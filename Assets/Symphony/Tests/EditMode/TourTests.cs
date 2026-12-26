using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class TourTests
    {
        private static SessionReport Report(double accuracy) => new SessionReport { Accuracy = accuracy, Perfect = accuracy > 0 ? 50 : 0 };

        [Test]
        public void EveryStop_HasPlayableSongAndVenue()
        {
            IReadOnlyList<DemoSong> songs = DemoSong.CreateAll();
            Assert.AreEqual(Tour.Stops.Count, Tour.Stops.Select(s => s.Id).Distinct().Count());
            Assert.AreEqual(Tour.Stops.Count, Tour.Stops.Select(s => s.SongId).Distinct().Count());
            foreach (TourStop stop in Tour.Stops)
            {
                Assert.IsTrue(stop.CreateTrack(songs).Map.Notes.Count > 0, stop.Id);
                Assert.IsTrue(StageModel.Venues.Contains(stop.Venue), stop.Id);
            }
            Assert.IsTrue(StageModel.Venues.All(v => Tour.Stops.Any(s => s.Venue == v)));
        }

        [TestCase(0, 0)]
        [TestCase(0.59, 0)]
        [TestCase(0.6, 1)]
        [TestCase(0.8, 2)]
        [TestCase(1, 3)]
        public void Stars_FollowAccuracy(double accuracy, int stars) => Assert.AreEqual(stars, Tour.Stars(Report(accuracy)));

        [Test]
        public void WorseResult_KeepsStars()
        {
            var progress = new Dictionary<string, int>();
            Assert.AreEqual(2, Tour.Submit(progress, Tour.Stops[0], Report(0.8)));
            Assert.AreEqual(0, Tour.Submit(progress, Tour.Stops[0], Report(0.6)));
            Assert.AreEqual(1, Tour.Submit(progress, Tour.Stops[0], Report(0.95)));
            Assert.AreEqual(3, Tour.Total(progress));
        }

        [Test]
        public void Stops_OpenInOrderAndChaptersNeedStars()
        {
            var progress = new Dictionary<string, int>();
            Assert.IsTrue(Tour.IsOpen(progress, 0) && !Tour.IsOpen(progress, 1));
            for (int i = 0; i < 4; i++) Tour.Submit(progress, Tour.Stops[i], Report(0.6));
            Assert.IsFalse(Tour.IsOpen(progress, 4)); // четыре звезды из шести
            Tour.Submit(progress, Tour.Stops[0], Report(1));
            Assert.IsTrue(Tour.IsOpen(progress, 4) && !Tour.IsOpen(progress, 5));
        }

        [Test]
        public void EveryChapter_CanBeOpened()
        {
            for (int chapter = 1; chapter < Tour.ChapterStars.Length; chapter++)
                Assert.IsTrue(Tour.Stops.Count(s => s.Chapter < chapter) * Tour.MaxStars >= Tour.ChapterStars[chapter]);
        }

        [Test]
        public void Progress_IsSavedAndDamagedValuesAreCorrected()
        {
            var p = new PlayerProfile();
            p.Tour["school"] = 2;
            Assert.AreEqual(2, PlayerProfile.Parse(p.Write()).Tour["school"]);
            p.Tour["school"] = 99;
            p.Tour["nowhere"] = 3;
            PlayerProfile q = PlayerProfile.Parse(p.Write());
            Assert.AreEqual(3, q.Tour["school"]);
            Assert.AreEqual(1, q.Tour.Count);
        }

        [Test]
        public void FinishedTour_GivesAchievements()
        {
            var p = new PlayerProfile();
            foreach (TourStop stop in Tour.Stops) p.Tour[stop.Id] = 1;
            Assert.IsTrue(p.UpdateAchievements().Contains("tour"));
            Assert.IsFalse(p.Achievements.Contains("tour-gold"));
            foreach (TourStop stop in Tour.Stops) p.Tour[stop.Id] = 3;
            Assert.IsTrue(p.UpdateAchievements().Contains("tour-gold"));
        }
    }
}
