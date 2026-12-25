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
    /// Проверка готовой сборки: SymphonyVR.exe -smoke каталог. Проходит меню, паузу и композицию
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
            yield return Shot("01-menu");
            yield return Tour();
            app.ShowMain();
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

        /// <summary>Обход режимов: урок, свободная игра с записью, редактор от файла до сохранённой карты, площадки.</summary>
        private IEnumerator Tour()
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
            foreach (string key in new[] { "menu.challenges", "menu.concert", "menu.progress", "menu.settings", "menu.sandbox", "menu.about" })
            {
                app.ShowMain();
                yield return Choose(key);
                yield return Shot("15-" + key.Substring(5));
            }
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

        private IEnumerator Play(bool full)
        {
            if (!app.IsPlaying) yield break;
            IReadOnlyList<BeatmapNote> notes = app.CurrentMap.Notes;
            int next = 0;
            bool shot = false, paused = false;
            double worstSync = 0;
            while (app.IsPlaying)
            {
                double now = app.Audio.Clock.Position;
                bool changed = false;
                foreach (Key key in held.Where(k => k.Value <= now).Select(k => k.Key).ToList()) { held.Remove(key); changed = true; }
                for (; next < notes.Count && notes[next].Time <= now; next++)
                {
                    held[DrumKeys[InstrumentIds.Basic.ToList().IndexOf(notes[next].Instrument)]] = now + KeyHold;
                    changed = true;
                }
                if (changed) Send();
                if (full) frames.Add(Time.unscaledDeltaTime);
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
            bool ok = errors.Count == 0 && r != null && r.Miss <= count * 0.02 && sync < 0.08;
            frames.Sort();
            double At(double p) => frames.Count == 0 ? 0 : frames[(int)((frames.Count - 1) * p)] * 1000;
            var lines = new List<string>
            {
                "ok: " + ok, "version: " + Application.version, "unity: " + Application.unityVersion,
                "gpu: " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsDeviceType, "screen: " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height,
                "notes: " + count,
                r == null ? "result: none" : string.Format(CultureInfo.InvariantCulture, "result: perfect {0}, good {1}, miss {2}, extra {3}, score {4}, mean error {5:F1} ms", r.Perfect, r.Good, r.Miss, r.ExtraHits, r.Score, r.MeanErrorMs),
                string.Format(CultureInfo.InvariantCulture, "sync: worst {0:F1} ms, resyncs {1}", sync * 1000, app.Audio.Resyncs),
                string.Format(CultureInfo.InvariantCulture, "frames: {0}, median {1:F2} ms, p95 {2:F2} ms, p99 {3:F2} ms, max {4:F2} ms", frames.Count, At(0.5), At(0.95), At(0.99), At(1)),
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
