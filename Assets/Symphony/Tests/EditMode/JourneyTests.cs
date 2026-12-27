using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class JourneyTests
    {
        private static readonly DateTime Day = new DateTime(2026, 12, 27);

        [Test]
        public void NextStep_LeadsFromMeetingToMastery()
        {
            var p = new PlayerProfile();
            Assert.AreEqual(StepKind.Meet, NextStep.For(p, Day).Kind);
            p.Met = true;
            List<Lesson> lessons = Lesson.All().ToList();
            for (int i = 0; i < NextStep.FirstLessons; i++)
            {
                Assert.AreEqual(lessons[i].Id, NextStep.For(p, Day).Id);
                p.Lessons.Add(lessons[i].Id);
            }
            foreach (TourStop stop in Tour.Stops)
            {
                NextStep step = NextStep.For(p, Day);
                Assert.IsTrue(step.Kind == StepKind.Tour && step.Id == stop.Id);
                p.Tour[stop.Id] = 2;
            }
            Assert.AreEqual(lessons[NextStep.FirstLessons].Id, NextStep.For(p, Day).Id);
            foreach (Lesson l in lessons) p.Lessons.Add(l.Id);
            Assert.AreEqual(StepKind.Daily, NextStep.For(p, Day).Kind);
            (string style, int number) = Composer.OfDay(Day);
            p.Best[Track.From(Composer.Compose(style, number), "normal").Map.TrackId] = new BestResult { Accuracy = 0.9 };
            Assert.AreEqual(StepKind.Tour, NextStep.For(p, Day).Kind);
            foreach (TourStop stop in Tour.Stops) p.Tour[stop.Id] = 3;
            p.Best["first-step"] = new BestResult { Accuracy = 0.7 };
            NextStep last = NextStep.For(p, Day);
            Assert.IsTrue(last.Kind == StepKind.Song && last.Id == "first-step");
        }

        [Test]
        public void NextStep_LockedChapterSendsToSchool()
        {
            var p = new PlayerProfile { Met = true };
            foreach (Lesson l in Lesson.All().Take(3)) p.Lessons.Add(l.Id);
            foreach (TourStop stop in Tour.Stops.Take(4)) p.Tour[stop.Id] = 1; // четыре звезды, а для второй главы нужно шесть
            Assert.AreEqual(StepKind.Lesson, NextStep.For(p, Day).Kind);
        }

        [Test]
        public void Met_IsKeptAndAssumedForOldProfiles()
        {
            Assert.IsFalse(PlayerProfile.Parse(new PlayerProfile().Write()).Met);
            Assert.IsTrue(PlayerProfile.Parse(new PlayerProfile { Met = true }.Write()).Met);
            Assert.IsFalse(new PlayerProfile { Met = true }.ForNewPlayer().Met);
            var old = new PlayerProfile();
            old.Lessons.Add("kick");
            Assert.IsTrue(PlayerProfile.Parse(old.Write().Replace("\"met\"", "\"other\"")).Met);
        }

        [Test]
        public void TileGrid_ReachesEveryTile()
        {
            foreach (int count in new[] { 1, 2, 15, 16, 17 })
            {
                var seen = new HashSet<int> { 0 };
                for (int i = 0, at = 0; i < count; i++) seen.Add(at = TileGrid.Move(count, at, 0, 1));
                Assert.AreEqual(count, seen.Count);
                for (int at = 0; at < count; at++)
                    foreach (int step in new[] { -1, 1 })
                    {
                        int to = TileGrid.Move(count, at, step, 0);
                        Assert.IsTrue(to >= 0 && to < count);
                    }
            }
            Assert.AreEqual(5, TileGrid.Move(16, 2, 1, 0));
            Assert.AreEqual(0, TileGrid.Move(16, 2, -1, 0));
            Assert.AreEqual(1, TileGrid.Move(16, 0, 1, 0));
            Assert.AreEqual(0, TileGrid.Move(16, 15, 1, 0));
            Assert.AreEqual(16, TileGrid.Move(17, 14, 1, 0));
        }

        [Test]
        public void Confetti_FliesLandsAndDisappears()
        {
            double top = 0;
            for (int i = 0; i < Confetti.Count; i++)
            {
                Assert.AreEqual(0.0, Confetti.At(i, Confetti.Duration).Size);
                for (double t = 0; t < Confetti.Duration; t += 0.1)
                {
                    var c = Confetti.At(i, t);
                    Assert.IsTrue(c.Place.Y >= 0.02 && c.Place.Y < 7 && Math.Abs(c.Place.X) < 5 && c.Place.Z > 0.3);
                    top = Math.Max(top, c.Place.Y);
                }
            }
            Assert.IsTrue(top > 3);
        }

        [Test]
        public void PictureScaler_SharpensOnlyWithHeadroom()
        {
            var strong = new PictureScaler();
            for (int i = 0; i < 3000; i++) strong.Add(1 / 60.0, true);
            Assert.AreEqual(PictureScaler.Largest, strong.Scale);
            strong.Reset();
            Assert.AreEqual(PictureScaler.Largest, strong.Scale);

            var weak = new PictureScaler();
            int changes = 0;
            for (int i = 0; i < 6000; i++) if (weak.Add(weak.Scale > 1.1 && i % 5 == 0 ? 0.033 : 1 / 60.0, true)) changes++;
            Assert.IsTrue(weak.Scale == 1 && changes == 2); // одна проба и возврат, без повторов
            weak.Reset();
            for (int i = 0; i < 6000; i++) Assert.IsFalse(weak.Add(1 / 60.0, true));

            // В меню хватало, а в игре нет: размер уменьшается, и это запоминается.
            for (int i = 0; i < 3000; i++) strong.Add(strong.Scale > 1.15 && i % 5 == 0 ? 0.025 : 1 / 60.0);
            Assert.IsTrue(strong.Scale <= 1.2);
            double kept = strong.Scale;
            strong.Reset();
            Assert.AreEqual(kept, strong.Scale);
        }
    }
}
