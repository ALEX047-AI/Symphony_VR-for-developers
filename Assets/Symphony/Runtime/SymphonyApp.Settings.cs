using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Настройки, калибровка и проверка шлема.</summary>
    public sealed partial class SymphonyApp
    {
        private string YesNo(bool v) => Text[v ? "on" : "off"];

        private void Page(string title, Action back, params MenuItem[] items)
        {
            mode = settingsInPause ? Mode.Paused : Mode.Menu;
            goBack = back;
            Screen.ShowMenu(Text[title], Text.Has(title + ".hint") ? Text[title + ".hint"] : "", items.Concat(new[] { Item("menu.back", back) }).ToList());
        }

        // Настройки открываются и из паузы: музыка остаётся на месте, а «Назад» возвращает к паузе.
        private bool settingsInPause;

        private void ShowSettings()
        {
            Action back = settingsInPause ? ShowPauseMenu : (Action)ShowMain;
            var items = new List<MenuItem>
            {
                Item("settings.sound", ShowSoundSettings), Item("settings.game", ShowGameSettings), Item("settings.kit", ShowKitSettings), Item("settings.picture", ShowPictureSettings), Item("settings.keys", () => ShowKeys("")),
                Switch(() => Text["settings.language"], () => { Profile.Language = Profile.Language == "en" ? "ru" : "en"; LoadLanguage(); }, ShowSettings)
            };
            if (!settingsInPause) items.Add(Item("settings.reset", () => Ask("settings.reset", Text["settings.reset.ask"], () => { store.Delete(); Replays.Clear(); Profile = new PlayerProfile(); LoadLanguage(); Commit(ShowSettings); }, ShowSettings)));
            Page("menu.settings", back, items.ToArray());
        }

        private void Commit(Action page)
        {
            ApplySettings();
            if (settingsInPause && current != null) ShowVenue(current.Venue ?? Profile.Venue, current.Audience);
            Save();
            page();
        }

        private void ShowGameSettings()
        {
            Action p = ShowGameSettings;
            Page("settings.game", ShowSettings,
                Range("settings.speed", 1, () => Profile.NoteSpeed, v => Profile.NoteSpeed = v, 0.5, 2, 0.25, p),
                Range("settings.lanes", 100, () => Profile.LaneLight, v => Profile.LaneLight = v, 0.25, 1.5, 0.25, p),
                Switch(() => Text.Format("settings.judgements", YesNo(Profile.Judgements)), () => Profile.Judgements = !Profile.Judgements, p),
                Switch(() => Text.Format("settings.keyhints", YesNo(Profile.KeyHints)), () => Profile.KeyHints = !Profile.KeyHints, p),
                Switch(() => Text.Format("settings.focus", YesNo(Profile.PauseOnFocusLoss)), () => Profile.PauseOnFocusLoss = !Profile.PauseOnFocusLoss, p));
        }

        private MenuItem Switch(Func<string> label, Action change, Action page) => new MenuItem(label, null, side => { change(); Commit(page); });
        private MenuItem Range(string key, double shown, Func<double> get, Action<double> set, double min, double max, double step, Action page) =>
            new MenuItem(() => Text.Format(key, get() * shown), null, side => { set(Math.Round(Math.Max(min, Math.Min(max, get() + side * step)), 3)); Commit(page); });

        private void ShowSoundSettings()
        {
            Action p = ShowSoundSettings;
            var items = new List<MenuItem>
            {
                Range("settings.master", 100, () => Profile.MasterVolume, v => Profile.MasterVolume = v, 0, 1, 0.1, p),
                Range("settings.music", 100, () => Profile.MusicVolume, v => Profile.MusicVolume = v, 0, 1, 0.1, p),
                Range("settings.drums", 100, () => Profile.DrumVolume, v => Profile.DrumVolume = v, 0, 1, 0.1, p),
                Range("settings.click", 100, () => Profile.ClickVolume, v => Profile.ClickVolume = v, 0, 1, 0.1, p),
                Range("settings.menumusic", 100, () => Profile.MenuVolume, v => Profile.MenuVolume = v, 0, 1, 0.05, p),
                Range("settings.crowd", 100, () => Profile.CrowdVolume, v => Profile.CrowdVolume = v, 0, 1, 0.1, p),
                Range("settings.rival", 100, () => Profile.RivalVolume, v => Profile.RivalVolume = v, 0, 1, 0.05, p),
                Item("settings.calibrate", StartCalibration),
                Range("settings.latency", 1, () => Profile.LatencyMs, v => Profile.LatencyMs = v, -300, 300, 5, p),
                Range("settings.visual", 1, () => Profile.VisualOffsetMs, v => Profile.VisualOffsetMs = v, -200, 200, 5, p)
            };
            if (settingsInPause) items.RemoveAt(6);
            Page("settings.sound", ShowSettings, items.ToArray());
        }

        private void ShowPictureSettings()
        {
            Action p = ShowPictureSettings;
            var items = new List<MenuItem>
            {
                Choice(() => Text.Format("settings.venue", Text["venue." + Profile.Venue]), side => { Profile.Venue = Turn(StageModel.Venues, Profile.Venue, side); Commit(p); }),
                Switch(() => Text.Format("settings.quality", Text[Profile.LowQuality ? "quality.low" : "quality.high"]), () => Profile.LowQuality = !Profile.LowQuality, p),
                Switch(() => Text.Format("settings.detail", YesNo(Profile.LowDetail)), () => Profile.LowDetail = !Profile.LowDetail, p),
                Switch(() => Text.Format("settings.effects", YesNo(Profile.ReducedEffects)), () => Profile.ReducedEffects = !Profile.ReducedEffects, p)
            };
            if (!Hands.HeadsetActive && !Application.isMobilePlatform)
            {
                items.Insert(1, Choice(() => Text.Format("settings.camera", Text["camera." + Profile.CameraView]), side => { Profile.CameraView = Turn(PlayerProfile.CameraViews, Profile.CameraView, side); Commit(p); }));
                items.Add(Choice(() => Text.Format("settings.fullscreen", YesNo(UnityEngine.Screen.fullScreen)), side => ToggleFullScreen()));
                items.Insert(2, Range("settings.camera.distance", 100, () => Profile.CameraDistance, v => Profile.CameraDistance = v, -0.4, 0.8, 0.1, p));
                items.Insert(3, Range("settings.camera.height", 100, () => Profile.CameraHeight, v => Profile.CameraHeight = v, -0.3, 0.5, 0.1, p));
                items.Add(Choice(() => Profile.FrameLimit == 0 ? Text["settings.frames.screen"] : Text.Format("settings.frames", Profile.FrameLimit), side => { Profile.FrameLimit = Turn(PlayerProfile.FrameLimits, Profile.FrameLimit, side); Commit(p); }));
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
                Item("settings.kit.closer", () => { Profile.KitScale = 0.85; Profile.KitDistance = -0.05; Commit(p); }),
                Item("settings.kit.default", () => { Profile.KitScale = 1; Profile.KitDistance = Profile.HeightOffset = 0; Commit(p); }),
                Range("settings.scale", 100, () => Profile.KitScale, v => Profile.KitScale = v, 0.8, 1.2, 0.05, p),
                Range("settings.height", 100, () => Profile.HeightOffset, v => Profile.HeightOffset = v, -0.3, 0.3, 0.05, p),
                Range("settings.distance", 100, () => Profile.KitDistance, v => Profile.KitDistance = v, -0.15, 0.25, 0.05, p),
                Switch(() => Text.Format("settings.left", YesNo(Profile.LeftHanded)), () => Profile.LeftHanded = !Profile.LeftHanded, p),
                Switch(() => Text.Format("settings.seated", YesNo(Profile.Seated)), () => Profile.Seated = !Profile.Seated, p));
        }

        private void ShowKeys(string note)
        {
            goBack = ShowSettings;
            var items = new List<MenuItem> { Choice(() => Text.Format("settings.layout", Text[Desktop.InOrder ? "layout.order" : "layout.usual"]), side => { Desktop.UseLayout(!Desktop.InOrder); ShowKeys(""); }) };
            for (int i = 0; i < InstrumentIds.All.Count; i++)
            {
                int index = i;
                items.Add(new MenuItem(() => Text.Format("settings.key", Text["instrument." + InstrumentIds.All[index]], Desktop.KeyName(index)),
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

        private void StartDiagnostics()
        {
            mode = Mode.Diagnostics;
            StartCoroutine(new QuestDiagnostics(this, library[0]).Run(summary => ShowInfo("menu.diagnostics", summary)));
        }
    }
}
