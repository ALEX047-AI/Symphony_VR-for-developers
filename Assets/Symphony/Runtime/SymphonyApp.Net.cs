using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Дуэль по сети между двумя компьютерами. Музыка у каждого своя и начинается одновременно, удары оцениваются
    /// на месте, а по сети приходят удары соперника: его видно за своей установкой с небольшим опозданием.
    /// </summary>
    public sealed partial class SymphonyApp
    {
        /// <summary>На столько отстаёт изображение соперника, чтобы его удары успевали прийти, с.</summary>
        private const double NetDelay = 0.35;
        private UdpLink link, searcher;
        private NetPeer net;
        private readonly List<FoundGame> found = new List<FoundGame>();
        private double askedAt, netWaitUntil, leaveAsked = -9;
        private int netRound, peerMoves, peerFlashes, netSong, foundShown;
        private string netDifficulty = "normal", lobby = "";
        private bool netCopied;
        private string ownAddresses = "";

        public NetPeer Net => net;
        private static double Now => Time.realtimeSinceStartupAsDouble;
        private string NetName => Profile.NetName.Length > 0 ? Profile.NetName : Text["net.player"];
        private bool NetPlaying => net != null && current != null && current.Net && (mode == Mode.Playing || mode == Mode.Loading);

        private void ShowNet()
        {
            CloseNet();
            ClearStage();
            goBack = ShowRivals;
            var items = new List<MenuItem> { Item("net.host", HostNet), Item("net.find", FindNet) };
            if (!Application.isMobilePlatform && !Hands.HeadsetActive)
            {
                string address = "";
                items.Add(new MenuItem(() => Text.Format("net.address", address.Length == 0 ? "…" : address), () => Desktop.Type(address, s => address = s, () =>
                {
                    IPEndPoint to = UdpLink.ParseAddress(address);
                    if (to == null) { if (address.Trim().Length > 0) ShowInfo("net", Text["net.badaddress"], ShowNet); return; }
                    JoinNet(to);
                })));
                items.Add(new MenuItem(() => Text.Format("net.name", NetName), () => Desktop.Type(Profile.NetName, s => Profile.NetName = NetPeer.Clean(s), Save)));
            }
            items.Add(Item("menu.back", ShowRivals));
            Screen.ShowMenu(Text["net"], Text["net.hint"], items, 0);
        }

        private bool OpenLink(Func<UdpLink> open, out UdpLink result)
        {
            try { result = open(); return true; }
            catch (SocketException ex) { result = null; ShowInfo("net", Text.Format("net.busy", ex.Message), ShowNet); return false; }
        }

        private NetPeer Introduce(bool host) => new NetPeer(host, NetName, host ? (uint)UnityEngine.Random.Range(1, int.MaxValue) : 0)
            { Outfit = host ? 3 : 4, Kit = Profile.Wardrobe.Equipped("drums").Id };

        public void HostNet()
        {
            if (!OpenLink(() => UdpLink.Host(SmokeFolder != null), out link)) return;
            net = Introduce(true);
            List<string> addresses = UdpLink.LocalAddresses();
            ownAddresses = addresses.Count == 0 ? "—" : string.Join(", ", addresses);
            netRound = 0;
            ShowLobby();
        }

        public void JoinNet(IPEndPoint address)
        {
            CloseNet();
            if (!OpenLink(() => UdpLink.Join(address), out link)) return;
            net = Introduce(false);
            netRound = 0;
            netWaitUntil = Now + 8;
            ShowLobby();
        }

        private void FindNet()
        {
            if (!OpenLink(UdpLink.Search, out searcher)) return;
            found.Clear();
            askedAt = -9;
            foundShown = -1;
            goBack = ShowNet;
        }

        private void ShowFound()
        {
            foundShown = found.Count;
            List<MenuItem> items = found.Select(f => new MenuItem(() => f.Name, () => JoinNet(f.Address)) { Note = f.Address.Address.ToString() }).ToList();
            items.Add(Item("menu.back", ShowNet));
            Screen.ShowMenu(Text["net.find"], Text[found.Count == 0 ? "net.searching" : "net.found"], items, 0);
        }

        private string LobbyState()
        {
            if (net.Connected(Now)) return Text.Format("net.with", net.PeerName.Length > 0 ? net.PeerName : Text["net.player"], double.IsNaN(net.RoundTrip) ? 0 : Math.Round(net.RoundTrip * 100) * 10) + "\n" + Text[net.IsHost ? "net.choose" : "net.waitsong"];
            if (!net.IsHost) return Text["net.connecting"];
            return Text.Format("net.waiting", ownAddresses);
        }

        private void ShowLobby()
        {
            if (net == null) { ShowNet(); return; }
            ClearStage();
            RestoreVenue();
            goBack = ShowNet;
            lobby = LobbyState();
            var items = new List<MenuItem>();
            if (net.IsHost && net.Connected(Now))
            {
                items.Add(Item("net.start", StartNetSong));
                items.Add(Choice(() => Text.Format("net.song", songs[netSong].Map.Title), side => { netSong = (netSong + side + songs.Count) % songs.Count; ShowLobby(); }));
                items.Add(Choice(() => Text.Format("song.difficulty", Text["difficulty." + netDifficulty]), side => { netDifficulty = Turn(MapTools.Difficulties, netDifficulty, side); ShowLobby(); }));
            }
            items.Add(Item("net.leave", ShowNet));
            Screen.ShowMenu(Text["net"], lobby, items, Screen.Title == Text["net"] ? Math.Min(Screen.Selected, items.Count - 1) : 0);
        }

        private void StartNetSong()
        {
            net.Offer(songs[netSong].Map.TrackId, netDifficulty);
            StartRound();
        }

        private void StartRound()
        {
            netRound = net.Round;
            DemoSong song = songs.FirstOrDefault(s => s.Map.TrackId == net.TrackId);
            if (song == null || !MapTools.Difficulties.Contains(net.Difficulty)) { CloseNet(); ShowInfo("net", Text["net.missing"], ShowNet); return; }
            peerMoves = peerFlashes = 0;
            netCopied = false;
            Play(new Performance
            {
                Track = Track.From(song, net.Difficulty), Net = true, Ranked = true, Exit = ShowLobby, Completed = NetResult,
                Next = () => new List<MenuItem> { Item("net.again", ShowLobby) }
            });
        }

        /// <summary>Музыка подготовлена; ждём вторую сторону и общий момент начала.</summary>
        private IEnumerator WaitForPeer(Performance performance)
        {
            rivalMotion = new DrummerMotion(Stage.RivalPads);
            net.SetPhase(NetPhase.Ready);
            goBack = ShowNet;
            Screen.ShowMenu(performance.Track.Map.Title, Text["net.ready"], new List<MenuItem>());
            while (net != null && current == performance && mode == Mode.Loading && double.IsNaN(net.StartAt(Now)))
            {
                if (!net.Connected(Now)) { CloseNet(); ShowInfo("net", Text["net.lost"], ShowNet); yield break; }
                yield return null;
            }
        }

        private void UpdateNet()
        {
            if (searcher != null)
            {
                searcher.CollectAnswers(found);
                if (Now - askedAt > 1) { askedAt = Now; searcher.Ask(); }
                if (foundShown != found.Count) ShowFound();
            }
            if (net == null) return;
            link.Receive(net, Now);
            if (NetPlaying && session != null && mode == Mode.Playing)
            {
                RhythmEngine e = session.Engine;
                net.Score = e.Score;
                net.Combo = e.Combo;
                net.MaxCombo = e.MaxCombo;
                net.Accuracy = e.Accuracy;
            }
            link.Send(net.Compose(Now));
            if (mode != Mode.Menu) return;
            if (!net.IsHost && net.Round > netRound && net.Connected(Now)) { StartRound(); return; }
            if (Screen.Title != Text["net"] || Desktop.Typing) return;
            if (!net.IsHost && !net.EverConnected && Now > netWaitUntil) { CloseNet(); ShowInfo("net", Text["net.noanswer"], ShowNet); return; }
            if (net.EverConnected && !net.Connected(Now) && !net.IsHost) { CloseNet(); ShowInfo("net", Text["net.lost"], ShowNet); return; }
            if (lobby != LobbyState()) ShowLobby();
        }

        // Удары соперника приходят заранее относительно показа, поэтому палочки успевают замахнуться.
        private void ShowPeer(double time)
        {
            for (; peerMoves < net.PeerHits.Count; peerMoves++) rivalMotion.Add(net.PeerHits[peerMoves].Time, net.PeerHits[peerMoves].Instrument);
            double shown = time - NetDelay;
            for (; peerFlashes < net.PeerHits.Count && net.PeerHits[peerFlashes].Time <= shown; peerFlashes++)
            {
                GameAction a = net.PeerHits[peerFlashes];
                Vector3 place = Stage.FlashRival(a.Instrument);
                // Звук с опозданием сбивал бы игрока, поэтому он тише половины обычной громкости соперника.
                if (Profile.RivalVolume > 0) Audio.PlayDrum(a.Instrument, place, a.Velocity, (float)Profile.RivalVolume * 0.4f);
            }
            Stage.MoveRival(rivalMotion, shown);
        }

        /// <summary>Ждать ли конца игры второй стороны, прежде чем показывать итог.</summary>
        private bool WaitingForPeer()
        {
            if (!netCopied) { netCopied = true; netWaitUntil = Now + 4; net.SetPhase(NetPhase.Finished); }
            return Now < netWaitUntil && net.Connected(Now) && net.SameRound && net.PeerPhase == NetPhase.Playing;
        }

        private string NetResult(SessionReport r)
        {
            if (net == null) return "";
            string line = Text.Format(r.Score > net.PeerScore ? "net.win" : r.Score < net.PeerScore ? "net.lose" : "net.draw", r.Score, net.PeerScore, net.PeerName, net.PeerAccuracy * 100, net.PeerMaxCombo);
            return net.Connected(Now) ? line : line + "\n" + Text["net.gone"];
        }

        /// <summary>Сетевую игру нельзя остановить на паузу: первое нажатие предупреждает, второе выходит.</summary>
        private void AskToLeave()
        {
            if (Now - leaveAsked < 2.5) { leaveAsked = -9; ShowNet(); return; }
            leaveAsked = Now;
            Screen.ShowJudgement(Text["net.esc"], new Color(1, 0.75f, 0.4f));
        }

        private void CloseNet()
        {
            searcher?.Dispose();
            searcher = null;
            if (net == null) return;
            net.SetPhase(NetPhase.Left);
            for (int i = 0; i < 3; i++) link.Send(net.Compose(Now, true));
            link.Dispose();
            link = null;
            net = null;
        }

        private void OnDestroy() => CloseNet();
    }
}
