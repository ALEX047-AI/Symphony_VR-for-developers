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
            yield return Shot("1-menu");
            yield return Tap(Key.Enter);
            yield return Shot("2-songs");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return Play();
            yield return WaitFor(() => app.LastReport != null, 10);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("5-results");
            Finish();
        }

        private IEnumerator Play()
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
                frames.Add(Time.unscaledDeltaTime);
                if (now > 1 && now < app.CurrentMap.Duration - 1 && app.Audio.MusicPlaying)
                    worstSync = Math.Max(worstSync, Math.Abs(app.Audio.MusicSamplePosition - now));
                if (!shot && now > app.CurrentMap.Duration * 0.4) { shot = true; yield return Shot("3-game"); }
                if (!paused && held.Count == 0 && now > app.CurrentMap.Duration * 0.6)
                {
                    paused = true;
                    yield return Tap(Key.Escape);
                    if (!app.IsPaused) errors.Add("Пауза не сработала.");
                    yield return Shot("4-pause");
                    yield return Tap(Key.Enter);
                }
                yield return null;
            }
            sync = worstSync;
        }

        private double sync;

        private void Send()
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(held.Keys.ToArray()));
        }

        private IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return new WaitForSecondsRealtime(0.1f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return new WaitForSecondsRealtime(0.3f);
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
