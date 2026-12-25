using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class BeatmapTests
    {
        private const string V1 = "{\"title\":\"Тест\",\"audioFile\":\"a.wav\",\"duration\":5,\"notes\":[{\"id\":\"a\",\"lane\":0,\"time\":1},{\"id\":\"b\",\"lane\":4,\"time\":2}]}";

        [Test]
        public void V1_IsMigrated()
        {
            Beatmap map = BeatmapSerializer.Parse(V1);
            Assert.AreEqual("kick", map.Notes[0].Instrument);
            Assert.AreEqual("crash", map.Notes[1].Instrument);
            Assert.AreEqual("a.wav", map.AudioSource);
            Assert.IsTrue(BeatmapSerializer.Write(map).Contains("\"schemaVersion\": 2"));
        }

        [Test]
        public void DemoMaps_AreValidDistinctAndRoundTrip()
        {
            IReadOnlyList<DemoSong> songs = DemoSong.CreateAll();
            foreach (DemoSong song in songs)
            {
                Assert.AreEqual(0, BeatmapSerializer.Validate(song.Map).Count);
                string json = BeatmapSerializer.Write(song.Map);
                Assert.AreEqual(json, BeatmapSerializer.Write(BeatmapSerializer.Parse(json)));
            }
            Assert.AreEqual(songs.Count, songs.Select(s => string.Join(",", s.Map.Notes.Select(n => n.Instrument + n.Time))).Distinct().Count());
        }

        [TestCase("\"lane\":0", "\"lane\":5")]
        [TestCase("\"id\":\"b\"", "\"id\":\"a\"")]
        [TestCase("\"time\":2", "\"time\":0.5")]
        [TestCase("\"time\":2", "\"time\":9")]
        [TestCase("\"duration\":5", "\"duration\":-1")]
        [TestCase("a.wav", "../../secret.wav")]
        [TestCase("{\"title\"", "{\"schemaVersion\":99,\"title\"")]
        [TestCase("\"time\":1}", "\"time\":\"1\"}")]
        [TestCase("]}", "]")]
        public void InvalidMaps_AreRejected(string from, string to)
        {
            Assert.IsTrue(V1.Contains(from));
            Assert.Throws<BeatmapException>(() => BeatmapSerializer.Parse(V1.Replace(from, to)));
        }

        [Test]
        public void Validation_ReportsAllProblems()
        {
            var map = new Beatmap { Duration = 1, Bpm = 1 };
            map.Notes.Add(new BeatmapNote { Id = "", Instrument = "gong", Time = 3, Velocity = 2 });
            Assert.IsTrue(BeatmapSerializer.Validate(map).Count >= 7);
        }

        [TestCase("Music/a.wav", true)]
        [TestCase("a..b.wav", true)]
        [TestCase("../a.wav", false)]
        [TestCase("Music/../../a", false)]
        [TestCase("/etc/passwd", false)]
        [TestCase("C:/a.wav", false)]
        [TestCase("a\\..\\b", false)]
        [TestCase("a/.. /b", false)]
        [TestCase("", false)]
        public void Paths_StayInsideContent(string path, bool safe) => Assert.AreEqual(safe, ContentPath.IsSafeRelative(path));

        [Test]
        public void Json_HandlesEscapesAndRejectsGarbage()
        {
            var o = (Dictionary<string, object>)Json.Parse("{\"a\":\"\\u0416\\n\\\"\",\"b\":[1,-2.5e1,true,null]}");
            Assert.AreEqual("Ж\n\"", o["a"]);
            Assert.AreEqual(-25.0, ((List<object>)o["b"])[1]);
            Assert.AreEqual(Json.Write(o), Json.Write(Json.Parse(Json.Write(o))));
            foreach (string bad in new[] { "", "{", "[1,]", "{\"a\":1,\"a\":2}", "1 2", "\"\\x\"", new string('[', 200), "NaN", "1e999" })
                Assert.Throws<JsonFormatException>(() => Json.Parse(bad));
        }
    }

    public class StudioTests
    {
        private static BeatmapStudio Studio()
        {
            var s = new BeatmapStudio(new Beatmap { TrackId = "s", Title = "S", Duration = 10, Bpm = 120 });
            s.Add("kick", 1.02);
            s.Add("snare", 1.49);
            s.Add("kick", 2);
            return s;
        }

        private static string Times(BeatmapStudio s) => string.Join(" ", s.Map.Notes.Select(n => n.Instrument[0] + n.Time.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));

        [Test]
        public void Add_SnapsAndRejectsDuplicate()
        {
            BeatmapStudio s = Studio();
            Assert.AreEqual("k1 s1.5 k2", Times(s));
            Assert.IsNull(s.Add("kick", 1.01));
        }

        [Test]
        public void MoveDeleteUndoRedo()
        {
            BeatmapStudio s = Studio();
            s.Select(n => n.Time < 1.8);
            s.MoveSelected(1.5);
            Assert.AreEqual("k2 k2.5 s3", Times(s));
            Assert.AreEqual(2, s.DeleteSelected());
            Assert.AreEqual("k2", Times(s));
            s.Undo();
            s.Undo();
            Assert.AreEqual("k1 s1.5 k2", Times(s));
            s.Redo();
            Assert.AreEqual("k2 k2.5 s3", Times(s));
            s.Add("tom", 5);
            Assert.IsFalse(s.CanRedo);
        }

        [Test]
        public void Move_KeepsIntervalsAtEdges()
        {
            BeatmapStudio s = Studio();
            s.Select(n => true);
            s.MoveSelected(-50);
            Assert.AreEqual("k0 s0.5 k1", Times(s));
            s.MoveSelected(50);
            Assert.AreEqual("k9 s9.5 k10", Times(s));
        }

        [Test]
        public void CopyPaste_CreatesNewIdsAndPlayableMap()
        {
            BeatmapStudio s = Studio();
            s.Select(n => true);
            s.Copy();
            Assert.AreEqual(3, s.Paste(4));
            Assert.AreEqual(0, s.Paste(4));
            Assert.AreEqual(2, s.Paste(9.5));
            Assert.AreEqual(8, s.Map.Notes.Select(n => n.Id).Distinct().Count());
            Beatmap map = BeatmapSerializer.Parse(BeatmapSerializer.Write(s.Map));
            var perfect = map.Notes.Select(n => new GameAction(n.Time, n.Instrument, "test"));
            Assert.AreEqual(8, GameSession.Simulate(map, new RecordedInputProvider(perfect)).Perfect);
        }

        [Test]
        public void Onsets_FindSynthesizedHits()
        {
            var audio = new float[SoundSynth.SampleRate * 4];
            float[] snare = SoundSynth.Drum("snare");
            double[] expected = { 0.5, 1.0, 1.75, 2.5, 3.1 };
            foreach (double t in expected)
                for (int i = 0; i < snare.Length; i++) audio[(int)(t * SoundSynth.SampleRate) + i] += snare[i];
            List<double> found = OnsetDetector.Detect(audio, SoundSynth.SampleRate);
            Assert.AreEqual(expected.Length, found.Count);
            for (int i = 0; i < expected.Length; i++) Make.Near(expected[i], found[i], 0.015);
            Assert.AreEqual(0, OnsetDetector.Detect(new float[44100], 44100).Count);
        }
    }

    public class AudioTests
    {
        [Test]
        public void Drums_AreAudibleBoundedAndReproducible()
        {
            foreach (string id in InstrumentIds.Basic)
            {
                float[] a = SoundSynth.Drum(id), b = SoundSynth.Drum(id);
                Assert.IsTrue(a.SequenceEqual(b));
                Assert.IsTrue(a.All(v => Math.Abs(v) <= 1f));
                Assert.IsTrue(a.Max() > 0.3f);
                Assert.IsTrue(Math.Abs(a[a.Length - 1]) < 0.01f);
            }
        }

        [Test]
        public void Backing_MatchesMapDuration()
        {
            DemoSong song = DemoSong.CreateAll()[2];
            float[] audio = song.RenderBacking();
            Make.Near(song.Map.Duration, (double)audio.Length / SoundSynth.SampleRate, 0.001);
            Assert.IsTrue(audio.All(v => Math.Abs(v) <= 0.71f));
        }

        [Test]
        public void Wav_HasCorrectHeader()
        {
            var stream = new MemoryStream();
            SoundSynth.WriteWav(stream, new[] { 0f, 1f, -1f });
            byte[] b = stream.ToArray();
            Assert.AreEqual(50, b.Length);
            Assert.AreEqual(6, BitConverter.ToInt32(b, 40));
            Assert.AreEqual((short)32767, BitConverter.ToInt16(b, 46));
        }
    }

    public class ProfileTests
    {
        private static void WithStore(Action<ProfileStore, string> test)
        {
            string dir = Path.Combine(Path.GetTempPath(), "symphony-" + Guid.NewGuid().ToString("N"));
            try { string file = Path.Combine(dir, "profile.json"); test(new ProfileStore(file), file); }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        private static SessionReport Report(int score) => new SessionReport { TrackId = "t", Score = score, Accuracy = 0.5, MaxCombo = 3 };

        [Test]
        public void SaveLoad_KeepsSettingsAndRecords() => WithStore((store, file) =>
        {
            var p = new PlayerProfile { Language = "en", LatencyMs = 35, LeftHanded = true };
            Assert.IsTrue(p.Submit(Report(100)));
            Assert.IsFalse(p.Submit(Report(90)));
            store.Save(p);
            PlayerProfile q = store.Load();
            Assert.AreEqual(p.Write(), q.Write());
            Assert.AreEqual(100, q.Best["t"].Score);
        });

        [Test]
        public void CorruptedFile_IsRestoredFromBackup() => WithStore((store, file) =>
        {
            store.Save(new PlayerProfile { LatencyMs = 10 });
            store.Save(new PlayerProfile { LatencyMs = 20 });
            File.WriteAllText(file, "{ обрыв");
            Make.Near(10, store.Load().LatencyMs);
            Assert.IsTrue(store.LastProblem.Length > 0);
            Assert.IsTrue(File.Exists(file + ".corrupt"));
            store.Save(new PlayerProfile { LatencyMs = 30 });
            Make.Near(30, store.Load().LatencyMs);
            store.Delete();
            Make.Near(0, store.Load().LatencyMs);
        });

        [Test]
        public void OutOfRangeSettings_AreClamped() =>
            Make.Near(1, PlayerProfile.Parse("{\"profileVersion\":1,\"musicVolume\":50}").MusicVolume);
    }
}
