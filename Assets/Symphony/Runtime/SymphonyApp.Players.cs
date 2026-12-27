using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Игроки одного компьютера, записи выступлений и их просмотр с разных камер.</summary>
    public sealed partial class SymphonyApp
    {
        /// <summary>Соперник — лучшая запись самого игрока.</summary>
        private static readonly RivalLevel SelfRival = new RivalLevel("self", 0, 0, 0);

        private PlayerStore players;
        private RecordedInputProvider watched;
        private readonly List<GameAction> watchedNow = new List<GameAction>();
        private DrummerMotion watchedMotion;
        private string watchView = "auto", shownCut = "";

        public ReplayStore Replays { get; private set; }
        public PlayerStore Players => players;
        /// <summary>Ракурс просмотра, который сейчас на экране; для проверки.</summary>
        public string WatchCut => current?.Watch != null ? shownCut : "";

        // ---------- Игроки ----------

        private void OpenProfile()
        {
            string folder = players.FolderOf(players.Current);
            store = new ProfileStore(Path.Combine(folder, "profile.json"));
            Profile = store.Load();
            Replays = new ReplayStore(Path.Combine(folder, "Replays"));
            if (store.LastProblem.Length > 0) Debug.LogWarning("Профиль восстановлен: " + store.LastProblem);
        }

        private string NameOf(Player p) => p.Name.Length > 0 ? p.Name.Replace('<', '‹') : p.Id.Length == 0 ? Text["players.first"] : Text.Format("players.unnamed", p.Id.Substring(1));

        private void ShowPlayers() => ShowPlayers(-1);

        private void ShowPlayers(int select)
        {
            goBack = ShowMain;
            var items = new List<MenuItem>();
            foreach (Player p in players.Players)
            {
                Player player = p;
                items.Add(new MenuItem(() => player == players.Current ? Text.Format("players.now", NameOf(player)) : NameOf(player), () => SwitchTo(player)));
            }
            bool keyboard = !Application.isMobilePlatform && !Hands.HeadsetActive;
            Player now = players.Current;
            if (keyboard) items.Add(new MenuItem(() => Text.Format("players.name", NameOf(now)), () => Desktop.Type(now.Name, s => now.Name = NetPeer.Clean(s), () => TryFiles(() => players.Rename(now, now.Name), () => ShowPlayers()))));
            if (players.Players.Count < PlayerStore.MaxPlayers) items.Add(Item("players.new", AddPlayer));
            if (now.Id.Length > 0) items.Add(Item("players.delete", () => Ask("players.delete", Text.Format("players.delete.ask", NameOf(now)), () => TryFiles(() => { players.Remove(now); OpenPlayer(); }, ShowPlayers), ShowPlayers)));
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["players"], Text["players.text"], items, select);
        }

        private void AddPlayer() => TryFiles(() =>
        {
            Save();
            PlayerProfile fresh = Profile.ForNewPlayer();
            players.Select(players.Add(""));
            new ProfileStore(Path.Combine(players.FolderOf(players.Current), "profile.json")).Save(fresh);
            OpenPlayer();
        }, () => ShowPlayers(players.Players.Count)); // сразу строка с именем

        private void SwitchTo(Player player)
        {
            if (player == players.Current) { ShowMain(); return; }
            TryFiles(() => { Save(); players.Select(player); OpenPlayer(); }, ShowMain);
        }

        private void OpenPlayer()
        {
            OpenProfile();
            LoadLanguage();
            chosenRival = null;
            progressTrack = "";
            ApplySettings();
        }

        private void TryFiles(Action work, Action then)
        {
            try { work(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { ShowInfo("error", ex.Message, ShowMain); return; }
            then();
        }

        // ---------- Записи ----------

        private void ShowReplays()
        {
            goBack = ShowProgressScreen;
            List<Replay> all = Replays.All();
            var items = new List<MenuItem>();
            foreach (Replay r in all)
            {
                Replay replay = r;
                Track track = Track.Find(library, r.TrackId);
                bool fits = track != null && Replay.KeyOf(track.Map) == r.MapKey;
                string label = TitleOf(r.TrackId).Replace('<', '‹');
                items.Add(new MenuItem(() => label, () => { if (fits) Watch(track, replay, null, ShowReplays); }) { Note = fits ? Points(r.Score) + "  " + Math.Round(r.Accuracy * 100) + "%" : Text["replays.gone"] });
            }
            items.Add(Item("menu.back", ShowProgressScreen));
            Screen.ShowMenu(Text["replays"], Text[all.Count == 0 ? "replays.empty" : "replays.text"], items);
        }

        private void Watch(Track track, Replay replay, string venue, Action exit) =>
            Play(new Performance { Track = track, Watch = replay, Venue = venue, Exit = exit, Finished = exit });

        private void PrepareWatching()
        {
            List<GameAction> played = current.Watch.Aligned();
            watched = new RecordedInputProvider(played);
            shownCut = "";
            Gear drums = Profile.Wardrobe.Equipped("drums");
            // В шлеме камеру ведёт голова, поэтому исполнитель выходит на место соперника.
            if (Hands.HeadsetActive) Stage.ShowRival(0, drums, Stage.Instrument);
            else Stage.ShowPerformer(0, drums);
            watchedMotion = new DrummerMotion(Stage.RivalPads, played);
        }

        /// <summary>В концерте для слушателя за установкой сидит исполнитель.</summary>
        private void PrepareDrummer(Beatmap map)
        {
            Gear drums = Profile.Wardrobe.Equipped("drums");
            if (Hands.HeadsetActive) Stage.ShowRival(0, drums, Stage.Instrument);
            else Stage.ShowPerformer(0, drums);
            watchedMotion = new DrummerMotion(Stage.RivalPads, map.Notes.Select(n => new GameAction(n.Time + map.TimingOffset, n.Instrument, "program", n.Velocity)).ToList());
        }

        private void UpdateWatching()
        {
            Beatmap map = current.Track.Map;
            double time = Audio.Clock.Position, shown = time - map.TimingOffset, beat = Math.Max(0, tempo.TimeToBeat(shown));
            watchedNow.Clear();
            watched.Collect(time, watchedNow);
            foreach (GameAction a in watchedNow)
            {
                session.Submit(a);
                StrikePad pad = Stage.Pads.FirstOrDefault(p => p.Instrument == a.Instrument);
                if (pad == null) continue;
                Sound(a.Instrument, Hands.HeadsetActive ? Stage.FlashRival(a.Instrument) : pad.Center.ToUnity(), a.Velocity, time);
                Stage.Flash(a.Instrument, a.Velocity);
            }
            session.Update(time);
            Stage.MoveRival(watchedMotion, time);
            Stage.ShowNotes(session.Engine, shown);
            Stage.Cheer = (float)CrowdMood.Of(session.Engine.Combo);
            Stage.ShowBeat(beat, map.BeatsPerBar, time >= 0 && time < map.Duration);
            Screen.ShowProgress((float)Math.Min(1, Math.Max(0, time / map.Duration)));
            RhythmEngine e = session.Engine;
            if (!Hands.HeadsetActive)
            {
                if (Desktop.MenuSide != 0) watchView = Turn(ReplayCamera.Views, watchView, Desktop.MenuSide);
                MoveWatchCamera(beat, map.BeatsPerBar);
            }
            Screen.ShowHud(e.Score, e.Combo, ScoreRules.Multiplier(e.Combo), Text.Format("hud.accuracy", e.Accuracy * 100), Hands.HeadsetActive ? "" : Text.Format("camera.watch", Text["camera." + watchView]));
            if (time < map.Duration + 0.6) return;
            Action finished = current.Finished;
            ClearStage();
            finished();
        }

        private void MoveWatchCamera(double beat, int beatsPerBar)
        {
            string cut = watchView == "auto" ? ReplayCamera.CutAt(beat, beatsPerBar) : watchView;
            (Vec3 at, Vec3 look) = ReplayCamera.At(cut, Profile.ReducedEffects ? 0 : beat);
            Vector3 place = at.ToUnity(), target = look.ToUnity();
            // Смена ракурса — монтажная склейка, внутри ракурса камера плывёт плавно.
            float smooth = cut == shownCut ? 1 - Mathf.Exp(-4 * Time.deltaTime) : 1;
            shownCut = cut;
            View.transform.position = Vector3.Lerp(View.transform.position, place, smooth);
            View.transform.rotation = Quaternion.Slerp(View.transform.rotation, Quaternion.LookRotation(target - View.transform.position), smooth);
        }
    }
}
