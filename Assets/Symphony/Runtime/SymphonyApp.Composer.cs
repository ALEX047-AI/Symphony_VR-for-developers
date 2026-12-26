using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SymphonyVR.Core;

namespace SymphonyVR.Runtime
{
    /// <summary>Музыка, которой ещё не было: композитор, ритм дня и повтор на слух.</summary>
    public sealed partial class SymphonyApp
    {
        private int composerStyle, composerNumber = -1;
        private int nextCall;
        private List<BeatmapNote> calls;

        // ---------- Композитор ----------

        private void ShowComposer() => ShowComposer(0);

        private void ShowComposer(int select)
        {
            ClearStage();
            if (composerNumber < 0) composerNumber = UnityEngine.Random.Range(0, Composer.MaxNumber + 1);
            difficulty ??= "normal";
            string style = Composer.Styles[composerStyle];
            DemoSong song = Composer.Compose(style, composerNumber);
            Track track = Track.From(song, difficulty);
            goBack = ShowMain;
            var items = new List<MenuItem>
            {
                Item("composer.play", () => Play(new Performance { Track = track, Exit = () => ShowComposer(2), Ranked = true })),
                Item("song.preview", () => ListenTo(track, () => ShowComposer(1))),
                Item("composer.new", () => { composerNumber = UnityEngine.Random.Range(0, Composer.MaxNumber + 1); ShowComposer(2); }),
                Choice(() => Text.Format("composer.style", Genre(style)), side => { composerStyle = (composerStyle + side + Composer.Styles.Length) % Composer.Styles.Length; ShowComposer(3); }),
                Choice(() => Text.Format("composer.number", composerNumber), side => { composerNumber = (composerNumber + side + Composer.MaxNumber + 1) % (Composer.MaxNumber + 1); ShowComposer(4); }),
                Choice(() => Text.Format("song.difficulty", Text["difficulty." + difficulty]), side => { difficulty = Turn(MapTools.Difficulties, difficulty, side); ShowComposer(5); })
            };
            if (!UnityEngine.Application.isMobilePlatform && !Hands.HeadsetActive) items.Add(Item("composer.type", () => Desktop.Type(composerNumber.ToString(), s => { if (int.TryParse(s, out int n) && n >= 0 && n <= Composer.MaxNumber) composerNumber = n; ShowComposer(0); }, () => ShowComposer(0))));
            items.Add(Item("composer.keep", () => StartCoroutine(Keep(song, track.Map))));
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.composer"], Text.Format("composer.hint", track.Map.Title, Math.Round(track.Map.Bpm), Clock(track.Map.Duration), track.Map.Notes.Count, Profile.BestScore(track.Map.TrackId)), items, select);
            Screen.ShowPicture(Cover(track.Map), Text.Format("composer.card", track.Map.Title, Genre(style), composerNumber));
        }

        /// <summary>Сохраняет сочинённое как карту игрока: дальше её можно изменить в редакторе.</summary>
        private IEnumerator Keep(DemoSong song, Beatmap map)
        {
            mode = Mode.Loading;
            goBack = null;
            Screen.ShowMenu(map.Title, Text["loading"], new List<MenuItem>());
            Task<float[]> render = Task.Run(song.RenderBacking);
            while (!render.IsCompleted) yield return null;
            mode = Mode.Menu;
            string problem = null;
            try
            {
                Beatmap saved = Library.Create(map.Title, render.Result, map.Bpm), copy = MapTools.Copy(map);
                copy.TrackId = saved.TrackId;
                copy.AudioSource = saved.AudioSource;
                copy.Tags = saved.Tags.Concat(map.Tags.Where(t => t != "demo")).Distinct().ToList();
                Library.Save(copy);
                ReloadLibrary();
            }
            catch (System.IO.IOException ex) { problem = ex.Message; }
            ShowInfo(problem == null ? "menu.composer" : "error", problem ?? Text["composer.kept"], ShowComposer);
        }

        // ---------- Ритм дня ----------

        private void PlayDaily()
        {
            (string style, int number) = Composer.OfDay(DateTime.Now);
            Track track = Track.From(Composer.Compose(style, number), "normal");
            Beatmap map = track.Map;
            goBack = ShowChallenges;
            Audio.Request(track);
            Screen.ShowMenu(Text["daily"], Text.Format("daily.hint", DateTime.Now.ToString("dd.MM.yyyy"), map.Title, Genre(style), Math.Round(map.Bpm), Profile.BestScore(map.TrackId)), new List<MenuItem>
            {
                Item("song.play", () => Play(new Performance { Track = track, Exit = ShowChallenges, Ranked = true })),
                Item("menu.back", ShowChallenges)
            }, 0);
            Screen.ShowPicture(Cover(map), Text.Format("composer.card", map.Title, Genre(style), number));
        }

        // ---------- Эхо ----------

        private void ShowEcho()
        {
            ClearStage();
            goBack = ShowLessons;
            var items = new List<MenuItem>();
            for (int i = 1; i <= EchoGame.Levels; i++)
            {
                int level = i;
                items.Add(new MenuItem(() => Text.Format("echo.level", level), () => PlayEcho(level)) { Note = Done(Profile.Challenges.Contains("echo-" + level)) });
            }
            items.Add(Item("echo.sounds", () => ShowSounds(0)));
            items.Add(Item("menu.back", ShowLessons));
            Screen.ShowMenu(Text["echo"], Text["echo.hint"], items, 0);
        }

        /// <summary>Знакомство со звуками до игры на слух: выбранный барабан звучит и вспыхивает.</summary>
        private void ShowSounds(int select)
        {
            goBack = ShowEcho;
            List<MenuItem> items = InstrumentIds.All.Select(id => new MenuItem(() => Text["instrument." + id], () => { Audio.PlayDrum(id, View.transform.position, 0.9); Stage.Flash(id, 0.9); })).ToList();
            items.Add(Item("menu.back", ShowEcho));
            Screen.ShowMenu(Text["echo.sounds"], Text["echo.sounds.hint"], items, select);
        }

        private void PlayEcho(int level)
        {
            // Каждая попытка новая: рисунок нельзя выучить, его нужно услышать.
            ulong seed = (ulong)DateTime.UtcNow.Ticks;
            EchoGame game = EchoGame.Create(level, seed);
            Play(new Performance
            {
                Track = new Track(game.Map, "echo-" + level + "-" + seed, game.Render), Calls = game.Calls, Exit = ShowEcho,
                Completed = r =>
                {
                    if (!Lesson.Passed(r)) return Text["echo.failed"];
                    Profile.Challenges.Add("echo-" + level);
                    return Text["echo.done"];
                },
                Next = () => new List<MenuItem> { new MenuItem(() => Text["echo.again"], () => PlayEcho(level)) }
            });
        }

        /// <summary>В «Эхе» программа играет за кадром: на сцене ничего не вспыхивает, строка говорит только, чей такт.</summary>
        private void ShowCalls(double beat)
        {
            int turn = EchoGame.TurnAt(beat);
            Screen.ShowCount(turn < 0 ? "" : Text[turn == 0 ? "echo.listen" : "echo.repeat"]);
        }
    }
}
