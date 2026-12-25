using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Состояние приложения и связь подсистем. Единственный компонент, который нужен в сцене.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed partial class SymphonyApp : MonoBehaviour
    {
        private enum Mode { Menu, Loading, Playing, Paused, FreePlay, Calibration, Sandbox, Diagnostics, Studio }

        private const double LeadIn = 2.5;
        private const double CalibrationBeat = 0.5;
        private const int CalibrationBeats = 24;

        private Mode mode;
        private Action goBack;
        private IReadOnlyList<DemoSong> songs;
        private Performance current;
        private TempoMap tempo;
        private GameSession session, rival;
        private RecordedInputProvider rivalInput;
        private readonly List<GameAction> rivalActions = new List<GameAction>();
        private LatencyCalibrator calibrator;
        private ProfileStore store;
        private float headLostFor;

        /// <summary>Каталог дымового теста из аргумента -smoke; в обычном запуске null.</summary>
        public static string SmokeFolder { get; } = SmokeArgument();
        public static string DataFolder => SmokeFolder ?? Application.persistentDataPath;

        public bool IsPlaying => mode == Mode.Playing;
        public bool IsPaused => mode == Mode.Paused;
        public Beatmap CurrentMap => current?.Track.Map;
        public SessionReport LastReport { get; private set; }

        public PlayerProfile Profile { get; private set; }
        public Localizer Text { get; private set; }
        public AudioDirector Audio { get; private set; }
        public StageView Stage { get; private set; }
        public Hands Hands { get; private set; }
        public ScreenView Screen { get; private set; }
        public DesktopInput Desktop { get; private set; }
        public Camera View { get; private set; }
        public StudioView Studio { get; private set; }
        public UserLibrary Library { get; private set; }

        /// <summary>Удар после выбора источника: инструмент, системное время, сила, источник.</summary>
        public event Action<string, double, double, string> Struck;

        private void Awake()
        {
            store = new ProfileStore(Path.Combine(DataFolder, "profile.json"));
            Profile = store.Load();
            if (store.LastProblem.Length > 0) Debug.LogWarning("Профиль восстановлен: " + store.LastProblem);
            LoadLanguage();
            songs = DemoSong.CreateAll();
            Library = new UserLibrary(Path.Combine(DataFolder, "Songs"));
            ReloadLibrary();

            View = Camera.main;
            if (View == null)
            {
                View = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
                View.gameObject.AddComponent<AudioListener>();
            }
            View.nearClipPlane = 0.05f;
            View.farClipPlane = 60;
            View.clearFlags = CameraClearFlags.SolidColor;
            View.backgroundColor = new Color(0.012f, 0.014f, 0.035f);
            View.transform.position = new Vector3(0, 1.55f, -0.75f);
            View.transform.rotation = Quaternion.Euler(20, 0, 0);

            Audio = Child<AudioDirector>("Audio");
            Audio.Request(library[0]);
            Stage = Child<StageView>("Stage");
            Hands = Child<Hands>("Hands");
            Desktop = Child<DesktopInput>("Desktop input");
            ApplySettings();
            Screen = Child<ScreenView>("Screen");
            Screen.Build(Hands.HeadsetActive, View);
            Studio = Child<StudioView>("Studio");
            Studio.Build(this);
            Studio.Closed += ShowStudio;
            Studio.TestRequested += TestStudioMap;
            Studio.PropertiesRequested += ShowStudioProperties;
            Desktop.Struck += (id, time, source) => OnStruck(id, time, 0.8, source);
            Hands.Struck += OnStruck;
            ShowMain();
        }

        private static string SmokeArgument()
        {
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-smoke");
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }

        private T Child<T>(string label) where T : Component
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            return child.AddComponent<T>();
        }

        private void LoadLanguage() => Text = new Localizer(Resources.Load<TextAsset>("Localization/" + (Profile.Language == "en" ? "en" : "ru")).text);

        private void ApplySettings()
        {
            Audio.MusicVolume = (float)Profile.MusicVolume;
            Audio.DrumVolume = (float)Profile.DrumVolume;
            Stage.Build(Profile);
            Hands.Build(View.transform, Stage.Pads);
        }

        private void Save()
        {
            try { store.Save(Profile); }
            catch (IOException ex) { Debug.LogError("Профиль не сохранён: " + ex.Message); }
        }

        // ---------- Кадр ----------

        private void Update()
        {
            Audio.Tick();
            Hands.Tick();
            if (Desktop.StatsToggled) Screen.ToggleStats();

            if (mode == Mode.Playing) UpdatePlaying();
            else if (mode == Mode.FreePlay) UpdateFreePlay();
            else if (mode == Mode.Calibration && Audio.Clock.Position > CalibrationBeat * CalibrationBeats) FinishCalibration();
            if (mode != Mode.Playing && mode != Mode.Paused) Stage.ShowBeat(Time.timeAsDouble * 1.2, 4, false);
            TurnView();
            if (Desktop.Rebinding || Desktop.Typing || mode == Mode.Diagnostics || (mode == Mode.Studio && !Screen.MenuVisible)) return;

            bool overMenu = Screen.PointerTick(Desktop.Pointer, Desktop.Clicked && mode != Mode.Loading, Desktop.Wheel);
            string clicked = overMenu ? null : Desktop.PadUnderPointer(View, Stage.Pads);
            if (clicked != null) OnStruck(clicked, Time.realtimeSinceStartupAsDouble, 0.8, "mouse");
            else if ((Desktop.Back || Hands.Back) && goBack != null) goBack();
            else if (mode != Mode.Playing && mode != Mode.Loading)
                Screen.Navigate(Desktop.MenuStep + Hands.MenuStep, Desktop.MenuSide + Hands.MenuSide, Desktop.Confirm || Hands.Confirm);
        }

        // Пока меню открыто слева, камера повёрнута так, чтобы установка была видна справа.
        private void TurnView()
        {
            if (Hands.HeadsetActive) return;
            Quaternion target = Quaternion.Euler(20, Screen.MenuVisible ? -17 : 0, 0);
            View.transform.rotation = Quaternion.Slerp(View.transform.rotation, target, 1 - Mathf.Exp(-6 * Time.unscaledDeltaTime));
        }

        private void UpdatePlaying()
        {
            headLostFor = Hands.HeadsetActive && !Hands.HeadTracked ? headLostFor + Time.unscaledDeltaTime : 0;
            if (headLostFor > 1) { Pause(); return; }
            double time = Audio.Clock.Position;
            session.Update(time);
            Beatmap map = current.Track.Map;
            double shown = time - Profile.LatencyMs / 1000 - map.TimingOffset, beat = tempo.TimeToBeat(shown);
            Stage.ShowNotes(session.Engine, shown);
            Stage.ShowBeat(Math.Max(0, beat), map.BeatsPerBar, time >= 0);
            Screen.ShowProgress((float)(time / map.Duration));
            // Отсчёт долей до начала музыки, а если вступление пустое — до первой ноты.
            double first = map.Notes.Count == 0 ? 0 : tempo.TimeToBeat(map.Notes[0].Time), left = first - beat;
            Screen.ShowCount(left > 0.02 && left <= map.BeatsPerBar && session.Engine.ResolvedCount == 0 ? Math.Ceiling(left - 0.02).ToString("F0") : "");
            if (rival != null)
            {
                rivalActions.Clear();
                rivalInput.Collect(time, rivalActions);
                foreach (GameAction a in rivalActions) rival.Submit(a);
                rival.Update(time);
            }
            RhythmEngine e = session.Engine;
            string hud = Text.Format("hud.score", e.Score, e.Combo, ScoreRules.Multiplier(e.Combo), e.Accuracy * 100);
            Screen.ShowScore(rival == null ? hud : hud + Text.Format("hud.rival", rival.Engine.Score));
            if (session.IsFinished) ShowResults();
        }

        private void OnStruck(string instrument, double realTime, double velocity, string source)
        {
            if (mode == Mode.Paused || mode == Mode.Loading || Desktop.Typing || (mode == Mode.Studio && Screen.MenuVisible)) return;
            StrikePad pad = Stage.Pads.First(p => p.Instrument == instrument);
            Audio.PlayDrum(instrument, pad.Center.ToUnity(), velocity);
            Stage.Flash(instrument, velocity);
            if (mode == Mode.Playing) session.Submit(new GameAction(Audio.SongTimeAt(realTime), instrument, source, velocity));
            else if (mode == Mode.FreePlay) RecordFree(instrument, realTime, velocity);
            else if (mode == Mode.Studio) Studio.Strike(instrument, Audio.SongTimeAt(realTime));
            else if (mode == Mode.Calibration)
            {
                calibrator.AddTap(Audio.SongTimeAt(realTime));
                Screen.ShowMenu(Text["menu.settings"], Text.Format("calibration", calibrator.Taps), new List<MenuItem>());
            }
            Struck?.Invoke(instrument, realTime, velocity, source);
        }

        private void OnJudged(GameAction action, HitResult result)
        {
            if (result.Outcome != HitOutcome.Scored) return;
            string side = result.Grade == HitGrade.Perfect ? "" : "  " + Text[result.ErrorMs < 0 ? "timing.early" : "timing.late"];
            Screen.ShowJudgement(Text["grade." + result.Grade] + side, StageView.Colors[action.Instrument]);
        }

        // ---------- Игра ----------

        /// <summary>Одно исполнение: что играть, с кем, что сделать с результатом и куда вернуться.</summary>
        private sealed class Performance
        {
            public Track Track;
            public RivalLevel Rival;
            public bool Ranked;                                // записывать рекорд и историю
            public Func<SessionReport, string> Completed;      // дополнительный текст итогов
            public Func<List<MenuItem>> Next;                  // строки меню итогов перед «Сначала»
            public Action Exit;
        }

        private void Play(Performance performance)
        {
            current = performance;
            StartCoroutine(LoadAndPlay());
        }

        private IEnumerator LoadAndPlay()
        {
            Track track = current.Track;
            mode = Mode.Loading;
            goBack = null;
            Audio.StopSong();
            Screen.ShowMenu(track.Map.Title, Text["loading"], new List<MenuItem>());
            string problem = null;
            yield return Audio.Load(track, p => problem = p);
            if (problem != null)
            {
                mode = Mode.Menu;
                ShowInfo("error", problem, current.Exit);
                yield break;
            }
            LastReport = null;
            tempo = track.Map.CreateTempoMap();
            session = new GameSession(track.Map, null, Profile.LatencyMs);
            session.Judged += OnJudged;
            session.Engine.NoteMissed += i => Screen.ShowJudgement(Text["grade.Miss"], new Color(0.6f, 0.62f, 0.7f));
            rival = null;
            if (current.Rival != null)
            {
                rival = new GameSession(track.Map);
                rivalInput = new RecordedInputProvider(VirtualPlayer.Perform(track.Map, current.Rival, (ulong)DateTime.UtcNow.Ticks));
            }
            Screen.HideMenu();
            headLostFor = 0;
            Audio.StartSong(LeadIn);
            mode = Mode.Playing;
            goBack = Pause;
        }

        private void Pause()
        {
            if (mode != Mode.Playing) return;
            Audio.PauseSong();
            mode = Mode.Paused;
            goBack = Resume;
            Screen.ShowMenu(Text["pause"], "", new List<MenuItem>
            {
                Item("pause.resume", Resume),
                Item("pause.restart", () => Play(current)),
                Item("pause.exit", () => { ClearStage(); current.Exit(); })
            });
        }

        private void Resume()
        {
            Screen.HideMenu();
            Audio.ResumeSong();
            headLostFor = 0;
            mode = Mode.Playing;
            goBack = Pause;
        }

        private void OnApplicationFocus(bool focused) { if (!focused && SmokeFolder == null) Pause(); }
        private void OnApplicationPause(bool paused) { if (paused) Pause(); }

        private void ClearStage()
        {
            Audio.StopSong();
            Stage.ShowNotes(null, 0);
            Screen.ShowScore("");
            Screen.ShowCount("");
            Screen.ShowProgress(-1);
            mode = Mode.Menu;
        }

        private void ShowResults()
        {
            SessionReport r = session.Finish();
            LastReport = r;
            ClearStage();
            bool record = current.Ranked && Profile.Submit(r);
            List<string> awards = current.Ranked ? Profile.Record(r, DateTime.UtcNow) : new List<string>();
            string text = Text.Format("results.body", r.Score, r.Rank, r.Accuracy * 100, r.MaxCombo, r.Perfect, r.Good, r.Miss, r.ExtraHits, r.MeanErrorMs, r.StdDevMs);
            text += "\n" + string.Join("   ", r.Instruments.Where(i => i.Notes > 0).Select(i => Text["instrument." + i.Instrument] + " " + i.Hits + "/" + i.Notes));
            if (rival != null)
            {
                int other = rival.Finish().Score;
                text += "\n" + Text.Format(r.Score > other ? "results.win" : r.Score < other ? "results.lose" : "results.draw", r.Score, other);
            }
            if (record) text += "\n" + Text["results.record"];
            string extra = current.Completed?.Invoke(r);
            if (!string.IsNullOrEmpty(extra)) text += "\n" + extra;
            awards.AddRange(Profile.UpdateAchievements());
            foreach (string id in awards) text += "\n" + Text.Format("achievement.new", Text["achievement." + id]);
            Save();
            SaveReplay();
            foreach (Advice a in Coach.Analyze(session.Engine).Take(3)) text += "\n• " + Describe(a);
            goBack = current.Exit;
            List<MenuItem> items = current.Next?.Invoke() ?? new List<MenuItem>();
            items.Add(Item("pause.restart", () => Play(current)));
            items.Add(Item("menu.back", current.Exit));
            Screen.ShowMenu(Text["results"], text, items, 0);
        }

        private string Describe(Advice a)
        {
            bool share = a.Kind == AdviceKind.WeakInstrument || a.Kind == AdviceKind.HardSection || a.Kind == AdviceKind.SlowDown || a.Kind == AdviceKind.SpeedUp;
            string instrument = a.Instrument.Length > 0 ? Text["instrument." + a.Instrument] : "";
            return Text.Format("advice." + a.Kind, instrument, share ? a.Value * 100 : Math.Abs(a.Value), a.From, a.To);
        }

        // Последняя игра сохраняется, чтобы её можно было пересчитать командой symphony-cli replay.
        private void SaveReplay()
        {
            try { File.WriteAllText(Path.Combine(DataFolder, "last-replay.json"), session.Recording.Write()); }
            catch (IOException ex) { Debug.LogWarning("Запись игры не сохранена: " + ex.Message); }
        }
    }
}
