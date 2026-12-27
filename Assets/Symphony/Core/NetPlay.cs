using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SymphonyVR.Core
{
    public enum NetPhase { Lobby, Ready, Playing, Finished, Left }

    /// <summary>
    /// Одна сторона сетевой игры. Каждый пакет несёт полное состояние и все удары, которые вторая сторона ещё
    /// не подтвердила, поэтому потерянные, повторённые и переставленные пакеты не портят игру.
    /// Свои удары оценивает своя программа: задержка сети не влияет на точность.
    /// </summary>
    public sealed class NetPeer
    {
        public const int Version = 2, MaxPacket = 1300, MaxName = 20;
        public const double Interval = 0.05, Timeout = 6, StartDelay = 3;
        private const int HitsPerPacket = 60, MaxHits = 20000;
        private const uint Magic = 0x314D5953; // SYM1

        public bool IsHost { get; }
        public uint Room { get; private set; }
        public string Name { get; private set; }
        public int Outfit;
        public string Kit = "violet";
        public NetPhase Phase { get; private set; }
        public int Score, Combo, MaxCombo;
        public double Accuracy;

        public string PeerName { get; private set; } = "";
        public int PeerOutfit { get; private set; }
        public string PeerKit { get; private set; } = "violet";
        public NetPhase PeerPhase { get; private set; }
        public int PeerScore { get; private set; }
        public int PeerCombo { get; private set; }
        public int PeerMaxCombo { get; private set; }
        public double PeerAccuracy { get; private set; }
        public IReadOnlyList<GameAction> PeerHits => peerHits;
        public IReadOnlyList<GameAction> OwnHits => hits;
        /// <summary>Вторая сторона доиграла, и все её удары пришли.</summary>
        public bool PeerComplete => PeerPhase == NetPhase.Finished && SameRound && peerHits.Count >= peerTotal;
        /// <summary>Время до второй стороны и обратно, с.</summary>
        public double RoundTrip { get; private set; } = double.NaN;

        /// <summary>Что играем; выбирает создатель игры. Round растёт с каждой новой композицией.</summary>
        public NetOffer Song { get; private set; } = new NetOffer();
        public string TrackId => Song.TrackId;
        public string Difficulty => Song.Difficulty;
        public int Round { get; private set; }

        private readonly List<GameAction> hits = new List<GameAction>(), peerHits = new List<GameAction>();
        private readonly List<(double Trip, double Offset)> samples = new List<(double, double)>();
        private int confirmed, peerRound, peerTotal;
        private double heardAt = double.NegativeInfinity, peerSent = double.NaN, startHost = double.NaN, sentAt = double.NegativeInfinity, offset;

        public NetPeer(bool host, string name, uint room = 0)
        {
            IsHost = host;
            Room = room;
            Name = Clean(name);
        }

        /// <summary>Имя показывается второму игроку: без управляющих знаков и не длиннее двадцати букв.</summary>
        public static string Clean(string name)
        {
            string s = new string((name ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim();
            return s.Length > MaxName ? s.Substring(0, MaxName) : s;
        }

        public bool Connected(double now) => PeerPhase != NetPhase.Left && now - heardAt < Timeout;
        public bool EverConnected => !double.IsNegativeInfinity(heardAt);
        /// <summary>Вторая сторона играет ту же композицию, что и эта.</summary>
        public bool SameRound => peerRound == Round;

        public void Offer(string trackId, string difficulty) => Offer(new NetOffer { TrackId = trackId, Difficulty = difficulty });

        public void Offer(NetOffer song)
        {
            if (!IsHost) throw new InvalidOperationException("Композицию выбирает создатель игры.");
            Begin(Round + 1, song);
        }

        private void Begin(int round, NetOffer song)
        {
            Round = round;
            Song = song;
            peerTotal = 0;
            Phase = NetPhase.Lobby;
            hits.Clear();
            peerHits.Clear();
            confirmed = 0;
            Score = Combo = MaxCombo = PeerScore = PeerCombo = PeerMaxCombo = 0;
            Accuracy = PeerAccuracy = 0;
            startHost = double.NaN;
        }

        public void SetPhase(NetPhase phase) => Phase = phase;

        public void AddHit(GameAction hit) { if (hits.Count < MaxHits) hits.Add(hit); }

        /// <summary>Когда начинать по своим часам; NaN, пока обе стороны не готовы.</summary>
        public double StartAt(double now)
        {
            if (IsHost && double.IsNaN(startHost) && Phase == NetPhase.Ready && PeerPhase == NetPhase.Ready && SameRound) startHost = now + StartDelay;
            return double.IsNaN(startHost) ? double.NaN : IsHost ? startHost : startHost - offset;
        }

        /// <summary>Пакет для отправки или null, если ещё рано.</summary>
        public byte[] Compose(double now, bool force = false)
        {
            if (!force && now - sentAt < Interval) return null;
            sentAt = now;
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream, Encoding.UTF8))
            {
                w.Write(Magic);
                w.Write((byte)Version);
                w.Write(IsHost);
                w.Write(Room);
                w.Write(now);
                w.Write(peerSent);
                w.Write(double.IsNaN(peerSent) ? 0 : now - heardAt);
                w.Write(Name);
                w.Write((byte)Outfit);
                w.Write(Kit);
                w.Write((byte)Phase);
                w.Write(Round);
                w.Write(TrackId);
                w.Write(Difficulty);
                w.Write(Song.HostPart);
                w.Write(Song.GuestPart);
                w.Write((byte)Song.Number);
                w.Write((byte)Song.Numbers);
                w.Write(startHost);
                w.Write(Score);
                w.Write(Combo);
                w.Write(MaxCombo);
                w.Write((float)Accuracy);
                w.Write(hits.Count);
                w.Write(peerHits.Count);
                int count = Math.Min(HitsPerPacket, hits.Count - confirmed);
                w.Write(confirmed);
                w.Write((byte)count);
                for (int i = 0; i < count; i++)
                {
                    GameAction h = hits[confirmed + i];
                    w.Write((float)h.Time);
                    w.Write((byte)Math.Max(0, Melodic.LaneOf(h.Instrument)));
                    w.Write((byte)Math.Round(255 * Math.Max(0, Math.Min(1, h.Velocity))));
                }
                w.Flush();
                return stream.ToArray();
            }
        }

        /// <summary>Разбирает пакет. Чужие, старые и повреждённые пакеты отбрасываются целиком.</summary>
        public bool Handle(byte[] data, double now)
        {
            if (data == null || data.Length > MaxPacket * 2) return false;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8))
                {
                    if (r.ReadUInt32() != Magic || r.ReadByte() != Version || r.ReadBoolean() == IsHost) return false;
                    uint room = r.ReadUInt32();
                    if (IsHost ? room != 0 && room != Room : Room != 0 && room != Room) return false; // гость узнаёт номер из первого ответа
                    double sent = Finite(r.ReadDouble()), echo = r.ReadDouble(), held = Finite(r.ReadDouble());
                    string name = Clean(r.ReadString());
                    int outfit = r.ReadByte();
                    string kit = Short(r.ReadString());
                    int phase = r.ReadByte(), round = r.ReadInt32();
                    var song = new NetOffer { TrackId = Short(r.ReadString()), Difficulty = Short(r.ReadString()), HostPart = Short(r.ReadString()), GuestPart = Short(r.ReadString()), Number = r.ReadByte(), Numbers = r.ReadByte() };
                    double start = r.ReadDouble();
                    int score = r.ReadInt32(), combo = r.ReadInt32(), best = r.ReadInt32();
                    double accuracy = Finite(r.ReadSingle());
                    int total = r.ReadInt32(), received = r.ReadInt32(), from = r.ReadInt32(), count = r.ReadByte();
                    if (phase > (int)NetPhase.Left || from < 0 || received < 0 || count > HitsPerPacket) return false;
                    // Инструмент второй стороны задан предложением создателя: своим или пришедшим сейчас.
                    IReadOnlyList<string> lanes = Melodic.Lanes((IsHost ? Song : song).ProfileOf(!IsHost));
                    var fresh = new List<GameAction>();
                    for (int i = 0; i < count; i++)
                    {
                        double time = Finite(r.ReadSingle());
                        int instrument = r.ReadByte();
                        double velocity = r.ReadByte() / 255.0;
                        if (instrument >= lanes.Count) { if (round == Round) return false; continue; }
                        fresh.Add(new GameAction(time, lanes[instrument], "net", velocity));
                    }

                    // Пакет цел. Сначала часы: они полезны даже из опоздавшего пакета.
                    if (Room == 0) Room = room;
                    if (!double.IsNaN(echo) && !double.IsInfinity(echo))
                    {
                        double trip = now - echo - held;
                        if (trip >= 0 && trip < 5)
                        {
                            samples.Add((trip, sent + trip / 2 - now));
                            if (samples.Count > 40) samples.RemoveAt(0);
                            // Самый быстрый обмен меньше всего искажён очередями.
                            (double Trip, double Offset) fastest = samples.OrderBy(s => s.Trip).First();
                            offset = fastest.Offset;
                            RoundTrip = fastest.Trip;
                        }
                    }
                    bool newest = double.IsNaN(peerSent) || sent > peerSent;
                    if (newest) { peerSent = sent; heardAt = now; PeerName = name; PeerOutfit = outfit; PeerKit = kit; }
                    if (!IsHost && round > Round) Begin(round, song);
                    if (newest) { peerRound = round; PeerPhase = (NetPhase)phase; }
                    if (round != Round) return true;
                    if (!IsHost && !double.IsNaN(start)) startHost = Finite(start);
                    if (newest) { peerTotal = total; PeerScore = Math.Max(0, score); PeerCombo = Math.Max(0, combo); PeerMaxCombo = Math.Max(0, best); PeerAccuracy = Math.Max(0, Math.Min(1, accuracy)); }
                    confirmed = Math.Max(confirmed, Math.Min(received, hits.Count));
                    for (int i = 0; i < fresh.Count; i++) if (from + i == peerHits.Count && peerHits.Count < MaxHits) peerHits.Add(fresh[i]);
                    return true;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is FormatException || ex is InvalidDataException) { return false; }
        }

        private static double Finite(double v) => double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 1e9 ? throw new InvalidDataException("Неверное число.") : v;
        private static string Short(string s) => s.Length > 80 ? throw new InvalidDataException("Слишком длинная строка.") : s;
    }

    /// <summary>Найденная в локальной сети игра.</summary>
    public sealed class FoundGame
    {
        public string Name = "";
        public IPEndPoint Address;
    }

    /// <summary>
    /// UDP между двумя компьютерами. Создатель слушает порт и запоминает первого, кто прислал верный пакет.
    /// Чтение не блокирует кадр. Сервера и учётных записей нет.
    /// </summary>
    public sealed class UdpLink : IDisposable
    {
        public const int Port = 47650;
        private static readonly byte[] Question = Encoding.ASCII.GetBytes("SYM1?"), Answer = Encoding.ASCII.GetBytes("SYM1!");
        private readonly Socket socket;
        private readonly byte[] buffer = new byte[4096];
        private readonly bool local;
        private EndPoint peer;

        private UdpLink(bool local)
        {
            this.local = local;
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
        }

        /// <param name="local">Только этот компьютер: для проверки двумя копиями игры.</param>
        public static UdpLink Host(bool local = false, int port = Port)
        {
            var link = new UdpLink(local);
            try { link.socket.Bind(new IPEndPoint(local ? IPAddress.Loopback : IPAddress.Any, port)); return link; }
            catch { link.Dispose(); throw; }
        }

        public static UdpLink Join(IPEndPoint address)
        {
            var link = new UdpLink(IPAddress.IsLoopback(address.Address)) { peer = address };
            try { link.socket.Bind(new IPEndPoint(link.local ? IPAddress.Loopback : IPAddress.Any, 0)); return link; }
            catch { link.Dispose(); throw; }
        }

        public static UdpLink Search()
        {
            var link = new UdpLink(false);
            try { link.socket.EnableBroadcast = true; link.socket.Bind(new IPEndPoint(IPAddress.Any, 0)); return link; }
            catch { link.Dispose(); throw; }
        }

        public bool HasPeer => peer != null;

        public void Send(byte[] data)
        {
            if (data == null || peer == null) return;
            try { socket.SendTo(data, peer); }
            catch (SocketException) { } // потеря пакета: следующий несёт то же состояние
        }

        /// <summary>Все пришедшие пакеты. Создатель отвечает на поиск и принимает только одного соперника.</summary>
        public void Receive(NetPeer into, double now)
        {
            for (int i = 0; i < 64; i++)
            {
                if (!Read(out byte[] data, out EndPoint from)) return;
                if (into.IsHost && data.SequenceEqual(Question))
                {
                    if (peer != null && into.Connected(now)) continue; // место занято
                    byte[] name = Encoding.UTF8.GetBytes(into.Name);
                    try { socket.SendTo(Answer.Concat(name).ToArray(), from); } catch (SocketException) { }
                    continue;
                }
                bool known = peer != null && peer.Equals(from);
                if (!known && !(into.IsHost && !into.Connected(now))) continue;
                if (into.Handle(data, now) && !known) peer = from;
            }
        }

        public void Ask()
        {
            foreach (IPAddress to in new[] { IPAddress.Broadcast, IPAddress.Loopback })
                try { socket.SendTo(Question, new IPEndPoint(to, Port)); } catch (SocketException) { }
        }

        public void CollectAnswers(List<FoundGame> found)
        {
            for (int i = 0; i < 64; i++)
            {
                if (!Read(out byte[] data, out EndPoint from)) return;
                if (data.Length < Answer.Length || !data.Take(Answer.Length).SequenceEqual(Answer)) continue;
                var address = (IPEndPoint)from;
                string name = NetPeer.Clean(Encoding.UTF8.GetString(data, Answer.Length, Math.Min(120, data.Length - Answer.Length)));
                // Одна игра на этом же компьютере отвечает и по внешнему адресу, и по внутреннему.
                if (found.Count < 20 && !found.Any(f => f.Address.Equals(address) || (IPAddress.IsLoopback(address.Address) && f.Name == name))) found.Add(new FoundGame { Name = name, Address = address });
            }
        }

        private bool Read(out byte[] data, out EndPoint from)
        {
            from = new IPEndPoint(IPAddress.Any, 0);
            data = null;
            try
            {
                if (socket.Available == 0) return false;
                int count = socket.ReceiveFrom(buffer, ref from);
                data = new byte[count];
                Array.Copy(buffer, data, count);
                return true;
            }
            catch (SocketException) { data = Array.Empty<byte>(); return true; } // «порт закрыт» от второй стороны: ждём следующий пакет
        }

        /// <summary>Адрес из строки «192.168.1.5» или «192.168.1.5:47650».</summary>
        public static IPEndPoint ParseAddress(string text)
        {
            string[] parts = (text ?? "").Trim().Split(':');
            if (parts.Length > 2 || parts[0].Split('.').Length != 4 || !IPAddress.TryParse(parts[0], out IPAddress address) || address.AddressFamily != AddressFamily.InterNetwork) return null;
            int port = Port;
            if (parts.Length == 2 && (!int.TryParse(parts[1], out port) || port < 1 || port > 65535)) return null;
            return new IPEndPoint(address, port);
        }

        /// <summary>Адреса этого компьютера в локальной сети: их диктуют второму игроку.</summary>
        public static List<string> LocalAddresses()
        {
            try { return Dns.GetHostEntry(Dns.GetHostName()).AddressList.Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)).Select(a => a.ToString()).Distinct().ToList(); }
            catch (SocketException) { return new List<string>(); }
        }

        public void Dispose() => socket.Dispose();
    }
}
