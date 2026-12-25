using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    internal static class Make
    {
        public static Beatmap Map(double duration, params (string instrument, double time)[] notes)
        {
            var map = new Beatmap { TrackId = "test", Title = "Тест", Duration = duration };
            foreach (var n in notes)
                map.Notes.Add(new BeatmapNote { Id = "n" + map.Notes.Count, Instrument = n.instrument, Time = n.time });
            return map;
        }

        public static void Near(double expected, double actual, double tolerance = 1e-6) =>
            Assert.IsTrue(Math.Abs(expected - actual) <= tolerance, "ожидалось " + expected + ", получено " + actual);

        public static string Summary(SessionReport r) =>
            string.Join("|", r.Score, r.MaxCombo, r.Perfect, r.Good, r.Miss, r.ExtraHits, r.MeanErrorMs.ToString("F6"), r.StdDevMs.ToString("F6"));
    }

    public class TimingTests
    {
        [Test]
        public void Clock_LeadInIsNegativeThenRuns()
        {
            var time = new ManualTimeSource(100);
            var clock = new MusicClock(time);
            clock.Start(2);
            Make.Near(-2, clock.Position);
            Make.Near(102, clock.Origin);
            time.Advance(5);
            Make.Near(3, clock.Position);
        }

        [Test]
        public void Clock_PauseResumeKeepsPosition()
        {
            var time = new ManualTimeSource();
            var clock = new MusicClock(time);
            clock.Start();
            time.Advance(2);
            clock.Pause();
            time.Advance(40);
            Make.Near(2, clock.Position);
            clock.Resume(0.5);
            Make.Near(1.5, clock.Position);
            time.Advance(1);
            Make.Near(2.5, clock.Position);
        }

        [Test]
        public void Clock_EventBeforePauseKeepsItsTime()
        {
            var time = new ManualTimeSource();
            var clock = new MusicClock(time);
            clock.Start();
            time.Advance(2);
            clock.Pause();
            time.Advance(1);
            Make.Near(1.9, clock.PositionAt(1.9));
            Make.Near(2, clock.PositionAt(2.7));
        }

        [Test]
        public void Clock_SeekAndRestart()
        {
            var time = new ManualTimeSource(7);
            var clock = new MusicClock(time);
            clock.Start();
            clock.Seek(30);
            time.Advance(1);
            Make.Near(31, clock.Position);
            clock.Start();
            Make.Near(0, clock.Position);
        }

        [Test]
        public void Tempo_ConvertsAcrossChanges()
        {
            var tempo = new TempoMap(120, new[] { new TempoChange(2, 60), new TempoChange(4, 240) });
            Make.Near(4, tempo.TimeToBeat(2));
            Make.Near(6, tempo.TimeToBeat(4));
            Make.Near(10, tempo.TimeToBeat(5));
            for (double t = 0; t < 8; t += 0.37) Make.Near(t, tempo.BeatToTime(tempo.TimeToBeat(t)));
        }

        [Test]
        public void Tempo_SnapsToGridAndRejectsBadBpm()
        {
            Make.Near(0.625, new TempoMap(120).Snap(0.61, 4));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TempoMap(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TempoMap(double.NaN));
        }
    }

    public class ScoringTests
    {
        [TestCase(0.0, HitGrade.Perfect)]
        [TestCase(0.050, HitGrade.Perfect)]
        [TestCase(-0.050, HitGrade.Perfect)]
        [TestCase(0.051, HitGrade.Good)]
        [TestCase(-0.120, HitGrade.Good)]
        [TestCase(0.121, HitGrade.Miss)]
        public void Grade_UsesInclusiveWindows(double error, HitGrade expected) =>
            Assert.AreEqual(expected, new ScoreRules().Grade(error));

        [Test]
        public void Rules_RejectInvalidWindows()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ScoreRules(120, 50));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ScoreRules(double.NaN, 50));
        }

        [Test]
        public void Hit_ScoresOnce_SecondIsExtra()
        {
            var e = new RhythmEngine(Make.Map(5, ("kick", 1), ("snare", 2)));
            HitResult first = e.Hit("kick", 1.03);
            Assert.AreEqual(HitGrade.Perfect, first.Grade);
            Make.Near(30, first.ErrorMs);
            Assert.AreEqual(HitOutcome.Extra, e.Hit("kick", 1.04).Outcome);
            Assert.AreEqual(100, e.Score);
            Assert.AreEqual(1, e.ExtraHits);
            Assert.AreEqual(1, e.Combo);
        }

        [Test]
        public void Hit_WrongInstrumentDoesNotConsumeNote()
        {
            var e = new RhythmEngine(Make.Map(5, ("kick", 1)));
            Assert.AreEqual(HitOutcome.Extra, e.Hit("tom", 1).Outcome);
            Assert.AreEqual(HitOutcome.Extra, e.Hit("unknown", 1).Outcome);
            Assert.AreEqual(HitOutcome.Scored, e.Hit("kick", 1).Outcome);
        }

        [Test]
        public void SimultaneousNotes_AreIndependent()
        {
            var e = new RhythmEngine(Make.Map(5, ("kick", 1), ("crash", 1), ("snare", 1)));
            foreach (string id in new[] { "snare", "kick", "crash" }) Assert.AreEqual(HitOutcome.Scored, e.Hit(id, 1).Outcome);
            Assert.IsTrue(e.IsComplete);
            Assert.AreEqual(3, e.MaxCombo);
        }

        [Test]
        public void DenseNotes_NearestIsChosen()
        {
            var e = new RhythmEngine(Make.Map(5, ("hihat", 1.0), ("hihat", 1.1), ("hihat", 1.2)));
            Assert.AreEqual(1, e.Hit("hihat", 1.09).NoteIndex);
            Assert.AreEqual(2, e.Hit("hihat", 1.11).NoteIndex);
            Assert.AreEqual(0, e.Hit("hihat", 1.115).NoteIndex);
        }

        [Test]
        public void Miss_ResetsComboAndIsCountedOnce()
        {
            var e = new RhythmEngine(Make.Map(5, ("kick", 1), ("kick", 2), ("kick", 3)));
            var missed = new List<int>();
            e.NoteMissed += missed.Add;
            e.Hit("kick", 1);
            e.Advance(2.12);
            Assert.AreEqual(0, e.MissCount);
            e.Advance(2.13);
            e.Advance(2.5);
            Assert.AreEqual(1, e.MissCount);
            Assert.AreEqual(0, e.Combo);
            Assert.AreEqual(1, missed.Single());
            e.Finish();
            e.Finish();
            Assert.AreEqual(2, e.MissCount);
        }

        [Test]
        public void StaleHit_IsIgnored()
        {
            var e = new RhythmEngine(Make.Map(5, ("kick", 1)));
            e.Advance(1.1);
            Assert.AreEqual(HitOutcome.Stale, e.Hit("kick", 1.05).Outcome);
            Assert.AreEqual(0, e.ExtraHits);
        }

        [Test]
        public void Multiplier_FollowsDocumentedSteps()
        {
            var map = Make.Map(100, Enumerable.Range(1, 60).Select(i => ("kick", (double)i)).ToArray());
            var e = new RhythmEngine(map);
            for (int i = 1; i <= 60; i++) e.Hit("kick", i);
            // 9×1 + 15×2 + 25×3 + 11×4 = 158
            Assert.AreEqual(15800, e.Score);
            Make.Near(1, e.Accuracy);
        }

        [Test]
        public void ExtraHit_CanBreakComboWhenConfigured()
        {
            var e = new RhythmEngine(Make.Map(5, ("kick", 1)), new ScoreRules(50, 120, true));
            e.Hit("kick", 1);
            e.Hit("kick", 2);
            Assert.AreEqual(0, e.Combo);
            Assert.AreEqual(1, e.MaxCombo);
        }

        [Test]
        public void EmptyMap_CompletesWithoutScore()
        {
            var e = new RhythmEngine(Make.Map(5));
            e.Finish();
            SessionReport r = SessionReport.From(e);
            Assert.IsTrue(e.IsComplete);
            Assert.AreEqual(0, r.Score);
            Make.Near(0, r.Accuracy);
        }

        [Test]
        public void Report_ComputesErrorsPerInstrument()
        {
            var e = new RhythmEngine(Make.Map(9, ("kick", 1), ("snare", 2), ("kick", 3), ("kick", 4)));
            e.Hit("kick", 0.98);
            e.Hit("snare", 2.06);
            e.Hit("kick", 3.04);
            e.Finish();
            SessionReport r = SessionReport.From(e);
            InstrumentStats kick = r.Instruments.Single(s => s.Instrument == "kick");
            Assert.AreEqual(3, kick.Notes);
            Assert.AreEqual(1, kick.Early);
            Assert.AreEqual(1, kick.Late);
            Make.Near(10, kick.MeanErrorMs, 1e-6);
            Make.Near(30, kick.StdDevMs, 1e-6);
            Make.Near(1 / 3.0, kick.MissRate);
            Make.Near(0.625, r.Accuracy);
            Assert.AreEqual("D", r.Rank);
        }
    }

    public class SessionTests
    {
        private static List<GameAction> Performance(Beatmap map) => VirtualPlayer.Perform(map, RivalLevel.Novice, 42);

        [Test]
        public void Result_DoesNotDependOnFrameRate()
        {
            foreach (DemoSong song in DemoSong.CreateAll())
            {
                List<GameAction> actions = Performance(song.Map);
                string expected = null;
                foreach (double fps in new[] { 24.0, 60, 72, 90, 144, 1000 })
                {
                    string actual = Make.Summary(GameSession.Simulate(song.Map, new RecordedInputProvider(actions), fps));
                    expected = expected ?? actual;
                    Assert.AreEqual(expected, actual);
                }
            }
        }

        [Test]
        public void Replay_RoundTripGivesSameResult()
        {
            Beatmap map = DemoSong.CreateAll()[1].Map;
            var session = new GameSession(map, null, 20);
            foreach (GameAction a in Performance(map)) session.Submit(a);
            string expected = Make.Summary(session.Finish());
            Replay copy = Replay.Parse(session.Recording.Write());
            Assert.AreEqual(map.TrackId, copy.TrackId);
            Assert.AreEqual(expected, Make.Summary(GameSession.Simulate(map, new RecordedInputProvider(copy.Actions), 72, copy.LatencyMs)));
        }

        [Test]
        public void Latency_IsSubtracted()
        {
            Beatmap map = Make.Map(5, ("kick", 1), ("kick", 2));
            var late = new[] { new GameAction(1.08, "kick", "t"), new GameAction(2.08, "kick", "t") };
            Assert.AreEqual(2, GameSession.Simulate(map, new RecordedInputProvider(late)).Good);
            SessionReport fixedReport = GameSession.Simulate(map, new RecordedInputProvider(late), 90, 80);
            Assert.AreEqual(2, fixedReport.Perfect);
            Make.Near(0, fixedReport.MeanErrorMs, 1e-6);
        }

        [Test]
        public void TimingOffset_ShiftsNotes()
        {
            Beatmap map = Make.Map(5, ("kick", 1));
            map.TimingOffset = 0.2;
            var hit = new[] { new GameAction(1.2, "kick", "t") };
            Assert.AreEqual(1, GameSession.Simulate(map, new RecordedInputProvider(hit)).Perfect);
        }

        [Test]
        public void EventDeliveredOneFrameLate_IsStillJudged()
        {
            var session = new GameSession(Make.Map(5, ("kick", 1)));
            session.Update(1.13); // кадр закончился раньше, чем пришло событие
            session.Submit(new GameAction(1.11, "kick", "t"));
            session.Update(1.14);
            Assert.AreEqual(1, session.Engine.GoodCount);
        }

        [Test]
        public void EventsOutOfOrder_AreSorted()
        {
            var session = new GameSession(Make.Map(5, ("kick", 1), ("snare", 1.02)));
            session.Submit(new GameAction(1.02, "snare", "t"));
            session.Submit(new GameAction(1.00, "kick", "t"));
            session.Update(1.05);
            Assert.AreEqual(2, session.Engine.PerfectCount);
        }

        [Test]
        public void EmptyMap_SessionEnds() =>
            Assert.AreEqual(0, GameSession.Simulate(Make.Map(1), new RecordedInputProvider(new GameAction[0])).Miss);
    }

    public class RivalAndCoachTests
    {
        [Test]
        public void Rival_IsDeterministicAndLevelsAreOrdered()
        {
            Beatmap map = DemoSong.CreateAll()[2].Map;
            double previous = 0;
            foreach (RivalLevel level in RivalLevel.All)
            {
                double sum = 0;
                for (ulong seed = 1; seed <= 20; seed++)
                {
                    SessionReport a = GameSession.Simulate(map, new RecordedInputProvider(VirtualPlayer.Perform(map, level, seed)));
                    SessionReport b = GameSession.Simulate(map, new RecordedInputProvider(VirtualPlayer.Perform(map, level, seed)));
                    Assert.AreEqual(Make.Summary(a), Make.Summary(b));
                    sum += a.Accuracy / 20;
                }
                Assert.IsTrue(sum > previous, level.Name + ": " + sum + " против " + previous);
                previous = sum;
            }
        }

        [Test]
        public void Random_HasExpectedMoments()
        {
            var random = new SeededRandom(7);
            double sum = 0, squares = 0;
            const int N = 20000;
            for (int i = 0; i < N; i++) { double g = random.Gaussian(); sum += g; squares += g * g; }
            Make.Near(0, sum / N, 0.03);
            Make.Near(1, squares / N, 0.05);
        }

        private static RhythmEngine Play(Func<int, double?> error)
        {
            var map = Make.Map(41, Enumerable.Range(1, 40).Select(i => (i % 2 == 0 ? "kick" : "snare", (double)i)).ToArray());
            var e = new RhythmEngine(map);
            for (int i = 0; i < 40; i++)
            {
                double? x = error(i);
                if (x.HasValue) e.Hit(map.Notes[i].Instrument, map.Notes[i].Time + x.Value);
            }
            e.Finish();
            return e;
        }

        [Test]
        public void Coach_FindsSystematicLateness()
        {
            Advice a = Coach.Analyze(Play(i => 0.03)).Single(x => x.Kind == AdviceKind.PlaysLate);
            Make.Near(30, a.Value, 1e-6);
        }

        [Test]
        public void Coach_FindsWeakInstrument()
        {
            Advice a = Coach.Analyze(Play(i => i % 2 == 0 && i < 20 ? (double?)null : 0)).Single(x => x.Kind == AdviceKind.WeakInstrument);
            Assert.AreEqual("snare", a.Instrument);
            Make.Near(0.5, a.Value);
        }

        [Test]
        public void Coach_FindsLostRhythmSection()
        {
            List<Advice> all = Coach.Analyze(Play(i => i >= 10 && i < 18 ? (double?)null : 0));
            Advice lost = all.Single(x => x.Kind == AdviceKind.LostRhythm);
            Make.Near(11, lost.From);
            Make.Near(18, lost.To);
            Assert.IsTrue(all.Any(x => x.Kind == AdviceKind.HardSection && x.From == 12));
        }

        [Test]
        public void Coach_PerfectPlayGetsOnlySpeedUp_AndSilentOnLittleData()
        {
            Assert.AreEqual(AdviceKind.SpeedUp, Coach.Analyze(Play(i => 0)).Single().Kind);
            var few = new RhythmEngine(Make.Map(5, ("kick", 1)));
            few.Finish();
            Assert.AreEqual(0, Coach.Analyze(few).Count);
        }
    }
}
