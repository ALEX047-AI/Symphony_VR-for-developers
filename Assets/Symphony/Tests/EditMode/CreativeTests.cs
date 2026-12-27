using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class CreativeTests
    {
        private string folder;
        [SetUp] public void Open() => Directory.CreateDirectory(folder = Path.Combine(Path.GetTempPath(), "symphony-" + Guid.NewGuid().ToString("N")));
        [TearDown] public void Close() => Directory.Delete(folder, true);

        private static BeatmapStudio Studio() => new BeatmapStudio(new Beatmap { TrackId = "s", Title = "S", Duration = 20, Bpm = 120 });

        [Test]
        public void Tempo_ChangesInsideMapAndUndoes()
        {
            BeatmapStudio s = Studio();
            s.Add(InstrumentIds.Snare, 6);
            Assert.IsTrue(s.SetTempo(4.02, 60)); // встаёт на ближайшую линию сетки
            Assert.IsTrue(s.Map.TempoChanges.Count == 1 && Math.Abs(s.Map.TempoChanges[0].Time - 4) < 1e-9);
            TempoMap tempo = s.Map.CreateTempoMap();
            Assert.AreEqual(8.0, tempo.TimeToBeat(4), 1e-9);
            Assert.AreEqual(10.0, tempo.TimeToBeat(6), 1e-9);
            Assert.AreEqual(6.0, s.Map.Notes[0].Time, 1e-9); // звук не меняется, поэтому ноты остаются на месте
            Assert.IsTrue(s.SetTempo(4, 90) && s.Map.TempoChanges.Count == 1);
            Assert.IsFalse(s.SetTempo(4, 1000));
            Assert.IsTrue(s.SetTempo(0, 100) && s.Map.Bpm == 100);
            s.Undo(); s.Undo();
            Assert.IsTrue(s.Map.Bpm == 120 && s.Map.TempoChanges[0].Bpm == 60);
            s.Undo();
            Assert.AreEqual(0, s.Map.TempoChanges.Count);
            s.Redo();
            Assert.IsTrue(s.RemoveTempo(5) && s.Map.TempoChanges.Count == 0);
            Assert.IsFalse(s.RemoveTempo(5));
        }

        [Test]
        public void AlignBeat_PutsBeatUnderCursor()
        {
            BeatmapStudio s = Studio();
            Assert.IsTrue(s.AlignBeat(4.1)); // восемь долей за 4,1 с
            Assert.AreEqual(8 * 60 / 4.1, s.Map.Bpm, 1e-9);
            Assert.IsTrue(s.SetTempo(4.1, s.Map.Bpm));
            Assert.IsTrue(s.AlignBeat(8));
            Assert.AreEqual(16.0, s.Map.CreateTempoMap().TimeToBeat(8), 1e-6);
            Assert.AreEqual(8.0, s.Map.CreateTempoMap().TimeToBeat(4.1), 1e-6);
            Assert.IsFalse(s.AlignBeat(0.1));
            Assert.AreEqual(0, BeatmapSerializer.Validate(BeatmapSerializer.Parse(BeatmapSerializer.Write(s.Map))).Count);
        }

        [Test]
        public void Theme_SurvivesSavingAndRejectsBadFiles()
        {
            var t = new VenueTheme { Name = "Северный зал", Base = "hall", Accent = VenueTheme.Hue(5), HazeAmount = 1.5, Crowd = 2, Props = VenueTheme.Decor("columns") };
            t.SetAir("mist");
            VenueTheme back = VenueTheme.Parse(t.Write());
            Assert.AreEqual(t.Write(), back.Write());
            Assert.IsTrue(back.Air == "mist" && back.DecorId == "columns" && VenueTheme.HueOf(back.Accent) == 5 && !back.Accent2.HasValue);
            Assert.AreEqual(t.Props.Count, back.Parts().Count);
            foreach (string bad in new[]
            {
                "{}", "{\"themeVersion\":1,\"name\":\"a\",\"base\":\"moon\"}", "{\"themeVersion\":1,\"name\":\"a\",\"colors\":{\"sky\":\"red\"}}", "{\"themeVersion\":1,\"name\":\"a\",\"light\":50}",
                "{\"themeVersion\":1,\"name\":\"a\",\"props\":[{\"shape\":\"box\",\"at\":[0,1,1],\"size\":[1,1,1]}]}", "{\"themeVersion\":1,\"name\":\"a\",\"props\":[{\"shape\":\"box\",\"at\":[9,1],\"size\":[1,1,1]}]}",
                "{\"themeVersion\":1,\"name\":\"a\",\"props\":[{\"shape\":\"cat\",\"at\":[9,1,1],\"size\":[1,1,1]}]}"
            }) Assert.Throws<JsonFormatException>(() => VenueTheme.Parse(bad));
            foreach (string id in VenueTheme.Decors) Assert.IsFalse(VenueTheme.Decor(id).Any(VenueTheme.Blocks), id);
        }

        [Test]
        public void Themes_LoadFromFolderAndFallBackToArena()
        {
            var themes = new VenueThemes(folder);
            string id = themes.Add(new VenueTheme { Name = "Моя", Base = "park" });
            File.WriteAllText(Path.Combine(folder, "broken.json"), "{");
            themes = new VenueThemes(folder);
            Assert.IsTrue(themes.Ids.Contains(id) && themes.Ids.Count == StageModel.Venues.Length + 1 && themes.Problems.Count == 1);
            Assert.AreEqual("park", themes.BaseOf(id));
            Assert.AreEqual("arena", themes.BaseOf(VenueTheme.Prefix + "missing"));
            Assert.AreEqual(StageModel.RecordRoom, themes.BaseOf(StageModel.RecordRoom));
            Assert.IsFalse(VenueTheme.IsVenue(VenueTheme.Prefix + "../x"));
            var plan = new ConcertPlan();
            plan.Items.Add(new ConcertPlan.Item { TrackId = "a", Venue = id });
            Assert.AreEqual(id, ConcertPlan.Parse(plan.Write()).Items[0].Venue);
            Assert.AreEqual(id, PlayerProfile.Parse(new PlayerProfile { Venue = id }.Write()).Venue);
            themes.Delete(id);
            Assert.AreEqual(StageModel.Venues.Length, themes.Ids.Count);
        }

        private (UserLibrary Library, VenueThemes Themes) Computer(string name) => (new UserLibrary(Path.Combine(folder, name, "Songs")), new VenueThemes(Path.Combine(folder, name, "Venues")));

        private static Beatmap Song(UserLibrary library, string title, int seed)
        {
            var audio = new float[SoundSynth.SampleRate * 3];
            for (int i = 0; i < audio.Length; i++) audio[i] = (float)Math.Sin(i * 0.01 * seed) * 0.4f;
            Beatmap map = library.Create(title, audio, 100);
            map.Notes.Add(new BeatmapNote { Id = "n1", Instrument = InstrumentIds.Snare, Time = 1 });
            library.Save(map);
            return map;
        }

        [Test]
        public void Pack_MovesConcertToAnotherComputer()
        {
            (UserLibrary library, VenueThemes themes) = Computer("one");
            Beatmap map = Song(library, "groove", 3);
            string venue = themes.Add(new VenueTheme { Name = "Лес", Base = "park", Props = VenueTheme.Decor("orbs") });
            var plan = new ConcertPlan();
            plan.Items.Add(new ConcertPlan.Item { TrackId = map.TrackId, Venue = venue });
            plan.Items.Add(new ConcertPlan.Item { TrackId = "ode-to-joy", Venue = "hall" });
            var file = new MemoryStream();
            ExchangePack.ForConcert("Вечер", "Автор", plan, library, themes).Write(file);

            (UserLibrary other, VenueThemes otherThemes) = Computer("two");
            Beatmap taken = Song(other, "groove", 7); // то же имя, другая музыка
            otherThemes.Add(new VenueTheme { Name = "Своя" });
            file.Position = 0;
            ExchangePack pack = ExchangePack.Read(file);
            Assert.IsTrue(pack.Title == "Вечер" && pack.Songs.Count == 1 && pack.Venues.Count == 1);
            ConcertPlan moved = pack.AddTo(other, otherThemes, out int songs, out int venues);
            Assert.IsTrue(songs == 1 && venues == 1 && moved.Items.Count == 2);
            Assert.IsTrue(moved.Items[0].TrackId != taken.TrackId && moved.Items[1].TrackId == "ode-to-joy");
            Assert.AreEqual("Лес", otherThemes.Find(moved.Items[0].Venue).Name);
            List<Track> all = other.Load();
            Assert.IsTrue(all.Count == 2 && other.Problems.Count == 0);
            Assert.IsTrue(library.AudioBytes(map).SequenceEqual(other.AudioBytes(all.First(t => t.Map.TrackId == moved.Items[0].TrackId).Map)));
            // Второй раз тот же файл ничего не добавляет.
            ConcertPlan again = pack.AddTo(other, otherThemes, out songs, out venues);
            Assert.IsTrue(songs == 0 && venues == 0 && again.Items[0].TrackId == moved.Items[0].TrackId);
        }

        [Test]
        public void Pack_RejectsBrokenAndHostileFiles()
        {
            Stream Zip(params (string Name, string Text)[] parts)
            {
                var s = new MemoryStream();
                using (var zip = new ZipArchive(s, ZipArchiveMode.Create, true))
                    foreach ((string name, string text) in parts) using (Stream e = zip.CreateEntry(name).Open()) { byte[] b = Encoding.UTF8.GetBytes(text); e.Write(b, 0, b.Length); }
                s.Position = 0;
                return s;
            }
            Assert.Throws<InvalidDataException>(() => ExchangePack.Read(new MemoryStream(new byte[] { 1, 2, 3 })));
            Assert.Throws<InvalidDataException>(() => ExchangePack.Read(Zip(("other", "1"))));
            Assert.Throws<InvalidDataException>(() => ExchangePack.Read(Zip(("pack.json", "{\"packVersion\":9}"))));
            Assert.Throws<InvalidDataException>(() => ExchangePack.Read(Zip(("pack.json", "{\"packVersion\":1,\"songs\":[\"a\"]}"))));
            // Имя карты с выходом из каталога не становится путём.
            (UserLibrary library, VenueThemes themes) = Computer("one");
            Beatmap map = Song(library, "x", 2);
            byte[] audio = library.AudioBytes(map);
            map.TrackId = "../../evil";
            var pack = new ExchangePack { Title = "t" };
            pack.Songs.Add((map, audio));
            var file = new MemoryStream();
            pack.Write(file);
            file.Position = 0;
            ExchangePack.Read(file).AddTo(library, themes, out int songs, out _);
            Assert.AreEqual(1, songs);
            Assert.IsTrue(Directory.GetFiles(folder, "*", SearchOption.AllDirectories).All(f => f.StartsWith(Path.Combine(folder, "one", "Songs"))));
            Assert.IsTrue(library.Load().All(t => t.Map.TrackId.StartsWith("user-")));
        }

        [Test]
        public void LightShow_IsSmoothAndSafe()
        {
            foreach (string style in LightShow.Styles)
                foreach (double bpm in new[] { 60.0, 128, 200, 400 })
                {
                    int flashes = 0;
                    double last = 0;
                    LightShow.State before = LightShow.At(style, 0, 1, 6, bpm);
                    for (int i = 1; i < 6000; i++) // 60 секунд по 10 мс
                    {
                        LightShow.State s = LightShow.At(style, i * 0.01 * bpm / 60, 1, 6, bpm);
                        if (s.Flash > last + 0.3) flashes++;
                        last = s.Flash;
                        if (style != "auto") Assert.IsTrue(Math.Abs(s.Yaw - before.Yaw) < 3 && Math.Abs(s.Pitch - before.Pitch) < 3, style);
                        before = s;
                    }
                    Assert.IsTrue(flashes <= 60 * LightShow.MaxFlashes + 1, style + " " + bpm + ": " + flashes);
                }
            Assert.AreEqual("wave", LightShow.StyleAt("auto", 3));
            Assert.AreEqual("sweep", LightShow.StyleAt("auto", 33));
        }
    }
}
