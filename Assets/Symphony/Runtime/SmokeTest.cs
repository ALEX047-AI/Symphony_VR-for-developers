#if UNITY_STANDALONE
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Проверка готовой сборки: SymphonyVR.exe -smoke каталог -part song|modes|create|look. Части независимы: композиция целиком,
    /// игровые режимы и инструменты творчества. Проходит меню и игру
    /// событиями клавиатуры, сохраняет снимки экрана и smoke.txt, код выхода 0 означает успех.
    /// Это робот, а не игрок: его точность не говорит об удобстве игры.
    /// </summary>
    public sealed class SmokeTest : MonoBehaviour
    {
        private const double KeyHold = 0.04;
        private static readonly Key[] DrumKeys = { Key.A, Key.S, Key.D, Key.F, Key.G };
        private readonly Dictionary<Key, double> held = new Dictionary<Key, double>();
        private readonly List<string> errors = new List<string>();
        private readonly List<float> frames = new List<float>();
        private SymphonyApp app;
        private Keyboard keyboard;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            if (SymphonyApp.SmokeFolder != null) new GameObject("Smoke test").AddComponent<SmokeTest>();
        }

        private void Awake()
        {
            Directory.CreateDirectory(SymphonyApp.SmokeFolder);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>("Smoke keyboard");
            Application.logMessageReceived += OnLog;
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Log && type != LogType.Warning) errors.Add(message);
        }

        private IEnumerator Start()
        {
            app = FindFirstObjectByType<SymphonyApp>();
            yield return new WaitForSecondsRealtime(1);
            string[] args = Environment.GetCommandLineArgs();
            app.Stage.KeepSharp = args.Contains("-photo");
            int at = Array.IndexOf(args, "-part");
            part = at >= 0 && at + 1 < args.Length ? args[at + 1] : "song";
            if (part == "modes") { yield return Modes(); Finish(); yield break; }
            if (part == "create") { yield return Create(); Finish(); yield break; }
            if (part == "look") { yield return Look(); Finish(); yield break; }
            yield return Shot("01-menu");
            yield return Choose("menu.play");
            yield return Shot("02-songs");
            yield return Tap(Key.Enter);
            yield return Shot("03-song");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return Play(true);
            yield return WaitFor(() => app.LastReport != null, 10);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("06-results");
            Finish();
        }

        private string part;

        /// <summary>Дуэт и подстраивающийся соперник до паузы, лаборатория с записью и повтором, все экраны меню.</summary>
        private IEnumerator Modes()
        {
            foreach (string opponent in new[] { "duo", "level.adaptive" })
            {
                app.ShowMain();
                yield return Choose("menu.rival");
                if (opponent == "duo") yield return Shot("16-rivals");
                yield return Choose(opponent);
                yield return Tap(Key.Enter);
                yield return Tap(Key.Enter);
                yield return WaitFor(() => app.IsPlaying, 20);
                yield return new WaitForSecondsRealtime(6);
                Check(app.IsPlaying, "Игра с соперником остановилась: " + opponent);
                yield return Shot("17-" + opponent.Replace("level.", ""));
                yield return Tap(Key.Escape);
                yield return Choose("pause.exit");
            }

            app.ShowMain();
            yield return Choose("menu.composer");
            yield return Shot("25-composer");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return new WaitForSecondsRealtime(9);
            Check(app.IsPlaying && app.Audio.MusicPlaying && app.CurrentMap.TrackId.StartsWith("composer-"), "Сочинённая композиция не играет.");
            yield return Shot("26-composed");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            yield return Choose("composer.keep");
            yield return WaitFor(() => app.Library.Load().Any(t => t.Map.Tags.Contains("user")), 20);
            Check(app.Library.Load().Count == 1 && app.Library.Problems.Count == 0, "Композиция не сохранилась в библиотеке.");

            app.ShowMain();
            yield return Choose("menu.training");
            yield return Choose("echo");
            yield return Shot("27-echo");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            Beatmap echo = app.CurrentMap;
            yield return new WaitForSecondsRealtime((float)(2.5 + 60 / echo.Bpm * 5.5));
            yield return Shot("28-echo-listen");
            yield return WaitFor(() => app.Audio.Clock.Position > echo.Notes[0].Time, 10);
            yield return Shot("29-echo-repeat");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");

            app.ShowMain();
            yield return Choose("menu.challenges");
            yield return Choose("daily");
            yield return Shot("30-daily");

            app.ShowMain();
            yield return Choose("menu.settings");
            yield return Choose("menu.tools");
            yield return Shot("15-tools");
            yield return Choose("menu.lab");
            Check(app.Lab.IsOpen, "Лаборатория не открылась.");
            StrikePad pad = app.Stage.Pads.First(p => p.Instrument == InstrumentIds.Snare);
            app.Lab.ToggleRecording();
            for (double from = Time.realtimeSinceStartupAsDouble, t = 0; t < 2.4; t = Time.realtimeSinceStartupAsDouble - from) // три взмаха по малому барабану
            {
                app.Lab.Place(1, StickTrajectory.Swing(pad, t % 0.8, 0.4, 0.25, 2).ToUnity());
                yield return null;
            }
            app.Lab.ToggleRecording();
            Check(app.Lab.Take.Hits.Count >= 2, "Лаборатория не распознала удары: " + app.Lab.Take.Hits.Count);
            app.Lab.Replay();
            yield return WaitFor(() => app.Hands.ScenarioRunning, 2);
            yield return WaitFor(() => !app.Hands.ScenarioRunning, 5);
            yield return null;
            Check(app.Hands.ScenarioHits.SequenceEqual(app.Lab.Take.Hits), "Повтор движений дал другие удары.");
            yield return Shot("18-lab");
            app.Lab.Exit();

            foreach (string key in new[] { "menu.challenges", "menu.concert", "menu.progress", "menu.settings", "menu.about" })
            {
                app.ShowMain();
                yield return Choose(key);
                yield return Shot("15-" + key.Substring(5));
            }
            foreach (string key in new[] { "settings.sound", "settings.picture", "settings.kit" })
            {
                app.ShowMain();
                yield return Choose("menu.settings");
                yield return Choose(key);
                yield return Shot("19-" + key.Substring(9));
            }
            foreach (string view in PlayerProfile.CameraViews)
            {
                app.Profile.CameraView = view;
                app.ResetView();
                app.ShowMain();
                yield return Choose("menu.free");
                yield return new WaitForSecondsRealtime(1);
                yield return Shot("20-camera-" + view);
            }
            app.ShowMain();
            yield return Choose("menu.concert");
            yield return Choose("concert.edit");
            yield return Shot("21-concert-plan");
            yield return Tap(Key.Enter);
            yield return Shot("22-concert-item");
        }

        /// <summary>Урок, свободная игра с записью, площадки, редактор от файла до сохранённой карты, мастерская ритмов.</summary>
        private IEnumerator Create()
        {
            yield return Choose("menu.training");
            yield return Shot("07-lessons");
            yield return Tap(Key.Enter);
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 10);
            yield return Play(false);
            yield return WaitFor(() => app.LastReport != null, 10);
            Check(app.Profile.Lessons.Contains("snare"), "Урок не зачтён.");
            yield return Shot("08-lesson-result");
            app.ShowMain();
            yield return Choose("menu.training");
            yield return Choose("plan");
            yield return Shot("23-plan");

            foreach (string venue in new[] { "hall", "studio" })
            {
                app.Profile.Venue = venue;
                app.Stage.Build(app.Profile);
                app.ShowMain();
                yield return Choose("menu.free");
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot("09-free-" + venue);
            }
            yield return Tap(Key.Escape);
            yield return Choose("free.record");
            yield return new WaitForSecondsRealtime(5.2f);
            foreach (Key key in DrumKeys) yield return Tap(key);
            yield return Tap(Key.Escape);
            yield return Shot("10-free-menu");
            yield return Choose("free.save");
            yield return Shot("11-free-saved");
            app.Profile.Venue = "arena";
            app.Stage.Build(app.Profile);

            app.ShowMain();
            Directory.CreateDirectory(app.Library.ImportFolder);
            DemoSong song = DemoSong.CreateAll()[1];
            var recorder = new FreeRecorder();
            foreach (BeatmapNote n in song.Map.Notes.Where(n => n.Time < 24)) recorder.Add(n.Time, n.Instrument, n.Velocity);
            using (FileStream wav = File.Create(Path.Combine(app.Library.ImportFolder, "Smoke groove.wav"))) SoundSynth.WriteWav(wav, recorder.Render(song.Map.Bpm, false));
            yield return Choose("menu.create");
            yield return Choose("menu.studio");
            yield return Shot("12-studio-list");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.Studio.Open, 20);
            app.Studio.AutoNotes();
            yield return null;
            Check(app.Studio.Model.Map.Notes.Count > 20, "Черновая разметка нашла мало нот: " + app.Studio.Model.Map.Notes.Count);
            Check(Math.Abs(app.Studio.Model.Map.Bpm - song.Map.Bpm) < 1, "Темп определён неверно: " + app.Studio.Model.Map.Bpm);
            yield return Tap(Key.Space);
            yield return new WaitForSecondsRealtime(3);
            Check(app.Studio.IsPlaying && app.Studio.Cursor > 2, "Редактор не воспроизводит музыку.");
            yield return Tap(Key.Space);
            yield return Shot("13-studio");
            app.Studio.Save();
            string id = app.Studio.Model.Map.TrackId;
            yield return Tap(Key.F5);
            yield return WaitFor(() => app.IsPlaying, 10);
            yield return new WaitForSecondsRealtime(4);
            yield return Shot("14-studio-test");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            yield return WaitFor(() => app.Studio.Open, 5);
            yield return Tap(Key.Escape);
            Check(app.Library.Load().Any(t => t.Map.TrackId == id && t.Map.Notes.Count > 20), "Сохранённой карты нет в библиотеке.");

            app.ShowMain();
            yield return Choose("menu.create");
            yield return Choose("menu.pattern");
            yield return Choose("pattern.new");
            Check(app.Pattern.Open, "Мастерская не открылась.");
            yield return Tap(Key.Space);
            yield return new WaitForSecondsRealtime(3);
            Check(app.Pattern.IsPlaying && app.Audio.DrumEvents > 5, "Рисунок не звучит.");
            yield return Shot("24-pattern");
            yield return Tap(Key.Space);
            app.Pattern.Export();
            app.Pattern.Save();
            app.Pattern.Save(); // повторное сохранение обновляет ту же карту
            string pattern = app.Pattern.SavedId;
            Check(app.Library.Load().Count(t => t.Map.AudioSource.StartsWith(pattern) && t.Map.Notes.Count > 20) == 1, "Рисунок не стал картой.");
            Check(Directory.GetFiles(Path.Combine(SymphonyApp.DataFolder, "Patterns"), "*.wav").Length == 1, "WAV не сохранён.");
            app.Pattern.Exit();
        }

        private void Check(bool ok, string problem) { if (!ok) errors.Add(problem); }

        /// <summary>Находит строку меню по тексту, доходит до неё стрелкой и нажимает Enter — как это делает человек.</summary>
        private IEnumerator Choose(string key)
        {
            string label = app.Text[key].Split('{')[0];
            int target = app.Screen.Items.ToList().FindIndex(i => i.Label().StartsWith(label));
            if (target < 0) { errors.Add("Нет строки меню " + key + " на экране " + app.Screen.Title); yield break; }
            for (int guard = 0; app.Screen.Selected != target && guard < 60; guard++) yield return Tap(app.Screen.Selected < target ? Key.DownArrow : Key.UpArrow, 0.02f);
            yield return Tap(Key.Enter);
        }

        /// <summary>Снимки площадок для документов и сайта: меню, игра и пауза без меню на каждой.</summary>
        private IEnumerator Look()
        {
            IReadOnlyList<DemoSong> songs = DemoSong.CreateAll();
            for (int i = 0; i < StageModel.Venues.Length; i++)
            {
                string venue = StageModel.Venues[i];
                app.Profile.Venue = venue;
                app.ShowMain();
                yield return new WaitForSecondsRealtime(1.2f);
                yield return Shot("look-" + venue + "-menu");
                yield return Choose("menu.play");
                for (int k = 0; k < i * 2; k++) yield return Tap(Key.DownArrow, 0.02f);
                yield return Tap(Key.Enter);
                yield return Tap(Key.Enter);
                yield return WaitFor(() => app.IsPlaying, 20);
                int from = frames.Count;
                yield return Play(false, 16, "look-" + venue);
                List<double> own = frames.Skip(from).OrderBy(f => f).Select(f => (double)f).ToList();
                if (own.Count > 0) venueFrames += string.Format(CultureInfo.InvariantCulture, "{0}: median {1:F2} ms, p95 {2:F2} ms, scale {3:F1}; ", venue, own[own.Count / 2] * 1000, own[own.Count * 95 / 100] * 1000, app.Stage.PictureScale);
                yield return Tap(Key.Escape);
                yield return Choose("pause.exit");
            }
        }

        private IEnumerator Play(bool full, double until = double.MaxValue, string series = null)
        {
            double nextShot = 6;
            if (!app.IsPlaying) yield break;
            IReadOnlyList<BeatmapNote> notes = app.CurrentMap.Notes;
            int next = 0;
            bool shot = false, paused = false;
            double worstSync = 0;
            while (app.IsPlaying && app.Audio.Clock.Position < until)
            {
                double now = app.Audio.Clock.Position;
                if (series != null && now > nextShot) { yield return Shot(series + "-" + nextShot); nextShot += 3.4; }
                bool changed = false;
                foreach (Key key in held.Where(k => k.Value <= now).Select(k => k.Key).ToList()) { held.Remove(key); changed = true; }
                for (; next < notes.Count && notes[next].Time <= now; next++)
                {
                    held[DrumKeys[InstrumentIds.Basic.ToList().IndexOf(notes[next].Instrument)]] = now + KeyHold;
                    changed = true;
                }
                if (changed) Send();
                if (full || series != null) frames.Add(Time.unscaledDeltaTime);
                if (now > 1 && now < app.CurrentMap.Duration - 1 && app.Audio.MusicPlaying)
                    worstSync = Math.Max(worstSync, Math.Abs(app.Audio.MusicSamplePosition - now));
                if (full && !shot && now > app.CurrentMap.Duration * 0.4) { shot = true; yield return Shot("04-game"); }
                if (full && !paused && held.Count == 0 && now > app.CurrentMap.Duration * 0.6)
                {
                    paused = true;
                    yield return Tap(Key.Escape);
                    if (!app.IsPaused) errors.Add("Пауза не сработала.");
                    yield return Shot("05-pause");
                    yield return Tap(Key.Enter);
                }
                yield return null;
            }
            held.Clear();
            Send();
            sync = Math.Max(sync, worstSync);
        }

        private double sync;
        private string venueFrames = "";

        private void Send()
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(held.Keys.ToArray()));
        }

        private IEnumerator Tap(Key key, float hold = 0.1f)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return new WaitForSecondsRealtime(hold);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return new WaitForSecondsRealtime(hold * 3);
        }

        private IEnumerator WaitFor(Func<bool> done, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
            if (!done()) errors.Add("Истекло ожидание шага.");
        }

        private static IEnumerator Shot(string label)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(SymphonyApp.SmokeFolder, label + ".png"));
            yield return null;
            yield return null;
        }

        private void Finish()
        {
            SessionReport r = app.LastReport;
            int count = app.CurrentMap == null ? 0 : app.CurrentMap.Notes.Count;
            // Порог намеренно ниже ста процентов: рывок кадра на загруженной машине не является дефектом игры.
            bool ok = errors.Count == 0 && (part != "song" || (r != null && r.Miss <= count * 0.02 && sync < 0.08));
            frames.Sort();
            double At(double p) => frames.Count == 0 ? 0 : frames[(int)((frames.Count - 1) * p)] * 1000;
            var lines = new List<string>
            {
                "ok: " + ok, "part: " + part, "version: " + Application.version, "unity: " + Application.unityVersion,
                "gpu: " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsDeviceType, "screen: " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height,
                "notes: " + count,
                r == null ? "result: none" : string.Format(CultureInfo.InvariantCulture, "result: perfect {0}, good {1}, miss {2}, extra {3}, score {4}, mean error {5:F1} ms", r.Perfect, r.Good, r.Miss, r.ExtraHits, r.Score, r.MeanErrorMs),
                string.Format(CultureInfo.InvariantCulture, "sync: worst {0:F1} ms, resyncs {1}", sync * 1000, app.Audio.Resyncs),
                string.Format(CultureInfo.InvariantCulture, "frames: {0}, median {1:F2} ms, p95 {2:F2} ms, p99 {3:F2} ms, max {4:F2} ms", frames.Count, At(0.5), At(0.95), At(0.99), At(1)),
                "venues: " + venueFrames,
                "errors: " + errors.Count
            };
            lines.AddRange(errors);
            File.WriteAllLines(Path.Combine(SymphonyApp.SmokeFolder, "smoke.txt"), lines);
            Application.Quit(ok ? 0 : 1);
        }

        private void OnDestroy() => Application.logMessageReceived -= OnLog;
    }
}
#endif
