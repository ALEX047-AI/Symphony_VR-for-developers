using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class PlayersTests
    {
        private string folder;
        [SetUp] public void Create() => folder = Path.Combine(Path.GetTempPath(), "symphony-players-" + Guid.NewGuid().ToString("N"));
        [TearDown] public void Clean() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

        [Test]
        public void FirstPlayer_KeepsOldFilesInPlace()
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "profile.json"), new PlayerProfile { BestConcert = 77 }.Write());
            var store = new PlayerStore(folder);
            Assert.AreEqual(1, store.Players.Count);
            Assert.AreEqual(77, new ProfileStore(Path.Combine(store.FolderOf(store.Current), "profile.json")).Load().BestConcert);
        }

        [Test]
        public void Players_AreRememberedRenamedAndRemoved()
        {
            var store = new PlayerStore(folder);
            Player anna = store.Add(" Аня<b> "), boris = store.Add("Боря");
            Assert.AreEqual("Аняb", anna.Name);
            Assert.IsTrue(store.FolderOf(anna) != store.FolderOf(boris));
            store.Rename(boris, "Борис");
            store.Select(boris);
            var again = new PlayerStore(folder);
            Assert.AreEqual("Борис", again.Current.Name);
            Assert.AreEqual(3, again.Players.Count);
            string gone = again.FolderOf(again.Current);
            again.Remove(again.Current);
            Assert.IsFalse(Directory.Exists(gone));
            Assert.AreEqual("", again.Current.Id);
            Assert.Throws<InvalidOperationException>(() => again.Remove(again.Players[0]));
            Assert.AreEqual(2, new PlayerStore(folder).Players.Count);
        }

        [Test]
        public void BrokenIndex_DoesNotLosePlayers()
        {
            var store = new PlayerStore(folder);
            store.Add("Аня");
            File.WriteAllText(Path.Combine(folder, "players.json"), "{ сломано");
            Assert.AreEqual(2, new PlayerStore(folder).Players.Count);
            // Чужой путь из файла не должен стать папкой игрока.
            File.WriteAllText(Path.Combine(folder, "players.json"), "{\"current\":\"../x\",\"players\":[{\"id\":\"../x\",\"name\":\"x\"}]}");
            Assert.IsTrue(new PlayerStore(folder).Players.All(p => !p.Id.Contains("..")));
        }

        [Test]
        public void PlayerLimit_IsKept()
        {
            var store = new PlayerStore(folder);
            while (store.Players.Count < PlayerStore.MaxPlayers) store.Add("");
            Assert.Throws<InvalidOperationException>(() => store.Add(""));
        }

        [Test]
        public void NewPlayer_KeepsComputerSettingsOnly()
        {
            var old = new PlayerProfile { LatencyMs = 35, LowQuality = true, LeftHanded = true, BestConcert = 9, NetName = "Аня" };
            old.Lessons.Add("pulse"); old.Wardrobe.Add(500); old.Best["x"] = new BestResult { Score = 1 };
            PlayerProfile fresh = old.ForNewPlayer();
            Assert.AreEqual(35.0, fresh.LatencyMs);
            Assert.IsTrue(fresh.LowQuality && !fresh.LeftHanded);
            Assert.AreEqual(0, fresh.BestConcert + fresh.Lessons.Count + fresh.Best.Count);
            Assert.AreEqual(new PlayerProfile().Wardrobe.Coins, fresh.Wardrobe.Coins);
            Assert.AreEqual(1, old.Lessons.Count);
        }

        private static Replay Played(Beatmap map, double latencyMs, double error, int skip = 0)
        {
            var session = new GameSession(map, null, latencyMs);
            foreach (BeatmapNote n in map.Notes.Skip(skip)) session.Submit(new GameAction(n.Time + map.TimingOffset + latencyMs / 1000 + error, n.Instrument, "keyboard", 0.8));
            session.Update(map.Duration + 1);
            SessionReport r = session.Finish();
            session.Recording.Score = r.Score;
            session.Recording.MapKey = Replay.KeyOf(map);
            return session.Recording;
        }

        [Test]
        public void Replay_GivesTheSameScoreWithoutLatency()
        {
            Beatmap map = Track.From(DemoSong.CreateAll()[1], "normal").Map;
            Replay replay = Replay.Parse(Played(map, 120, 0.03).Write());
            SessionReport again = GameSession.Simulate(map, new RecordedInputProvider(replay.Aligned()));
            Assert.AreEqual(replay.Score, again.Score);
            Make.Near(30, again.MeanErrorMs, 0.5);
        }

        [Test]
        public void ReplayStore_KeepsTheBestAndNoticesEditedMap()
        {
            var store = new ReplayStore(Path.Combine(folder, "Replays"));
            Beatmap map = Track.From(DemoSong.CreateAll()[0]).Map;
            Assert.IsTrue(store.Offer(Played(map, 0, 0, 10)));
            Assert.IsFalse(store.Offer(Played(map, 0, 0, 30)));
            Assert.IsTrue(store.Offer(Played(map, 0, 0)));
            Assert.AreEqual(1, store.All().Count);
            Assert.IsNotNull(store.Find(map));
            Beatmap edited = MapTools.Copy(map);
            edited.Notes.RemoveAt(3);
            Assert.IsNull(store.Find(edited));
            Assert.IsTrue(store.Offer(Played(edited, 0, 0, 40)));
            File.WriteAllText(Path.Combine(folder, "Replays", "bad.json"), "нет");
            Assert.AreEqual(1, store.All().Count);
            store.Clear();
            Assert.AreEqual(0, store.All().Count);
        }

        [Test]
        public void Track_IsFoundByEveryHistoryId()
        {
            List<Track> library = DemoSong.CreateAll().Take(3).Select(s => Track.From(s)).ToList();
            foreach (DemoSong song in library.Select(t => t.Demo))
                foreach (string profile in Melodic.Profiles)
                    foreach (string difficulty in MapTools.Difficulties)
                    {
                        Track wanted = Track.From(song, difficulty, profile), found = Track.Find(library, wanted.Map.TrackId);
                        Assert.AreEqual(Replay.KeyOf(wanted.Map), Replay.KeyOf(found.Map), wanted.Map.TrackId);
                    }
            Track composed = Track.From(Composer.Compose("rock", 12), "hard");
            Assert.AreEqual(composed.Map.TrackId, Track.Find(library, composed.Map.TrackId)?.Map.TrackId);
            Assert.IsNull(Track.Find(library, "нет"));
            Assert.IsNull(Track.Find(library, library[0].Map.TrackId + "~violin-easy"));
        }

        [Test]
        public void Trend_ComparesStartAndEnd()
        {
            var profile = new PlayerProfile();
            for (int i = 0; i < 10; i++) profile.History.Add(new HistoryEntry { TrackId = i % 2 == 0 ? "a" : "b", Accuracy = 0.5 + i * 0.04 });
            Assert.AreEqual(5, Progress.Of(profile, "a").Count);
            Assert.AreEqual(10, Progress.Of(profile, "").Count);
            var trend = Progress.Trend(Progress.Of(profile, ""));
            Make.Near(0.58, trend.Value.Before, 1e-9);
            Make.Near(0.78, trend.Value.After, 1e-9);
            Assert.IsTrue(Progress.Trend(profile.History.Take(3).ToList()) == null);
            foreach (int count in new[] { 1, 2, 30 }) Assert.AreEqual(64 * 64 * 4, Progress.Chart(Enumerable.Repeat(0.7, count).ToList(), 64).Length);
        }

        [Test]
        public void Director_CutsOnBarLinesAndStaysOutOfPlayer()
        {
            for (int bar = 0; bar < 48; bar++)
                Assert.AreEqual(bar % ReplayCamera.BarsPerCut != 0 || bar == 0, ReplayCamera.CutAt(bar * 4, 4) == ReplayCamera.CutAt(Math.Max(0, bar * 4 - 0.01), 4), "такт " + bar);
            foreach (string view in ReplayCamera.Views)
                for (double beat = 0; beat < 96; beat += 0.5)
                {
                    (Vec3 at, Vec3 target) = ReplayCamera.At(view, beat);
                    Assert.IsTrue((at - new Vec3(0, 1, 0)).Length > 0.85, view + ": камера внутри исполнителя");
                    Assert.IsTrue(at.Y > 0.5 && (at - target).Length > 1, view);
                }
        }
    }
}
