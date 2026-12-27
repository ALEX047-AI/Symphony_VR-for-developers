using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class NetConcertTests
    {
        private static DemoSong Ode => DemoSong.CreateAll().First(s => s.Map.TrackId == "ode-to-joy");
        private static List<GameAction> Perfect(Beatmap map) => map.Notes.Select(n => new GameAction(n.Time + map.TimingOffset, n.Instrument, "x", 0.8)).ToList();

        [Test]
        public void Together_CountsOnlyMomentsPlayedByBoth()
        {
            Beatmap drums = Track.From(Ode, "easy", Melodic.Kit).Map, bells = Track.From(Ode, "easy", Melodic.Bells).Map;
            JointResult best = JointResult.Of(drums, Perfect(drums), bells, Perfect(bells));
            Assert.IsTrue(best.TogetherOf > 10 && best.Together == best.TogetherOf);
            Assert.AreEqual(best.First.Score + best.Second.Score + best.Together * JointResult.TogetherBonus, best.Total);
            Make.Near(1, best.Accuracy, 1e-9);
            JointResult half = JointResult.Of(drums, Perfect(drums), bells, Perfect(bells).Where(h => h.Time < bells.Duration / 2));
            Assert.IsTrue(half.Together > 0 && half.Together < best.Together && half.TogetherOf == best.TogetherOf);
            Assert.AreEqual(0, JointResult.Of(drums, new GameAction[0], bells, Perfect(bells)).Together);
        }

        [Test]
        public void Concert_BothSidesGetTheSameResult()
        {
            var host = new NetPeer(true, "a", 5);
            var guest = new NetPeer(false, "b");
            var offer = new NetOffer { TrackId = "ode-to-joy", HostPart = "timpani-easy", GuestPart = "marimba-normal", Number = 2, Numbers = 3 };
            double t = 0;
            void Exchange() { t += 0.06; guest.Handle(host.Compose(t, true), t); host.Handle(guest.Compose(t, true), t); }
            Exchange();
            host.Offer(offer);
            Exchange();
            Assert.IsTrue(guest.Song.Concert && guest.Song.Number == 2 && guest.Song.Numbers == 3);
            Beatmap low = Track.From(Ode, "easy", Melodic.Timpani).Map, high = Track.From(Ode, "normal", Melodic.Marimba).Map;
            var random = new SeededRandom(4);
            foreach (GameAction h in Perfect(low)) host.AddHit(new GameAction(h.Time + random.Gaussian() * 0.03, h.Instrument, "x", 0.8));
            foreach (GameAction h in Perfect(high)) guest.AddHit(new GameAction(h.Time + random.Gaussian() * 0.03, h.Instrument, "x", 0.8));
            host.SetPhase(NetPhase.Finished);
            guest.SetPhase(NetPhase.Finished);
            Exchange();
            Assert.IsFalse(host.PeerComplete && guest.PeerComplete); // партии длиннее одного пакета
            for (int i = 0; i < 12; i++) Exchange();
            Assert.IsTrue(host.PeerComplete && guest.PeerComplete);
            Assert.IsTrue(host.PeerHits.All(h => h.Instrument.StartsWith("bar")) && guest.PeerHits.All(h => h.Instrument.StartsWith("timp")));
            JointResult one = JointResult.Of(low, host.OwnHits, high, host.PeerHits), two = JointResult.Of(low, guest.PeerHits, high, guest.OwnHits);
            Assert.AreEqual(one.Total, two.Total);
            Assert.AreEqual(one.Together, two.Together);
            Assert.IsTrue(one.Total > 0);
        }

        [Test]
        public void Parts_AreParsedStrictly()
        {
            Assert.IsTrue(NetOffer.TryPart(NetOffer.Part(Melodic.Kit, "hard"), out string profile, out string difficulty) && profile == Melodic.Kit && difficulty == "hard");
            foreach (string bad in new[] { "", null, "kit7", "violin-easy", "marimba-expert", "a-b-c" }) Assert.IsFalse(NetOffer.TryPart(bad, out _, out _));
        }

        [Test]
        public void SharedBacking_IsWithoutBothParts()
        {
            Track alone = Track.From(Ode, "hard", Melodic.Marimba), both = Track.Together(Ode, "hard", Melodic.Marimba, "easy", Melodic.Kit);
            Assert.IsTrue(alone.AudioId != both.AudioId);
            float[] a = alone.Render(), b = both.Render();
            Assert.AreEqual(a.Length, b.Length);
            // Без барабанов программы в такте вступления тише, чем с ними.
            double Power(float[] x) => x.Sum(v => (double)v * v);
            Assert.IsTrue(Math.Abs(Power(a) - Power(b)) > 1);
            Assert.AreEqual(b.Length, both.WithEnsemble("quartet").Render().Length);
        }

        [Test]
        public void PartnerVoice_FallsSilentAndReturns()
        {
            var map = new Beatmap { Duration = 20 };
            for (int i = 0; i < 16; i++) map.Notes.Add(new BeatmapNote { Id = "n" + i, Time = 1 + i, Instrument = InstrumentIds.Snare });
            var voice = new PartnerVoice(map);
            List<GameAction> hits = Perfect(map).Where(h => h.Time < 5 || h.Time > 10).ToList();
            Assert.AreEqual(1.0, voice.Presence);
            Assert.AreEqual(3, voice.Due(3.5).Count());
            voice.Listen(hits, 4.5);
            Assert.AreEqual(1.0, voice.Presence);
            voice.Listen(hits, 9.5);
            Assert.AreEqual(0.0, voice.Presence);
            voice.Listen(hits, 15);
            Assert.AreEqual(1.0, voice.Presence);
            Assert.AreEqual(13, voice.Due(99).Count());
        }
    }
}
