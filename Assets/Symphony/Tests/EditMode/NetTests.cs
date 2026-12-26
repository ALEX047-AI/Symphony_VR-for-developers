using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class NetTests
    {
        /// <summary>Плохая сеть: задержка с разбросом, потери, повторы и перестановки пакетов.</summary>
        private sealed class BadLine
        {
            private readonly SeededRandom random = new SeededRandom(9);
            private readonly List<(double At, byte[] Data)> way = new List<(double, byte[])>();
            private readonly double delay, spread, loss;
            public BadLine(double delay, double spread, double loss) { this.delay = delay; this.spread = spread; this.loss = loss; }
            public void Send(byte[] data, double now)
            {
                if (data == null) return;
                Assert.IsTrue(data.Length <= NetPeer.MaxPacket, "Пакет слишком велик: " + data.Length);
                if (random.Next() < loss) return;
                way.Add((now + delay + random.Next() * spread, data));
                if (random.Next() < 0.1) way.Add((now + delay + random.Next() * spread * 2, data));
            }
            public void Deliver(NetPeer to, double world, double clock)
            {
                foreach ((double at, byte[] data) in way.Where(w => w.At <= world).ToList()) { to.Handle(data, clock); way.Remove((at, data)); }
            }
        }

        [Test]
        public void Duel_SurvivesDelayLossAndReordering()
        {
            const double GuestClock = 731.5; // часы второго компьютера идут по-своему
            foreach ((double delay, double spread, double loss) in new[] { (0.002, 0.001, 0.0), (0.06, 0.05, 0.1), (0.12, 0.1, 0.3) })
            {
                DemoSong song = DemoSong.CreateAll()[0];
                var host = new NetPeer(true, "Первый", 77) { Outfit = 1 };
                var guest = new NetPeer(false, "Второй") { Kit = "gold" };
                BadLine there = new BadLine(delay, spread, loss), back = new BadLine(delay, spread, loss);
                List<GameAction> a = VirtualPlayer.Perform(song.Map, RivalLevel.Musician, 1), b = VirtualPlayer.Perform(song.Map, RivalLevel.Virtuoso, 2);
                int sentA = 0, sentB = 0;
                double startA = double.NaN, startB = double.NaN;
                for (double t = 0; t < song.Map.Duration + 14; t += 0.01)
                {
                    there.Deliver(guest, t, t + GuestClock);
                    back.Deliver(host, t, t);
                    if (host.Round == 0 && host.Connected(t)) host.Offer(song.Map.TrackId, "hard");
                    if (host.Round == 1 && t > 2 && host.Phase == NetPhase.Lobby) host.SetPhase(NetPhase.Ready);
                    if (guest.Round == 1 && t > 3 && guest.Phase == NetPhase.Lobby) guest.SetPhase(NetPhase.Ready);
                    if (double.IsNaN(startA)) startA = host.StartAt(t);
                    if (double.IsNaN(startB)) startB = guest.StartAt(t + GuestClock) - GuestClock;
                    while (sentA < a.Count && t - startA >= a[sentA].Time) { host.AddHit(a[sentA++]); host.Score += 100; }
                    while (sentB < b.Count && t - startB >= b[sentB].Time) { guest.AddHit(b[sentB++]); guest.Score += 100; }
                    there.Send(host.Compose(t), t);
                    back.Send(guest.Compose(t + GuestClock), t);
                }
                Assert.AreEqual(song.Map.TrackId, guest.TrackId);
                Assert.AreEqual("hard", guest.Difficulty);
                Assert.AreEqual("Второй", host.PeerName);
                Assert.AreEqual("gold", host.PeerKit);
                Assert.IsTrue(Math.Abs(startA - startB) < 0.004 + spread, "Старт разошёлся на " + (startA - startB) + " с");
                Assert.AreEqual(a.Count, guest.PeerHits.Count);
                Assert.AreEqual(b.Count, host.PeerHits.Count);
                for (int i = 0; i < a.Count; i++) Assert.IsTrue(guest.PeerHits[i].Instrument == a[i].Instrument && Math.Abs(guest.PeerHits[i].Time - a[i].Time) < 1e-4);
                Assert.AreEqual(host.Score, guest.PeerScore);
                Assert.IsTrue(Math.Abs(host.RoundTrip - 2 * delay) < 0.03 + 2 * spread, "Время обмена: " + host.RoundTrip);
            }
        }

        [Test]
        public void NextRound_ClearsOldHits()
        {
            var host = new NetPeer(true, "a", 5);
            var guest = new NetPeer(false, "b");
            void Exchange(double t) { guest.Handle(host.Compose(t, true), t); host.Handle(guest.Compose(t, true), t); }
            host.Offer("one", "easy");
            Exchange(0);
            guest.AddHit(new GameAction(1, InstrumentIds.Snare, "x"));
            Exchange(1);
            Assert.AreEqual(1, host.PeerHits.Count);
            host.Offer("two", "normal");
            Assert.AreEqual(0, host.PeerHits.Count);
            Exchange(2);
            Exchange(3);
            Assert.AreEqual("two", guest.TrackId);
            Assert.AreEqual(0, host.PeerHits.Count);
            guest.SetPhase(NetPhase.Left);
            Exchange(4);
            Assert.IsFalse(host.Connected(4));
        }

        [Test]
        public void BrokenPackets_AreIgnored()
        {
            var host = new NetPeer(true, "a", 5);
            var stranger = new NetPeer(false, "чужой", 6);
            Assert.IsFalse(host.Handle(stranger.Compose(0, true), 0));
            Assert.IsFalse(host.Handle(null, 0));
            Assert.IsFalse(host.Handle(new byte[0], 0));
            var guest = new NetPeer(false, "b", 5);
            guest.AddHit(new GameAction(1, InstrumentIds.Snare, "x"));
            byte[] good = guest.Compose(0, true);
            var random = new SeededRandom(3);
            for (int i = 0; i < 4000; i++)
            {
                byte[] bad = good.Take(i % 5 == 0 ? (int)(random.Next() * good.Length) : good.Length).ToArray();
                for (int k = 0; k < 4 && bad.Length > 0; k++) bad[(int)(random.Next() * bad.Length)] = (byte)(random.Next() * 256);
                host.Handle(bad, 1); // не должно быть исключений
            }
            Assert.IsTrue(NetPeer.Clean("  <b>Очень\nдлинное имя игрока из сети</b> ").Length <= NetPeer.MaxName);
        }

        [Test]
        public void Udp_FindsGameAndExchangesOnThisComputer()
        {
            Assert.IsNull(UdpLink.ParseAddress("192.168.1"));
            Assert.IsNull(UdpLink.ParseAddress("1.2.3.4:99999"));
            Assert.AreEqual(new IPEndPoint(IPAddress.Parse("192.168.1.5"), UdpLink.Port), UdpLink.ParseAddress(" 192.168.1.5 "));
            const int Port = 47739;
            using (UdpLink one = UdpLink.Host(true, Port))
            using (UdpLink two = UdpLink.Join(new IPEndPoint(IPAddress.Loopback, Port)))
            {
                var host = new NetPeer(true, "Первый", 12);
                var guest = new NetPeer(false, "Второй");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (clock.Elapsed.TotalSeconds < 5 && !(host.EverConnected && guest.EverConnected))
                {
                    double now = clock.Elapsed.TotalSeconds;
                    two.Send(guest.Compose(now));
                    one.Receive(host, now);
                    one.Send(host.Compose(now));
                    two.Receive(guest, now);
                    System.Threading.Thread.Sleep(5);
                }
                Assert.AreEqual("Второй", host.PeerName);
                Assert.AreEqual("Первый", guest.PeerName);
                Assert.AreEqual(12u, guest.Room);
            }
        }
    }
}
