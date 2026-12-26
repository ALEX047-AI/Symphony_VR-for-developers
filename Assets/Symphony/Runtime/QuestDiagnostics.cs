using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.XR;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Пошаговая проверка на Quest 3 для тестировщика. Результат шага основан на измеренном сигнале;
    /// звук и вибрацию подтверждает человек. По истечении времени шаг считается непройденным.
    /// </summary>
    public sealed class QuestDiagnostics
    {
        private readonly SymphonyApp app;
        private readonly Track song;
        private readonly DiagnosticReport report = new DiagnosticReport();
        private readonly double startedAt = Time.realtimeSinceStartupAsDouble;

        public QuestDiagnostics(SymphonyApp app, Track song) { this.app = app; this.song = song; }

        private double Elapsed => Time.realtimeSinceStartupAsDouble - startedAt;

        public IEnumerator Run(Action<string> done)
        {
            Application.logMessageReceived += OnLog;
            app.Struck += OnStruck;
            DescribeEnvironment();
            Set("launch", true, Application.version);
            Set("openxr", app.Hands.HeadsetActive, XRSettings.loadedDeviceName);

            yield return Movement("head", () => app.Hands.HeadTracked, () => app.Hands.HeadPosition);
            yield return Movement("left-controller", () => app.Hands.IsTracked(0), () => Position(XRNode.LeftHand));
            yield return Movement("right-controller", () => app.Hands.IsTracked(1), () => Position(XRNode.RightHand));

            int before = report.Strikes.Count;
            yield return WaitFor("sticks", 30, () => report.Strikes.Count > before, () => app.Text["diag.sticks"], () => "ударов: " + (report.Strikes.Count - before));
            yield return WaitFor("instruments", 60, () => Missing(before).Count == 0,
                () => app.Text.Format("diag.instruments", string.Join(", ", Missing(before).Select(id => app.Text["instrument." + id]))),
                () => "не сработали: " + string.Join(", ", Missing(before)));
            int pairStart = report.Strikes.Count;
            yield return WaitFor("simultaneous", 30, () => HasPair(pairStart), () => app.Text["diag.simultaneous"], () => "пара в пределах 40 мс");

            yield return Ask("sound", () => app.Audio.DrumEvents > 0);
            yield return Ask("haptics", () => app.Hands.LastHapticSent);
            yield return Calibration();
            yield return Playback();

            app.Struck -= OnStruck;
            Application.logMessageReceived -= OnLog;
            string path = Path.Combine(Application.persistentDataPath, "diagnostics-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json");
            string location = path;
            try { File.WriteAllText(path, report.Write()); File.WriteAllText(Path.ChangeExtension(path, ".txt"), report.WriteText()); }
            catch (IOException ex) { location = ex.Message; }
            int passed = DiagnosticReport.CheckIds.Count(id => report.StatusOf(id) == CheckStatus.Passed);
            string rest = string.Join(", ", DiagnosticReport.CheckIds.Where(id => report.StatusOf(id) != CheckStatus.Passed).Select(id => app.Text["check." + id]));
            done(app.Text.Format("diag.done", passed, DiagnosticReport.CheckIds.Count, location) + (rest.Length > 0 ? "\n\n" + app.Text.Format("diag.rest", rest) : ""));
        }

        private void DescribeEnvironment()
        {
            AudioConfiguration audio = AudioSettings.GetConfiguration();
            report.Environment["app"] = Application.version;
            report.Environment["build"] = Application.buildGUID;
            TextAsset commit = Resources.Load<TextAsset>("commit");
            report.Environment["commit"] = commit == null ? "неизвестен" : commit.text.Trim();
            report.Environment["unity"] = Application.unityVersion;
            report.Environment["os"] = SystemInfo.operatingSystem;
            report.Environment["device"] = SystemInfo.deviceModel;
            report.Environment["gpu"] = SystemInfo.graphicsDeviceName;
            report.Environment["xr"] = XRSettings.loadedDeviceName;
            report.Environment["refreshRate"] = DisplayRefreshRate().ToString("F1", CultureInfo.InvariantCulture);
            report.Environment["origin"] = Headset.Origin;
            report.Environment["audio"] = audio.sampleRate + " Гц, буфер " + audio.dspBufferSize;
            report.Environment["utc"] = DateTime.UtcNow.ToString("s", CultureInfo.InvariantCulture);
        }

        private void Set(string id, bool ok, string details) => report.Set(id, ok ? CheckStatus.Passed : CheckStatus.Failed, details, Math.Round(Elapsed, 2));

        private void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Log && type != LogType.Warning && report.Errors.Count < 100) report.Errors.Add(type + ": " + message);
        }

        private void OnStruck(string instrument, double time, double velocity, string source) =>
            report.Strikes.Add(new GameAction(time - startedAt, instrument, source, velocity));

        private static Vector3 Position(XRNode node) =>
            InputDevices.GetDeviceAtXRNode(node).TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 p) ? p : Vector3.zero;

        private void Prompt(string text) => app.Screen.ShowMenu(app.Text["menu.diagnostics"], text, new List<MenuItem>());

        private IEnumerator WaitFor(string id, double limit, Func<bool> condition, Func<string> prompt, Func<string> details)
        {
            double end = Elapsed + limit;
            while (!condition() && Elapsed < end) { Prompt(prompt()); yield return null; }
            Set(id, condition(), details());
        }

        private IEnumerator Movement(string id, Func<bool> tracked, Func<Vector3> position)
        {
            Vector3? min = null, max = null;
            float Range() => min.HasValue ? (max.Value - min.Value).magnitude : 0;
            bool Moved()
            {
                if (!tracked()) return Range() > 0.05f;
                Vector3 p = position();
                min = min.HasValue ? Vector3.Min(min.Value, p) : p;
                max = max.HasValue ? Vector3.Max(max.Value, p) : p;
                return Range() > 0.05f;
            }
            yield return WaitFor(id, 20, Moved, () => app.Text["diag." + id], () => "размах " + (Range() * 100).ToString("F1", CultureInfo.InvariantCulture) + " см");
        }

        private List<string> Missing(int from) => InstrumentIds.All.Except(report.Strikes.Skip(from).Select(s => s.Instrument)).ToList();

        private bool HasPair(int from)
        {
            for (int i = from + 1; i < report.Strikes.Count; i++)
                if (report.Strikes[i].Instrument != report.Strikes[i - 1].Instrument && Math.Abs(report.Strikes[i].Time - report.Strikes[i - 1].Time) <= 0.04) return true;
            return false;
        }

        private IEnumerator Ask(string id, Func<bool> signal)
        {
            bool? answer = null;
            double end = Elapsed + 60;
            while (!answer.HasValue && Elapsed < end)
            {
                Prompt(app.Text["diag." + id]);
                yield return null;
                if (app.Hands.Confirm) answer = true; else if (app.Hands.Back) answer = false;
            }
            Set(id, answer == true && signal(), "ответ: " + (answer.HasValue ? (answer.Value ? "да" : "нет") : "нет ответа") + ", сигнал: " + (signal() ? "отправлен" : "не отправлен"));
        }

        private IEnumerator Calibration()
        {
            const double Beat = 0.5;
            const int Beats = 24;
            var calibrator = new LatencyCalibrator(Beat);
            void Tap(string instrument, double time, double velocity, string source) => calibrator.AddTap(app.Audio.SongTimeAt(time));
            app.Audio.Prepare("calibration", () => LatencyCalibrator.ClickTrack(Beat, Beats));
            app.Audio.StartSong(1);
            app.Struck += Tap;
            while (app.Audio.Clock.Position < Beat * Beats) { Prompt(app.Text.Format("calibration", calibrator.Taps)); yield return null; }
            app.Struck -= Tap;
            app.Audio.StopSong();
            bool ok = calibrator.TryGetLatency(out double latency, out double spread);
            Set("calibration", ok, string.Format(CultureInfo.InvariantCulture, "ударов {0}, задержка {1:F1} мс, разброс {2:F1} мс", calibrator.Taps, latency, spread));
        }

        private IEnumerator Playback()
        {
            Prompt(app.Text["loading"]);
            yield return null;
            app.Audio.Prepare(song.AudioId, song.Render);
            var session = new GameSession(song.Map);
            app.Audio.StartSong(1);
            Prompt(app.Text["diag.sync"]);
            var frames = new FrameStats();
            double worst = 0;
            int samples = 0;
            while (app.Audio.Clock.Position < 15)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime);
                double position = app.Audio.Clock.Position;
                session.Update(position);
                app.Stage.ShowNotes(session.Engine, position);
                if (position < 1 || !app.Audio.MusicPlaying) continue;
                worst = Math.Max(worst, Math.Abs(app.Audio.MusicSamplePosition - position));
                samples++;
            }
            Set("sync", samples > 0 && worst < 0.05, string.Format(CultureInfo.InvariantCulture, "наибольшее расхождение {0:F1} мс, измерений {1}", worst * 1000, samples));

            Prompt(app.Text["diag.pause"]);
            app.Audio.PauseSong();
            double paused = app.Audio.Clock.Position;
            yield return new WaitForSecondsRealtime(1);
            double held = Math.Abs(app.Audio.Clock.Position - paused);
            app.Audio.ResumeSong();
            yield return new WaitForSecondsRealtime(1);
            double drift = Math.Abs(app.Audio.MusicSamplePosition - app.Audio.Clock.Position);
            Set("pause", held < 0.001 && app.Audio.MusicPlaying && drift < 0.05, string.Format(CultureInfo.InvariantCulture, "сдвиг на паузе {0:F2} мс, после продолжения {1:F1} мс", held * 1000, drift * 1000));

            float target = DisplayRefreshRate();
            Set("performance", target > 0 && frames.AverageFps >= target * 0.95, string.Format(CultureInfo.InvariantCulture,
                "среднее {0:F1} к/с при экране {1:F0} Гц, 95% кадров до {2:F1} мс, 99% до {3:F1} мс, кадров {4}",
                frames.AverageFps, target, frames.PercentileMs(0.95), frames.PercentileMs(0.99), frames.Count));

            app.Audio.StopSong();
            SessionReport result = session.Finish();
            app.Stage.ShowNotes(null, 0);
            Set("finish", result.Perfect + result.Good + result.Miss == song.Map.Notes.Count && report.Errors.Count == 0,
                "обработано нот: " + (result.Perfect + result.Good + result.Miss) + " из " + song.Map.Notes.Count + ", ошибок: " + report.Errors.Count);
        }

        /// <summary>Частота экрана шлема; ноль, если XR не запущен или среда её не сообщает.</summary>
        private static float DisplayRefreshRate()
        {
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            foreach (XRDisplaySubsystem display in displays)
                if (display.running && display.TryGetDisplayRefreshRate(out float rate)) return rate;
            return 0;
        }
    }
}
