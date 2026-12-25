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
    public sealed class SymphonyApp : MonoBehaviour
    {
        private enum Mode { Menu, Loading, Playing, Paused, FreePlay, Calibration, Sandbox, Diagnostics }

        private const double LeadIn = 2.5;
        private const double CalibrationBeat = 0.5;
        private const int CalibrationBeats = 24;

        private Mode mode;
        private Action goBack;
        private IReadOnlyList<DemoSong> songs;
        private DemoSong song;
        private RivalLevel rivalLevel;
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
        public Beatmap CurrentMap => song?.Map;
        public SessionReport LastReport { get; private set; }

        public PlayerProfile Profile { get; private set; }
        public Localizer Text { get; private set; }
        public AudioDirector Audio { get; private set; }
        public StageView Stage { get; private set; }
        public Hands Hands { get; private set; }
        public ScreenView Screen { get; private set; }
        public DesktopInput Desktop { get; private set; }
        public Camera View { get; private set; }

        /// <summary>Удар после выбора источника: инструмент, системное время, сила, источник.</summary>
        public event Action<string, double, double, string> Struck;

        private void Awake()
        {
            store = new ProfileStore(Path.Combine(DataFolder, "profile.json"));
            Profile = store.Load();
            if (store.LastProblem.Length > 0) Debug.LogWarning("Профиль восстановлен: " + store.LastProblem);
            LoadLanguage();
            songs = DemoSong.CreateAll();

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
            Audio.RenderInBackground(songs);
            Stage = Child<StageView>("Stage");
            Hands = Child<Hands>("Hands");
            Desktop = Child<DesktopInput>("Desktop input");
            ApplySettings();
            Screen = Child<ScreenView>("Screen");
            Screen.Build(Hands.HeadsetActive, View);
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
            string clicked = Desktop.PadUnderPointer(View, Stage.Pads);
            if (clicked != null) OnStruck(clicked, Time.realtimeSinceStartupAsDouble, 0.8, "mouse");

            if (mode == Mode.Playing) UpdatePlaying();
            else if (mode == Mode.Calibration && Audio.Clock.Position > CalibrationBeat * CalibrationBeats) FinishCalibration();
            if (Desktop.Rebinding || mode == Mode.Diagnostics) return;

            if ((Desktop.Back || Hands.Back) && goBack != null) goBack();
            else if (mode != Mode.Playing && mode != Mode.Loading) Screen.Navigate(Desktop.MenuStep + Hands.MenuStep, Desktop.Confirm || Hands.Confirm);
        }

        private void UpdatePlaying()
        {
            headLostFor = Hands.HeadsetActive && !Hands.HeadTracked ? headLostFor + Time.unscaledDeltaTime : 0;
            if (headLostFor > 1) { Pause(); return; }
            double time = Audio.Clock.Position;
            session.Update(time);
            Stage.ShowNotes(session.Engine, time - Profile.LatencyMs / 1000 - song.Map.TimingOffset);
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
            if (mode == Mode.Paused || mode == Mode.Loading) return;
            StrikePad pad = Stage.Pads.First(p => p.Instrument == instrument);
            Audio.PlayDrum(instrument, pad.Center.ToUnity(), velocity);
            Stage.Flash(instrument, velocity);
            if (mode == Mode.Playing) session.Submit(new GameAction(Audio.SongTimeAt(realTime), instrument, source, velocity));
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

        private void StartSong(DemoSong value, RivalLevel level)
        {
            song = value;
            rivalLevel = level;
            StartCoroutine(LoadAndPlay());
        }

        private IEnumerator LoadAndPlay()
        {
            mode = Mode.Loading;
            goBack = null;
            Screen.ShowMenu(song.Map.Title, Text["loading"], new List<MenuItem>());
            yield return null; // дать кадру показать сообщение до синтеза
            Audio.Prepare(song);
            LastReport = null;
            session = new GameSession(song.Map, null, Profile.LatencyMs);
            session.Judged += OnJudged;
            session.Engine.NoteMissed += i => Screen.ShowJudgement(Text["grade.Miss"], new Color(0.6f, 0.62f, 0.7f));
            rival = null;
            if (rivalLevel != null)
            {
                rival = new GameSession(song.Map);
                rivalInput = new RecordedInputProvider(VirtualPlayer.Perform(song.Map, rivalLevel, (ulong)DateTime.UtcNow.Ticks));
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
                Item("pause.restart", () => { Audio.StopSong(); StartSong(song, rivalLevel); }),
                Item("pause.quit", ShowMain)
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

        private void ShowResults()
        {
            SessionReport r = session.Finish();
            LastReport = r;
            Audio.StopSong();
            Stage.ShowNotes(null, 0);
            bool record = Profile.Submit(r);
            Save();
            SaveReplay();
            string text = Text.Format("results.body", r.Score, r.Rank, r.Accuracy * 100, r.MaxCombo, r.Perfect, r.Good, r.Miss, r.ExtraHits, r.MeanErrorMs, r.StdDevMs);
            if (rival != null)
            {
                int other = rival.Finish().Score;
                text += "\n" + Text.Format(r.Score > other ? "results.win" : r.Score < other ? "results.lose" : "results.draw", r.Score, other);
            }
            if (record) text += "\n" + Text["results.record"];
            foreach (Advice a in Coach.Analyze(session.Engine).Take(3)) text += "\n• " + Describe(a);
            mode = Mode.Menu;
            goBack = ShowMain;
            Screen.ShowScore("");
            Screen.ShowMenu(Text["results"], text, new List<MenuItem> { Item("pause.restart", () => StartSong(song, rivalLevel)), Item("pause.quit", ShowMain) });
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

        // ---------- Экраны ----------

        private MenuItem Item(string key, Action run) => new MenuItem(() => Text[key], run);

        public void ShowMain()
        {
            Audio.StopSong();
            Stage.ShowNotes(null, 0);
            Screen.ShowScore("");
            mode = Mode.Menu;
            goBack = null;
            var items = new List<MenuItem>
            {
                Item("menu.play", () => ShowSongs(null)), Item("menu.rival", ShowRivals), Item("menu.free", ShowFreePlay),
                Item("menu.settings", ShowSettings), Item("menu.sandbox", () => ShowSandbox("")), Item("menu.diagnostics", StartDiagnostics),
                Item("menu.about", () => ShowInfo("menu.about", Text.Format("about", Application.version)))
            };
            if (!Application.isMobilePlatform) items.Add(Item("menu.quit", Application.Quit));
            Screen.ShowMenu(Text["title"], Text["menu.hint"], items);
        }

        private void ShowInfo(string title, string text)
        {
            goBack = ShowMain;
            Screen.ShowMenu(Text[title], text, new List<MenuItem> { Item("menu.back", ShowMain) });
        }

        private void ShowRivals()
        {
            goBack = ShowMain;
            List<MenuItem> items = RivalLevel.All.Select(level => Item("level." + level.Name, () => ShowSongs(level))).ToList();
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.rival"], "", items);
        }

        private void ShowSongs(RivalLevel level)
        {
            goBack = ShowMain;
            var items = new List<MenuItem>();
            foreach (DemoSong s in songs)
            {
                string label = Text.Format("song.line", s.Map.Title, Text["difficulty." + s.Map.Difficulty], s.Map.Bpm, s.Map.Notes.Count);
                if (Profile.Best.TryGetValue(s.Map.TrackId, out BestResult best)) label += ", " + Text.Format("song.best", best.Score);
                DemoSong chosen = s;
                items.Add(new MenuItem(() => label, () => StartSong(chosen, level)));
            }
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text[level == null ? "menu.play" : "menu.rival"], "", items);
        }

        private void ShowFreePlay()
        {
            mode = Mode.FreePlay;
            goBack = ShowMain;
            Screen.HideMenu();
            Screen.ShowScore(Text.Format("free.hint", string.Join("\n", InstrumentIds.Basic.Select((id, i) => Desktop.KeyName(i) + " — " + Text["instrument." + id]))));
        }

        private void ShowSettings()
        {
            mode = Mode.Menu;
            goBack = ShowMain;
            MenuItem Setting(Func<string> label, Action change) => new MenuItem(label, () => { change(); ApplySettings(); Save(); ShowSettings(); });
            string YesNo(bool v) => Text[v ? "on" : "off"];
            double Cycle(double v, double min, double max, double step) => v + step > max + 1e-6 ? min : Math.Round(v + step, 3);
            Screen.ShowMenu(Text["menu.settings"], "", new List<MenuItem>
            {
                new MenuItem(() => Text.Format("settings.calibrate", Profile.LatencyMs), StartCalibration),
                Setting(() => Text.Format("settings.music", Profile.MusicVolume * 100), () => Profile.MusicVolume = Cycle(Profile.MusicVolume, 0, 1, 0.1)),
                Setting(() => Text.Format("settings.drums", Profile.DrumVolume * 100), () => Profile.DrumVolume = Cycle(Profile.DrumVolume, 0, 1, 0.1)),
                Setting(() => Text.Format("settings.speed", Profile.NoteSpeed), () => Profile.NoteSpeed = Cycle(Profile.NoteSpeed, 0.5, 2, 0.25)),
                Setting(() => Text.Format("settings.height", Profile.HeightOffset * 100), () => Profile.HeightOffset = Cycle(Profile.HeightOffset, -0.3, 0.3, 0.05)),
                Setting(() => Text.Format("settings.left", YesNo(Profile.LeftHanded)), () => Profile.LeftHanded = !Profile.LeftHanded),
                Setting(() => Text.Format("settings.seated", YesNo(Profile.Seated)), () => Profile.Seated = !Profile.Seated),
                Setting(() => Text.Format("settings.effects", YesNo(Profile.ReducedEffects)), () => Profile.ReducedEffects = !Profile.ReducedEffects),
                Setting(() => Text["settings.language"], () => { Profile.Language = Profile.Language == "en" ? "ru" : "en"; LoadLanguage(); }),
                Item("settings.keys", () => ShowKeys("")),
                Setting(() => Text["settings.reset"], () => { store.Delete(); Profile = new PlayerProfile(); LoadLanguage(); }),
                Item("menu.back", ShowMain)
            });
        }

        private void ShowKeys(string note)
        {
            goBack = ShowSettings;
            var items = new List<MenuItem>();
            for (int i = 0; i < InstrumentIds.Basic.Count; i++)
            {
                int index = i;
                items.Add(new MenuItem(() => Text.Format("settings.key", Text["instrument." + InstrumentIds.Basic[index]], Desktop.KeyName(index)),
                    () => { ShowKeys(Text["settings.press"]); Desktop.Rebind(index, () => ShowKeys("")); }));
            }
            items.Add(Item("menu.back", ShowSettings));
            Screen.ShowMenu(Text["settings.keys"], note, items);
        }

        private void StartCalibration()
        {
            calibrator = new LatencyCalibrator(CalibrationBeat);
            Audio.Prepare("calibration", () => LatencyCalibrator.ClickTrack(CalibrationBeat, CalibrationBeats));
            Audio.StartSong(1);
            mode = Mode.Calibration;
            goBack = () => { Audio.StopSong(); ShowSettings(); };
            Screen.ShowMenu(Text["menu.settings"], Text.Format("calibration", 0), new List<MenuItem>());
        }

        private void FinishCalibration()
        {
            Audio.StopSong();
            mode = Mode.Menu;
            bool ok = calibrator.TryGetLatency(out double latency, out double spread);
            if (ok) { Profile.LatencyMs = Math.Round(latency); Save(); }
            goBack = ShowSettings;
            Screen.ShowMenu(Text["menu.settings"], ok ? Text.Format("calibration.done", latency, spread) : Text["calibration.failed"],
                new List<MenuItem> { Item("menu.back", ShowSettings) });
        }

        private void ShowSandbox(string result)
        {
            mode = Mode.Sandbox;
            goBack = ShowMain;
            var items = new List<MenuItem>();
            foreach (XrScenario s in XrScenario.All(Stage.Pads))
            {
                XrScenario chosen = s;
                items.Add(new MenuItem(() => chosen.Id, () => StartCoroutine(RunScenario(chosen))));
            }
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.sandbox"], result.Length > 0 ? result : Text["sandbox.note"], items);
        }

        private IEnumerator RunScenario(XrScenario scenario)
        {
            Screen.HideMenu();
            goBack = null;
            Hands.RunScenario(scenario);
            while (Hands.ScenarioRunning) yield return null;
            bool ok = Hands.ScenarioHits.SequenceEqual(scenario.Expected);
            ShowSandbox(Text.Format("sandbox.result", scenario.Id, string.Join(", ", scenario.Expected), string.Join(", ", Hands.ScenarioHits), Text[ok ? "sandbox.pass" : "sandbox.fail"]));
        }

        private void StartDiagnostics()
        {
            if (!Hands.HeadsetActive) { ShowInfo("menu.diagnostics", Text["diag.noheadset"]); return; }
            mode = Mode.Diagnostics;
            StartCoroutine(new QuestDiagnostics(this, songs[0]).Run(summary => ShowInfo("menu.diagnostics", summary)));
        }
    }
}
