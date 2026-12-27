using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class TrackTests
    {
        [Test]
        public void Difficulties_DifferInDensityAndStayValid()
        {
            foreach (DemoSong song in DemoSong.CreateAll())
            {
                List<Beatmap> maps = MapTools.Difficulties.Select(d => MapTools.Arrange(song.Map, d)).ToList();
                foreach (Beatmap m in maps)
                {
                    Assert.AreEqual("", string.Join(";", BeatmapSerializer.Validate(m)));
                    Assert.AreEqual(m.Notes.Count, m.Notes.Select(n => n.Instrument + Math.Round(n.Time, 3)).Distinct().Count());
                }
                Assert.IsTrue(maps[0].Notes.Count < maps[1].Notes.Count && maps[1].Notes.Count < maps[2].Notes.Count, song.Map.TrackId + ": " + string.Join(" ", maps.Select(m => m.Notes.Count)));
                Assert.AreEqual(3, maps.Select(m => m.TrackId).Distinct().Count());
            }
        }

        [Test]
        public void Songs_SoundDifferent()
        {
            var prints = new List<string>();
            foreach (DemoSong song in DemoSong.CreateAll())
            {
                float[] data = song.AtSpeed(2).RenderBacking();
                Assert.IsTrue(data.Max(Math.Abs) <= 0.94f && data.All(v => !float.IsNaN(v)));
                Assert.IsTrue(data.Select(v => (double)v * v).Average() > 1e-4, song.Map.TrackId + " почти не слышна");
                prints.Add(string.Join(",", data.Skip(30000).Take(50).Select(v => Math.Round(v, 3))));
            }
            Assert.AreEqual(prints.Count, prints.Distinct().Count());
        }

        [Test]
        public void Speed_ScalesTimeButKeepsBeats()
        {
            Track normal = Track.From(DemoSong.CreateAll()[2]), slow = normal.AtSpeed(0.5);
            Assert.AreEqual(normal.Bars, slow.Bars);
            for (int i = 0; i < normal.Map.Notes.Count; i += 25)
                Assert.IsTrue(Math.Abs(normal.Map.CreateTempoMap().TimeToBeat(normal.Map.Notes[i].Time) - slow.Map.CreateTempoMap().TimeToBeat(slow.Map.Notes[i].Time)) < 1e-3);
            Assert.AreEqual(0, BeatmapSerializer.Validate(slow.Map).Count);
        }

        [Test]
        public void Practice_RepeatsSectionAfterCountIn()
        {
            Track track = Track.From(DemoSong.CreateAll()[0]);
            Track part = track.Practice(2, 4, 0.75, 3);
            double bar = 4 * 60 / (90 * 0.75);
            Assert.AreEqual(0, BeatmapSerializer.Validate(part.Map).Count);
            Assert.IsTrue(Math.Abs(part.Map.Duration - bar * 9) < 1e-6);
            int one = track.Map.Notes.Count(n => n.Time >= 2 * 4 * 60 / 90.0 - 1e-6 && n.Time < 4 * 4 * 60 / 90.0 - 1e-6);
            Assert.AreEqual(one * 3, part.Map.Notes.Count);
            Assert.IsTrue(Math.Abs(part.Map.Notes[0].Time - bar) < 1e-4);
            float[] sound = part.Render();
            Assert.IsTrue(Math.Abs(sound.Length / (double)SoundSynth.SampleRate - part.Map.Duration) < 0.01);
            Assert.IsTrue(sound.Skip((int)(bar * 1.2 * SoundSynth.SampleRate)).Take(4000).Any(v => Math.Abs(v) > 0.01f));
            Assert.Throws<ArgumentOutOfRangeException>(() => track.Practice(3, 3, 1, 1));
        }

        [Test]
        public void Lessons_ArePassedByGoodPlayingOnly()
        {
            foreach (Lesson lesson in Lesson.All())
            {
                Assert.AreEqual(0, BeatmapSerializer.Validate(lesson.Track.Map).Count);
                SessionReport good = GameSession.Simulate(lesson.Track.Map, new RecordedInputProvider(VirtualPlayer.Perform(lesson.Track.Map, RivalLevel.All.Last(), 7)));
                SessionReport silent = GameSession.Simulate(lesson.Track.Map, new RecordedInputProvider(new GameAction[0]));
                Assert.IsTrue(Lesson.Passed(good), lesson.Id);
                Assert.IsFalse(Lesson.Passed(silent));
            }
        }

        [Test]
        public void Challenges_AreReachableAndNotFree()
        {
            IReadOnlyList<DemoSong> songs = DemoSong.CreateAll();
            foreach (Challenge c in Challenge.All())
            {
                Beatmap map = c.CreateTrack(songs).Map;
                SessionReport perfect = GameSession.Simulate(map, new RecordedInputProvider(map.Notes.Select(n => new GameAction(n.Time, n.Instrument, "test"))));
                SessionReport silent = GameSession.Simulate(map, new RecordedInputProvider(new GameAction[0]));
                Assert.IsTrue(c.Met(perfect), c.Id);
                Assert.IsFalse(c.Met(silent), c.Id);
            }
        }

        [TestCase(16, 1, 44100)]
        [TestCase(24, 2, 48000)]
        [TestCase(32, 2, 22050)]
        public void Wav_IsReadInCommonFormats(int bits, int channels, int rate)
        {
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            int frames = rate / 2, frame = channels * bits / 8;
            foreach (char c in "RIFF") w.Write((byte)c);
            w.Write(36 + frames * frame);
            foreach (char c in "WAVEfmt ") w.Write((byte)c);
            w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * frame); w.Write((short)frame); w.Write((short)bits);
            foreach (char c in "data") w.Write((byte)c);
            w.Write(frames * frame);
            for (int i = 0; i < frames; i++)
                for (int c = 0; c < channels; c++)
                {
                    int v = (int)(Math.Sin(2 * Math.PI * 440 * i / rate) * 0.5 * int.MaxValue);
                    for (int b = 4 - bits / 8; b < 4; b++) w.Write((byte)(v >> (b * 8)));
                }
            stream.Position = 0;
            float[] data = WavFile.Read(stream);
            Assert.IsTrue(Math.Abs(data.Length - 22050) <= 2);
            Assert.IsTrue(Math.Abs(data.Max() - 0.5) < 0.01);
            int crossings = Enumerable.Range(1, data.Length - 1).Count(i => data[i - 1] < 0 && data[i] >= 0);
            Assert.IsTrue(Math.Abs(crossings - 220) <= 2);
        }

        [Test]
        public void Wav_RejectsGarbage()
        {
            Assert.Throws<InvalidDataException>(() => WavFile.Read(new MemoryStream(new byte[100])));
            Assert.Throws<InvalidDataException>(() => WavFile.Read(new MemoryStream(new byte[] { 82, 73, 70, 70 })));
        }

        [Test]
        public void UserLibrary_GoesFromAudioToPlayedResult()
        {
            string folder = Path.Combine(Path.GetTempPath(), "symphony-library-" + Guid.NewGuid().ToString("N"));
            try
            {
                var library = new UserLibrary(folder);
                float[] audio = LatencyCalibrator.ClickTrack(0.5, 16);
                Beatmap map = library.Create("Моя Song 1", audio, 120);
                var studio = new BeatmapStudio(map);
                foreach (double t in OnsetDetector.Detect(audio, SoundSynth.SampleRate)) studio.Add(InstrumentIds.Snare, t);
                Assert.IsTrue(map.Notes.Count >= 14);
                library.Save(map);
                library.Save(map); // повторное сохранение оставляет резервную копию
                File.WriteAllText(Path.Combine(folder, "broken.json"), "{");
                Track track = library.Load().Single();
                Assert.AreEqual(1, library.Problems.Count);
                Assert.IsTrue(Math.Abs(track.Render().Length - audio.Length) <= 1);
                SessionReport r = GameSession.Simulate(track.Map, new RecordedInputProvider(track.Map.Notes.Select(n => new GameAction(n.Time, n.Instrument, "test"))));
                Assert.AreEqual(track.Map.Notes.Count, r.Perfect);
                Assert.IsTrue(library.Create("Моя Song 1", audio, 120).TrackId != map.TrackId);
                library.Delete(map);
                Assert.AreEqual(0, library.Load().Count);
                Assert.IsFalse(File.Exists(Path.Combine(folder, map.AudioSource)));
                map.TrackId = "../x";
                Assert.Throws<ArgumentException>(() => library.Save(map));
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        [Test]
        public void Onset_IsAssignedToDrum()
        {
            foreach (string id in new[] { InstrumentIds.Kick, InstrumentIds.Snare, InstrumentIds.HiHat })
            {
                var data = new float[SoundSynth.SampleRate];
                Array.Copy(SoundSynth.Drum(id), 0, data, 10000, 5000);
                Assert.AreEqual(id, OnsetDetector.Classify(data, SoundSynth.SampleRate, 10000.0 / SoundSynth.SampleRate));
            }
        }

        [Test]
        public void LoopAccuracy_ShowsEachRepeat()
        {
            Beatmap map = Track.From(DemoSong.CreateAll()[0]).Practice(2, 3, 1, 2).Map;
            var session = new GameSession(map);
            foreach (BeatmapNote n in map.Notes.Where(n => n.Id.StartsWith("r1-"))) session.Submit(new GameAction(n.Time, n.Instrument, "test"));
            session.Finish();
            Assert.AreEqual("0 1", string.Join(" ", MapTools.LoopAccuracy(session.Engine)));
        }

        [Test]
        public void FreeRecording_BecomesSoundAndMap()
        {
            var recorder = new FreeRecorder();
            recorder.Add(0.5, "kick", 1);
            recorder.Add(1, "snare", 1);
            float[] sound = recorder.Render(120, false);
            Assert.IsTrue(sound.Take(22000).All(v => v == 0) && Math.Abs(sound.Skip(22050).Take(400).Max(Math.Abs)) > 0.05f);
            Beatmap map = recorder.FillMap(new Beatmap { TrackId = "t", Title = "t", Bpm = 120, Duration = 8 }, 4);
            Assert.AreEqual("2.5 3", string.Join(" ", map.Notes.Select(n => n.Time.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }

        [TestCase(96, 0.2)]
        [TestCase(128, 0)]
        public void Tempo_IsEstimatedFromRegularPlaying(double bpm, double start)
        {
            var onsets = new List<double>();
            for (int i = 0; i < 64; i++) if (i % 8 != 3) onsets.Add(start + i * 30 / bpm + (i % 3 - 1) * 0.004);
            Assert.IsTrue(OnsetDetector.TryEstimateTempo(onsets, out double found, out double first));
            Assert.IsTrue(Math.Abs(found - bpm) <= 1, "найдено " + found);
            double beat = 60 / bpm, phase = (first - start) / beat * 2; // сетка восьмых: сильную долю по одинаковым ударам не отличить
            Assert.IsTrue(Math.Abs(phase - Math.Round(phase)) < 0.15, "первая доля " + first);
        }

        [Test]
        public void Tempo_IsFoundInSynthesizedDrums()
        {
            // Карты со сменой темпа пропускаются: метод ищет один темп на всю запись.
            foreach (DemoSong song in DemoSong.CreateAll().Where(s => s.Map.TempoChanges.Count == 0))
            {
                var recorder = new FreeRecorder();
                foreach (BeatmapNote n in song.Map.Notes.Where(n => n.Time < 24)) recorder.Add(n.Time, n.Instrument, n.Velocity);
                List<double> onsets = OnsetDetector.Detect(recorder.Render(song.Map.Bpm, false), SoundSynth.SampleRate);
                Assert.IsTrue(OnsetDetector.TryEstimateTempo(onsets, out double bpm, out double first));
                double ratio = bpm / song.Map.Bpm; // удвоенный темп — известное ограничение метода
                Assert.IsTrue(Math.Abs(ratio - 1) < 0.005 || Math.Abs(ratio - 2) < 0.01, song.Map.TrackId + ": " + bpm);
                int events = recorder.Actions.Select(a => a.Time).Distinct().Count();
                // Хвост крэша закрывает часть тихих ударов рядом с ним.
                Assert.IsTrue(onsets.Count >= events * 0.85 && onsets.Count <= events * 1.1, song.Map.TrackId + ": " + onsets.Count + " из " + events);
            }
        }

        [Test]
        public void FreeRecording_SnapsToGridWithoutDuplicates()
        {
            var recorder = new FreeRecorder();
            recorder.Add(0.51, "kick", 1);
            recorder.Add(0.49, "kick", 0.5);
            recorder.Add(0.76, "snare", 0);
            List<BeatmapNote> notes = recorder.ToNotes(120, 4);
            Assert.AreEqual("kick0.5 snare0.75", string.Join(" ", notes.Select(n => n.Instrument + n.Time.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }

        [Test]
        public void Profile_KeepsProgressAndAwardsOnce()
        {
            var p = new PlayerProfile { Venue = "studio", BestConcert = 5 };
            p.Favorites.Add("neon-avenue");
            var r = new SessionReport { TrackId = "t", Score = 10, Perfect = 120, MaxCombo = 120, Accuracy = 1, Rank = "S" };
            Assert.AreEqual("combo-100,concert,first,no-miss,rank-s", string.Join(",", p.Record(r, new DateTime(2026, 1, 2)).OrderBy(x => x, StringComparer.Ordinal)));
            Assert.AreEqual(0, p.Record(r, new DateTime(2026, 1, 2)).Count);
            PlayerProfile q = PlayerProfile.Parse(p.Write());
            Assert.AreEqual(p.Write(), q.Write());
            Assert.IsTrue(q.Favorites.Contains("neon-avenue") && q.History.Count == 2 && q.Venue == "studio");
        }

        [Test]
        public void Concert_SumsSongs()
        {
            var c = new ConcertResult();
            c.Songs.Add(new SessionReport { Score = 100, Perfect = 1 });
            c.Songs.Add(new SessionReport { Score = 50, Good = 2, Miss = 1 });
            Assert.AreEqual(150, c.Score);
            Assert.AreEqual(0.5, c.Accuracy);
            Assert.IsTrue(ConcertResult.Program.All(id => DemoSong.CreateAll().Any(s => s.Map.TrackId == id)));
        }
    }
}
