using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    public static class InstrumentIds
    {
        public const string Kick = "kick", Snare = "snare", HiHat = "hihat", Tom = "tom", Crash = "crash", Floor = "floor", Ride = "ride";
        /// <summary>Набор первых версий: порядок совпадает с дорожками формата v1.</summary>
        public static readonly IReadOnlyList<string> Basic = new[] { Kick, Snare, HiHat, Tom, Crash };
        /// <summary>Вся установка. Порядок совпадает с клавишами A, S, D, F, G, H, J; новые инструменты добавляются в конец.</summary>
        public static readonly IReadOnlyList<string> All = new[] { Kick, Snare, HiHat, Tom, Crash, Floor, Ride };

        public static bool IsCymbal(string id) => id == HiHat || id == Crash || id == Ride;
        public static int IndexOf(string id) { for (int i = 0; i < All.Count; i++) if (All[i] == id) return i; return -1; }
    }

    public sealed class BeatmapNote
    {
        public string Id;
        public double Time;
        public string Instrument;
        public double Velocity = 0.8; // 0..1, акцент — от 0.9
        public double Duration;       // 0 — одиночный удар
        public int Pitch;             // высота MIDI у мелодических инструментов, 0 — у барабанов

        public BeatmapNote Clone() => (BeatmapNote)MemberwiseClone();
    }

    public sealed class Beatmap
    {
        public string TrackId = "";
        public string Title = "";
        public string Artist = "";
        public string Author = "";
        public string License = "";
        public string AudioSource = "";
        public double Duration;
        public double Bpm = 120;
        public List<TempoChange> TempoChanges = new List<TempoChange>();
        public int BeatsPerBar = 4;
        public int BeatUnit = 4;
        public string Difficulty = "normal";
        public string InstrumentProfile = "kit7";
        public double TimingOffset;
        public double PreviewStart;
        public double PreviewDuration = 10;
        public List<string> Tags = new List<string>();
        public List<BeatmapNote> Notes = new List<BeatmapNote>();

        public TempoMap CreateTempoMap() => new TempoMap(Bpm, TempoChanges);
    }

    public sealed class BeatmapException : Exception
    {
        public IReadOnlyList<string> Problems { get; }
        public BeatmapException(IReadOnlyList<string> problems) : base(string.Join("; ", problems)) { Problems = problems; }
    }

    /// <summary>Чтение, проверка, миграция и запись музыкальных карт.</summary>
    public static class BeatmapSerializer
    {
        public const int CurrentVersion = 2;
        public const int MaxNotes = 50000;

        public static Beatmap Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new BeatmapException(new[] { "Пустая музыкальная карта." });
            Beatmap map;
            try
            {
                Dictionary<string, object> root = Json.Obj(Json.Parse(json), "Карта");
                // В исходном прототипе поля schemaVersion не было: такая карта считается версией 1.
                int version = Json.Int(root, "schemaVersion", 1);
                if (version == 1) root = MigrateV1(root);
                else if (version != CurrentVersion)
                    throw new JsonFormatException("Версия формата " + version + " не поддерживается.");
                map = Read(root);
            }
            catch (JsonFormatException ex) { throw new BeatmapException(new[] { ex.Message }); }
            List<string> problems = Validate(map);
            if (problems.Count > 0) throw new BeatmapException(problems);
            if (map.InstrumentProfile == "basic5") map.InstrumentProfile = Melodic.Kit; // старый набор входит в новый, поэтому карту можно дополнять
            return map;
        }

        private static Dictionary<string, object> MigrateV1(Dictionary<string, object> v1)
        {
            var notes = new List<object>();
            foreach (object item in Json.Arr(v1, "notes"))
            {
                Dictionary<string, object> n = Json.Obj(item, "Нота");
                int lane = Json.Int(n, "lane", -1);
                if (lane < 0 || lane >= InstrumentIds.Basic.Count) throw new JsonFormatException("Неверная дорожка " + lane + ".");
                notes.Add(new Dictionary<string, object>
                {
                    ["id"] = Json.Str(n, "id"),
                    ["time"] = Json.Num(n, "time", double.NaN),
                    ["instrument"] = InstrumentIds.Basic[lane]
                });
            }
            string title = Json.Str(v1, "title");
            return new Dictionary<string, object>
            {
                ["trackId"] = "legacy", ["title"] = title, ["audioSource"] = Json.Str(v1, "audioFile"),
                ["duration"] = Json.Num(v1, "duration", double.NaN), ["bpm"] = 120.0, ["notes"] = notes
            };
        }

        private static Beatmap Read(Dictionary<string, object> o)
        {
            var map = new Beatmap
            {
                TrackId = Json.Str(o, "trackId"), Title = Json.Str(o, "title"), Artist = Json.Str(o, "artist"),
                Author = Json.Str(o, "author"), License = Json.Str(o, "license"), AudioSource = Json.Str(o, "audioSource"),
                Duration = Json.Num(o, "duration", double.NaN), Bpm = Json.Num(o, "bpm", double.NaN),
                Difficulty = Json.Str(o, "difficulty", "normal"),
                InstrumentProfile = Json.Str(o, "instrumentProfile", "basic5"),
                TimingOffset = Json.Num(o, "timingOffset", 0), PreviewStart = Json.Num(o, "previewStart", 0),
                PreviewDuration = Json.Num(o, "previewDuration", 10)
            };
            string[] signature = Json.Str(o, "timeSignature", "4/4").Split('/');
            if (signature.Length != 2 || !int.TryParse(signature[0], out map.BeatsPerBar) || !int.TryParse(signature[1], out map.BeatUnit))
                throw new JsonFormatException("timeSignature должен иметь вид 4/4.");
            foreach (object item in Json.Arr(o, "tempoChanges"))
            {
                Dictionary<string, object> c = Json.Obj(item, "Смена темпа");
                map.TempoChanges.Add(new TempoChange(Json.Num(c, "time", double.NaN), Json.Num(c, "bpm", double.NaN)));
            }
            foreach (object tag in Json.Arr(o, "tags"))
                map.Tags.Add(tag as string ?? throw new JsonFormatException("Метка должна быть строкой."));
            foreach (object item in Json.Arr(o, "notes"))
            {
                Dictionary<string, object> n = Json.Obj(item, "Нота");
                map.Notes.Add(new BeatmapNote
                {
                    Id = Json.Str(n, "id"), Time = Json.Num(n, "time", double.NaN), Instrument = Json.Str(n, "instrument"),
                    Velocity = Json.Num(n, "velocity", 0.8), Duration = Json.Num(n, "duration", 0), Pitch = Json.Int(n, "pitch", 0)
                });
            }
            return map;
        }

        /// <summary>Возвращает все найденные ошибки сразу, чтобы автор карты исправил их за один проход.</summary>
        public static List<string> Validate(Beatmap map)
        {
            var problems = new List<string>();
            if (string.IsNullOrWhiteSpace(map.TrackId)) problems.Add("Не указан trackId.");
            if (string.IsNullOrWhiteSpace(map.Title)) problems.Add("Не указан title.");
            bool durationOk = Guard.IsFinite(map.Duration) && map.Duration > 0;
            if (!durationOk) problems.Add("duration должен быть положительным числом.");
            if (map.BeatsPerBar < 1 || map.BeatsPerBar > 32 || !new[] { 1, 2, 4, 8, 16 }.Contains(map.BeatUnit))
                problems.Add("Неверный музыкальный размер.");
            if (!Guard.IsFinite(map.TimingOffset) || Math.Abs(map.TimingOffset) > 10) problems.Add("Неверный timingOffset.");
            if (!(map.PreviewStart >= 0) || !(map.PreviewDuration >= 0)) problems.Add("Неверные параметры предпрослушивания.");
            if (!string.IsNullOrEmpty(map.AudioSource) && !ContentPath.IsSafeRelative(map.AudioSource))
                problems.Add("audioSource выходит за пределы разрешённого каталога.");
            try { map.CreateTempoMap(); }
            catch (ArgumentException ex) { problems.Add("Темп: " + ex.Message); }
            if (map.Notes.Count > MaxNotes) problems.Add("Слишком много нот.");

            if (map.InstrumentProfile != "basic5" && !Melodic.Profiles.Contains(map.InstrumentProfile)) problems.Add("Неизвестный набор инструментов " + map.InstrumentProfile + ".");

            var ids = new HashSet<string>();
            double previous = double.NegativeInfinity;
            for (int i = 0; i < map.Notes.Count; i++)
            {
                BeatmapNote n = map.Notes[i];
                string name = "Нота " + (i + 1) + ": ";
                if (string.IsNullOrWhiteSpace(n.Id)) problems.Add(name + "нет id.");
                else if (!ids.Add(n.Id)) problems.Add(name + "повтор id " + n.Id + ".");
                if (string.IsNullOrWhiteSpace(n.Instrument)) problems.Add(name + "не указан инструмент.");
                else if ((map.InstrumentProfile == "basic5" ? InstrumentIds.Basic : Melodic.Lanes(map.InstrumentProfile)).Contains(n.Instrument) == false)
                    problems.Add(name + "неизвестный инструмент " + n.Instrument + ".");
                if (n.Pitch < 0 || n.Pitch > 127) problems.Add(name + "pitch вне диапазона 0–127.");
                if (!(n.Velocity > 0 && n.Velocity <= 1)) problems.Add(name + "velocity вне диапазона (0; 1].");
                if (!Guard.IsFinite(n.Time) || n.Time < 0) { problems.Add(name + "неверное время."); continue; }
                if (!(n.Duration >= 0) || (durationOk && n.Time + n.Duration > map.Duration)) problems.Add(name + "выходит за конец композиции.");
                if (n.Time < previous) problems.Add(name + "нарушен порядок времени.");
                previous = n.Time;
            }
            return problems;
        }

        public static string Write(Beatmap map)
        {
            List<string> problems = Validate(map);
            if (problems.Count > 0) throw new BeatmapException(problems);
            return Json.Write(new Dictionary<string, object>
            {
                ["schemaVersion"] = CurrentVersion, ["trackId"] = map.TrackId, ["title"] = map.Title,
                ["artist"] = map.Artist, ["author"] = map.Author, ["license"] = map.License,
                ["audioSource"] = map.AudioSource, ["duration"] = map.Duration, ["bpm"] = map.Bpm,
                ["tempoChanges"] = map.TempoChanges.Select(c => (object)new Dictionary<string, object> { ["time"] = c.Time, ["bpm"] = c.Bpm }).ToList(),
                ["timeSignature"] = map.BeatsPerBar + "/" + map.BeatUnit, ["difficulty"] = map.Difficulty,
                ["instrumentProfile"] = map.InstrumentProfile, ["timingOffset"] = map.TimingOffset,
                ["previewStart"] = map.PreviewStart, ["previewDuration"] = map.PreviewDuration,
                ["tags"] = map.Tags.Cast<object>().ToList(),
                ["notes"] = map.Notes.Select(WriteNote).ToList()
            });
        }

        private static object WriteNote(BeatmapNote n)
        {
            var o = new Dictionary<string, object> { ["id"] = n.Id, ["time"] = n.Time, ["instrument"] = n.Instrument, ["velocity"] = n.Velocity, ["duration"] = n.Duration };
            if (n.Pitch > 0) o["pitch"] = n.Pitch;
            return o;
        }
    }

    public static class ContentPath
    {
        /// <summary>Разрешены только относительные пути без выхода вверх, дисков и спецсимволов.</summary>
        public static bool IsSafeRelative(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(new[] { ':', '\\', '\0', '*', '?', '"', '<', '>', '|' }) >= 0) return false;
            return path.Split('/').All(part => part.Length > 0 && part.Trim(' ', '.').Length > 0);
        }
    }
}
