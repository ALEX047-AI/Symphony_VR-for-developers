using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SymphonyVR.Core
{
    /// <summary>
    /// Композиции, концерт и площадки одним файлом .symphony (архив zip). Файл приходит от другого человека, поэтому
    /// до записи проверяется целиком, а имена внутри архива не используются как пути.
    /// </summary>
    public sealed class ExchangePack
    {
        public const int CurrentVersion = 1, MaxSongs = 40, MaxEntries = 200;
        public const long MaxBytes = 300L * 1024 * 1024;
        public const string Extension = ".symphony";

        public string Title = "", Author = "";
        public readonly List<(Beatmap Map, byte[] Audio)> Songs = new List<(Beatmap, byte[])>();
        public readonly List<(string Id, VenueTheme Theme)> Venues = new List<(string, VenueTheme)>();
        /// <summary>Программа концерта или null, если передаются только композиции или площадки.</summary>
        public ConcertPlan Concert;

        /// <summary>Концерт вместе со своими композициями и площадками; встроенные есть у каждого.</summary>
        public static ExchangePack ForConcert(string title, string author, ConcertPlan plan, UserLibrary library, VenueThemes themes)
        {
            var pack = new ExchangePack { Title = title, Author = author, Concert = ConcertPlan.Parse(plan.Write()) };
            Dictionary<string, Track> own = library.Load().ToDictionary(t => t.Map.TrackId);
            foreach (string id in plan.Items.Select(i => i.TrackId).Distinct()) if (own.TryGetValue(id, out Track t)) pack.Songs.Add((t.Map, library.AudioBytes(t.Map)));
            foreach (string id in plan.Items.Select(i => i.Venue).Distinct()) if (themes.Find(id) is VenueTheme theme) pack.Venues.Add((id, theme));
            return pack;
        }

        public void Write(Stream stream)
        {
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                void Text(string name, string text)
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                    using (Stream s = zip.CreateEntry(name).Open()) s.Write(bytes, 0, bytes.Length);
                }
                var root = new Dictionary<string, object>
                {
                    ["packVersion"] = CurrentVersion, ["title"] = Title, ["author"] = Author,
                    ["songs"] = Songs.Select((s, i) => (object)("song-" + i)).ToList(), ["venues"] = Venues.Select(v => (object)v.Id).ToList()
                };
                if (Concert != null) root["concert"] = Concert.Write();
                Text("pack.json", Json.Write(root));
                for (int i = 0; i < Songs.Count; i++)
                {
                    Text("song-" + i + ".json", BeatmapSerializer.Write(Songs[i].Map));
                    using (Stream s = zip.CreateEntry("song-" + i + ".wav", CompressionLevel.Fastest).Open()) s.Write(Songs[i].Audio, 0, Songs[i].Audio.Length);
                }
                for (int i = 0; i < Venues.Count; i++) Text("venue-" + i + ".json", Venues[i].Theme.Write());
            }
        }

        /// <summary>Читает и проверяет файл. Любая неисправность — InvalidDataException с понятным текстом; на диск ничего не пишется.</summary>
        public static ExchangePack Read(Stream stream)
        {
            try
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, true))
                {
                    if (zip.Entries.Count > MaxEntries) throw new InvalidDataException("В файле слишком много частей.");
                    long left = MaxBytes;
                    byte[] Bytes(string name)
                    {
                        ZipArchiveEntry entry = zip.Entries.FirstOrDefault(e => e.FullName == name) ?? throw new InvalidDataException("В файле нет части " + name + ".");
                        using (Stream s = entry.Open())
                        using (var copy = new MemoryStream())
                        {
                            // Заявленному размеру верить нельзя: считаем то, что распаковали.
                            var buffer = new byte[81920];
                            for (int n; (n = s.Read(buffer, 0, buffer.Length)) > 0;)
                            {
                                if ((left -= n) < 0) throw new InvalidDataException("Файл распаковывается больше чем в " + MaxBytes / 1024 / 1024 + " МБ.");
                                copy.Write(buffer, 0, n);
                            }
                            return copy.ToArray();
                        }
                    }
                    string Text(string name) => Encoding.UTF8.GetString(Bytes(name));

                    Dictionary<string, object> root = Json.Obj(Json.Parse(Text("pack.json")), "Файл обмена");
                    if (Json.Int(root, "packVersion", 0) != CurrentVersion) throw new InvalidDataException("Файл сделан другой версией игры.");
                    var pack = new ExchangePack { Title = VenueTheme.CleanName(Json.Str(root, "title")), Author = VenueTheme.CleanName(Json.Str(root, "author")) };
                    List<object> songs = Json.Arr(root, "songs"), venues = Json.Arr(root, "venues");
                    if (songs.Count > MaxSongs || venues.Count > VenueThemes.MaxThemes) throw new InvalidDataException("В файле слишком много композиций или площадок.");
                    for (int i = 0; i < songs.Count; i++)
                    {
                        Beatmap map = BeatmapSerializer.Parse(Text("song-" + i + ".json"));
                        byte[] audio = Bytes("song-" + i + ".wav");
                        using (var check = new MemoryStream(audio)) WavFile.Read(check);
                        map.Title = Clean(map.Title); map.Artist = Clean(map.Artist); map.Author = Clean(map.Author); map.License = Clean(map.License);
                        pack.Songs.Add((map, audio));
                    }
                    for (int i = 0; i < venues.Count; i++) pack.Venues.Add((venues[i] as string ?? "", VenueTheme.Parse(Text("venue-" + i + ".json"))));
                    if (root.TryGetValue("concert", out object concert) && concert is List<object> items) pack.Concert = ConcertPlan.Parse(items);
                    return pack;
                }
            }
            catch (Exception ex) when (ex is JsonFormatException || ex is BeatmapException) { throw new InvalidDataException(ex.Message); }
        }

        private static string Clean(string s)
        {
            s = new string((s ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim();
            return s.Length == 0 ? "—" : s.Length > 100 ? s.Substring(0, 100) : s;
        }

        /// <summary>
        /// Добавляет содержимое к своему. Ничего не заменяется: то, что уже есть, пропускается, а при совпадении имён
        /// новое получает другое имя. Возвращает программу концерта с новыми именами или null.
        /// </summary>
        public ConcertPlan AddTo(UserLibrary library, VenueThemes themes, out int songs, out int venues)
        {
            songs = venues = 0;
            var names = new Dictionary<string, string>();
            foreach ((Beatmap map, byte[] audio) in Songs)
            {
                names[map.TrackId] = library.Add(map, audio, out bool fresh);
                if (fresh) songs++;
            }
            foreach ((string id, VenueTheme theme) in Venues)
            {
                string same = themes.Own.FirstOrDefault(k => themes.Find(k).Write() == theme.Write());
                if (same == null) { same = themes.Add(theme); venues++; }
                names["venue " + id] = same;
            }
            if (Concert == null) return null;
            ConcertPlan plan = ConcertPlan.Parse(Concert.Write());
            foreach (ConcertPlan.Item item in plan.Items)
            {
                if (names.TryGetValue(item.TrackId, out string track)) item.TrackId = track;
                if (names.TryGetValue("venue " + item.Venue, out string venue)) item.Venue = venue;
            }
            return plan;
        }
    }
}
