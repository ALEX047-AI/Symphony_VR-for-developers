using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class GrowthTests
    {
        private static HistoryEntry Entry(string track, double accuracy, double mean = 0, double spread = 20, string weak = "") =>
            new HistoryEntry { TrackId = track, Accuracy = accuracy, MeanErrorMs = mean, StdDevMs = spread, Weak = weak, Date = "2026-01-01" };

        [TestCase(0.5)]
        [TestCase(0.75)]
        [TestCase(0.92)]
        public void AdaptiveRival_ReachesPlayersLevel(double target)
        {
            Beatmap map = DemoSong.CreateAll()[1].Map;
            RivalLevel level = AdaptiveRival.For(map, target, 5);
            double played = GameSession.Simulate(map, new RecordedInputProvider(VirtualPlayer.Perform(map, level, 77))).Accuracy;
            Assert.IsTrue(Math.Abs(played - target) < 0.1, "цель " + target + ", сыграно " + played);
            Assert.AreEqual(level.JitterMs, AdaptiveRival.For(map, target, 5).JitterMs);
        }

        [Test]
        public void AdaptiveRival_FollowsHistory()
        {
            Assert.IsTrue(AdaptiveRival.TargetFor(new[] { Entry("a", 0.4), Entry("a", 0.5) }) < AdaptiveRival.TargetFor(new[] { Entry("a", 0.9) }));
        }

        [Test]
        public void Histogram_ShowsLateHits()
        {
            Beatmap map = DemoSong.CreateAll()[0].Map;
            var session = new GameSession(map);
            foreach (BeatmapNote n in map.Notes) session.Submit(new GameAction(n.Time + 0.03, n.Instrument, "test"));
            session.Finish();
            int[] bins = ErrorHistogram.From(session.Engine);
            Assert.AreEqual(map.Notes.Count, bins.Sum());
            Assert.AreEqual(map.Notes.Count, bins.Skip(6).Sum());
        }

        [Test]
        public void Plan_FollowsMeasuredProblems()
        {
            var p = new PlayerProfile();
            Assert.AreEqual("snare", TrainingPlan.Build(p).Single().LessonId);
            for (int i = 0; i < 4; i++) p.History.Add(Entry("song", 0.5 + i * 0.1, 40, 60, "hihat"));
            List<PlanItem> plan = TrainingPlan.Build(p);
            Assert.AreEqual("Calibrate,Steady,Instrument,NextLesson,Improved", string.Join(",", plan.Select(x => x.Kind)));
            Assert.AreEqual("eighths", plan[2].LessonId);
            Assert.IsTrue(plan.Where(x => x.LessonId.Length > 0).All(x => Lesson.All().Any(l => l.Id == x.LessonId)));
        }

        [Test]
        public void Duo_ScoresPlayersSeparately()
        {
            Beatmap map = DemoSong.CreateAll()[0].Map;
            var duo = new DuoSession(map);
            foreach (BeatmapNote n in map.Notes.Where(n => DuoSession.PlayerOf(n.Instrument) == 0)) duo.Submit(new GameAction(n.Time, n.Instrument, "p1"));
            duo.Update(map.Duration + 1);
            Assert.IsTrue(duo.IsFinished);
            SessionReport[] r = duo.Finish();
            Assert.AreEqual(0, r[0].Miss);
            Assert.AreEqual(0, r[1].Perfect);
            Assert.AreEqual(map.Notes.Count, r[0].Perfect + r[1].Miss);
            Assert.AreEqual(r[0].Score, duo.Score);
        }

        [Test]
        public void Pattern_BecomesMapSoundAndFile()
        {
            var s = new PatternSong { Title = "Тест", Bpm = 120 };
            s.Toggle("kick", 0); s.Toggle("snare", 4); s.Toggle("snare", 8); s.Toggle("snare", 8);
            Assert.AreEqual(1, s.Overlay(new[] { new GameAction(0.13, "hihat", "t"), new GameAction(4.0, "kick", "t") }));
            Beatmap map = s.ToMap("user-t", "user-t.wav");
            Assert.AreEqual("", string.Join(";", BeatmapSerializer.Validate(map)));
            Assert.AreEqual(12, map.Notes.Count);
            Assert.AreEqual(2.0, map.Notes[0].Time);
            float[] with = s.Render(true), without = s.Render(false);
            Assert.AreEqual((int)(map.Duration * SoundSynth.SampleRate), with.Length);
            Assert.IsFalse(with.SequenceEqual(without));
            s.Bass[1] = int.MinValue;
            Assert.AreEqual(s.Write(), PatternSong.Parse(s.Write()).Write());
            s.SetBars(1);
            Assert.IsTrue(s.Hits.All(h => h.Step < 16));
        }

        [Test]
        public void Take_WithUnevenFrames_ReplaysWithSameHits()
        {
            List<StrikePad> pads = StageModel.Pads();
            StrikePad snare = pads.Single(p => p.Instrument == InstrumentIds.Snare);
            for (uint seed = 1; seed <= 40; seed++)
            {
                var random = new SeededRandom(seed);
                var take = new TrajectoryTake();
                var detector = new StrikeDetector(pads);
                for (double t = 0; t < 3; t += 0.01 + random.Next() * 0.05) // от 16 до 100 кадров в секунду
                {
                    Vec3 tip = StickTrajectory.Swing(snare, t % 0.6, 0.3, 0.25, 0.8);
                    take.Add(t, null, tip);
                    Strike? hit = detector.Sample(t, tip);
                    if (hit.HasValue) take.Hits.Add(hit.Value.Instrument);
                }
                Assert.AreEqual(string.Join(",", take.Hits), string.Join(",", XrScenario.FromTake(take).Run(pads, 90)));
            }
        }

        [Test]
        public void Take_ReplaysWithSameHits()
        {
            List<StrikePad> pads = StageModel.Pads();
            foreach (XrScenario s in XrScenario.All(pads))
            {
                var take = new TrajectoryTake();
                for (int i = 0; i / 90.0 <= s.Duration; i++) take.Add(i / 90.0, s.Left(i / 90.0), s.Right(i / 90.0));
                take.Hits.AddRange(s.Run(pads, 90));
                Assert.AreEqual(string.Join(",", s.Expected), string.Join(",", XrScenario.FromTake(take).Run(pads, 90)));
            }
        }

        [Test]
        public void Covers_DifferAndAreOpaque()
        {
            var covers = DemoSong.CreateAll().Select(s => CoverArt.Cover(s.Map, 32)).ToList();
            Assert.AreEqual(covers.Count, covers.Select(Convert.ToBase64String).Distinct().Count());
            Assert.IsTrue(covers.All(c => c.Length == 32 * 32 * 4 && c.Where((v, i) => i % 4 == 3).All(v => v == 255)));
            Assert.IsTrue(CoverArt.Logo(32).Distinct().Count() > 10);
        }

        [Test]
        public void Report_HasReadableText()
        {
            var r = new DiagnosticReport();
            r.Set("launch", CheckStatus.Passed, "0.4", 0);
            string text = r.WriteText();
            Assert.IsTrue(text.Contains("PASS    launch — 0.4"));
            Assert.IsTrue(text.Contains("NOT RUN head"));
        }

        [Test]
        public void ConcertPlan_IsSavedAndReordered()
        {
            var p = new PlayerProfile();
            p.Concert = ConcertPlan.Default();
            p.Concert.Move(0, 1);
            p.Concert.Move(0, -1);
            PlayerProfile q = PlayerProfile.Parse(p.Write());
            Assert.AreEqual("midnight-swing,hall-at-dawn,granite-reef", string.Join(",", q.Concert.Items.Select(i => i.TrackId)));
            Assert.AreEqual("studio", q.Concert.Items[0].Venue);
        }
    }
}
