using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class MelodicTests
    {
        private static readonly string[] Tuned = Melodic.Profiles.Skip(1).ToArray();

        [Test]
        public void Parts_AreValidPlayableAndGetDenser()
        {
            foreach (DemoSong song in DemoSong.CreateAll())
                foreach (string profile in Tuned)
                {
                    List<Beatmap> maps = MapTools.Difficulties.Select(d => Melodic.Part(song, profile, d)).ToList();
                    foreach (Beatmap map in maps)
                    {
                        string name = map.TrackId;
                        Assert.AreEqual(0, BeatmapSerializer.Validate(map).Count, name + ": " + string.Join("; ", BeatmapSerializer.Validate(map)));
                        Assert.IsTrue(map.Notes.Count >= 12, name + ": мало нот, " + map.Notes.Count);
                        Assert.IsTrue(map.Notes.All(n => n.Pitch > 0), name);
                        Assert.IsTrue(map.Notes.Select(n => n.Instrument).Distinct().Count() >= 2, name + ": одна дорожка");
                        double gap = map.Notes.Zip(map.Notes.Skip(1), (a, b) => b.Time - a.Time).Min();
                        Assert.IsTrue(gap >= (map.Difficulty == "easy" ? 0.5 : map.Difficulty == "normal" ? 0.28 : 0.1), name + ": ноты чаще, чем можно сыграть, " + gap);
                        var perfect = map.Notes.Select(n => new GameAction(n.Time, n.Instrument, "test"));
                        Assert.AreEqual(map.Notes.Count, GameSession.Simulate(map, new RecordedInputProvider(perfect)).Perfect, name);
                    }
                    Assert.IsTrue(maps[0].Notes.Count <= maps[1].Notes.Count && maps[1].Notes.Count <= maps[2].Notes.Count, song.Map.TrackId);
                    // Один и тот же звук на всех сложностях лежит на одном бруске.
                    foreach (var pitch in maps.SelectMany(m => m.Notes).GroupBy(n => n.Pitch)) Assert.AreEqual(1, pitch.Select(n => n.Instrument).Distinct().Count());
                }
        }

        [Test]
        public void HigherNotes_NeverLieToTheLeft()
        {
            foreach (DemoSong song in DemoSong.CreateAll())
                foreach (string profile in Tuned)
                {
                    var order = Melodic.Part(song, profile, "hard").Notes.OrderBy(n => n.Pitch).Select(n => Melodic.LaneOf(n.Instrument)).ToList();
                    Assert.IsTrue(order.Zip(order.Skip(1), (a, b) => b >= a).All(x => x), song.Map.TrackId + " " + profile);
                }
        }

        [Test]
        public void Pitch_FollowsTheNearestNoteOfTheBar()
        {
            var map = new Beatmap { InstrumentProfile = Melodic.Marimba, Notes = { new BeatmapNote { Instrument = "bar3", Time = 1, Pitch = 70 }, new BeatmapNote { Instrument = "bar4", Time = 1.5, Pitch = 80 }, new BeatmapNote { Instrument = "bar3", Time = 2, Pitch = 71 } } };
            Assert.AreEqual(70, Melodic.PitchAt(map, "bar3", 0));
            Assert.AreEqual(70, Melodic.PitchAt(map, "bar3", 1.4));
            Assert.AreEqual(71, Melodic.PitchAt(map, "bar3", 1.6));
            Assert.AreEqual(60, Melodic.PitchAt(map, "bar1", 1));
            Assert.AreEqual(53, Melodic.PitchAt(null, "timp4", 1));
        }

        [Test]
        public void Tones_HaveTheRightPitchAndEndQuietly()
        {
            foreach (string profile in Tuned)
                foreach (int midi in new[] { 48, 60, 72 })
                {
                    float[] tone = Melodic.Tone(profile, midi);
                    double f = 440 * Math.Pow(2, (midi - 69) / 12.0) * (profile == Melodic.Bells ? 2 : 1);
                    // После атаки основной тон громче соседних полутонов.
                    double Level(double frequency)
                    {
                        double re = 0, im = 0;
                        for (int i = 4000; i < 24000 && i < tone.Length; i++) { double w = 2 * Math.PI * frequency * i / SoundSynth.SampleRate; re += tone[i] * Math.Cos(w); im += tone[i] * Math.Sin(w); }
                        return re * re + im * im;
                    }
                    Assert.IsTrue(Level(f) > 4 * Level(f * 1.0595) && Level(f) > 4 * Level(f / 1.0595), profile + " " + midi);
                    Assert.IsTrue(tone.Max(Math.Abs) <= 0.91f && Math.Abs(tone[tone.Length - 1]) < 0.01f);
                }
        }

        [Test]
        public void Backing_LeavesPlayerNotesOut()
        {
            DemoSong song = DemoSong.CreateAll().First(s => s.Map.TrackId == "ode-to-joy");
            Track easy = Track.From(song, "easy", Melodic.Marimba), hard = Track.From(song, "hard", Melodic.Marimba);
            Assert.IsTrue(easy.AudioId != hard.AudioId);
            float[] a = easy.Render(), b = hard.Render();
            Assert.AreEqual(a.Length, b.Length);
            Assert.IsFalse(a.SequenceEqual(b)); // на лёгком уровне часть мелодии доигрывает сопровождение
            Track slow = hard.AtSpeed(0.5);
            Assert.AreEqual(hard.Map.Notes.Count, slow.Map.Notes.Count);
            Assert.AreEqual(Melodic.Marimba, slow.Map.InstrumentProfile);
            Make.Near(slow.Map.Duration, slow.Render().Length / (double)SoundSynth.SampleRate, 0.01);
            Assert.AreEqual(b.Length, hard.WithDrums().Render().Length);
        }

        [Test]
        public void Map_KeepsPitchAndProfile()
        {
            Beatmap map = Melodic.Part(DemoSong.CreateAll()[0], Melodic.Bells, "normal"), copy = BeatmapSerializer.Parse(BeatmapSerializer.Write(map));
            Assert.AreEqual(Melodic.Bells, copy.InstrumentProfile);
            Assert.IsTrue(map.Notes.Select(n => n.Pitch).SequenceEqual(copy.Notes.Select(n => n.Pitch)));
            Assert.Throws<BeatmapException>(() => BeatmapSerializer.Parse(BeatmapSerializer.Write(map).Replace("\"bells\"", "\"violin\"")));
        }

        [Test]
        public void EveryBar_IsHitAlongItsWholeLengthAndNothingElse()
        {
            foreach (string profile in Tuned)
            {
                List<StrikePad> pads = StageModel.Pads(profile, false, 0, 0, 1, 1);
                Assert.IsTrue(pads.Select(p => p.Instrument).SequenceEqual(Melodic.Lanes(profile)));
                foreach (StrikePad pad in pads)
                    foreach (double shift in new[] { -0.9, 0, 0.9 })
                    {
                        var detector = new StrikeDetector(pads);
                        var hits = new List<string>();
                        for (int i = 0; i < 40; i++)
                        {
                            double t = i / 90.0;
                            Strike? strike = detector.Sample(t, StickTrajectory.Swing(pad, t, 0.2, 0.15, 2) + new Vec3(0, 0, 0).ShiftAlong(pad, shift * pad.HalfLength));
                            if (strike.HasValue) hits.Add(strike.Value.Instrument);
                        }
                        Assert.AreEqual(pad.Instrument, string.Join(",", hits), profile + " " + shift);
                    }
                for (int i = 1; i < pads.Count; i++) Assert.IsTrue((pads[i].Center - pads[i - 1].Center).Length > pads[i].Radius + pads[i - 1].Radius, "Соседние зоны пересекаются.");
                Assert.IsFalse(pads[0].Contains(pads[0].Center + new Vec3(pads[0].Radius + 0.01, 0, 0)));
            }
        }

        [Test]
        public void Models_AreCompleteAndStandOnTheFloor()
        {
            foreach (string profile in Tuned)
            {
                List<StrikePad> pads = StageModel.Pads(profile, false, 0, 0, 1, 1);
                List<ModelPart> parts = StageModel.Kit(profile, pads);
                foreach (StrikePad pad in pads) Assert.IsTrue(parts.Any(p => p.Instrument == pad.Instrument));
                double low = parts.SelectMany(p => p.Mesh.Vertices.Select(v => p.ToWorld(v).Y)).Min();
                Assert.IsTrue(low > -0.02 && low < 0.03, profile + ": низ модели " + low);
                Assert.IsTrue(parts.Sum(p => p.Mesh.Triangles.Count / 3) < 40000);
                Assert.IsNotNull(StageModel.Mallet(profile));
            }
            Assert.IsNull(StageModel.Mallet(Melodic.Kit));
        }

        [Test]
        public void FreeRecording_OnMarimbaBecomesMap()
        {
            var take = new FreeRecorder { Profile = Melodic.Marimba };
            for (int i = 0; i < 8; i++) take.Add(i * 0.5, Melodic.Bars[i], 0.8);
            Beatmap map = take.FillMap(new Beatmap { TrackId = "t", Title = "t", Bpm = 120, Duration = 10 }, 4);
            Assert.AreEqual(0, BeatmapSerializer.Validate(map).Count);
            Assert.AreEqual(72, map.Notes.Last().Pitch);
            Assert.IsTrue(take.Render(120, false).Max(Math.Abs) > 0.5f);
        }

        [Test]
        public void Duo_SplitsBarsInHalves()
        {
            Beatmap map = Melodic.Part(DemoSong.CreateAll().First(s => s.Map.TrackId == "ode-to-joy"), Melodic.Marimba, "hard");
            var duo = new DuoSession(map);
            foreach (BeatmapNote n in map.Notes) duo.Submit(new GameAction(n.Time, n.Instrument, "p"));
            duo.Update(map.Duration + 1);
            Assert.AreEqual(map.Notes.Count, duo.Finish().Sum(r => r.Perfect));
            Assert.IsTrue(duo.Players.All(p => p.Engine.Map.Notes.Count > 0));
        }
    }

    internal static class PadExtensions
    {
        /// <summary>Сдвиг точки вдоль бруска в плоскости зоны удара.</summary>
        public static Vec3 ShiftAlong(this Vec3 point, StrikePad pad, double distance)
        {
            var frame = new ModelPart { Up = pad.Normal };
            return point + frame.ToWorld(new Vec3(0, 0, distance), true);
        }
    }
}
