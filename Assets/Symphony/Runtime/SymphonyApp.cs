using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Состояние приложения и связь подсистем. Единственный компонент, который нужен в сцене.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed partial class SymphonyApp : MonoBehaviour
    {
        private enum Mode { Menu, Loading, Playing, Paused, FreePlay, Calibration, Diagnostics, Studio, Pattern, Recorder }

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
        private DrummerMotion rivalMotion;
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
        public PatternView Pattern { get; private set; }
        public RecorderView Recorder { get; private set; }
        public UserLibrary Library { get; private set; }

        /// <summary>Удар после выбора источника: инструмент, системное время, сила, источник.</summary>
        public event Action<string, double, double, string> Struck;

        private void Awake()
        {
            #if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // Игре со звуком по расписанию важно вовремя получать процессор, когда рядом работают другие программы.
            try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.AboveNormal; }
            catch (Exception) { } // без прав на это игра работает как раньше
            #endif
            players = new PlayerStore(DataFolder);
            OpenProfile();
            LoadLanguage();
            songs = DemoSong.CreateAll();
            NameSongs();
            Library = new UserLibrary(Path.Combine(DataFolder, "Songs"));
            Themes = new VenueThemes(Path.Combine(DataFolder, "Venues"));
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
            View.transform.position = new Vector3(0, 1.62f, -0.98f);
            View.transform.rotation = Quaternion.Euler(14, -17, 0);
            foreach (Track track in library)
            {
                Beatmap map = track.Map;
                coverTasks[CoverKey(map)] = Task.Run(() => CoverArt.Cover(map, CoverSize));
            }

            Audio = Child<AudioDirector>("Audio");
            Audio.Request(library[0]);
            Stage = Child<StageView>("Stage");
            Stage.Themes = Themes;
            Hands = Child<Hands>("Hands");
            Desktop = Child<DesktopInput>("Desktop input");
            ApplySettings();
            Screen = Child<ScreenView>("Screen");
            Screen.Build(Hands.HeadsetActive, View);
            Screen.Moved += () => Audio.PlayUi(false);
            Screen.Pressed += () => Audio.PlayUi(true);
            Studio = Child<StudioView>("Studio");
            Studio.Build(this);
            Studio.Closed += ShowStudio;
            Studio.TestRequested += TestStudioMap;
            Studio.PropertiesRequested += ShowStudioProperties;
            Studio.TempoRequested += () => ShowStudioTempo(0);
            Pattern = Child<PatternView>("Pattern");
            Pattern.Build(this, SavePattern, ExportPattern);
            Pattern.Closed += ShowPatterns;
            Recorder = Child<RecorderView>("Recorder");
            Recorder.Build(this, SaveRecording, ExportRecording, RecordingToMap, PerformRecording);
            Recorder.Closed += ShowRecordings;
            Desktop.Struck += (id, time, source) => OnStruck(id, time, 0.8, source);
            Hands.Struck += OnStruck;
            ShowMain();
            if (!Profile.Met && SmokeFolder == null) ShowWelcome();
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

        private void LoadLanguage()
        {
            Text = new Localizer(Resources.Load<TextAsset>("Localization/" + (Profile.Language == "en" ? "en" : "ru")).text);
            NameSongs();
        }

        private void NameSongs()
        {
            Names.English = Profile.Language == "en";
            foreach (DemoSong s in songs ?? Array.Empty<DemoSong>()) Names.Apply(s.Map, s.Map.TrackId, Names.English);
            foreach (Track t in library) if (t.Demo != null) Names.Apply(t.Map, t.Demo.Map.TrackId, Names.English);
        }

        private void ApplySettings()
        {
            Audio.MusicVolume = (float)Profile.MusicVolume;
            Audio.DrumVolume = (float)Profile.DrumVolume;
            Audio.ClickVolume = (float)Profile.ClickVolume;
            Audio.MenuVolume = (float)Profile.MenuVolume;
            Audio.CrowdVolume = (float)Profile.CrowdVolume;
            AudioDirector.MasterVolume = (float)Profile.MasterVolume;
            if (!Application.isMobilePlatform && !Hands.HeadsetActive)
            {
                QualitySettings.vSyncCount = Profile.FrameLimit == 0 ? 1 : 0;
                Application.targetFrameRate = Profile.FrameLimit == 0 ? -1 : Profile.FrameLimit;
            }
            View.allowMSAA = !Profile.LowQuality;
            BuildStage();
            Audio.SetVenue(Stage.BaseVenue);
            Audio.SetGear(Profile.Wardrobe.Equipped("drums"), Profile.Wardrobe.Equipped("cymbals"));
            ApplyView();
        }

        private void BuildStage()
        {
            Stage.Build(Profile, Hands.HeadsetActive);
            Hands.Build(View.transform, Stage.Pads, Stage.StickMaterial);
            foreach (Transform stick in Hands.Sticks) Stage.SetMallet(stick, Stage.Instrument);
        }

        /// <summary>Ставит на сцену барабаны, маримбу, колокольчики или литавры.</summary>
        private void SetInstrument(string profile)
        {
            if (Stage.Instrument == profile) return;
            Stage.Instrument = Desktop.Instrument = profile;
            BuildStage();
        }

        /// <summary>Звук удара: у бруска высоту подсказывает нота карты, которая сейчас на его дорожке.</summary>
        private void Sound(string instrument, Vector3 place, double velocity, double songTime, float gain = 1)
        {
            if (InstrumentIds.IndexOf(instrument) >= 0) { Audio.PlayDrum(instrument, place, velocity, gain); return; }
            Audio.PlayTuned(Stage.Instrument, Melodic.PitchAt(mode == Mode.Playing ? CurrentMap : null, instrument, songTime), place, velocity, gain);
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
            if (Desktop.FullScreenToggled) ToggleFullScreen();
            if (Desktop.LightToggled && mode == Mode.Playing) NextLightStyle();
            HideIdleCursor();

            Audio.MenuTick(mode == Mode.Menu);
            UpdateNet();
            if (mode == Mode.Playing && current.Watch != null) UpdateWatching();
            else if (mode == Mode.Playing && Listening) UpdateListening();
            else if (mode == Mode.Playing) UpdatePlaying();
            else if (mode == Mode.FreePlay && meeting != null) UpdateMeeting();
            else if (mode == Mode.FreePlay) UpdateFreePlay();
            else if (mode == Mode.Calibration && Audio.Clock.Position > CalibrationBeat * CalibrationBeats) FinishCalibration();
            if (mode != Mode.Playing && mode != Mode.Paused) Stage.ShowBeat(Time.timeAsDouble * 1.2, 4, false);
            TurnView();
            bool striking = (mode == Mode.Playing && !Listening) || mode == Mode.Calibration || (mode == Mode.FreePlay && !Screen.MenuVisible) || Recorder.Performing;
            if (Recorder.Performing && Desktop.Clicked && Desktop.PadUnderPointer(View, Stage.Pads) is string pressed) OnStruck(pressed, Time.realtimeSinceStartupAsDouble, 0.8, "mouse");
            Screen.ShowKeys(striking && Profile.KeyHints && !Hands.HeadsetActive && !Application.isMobilePlatform, View, Stage.Pads, Desktop.KeyOf);
            if (Desktop.Rebinding || Desktop.Typing || mode == Mode.Diagnostics || mode == Mode.Pattern || mode == Mode.Recorder || (mode == Mode.Studio && !Screen.MenuVisible)) return;

            bool overMenu = Screen.PointerTick(Desktop.Pointer, Desktop.Clicked && mode != Mode.Loading, Desktop.Wheel);
            string clicked = overMenu ? null : Desktop.PadUnderPointer(View, Stage.Pads);
            if (clicked != null) OnStruck(clicked, Time.realtimeSinceStartupAsDouble, 0.8, "mouse");
            else if ((Desktop.Back || Hands.Back) && goBack != null) goBack();
            else if (mode != Mode.Playing && mode != Mode.Loading)
                Screen.Navigate(Desktop.MenuStep + Hands.MenuStep, Desktop.MenuSide + Hands.MenuSide, Desktop.Accept || Hands.Confirm);
        }

        private Vector2 cursorAt;
        private float cursorMoved;

        // Неподвижный указатель не закрывает дорожки нот.
        private void HideIdleCursor()
        {
            if (Hands.HeadsetActive || Application.isMobilePlatform) return;
            if ((Desktop.Pointer - cursorAt).sqrMagnitude > 4 || Desktop.Clicked) { cursorAt = Desktop.Pointer; cursorMoved = Time.unscaledTime; }
            Cursor.visible = mode != Mode.Playing || Time.unscaledTime - cursorMoved < 2;
        }

        // Пока меню открыто слева, камера повёрнута так, чтобы установка была видна справа.
        private void TurnView()
        {
            if (Hands.HeadsetActive || (mode == Mode.Playing && Listening && !current.ShowNotes)) return;
            Quaternion target = Recorder.Open && !Recorder.Performing ? Quaternion.Euler(17, 0, 0) : Surveying ? Quaternion.Euler(1, 10, 0) : Quaternion.Euler(viewAngle.x, viewAngle.y + (Screen.MenuVisible ? -17 : 0), 0); // над пультом студии видно окно аппаратной
            View.transform.rotation = Quaternion.Slerp(View.transform.rotation, target, 1 - Mathf.Exp(-6 * Time.deltaTime));
        }

        // При правке своей площадки камера показывает правую половину сцены целиком: предметы стоят по обе стороны одинаково.
        private bool Surveying => Screen.MenuVisible && goBack == ShowVenues;

        private Vector2 viewAngle = new Vector2(20, 0);

        /// <summary>Ракурс на компьютере. В шлеме положение камеры задаёт голова игрока.</summary>
        private void ApplyView()
        {
            if (Hands.HeadsetActive) return;
            string view = Profile.CameraView;
            View.transform.position = view == "top" ? new Vector3(0, 2.35f, -0.35f) : view == "stage" ? new Vector3(0, 2.1f, -2.6f) : new Vector3(0, 1.62f, -0.98f);
            viewAngle = new Vector2(view == "top" ? 48 : view == "stage" ? 11 : 14, 0);
            View.transform.position += new Vector3(0, (float)Profile.CameraHeight, -(float)Profile.CameraDistance);
        }

        public void ResetView() => ApplyView();

        private void UpdatePlaying()
        {
            headLostFor = Hands.HeadsetActive && !Hands.HeadTracked ? headLostFor + Time.unscaledDeltaTime : 0;
            if (headLostFor > 1 && !current.Net) { Pause(); return; }
            double time = Audio.Clock.Position;
            session.Update(time);
            Beatmap map = current.Track.Map;
            double shown = time - (Profile.LatencyMs - Profile.VisualOffsetMs) / 1000 - map.TimingOffset, beat = tempo.TimeToBeat(shown);
            Stage.ShowNotes(calls == null ? session.Engine : null, shown);
            Stage.Cheer = (float)CrowdMood.Of(session.Engine.Combo);
            Stage.ShowBeat(Math.Max(0, beat), map.BeatsPerBar, time >= 0);
            Screen.ShowProgress((float)(time / map.Duration));
            // Отсчёт долей до начала музыки, а если вступление пустое — до первой ноты.
            double first = map.Notes.Count == 0 ? 0 : tempo.TimeToBeat(map.Notes[0].Time), left = first - beat;
            Screen.ShowCount(left > 0.02 && left <= map.BeatsPerBar && session.Engine.ResolvedCount == 0 ? Math.Ceiling(left - 0.02).ToString("F0") : "");
            if (calls != null) ShowCalls(beat);
            if (rival != null)
            {
                rivalActions.Clear();
                rivalInput.Collect(time, rivalActions);
                foreach (GameAction a in rivalActions)
                {
                    rival.Submit(a);
                    Vector3 place = Stage.FlashRival(a.Instrument);
                    if (Profile.RivalVolume > 0) Sound(a.Instrument, place, a.Velocity, time, (float)Profile.RivalVolume);
                }
                rival.Update(time);
                Stage.MoveRival(rivalMotion, time);
            }
            duo?.Update(time);
            if (current.Net) ShowPeer(time);
            RhythmEngine e = session.Engine;
            if (duo != null) Screen.ShowHud(duo.Score, 0, 1, "", Text.Format("hud.duo", duo.Players[0].Engine.Score, duo.Players[0].Engine.Combo, duo.Players[1].Engine.Score, duo.Players[1].Engine.Combo));
            else if (current.Partner != null) Screen.ShowHud(e.Score + net.PeerScore, e.Combo, ScoreRules.Multiplier(e.Combo), Text["net.joint"], Text.Format("net.joint.parts", e.Score, net.PeerName.Length > 0 ? net.PeerName : Text["net.partner"], net.PeerScore));
            else Screen.ShowHud(e.Score, e.Combo, ScoreRules.Multiplier(e.Combo), Text.Format("hud.accuracy", e.Accuracy * 100), current.Net ? Text.Format("hud.rival", net.PeerScore) : rival == null ? "" : Text.Format("hud.rival", rival.Engine.Score));
            if (session.IsFinished && !(current.Net && WaitingForPeer())) ShowResults();
        }

        private void OnStruck(string instrument, double realTime, double velocity, string source)
        {
            if (mode == Mode.Paused || mode == Mode.Loading || Desktop.Typing || (mode == Mode.Playing && Listening) || (mode == Mode.Studio && Screen.MenuVisible)) return;
            if (mode == Mode.Recorder) { Recorder.Strike(instrument, Audio.SongTimeAt(realTime), velocity); return; }
            StrikePad pad = Stage.Pads.FirstOrDefault(p => p.Instrument == instrument);
            if (pad == null) return;
            Sound(instrument, pad.Center.ToUnity(), velocity, Audio.SongTimeAt(realTime) - Profile.LatencyMs / 1000);
            Stage.Flash(instrument, velocity);
            if (mode == Mode.Playing)
            {
                var action = new GameAction(Audio.SongTimeAt(realTime), instrument, source, velocity);
                session.Submit(action);
                duo?.Submit(action);
                if (current.Net) net.AddHit(new GameAction(action.Time - Profile.LatencyMs / 1000, instrument, source, velocity));
            }
            else if (mode == Mode.FreePlay && meeting != null) meeting.Add(instrument);
            else if (mode == Mode.FreePlay) RecordFree(instrument, realTime, velocity);
            else if (mode == Mode.Pattern) Pattern.Strike(instrument, Audio.SongTimeAt(realTime));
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
            if (result.Outcome != HitOutcome.Scored || !Profile.Judgements) return;
            string side = result.Grade == HitGrade.Perfect ? "" : "  " + Text[result.ErrorMs < 0 ? "timing.early" : "timing.late"];
            Screen.ShowJudgement(Text["grade." + result.Grade] + side, StageView.Colors[action.Instrument]);
        }

        // ---------- Игра ----------

        /// <summary>Одно исполнение: что играть, с кем, что сделать с результатом и куда вернуться.</summary>
        private sealed class Performance
        {
            public Track Track;
            public RivalLevel Rival;
            public bool Duo;
            public PartnerVoice Partner;                       // концерт вдвоём: партия напарника
            public bool Net;                                   // соперник на другом компьютере
            public List<BeatmapNote> Calls;                    // «Эхо»: ноты скрыты, удары программы только слышны
            public bool Listen;                                // играет программа: концерт для слушателя или показ урока
            public bool ShowNotes;                             // при прослушивании показать дорожки и ноты
            public Action Finished;                            // что делать после прослушивания
            public Replay Watch;                               // показать запись вместо игры
            public string Venue;                               // null — площадка из настроек
            public int Audience = FullHouse;                   // сколько групп зрителей из четырёх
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
            Track track = current.Track.WithEnsemble(Profile.Wardrobe.Equipped("band").Id);
            if (current.Listen) track = track.WithDrums();
            Listening = current.Listen || current.Watch != null;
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
            SetInstrument(track.Map.InstrumentProfile);
            if (Melodic.IsMelodic(track.Map.InstrumentProfile)) yield return Audio.PrepareTuned(track.Map.InstrumentProfile, track.Map.Notes.Select(n => n.Pitch).Concat(Stage.Pads.Select(p => Melodic.DefaultPitch(p.Instrument))));
            LastReport = null;
            tempo = track.Map.CreateTempoMap();
            session = new GameSession(track.Map, null, Listening ? 0 : Profile.LatencyMs);
            duo = current.Duo ? new DuoSession(track.Map, Profile.LatencyMs) : null;
            calls = current.Calls;
            nextCall = 0;
            ShowVenue(current.Venue ?? Profile.Venue, current.Audience);
            if (!Listening || current.Watch != null) session.Judged += OnJudged;
            if (!Listening) session.Engine.NoteMissed += i => { if (Profile.Judgements) Screen.ShowJudgement(Text["grade.Miss"], new Color(0.6f, 0.62f, 0.7f)); };
            rival = null;
            if (current.Watch != null) PrepareWatching();
            else if (current.Listen && !current.ShowNotes) PrepareDrummer(track.Map);
            else if (current.Rival == SelfRival)
            {
                Replay best = Replays.Find(track.Map);
                if (best != null)
                {
                    rival = new GameSession(track.Map);
                    List<GameAction> played = best.Aligned();
                    rivalInput = new RecordedInputProvider(played);
                    Stage.ShowRival(2, Profile.Wardrobe.Equipped("drums"), Stage.Instrument);
                    rivalMotion = new DrummerMotion(Stage.RivalPads, played);
                }
            }
            else if (current.Rival != null)
            {
                ulong seed = (ulong)DateTime.UtcNow.Ticks;
                RivalLevel level = current.Rival;
                if (level.Name == AdaptiveRival.Name)
                {
                    double goal = AdaptiveRival.TargetFor(Profile.History);
                    Task<RivalLevel> search = Task.Run(() => AdaptiveRival.For(track.Map, goal, seed));
                    while (!search.IsCompleted) yield return null;
                    level = search.Result;
                }
                rival = new GameSession(track.Map);
                List<GameAction> played = VirtualPlayer.Perform(track.Map, level, seed);
                rivalInput = new RecordedInputProvider(played);
                int outfit = Array.IndexOf(Rivals, current.Rival);
                Stage.ShowRival(outfit, Shop.Find("drums", RivalKits[Math.Max(0, outfit) % RivalKits.Length]), Stage.Instrument);
                rivalMotion = new DrummerMotion(Stage.RivalPads, played);
            }
            double lead = LeadIn;
            if (current.Net)
            {
                Performance own = current;
                Stage.ShowRival(net.PeerOutfit, Shop.Find("drums", net.PeerKit), PartnerProfile);
                if (Melodic.IsMelodic(PartnerProfile)) yield return Audio.PrepareTuned(PartnerProfile, current.Track.Partner.Notes.Select(n => n.Pitch));
                yield return WaitForPeer(own);
                if (net == null || current != own || mode != Mode.Loading) yield break;
                net.SetPhase(NetPhase.Playing);
                lead = Math.Max(0.3, net.StartAt(Now) - Now);
            }
            Screen.HideMenu();
            headLostFor = 0;
            Audio.StartSong(lead);
            mode = Mode.Playing;
            goBack = Pause;
        }

        private void Pause()
        {
            if (mode != Mode.Playing) return;
            if (current.Net) { AskToLeave(); return; }
            Audio.PauseSong();
            ShowPauseMenu();
        }

        private void ShowPauseMenu()
        {
            mode = Mode.Paused;
            settingsInPause = false;
            if (Listening) Screen.ShowScore("");
            goBack = Resume;
            Screen.ShowMenu(Text["pause"], "", new List<MenuItem>
            {
                Item("pause.resume", Resume),
                Item("pause.restart", () => Play(current)),
                Item("menu.settings", () => { settingsInPause = true; ShowSettings(); }),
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

        private void OnApplicationFocus(bool focused) { if (!focused && SmokeFolder == null && Profile.PauseOnFocusLoss && !NetPlaying) Pause(); }
        private void OnApplicationPause(bool paused) { if (paused && !NetPlaying) Pause(); }

        private void ClearStage()
        {
            Audio.StopSong();
            Stage.ShowNotes(null, 0);
            Stage.HideRival();
            Screen.ShowScore("");
            Screen.ShowCount("");
            Screen.ShowProgress(-1);
            mode = Mode.Menu;
            if (Listening) { Listening = false; ApplyView(); }
        }

        private void ShowResults()
        {
            SessionReport r = session.Finish();
            LastReport = r;
            Track track = current.Track;
            Replay own = session.Recording;
            string venue = current.Venue;
            Action back = current.Exit;
            ClearStage();
            bool record = current.Ranked && Profile.Submit(r);
            List<string> awards = current.Ranked ? Profile.Record(r, DateTime.UtcNow) : new List<string>();
            var figures = new List<(string, string)>
            {
                (Points(r.Score), Text["tile.score"]), (r.Rank, Text["tile.rank"]), ((r.Accuracy * 100).ToString("F1") + "%", Text["tile.accuracy"]), (r.MaxCombo.ToString(), Text["tile.combo"]),
                (r.Perfect.ToString(), Text["grade.Perfect"]), (r.Good.ToString(), Text["grade.Good"]), (r.Miss.ToString(), Text["tile.miss"]), (r.ExtraHits.ToString(), Text["tile.extra"])
            };
            if (Stage.BaseVenue != "studio" && r.Accuracy >= 0.5) Audio.PlayApplause((float)r.Accuracy);
            if (r.Accuracy >= Confetti.MinAccuracy && r.Perfect + r.Good > 0) Stage.Celebrate();
            string text = Text.Format("results.timing", r.MeanErrorMs, r.StdDevMs) + "\n" + (Melodic.IsMelodic(Stage.Instrument) ? Text["results.bars"] + "  " + string.Join("   ", r.Instruments.Where(i => i.Notes > 0).Select(i => Melodic.LaneOf(i.Instrument) + 1 + ":\u00A0" + i.Hits + "/" + i.Notes))
                : string.Join("   ", r.Instruments.Where(i => i.Notes > 0).Select(i => Text["instrument." + i.Instrument] + " " + i.Hits + "/" + i.Notes)));
            if (rival != null)
            {
                int other = rival.Finish().Score;
                text += "\n" + Text.Format(r.Score > other ? "results.win" : r.Score < other ? "results.lose" : "results.draw", r.Score, other);
            }
            if (duo != null) text += "\n" + DuoResult();
            if (record && current.Partner == null) text += "\n" + Text["results.record"];
            string extra = current.Completed?.Invoke(r);
            if (!string.IsNullOrEmpty(extra)) text += "\n" + extra;
            // Монеты дают режимы с зачётом; проверка своей карты в редакторе и дуэт их не приносят.
            int coins = duo == null && (current.Ranked || current.Completed != null || current.Calls != null) ? Wardrobe.Reward(r, Profile.Wardrobe.Premium) : 0;
            Profile.Wardrobe.Add(coins);
            if (coins > 0) text += "\n" + Text.Format("shop.reward", coins, Profile.Wardrobe.Coins);
            awards.AddRange(Profile.UpdateAchievements());
            if (awards.Count > 0) text += "\n" + Text.Format(awards.Count == 1 ? "achievement.new" : "achievement.many", string.Join(", ", awards.Select(id => Text["achievement." + id])));
            Save();
            SaveReplay(r, track);
            foreach (Advice a in Coach.Analyze(session.Engine).Take(current.Partner != null ? 0 : awards.Count > 0 ? 2 : 3)) text += "\n• " + Describe(a);
            goBack = current.Exit;
            List<MenuItem> items = current.Next?.Invoke() ?? new List<MenuItem>();
            if (!current.Net) items.Add(Item("pause.restart", () => Play(current)));
            if (duo == null && !current.Net && current.Calls == null) items.Add(Item("replay.watch", () => Watch(track, own, venue, back)));
            items.Add(Item("menu.back", current.Exit));
            Screen.ShowMenu(current.Track.Map.Title, text, items, 0, figures);
            Screen.ShowHistogram(ErrorHistogram.From(session.Engine), Text.Format("results.histogram", ScoreRules.DefaultGoodMs));
        }

        private static string Points(int value) => value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');

        private string Describe(Advice a)
        {
            bool share = a.Kind == AdviceKind.WeakInstrument || a.Kind == AdviceKind.HardSection || a.Kind == AdviceKind.SlowDown || a.Kind == AdviceKind.SpeedUp;
            string instrument = a.Instrument.Length > 0 ? Text["instrument." + a.Instrument] : "";
            return Text.Format("advice." + a.Kind, instrument, share ? a.Value * 100 : Math.Abs(a.Value), a.From, a.To);
        }

        // Последняя игра сохраняется, чтобы её можно было пересчитать командой symphony-cli replay, а лучшая — чтобы посмотреть и вызвать на дуэль.
        private void SaveReplay(SessionReport r, Track track)
        {
            Replay replay = session.Recording;
            replay.Score = r.Score;
            replay.Accuracy = r.Accuracy;
            replay.MapKey = Replay.KeyOf(track.Map);
            replay.Date = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
            try
            {
                if (current.Ranked && r.Score > 0) Replays.Offer(replay);
                File.WriteAllText(Path.Combine(DataFolder, "last-replay.json"), replay.Write());
            }
            catch (IOException ex) { Debug.LogWarning("Запись игры не сохранена: " + ex.Message); }
        }
    }
}
