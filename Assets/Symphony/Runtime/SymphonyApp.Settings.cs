using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Настройки, калибровка, симулятор XR и диагностика.</summary>
    public sealed partial class SymphonyApp
    {
        private string YesNo(bool v) => Text[v ? "on" : "off"];

        private void Page(string title, Action back, params MenuItem[] items)
        {
            mode = Mode.Menu;
            goBack = back;
            Screen.ShowMenu(Text[title], Text.Has(title + ".hint") ? Text[title + ".hint"] : "", items.Concat(new[] { Item("menu.back", back) }).ToList());
        }

        private void ShowSettings()
        {
            Page("menu.settings", ShowMain,
                Item("settings.sound", ShowSoundSettings), Item("settings.picture", ShowPictureSettings), Item("settings.kit", ShowKitSettings), Item("settings.keys", () => ShowKeys("")), Item("menu.tools", ShowTools),
                Switch(() => Text["settings.language"], () => { Profile.Language = Profile.Language == "en" ? "ru" : "en"; LoadLanguage(); }, ShowSettings),
                Item("settings.reset", () => Ask("settings.reset", Text["settings.reset.ask"], () => { store.Delete(); Profile = new PlayerProfile(); LoadLanguage(); Commit(ShowSettings); }, ShowSettings)));
        }

        private void Commit(Action page) { ApplySettings(); Save(); page(); }
        private MenuItem Switch(Func<string> label, Action change, Action page) => new MenuItem(label, null, side => { change(); Commit(page); });
        private MenuItem Range(string key, double shown, Func<double> get, Action<double> set, double min, double max, double step, Action page) =>
            new MenuItem(() => Text.Format(key, get() * shown), null, side => { set(Math.Round(Math.Max(min, Math.Min(max, get() + side * step)), 3)); Commit(page); });

        private void ShowSoundSettings()
        {
            Action p = ShowSoundSettings;
            Page("settings.sound", ShowSettings,
                Range("settings.master", 100, () => Profile.MasterVolume, v => Profile.MasterVolume = v, 0, 1, 0.1, p),
                Range("settings.music", 100, () => Profile.MusicVolume, v => Profile.MusicVolume = v, 0, 1, 0.1, p),
                Range("settings.drums", 100, () => Profile.DrumVolume, v => Profile.DrumVolume = v, 0, 1, 0.1, p),
                Range("settings.click", 100, () => Profile.ClickVolume, v => Profile.ClickVolume = v, 0, 1, 0.1, p),
                Item("settings.calibrate", StartCalibration),
                Range("settings.latency", 1, () => Profile.LatencyMs, v => Profile.LatencyMs = v, -300, 300, 5, p),
                Range("settings.visual", 1, () => Profile.VisualOffsetMs, v => Profile.VisualOffsetMs = v, -200, 200, 5, p));
        }

        private void ShowPictureSettings()
        {
            Action p = ShowPictureSettings;
            var items = new List<MenuItem>
            {
                Choice(() => Text.Format("settings.venue", Text["venue." + Profile.Venue]), side => { Profile.Venue = Turn(StageModel.Venues, Profile.Venue, side); Commit(p); }),
                Range("settings.speed", 1, () => Profile.NoteSpeed, v => Profile.NoteSpeed = v, 0.5, 2, 0.25, p),
                Switch(() => Text.Format("settings.quality", Text[Profile.LowQuality ? "quality.low" : "quality.high"]), () => Profile.LowQuality = !Profile.LowQuality, p),
                Switch(() => Text.Format("settings.detail", YesNo(Profile.LowDetail)), () => Profile.LowDetail = !Profile.LowDetail, p),
                Switch(() => Text.Format("settings.effects", YesNo(Profile.ReducedEffects)), () => Profile.ReducedEffects = !Profile.ReducedEffects, p)
            };
            if (!Hands.HeadsetActive && !Application.isMobilePlatform)
            {
                items.Insert(1, Choice(() => Text.Format("settings.camera", Text["camera." + Profile.CameraView]), side => { Profile.CameraView = Turn(PlayerProfile.CameraViews, Profile.CameraView, side); Commit(p); }));
                items.Add(Choice(() => Text.Format("settings.fullscreen", YesNo(UnityEngine.Screen.fullScreen)), side => ToggleFullScreen()));
                items.Add(Switch(() => Text.Format("settings.keyhints", YesNo(Profile.KeyHints)), () => Profile.KeyHints = !Profile.KeyHints, p));
                items.Add(Choice(() => Text.Format("settings.resolution", UnityEngine.Screen.width, UnityEngine.Screen.height), side =>
                {
                    List<(int W, int H)> sizes = UnityEngine.Screen.resolutions.Select(r => (r.width, r.height)).Append((1280, 720)).Where(r => r.Item1 >= 960).Distinct().OrderBy(r => r.Item1 * r.Item2).ToList();
                    int at = Math.Max(0, sizes.FindIndex(r => r.W == UnityEngine.Screen.width && r.H == UnityEngine.Screen.height));
                    (int w, int h) = sizes[(at + side + sizes.Count) % sizes.Count];
                    SetScreen(w, h, UnityEngine.Screen.fullScreen);
                }));
            }
            Page("settings.picture", ShowSettings, items.ToArray());
        }

        /// <summary>F11: весь экран в родном размере или окно, которое на нём помещается.</summary>
        private void ToggleFullScreen()
        {
            DisplayInfo display = UnityEngine.Screen.mainWindowDisplayInfo;
            if (!UnityEngine.Screen.fullScreen) SetScreen(display.width, display.height, true);
            else if (display.width > 1700 && display.height > 1000) SetScreen(1600, 900, false);
            else SetScreen(1280, 720, false);
        }

        // Новый размер окна Unity применяет в конце кадра, поэтому строки меню обновляются чуть позже.
        private void SetScreen(int width, int height, bool full)
        {
            UnityEngine.Screen.SetResolution(width, height, full);
            StartCoroutine(Refresh());
            IEnumerator Refresh()
            {
                yield return new WaitForSecondsRealtime(0.3f);
                if (Screen.Title == Text["settings.picture"]) ShowPictureSettings();
            }
        }

        private void ShowKitSettings()
        {
            Action p = ShowKitSettings;
            Page("settings.kit", ShowSettings,
                Range("settings.height", 100, () => Profile.HeightOffset, v => Profile.HeightOffset = v, -0.3, 0.3, 0.05, p),
                Range("settings.distance", 100, () => Profile.KitDistance, v => Profile.KitDistance = v, -0.15, 0.25, 0.05, p),
                Switch(() => Text.Format("settings.left", YesNo(Profile.LeftHanded)), () => Profile.LeftHanded = !Profile.LeftHanded, p),
                Switch(() => Text.Format("settings.seated", YesNo(Profile.Seated)), () => Profile.Seated = !Profile.Seated, p));
        }

        // ---------- Инструменты разработчика ----------

        private void ShowTools()
        {
            mode = Mode.Menu;
            goBack = ShowSettings;
            var items = new List<MenuItem>();
            if (!Hands.HeadsetActive && !Application.isMobilePlatform) items.Add(Item("menu.lab", StartLab));
            items.Add(Item("menu.sandbox", () => ShowSandbox("")));
            items.Add(Item("menu.diagnostics", StartDiagnostics));
            items.Add(Item("menu.back", ShowSettings));
            Screen.ShowMenu(Text["menu.tools"], Text["tools.hint"], items);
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
            goBack = () => { Audio.StopSong(); ShowSoundSettings(); };
            Screen.ShowMenu(Text["menu.settings"], Text.Format("calibration", 0), new List<MenuItem>());
        }

        private void FinishCalibration()
        {
            Audio.StopSong();
            mode = Mode.Menu;
            bool ok = calibrator.TryGetLatency(out double latency, out double spread);
            if (ok) { Profile.LatencyMs = Math.Round(latency); Save(); }
            goBack = ShowSoundSettings;
            Screen.ShowMenu(Text["menu.settings"], ok ? Text.Format("calibration.done", latency, spread) : Text["calibration.failed"],
                new List<MenuItem> { Item("menu.back", ShowSoundSettings) });
        }

        private void ShowSandbox(string result)
        {
            mode = Mode.Sandbox;
            goBack = ShowTools;
            var items = new List<MenuItem>();
            foreach (XrScenario s in XrScenario.All(Stage.Pads))
            {
                XrScenario chosen = s;
                items.Add(new MenuItem(() => chosen.Id, () => StartCoroutine(RunScenario(chosen))));
            }
            items.Add(Item("menu.back", ShowTools));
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
            if (!Hands.HeadsetActive) { ShowInfo("menu.diagnostics", Text["diag.noheadset"], ShowTools); return; }
            mode = Mode.Diagnostics;
            StartCoroutine(new QuestDiagnostics(this, library[0]).Run(summary => ShowInfo("menu.diagnostics", summary, ShowTools)));
        }
    }
}
