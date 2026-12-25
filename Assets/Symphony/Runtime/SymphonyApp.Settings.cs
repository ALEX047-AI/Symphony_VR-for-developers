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
        private void ShowSettings()
        {
            mode = Mode.Menu;
            goBack = ShowMain;
            void Apply() { ApplySettings(); Save(); ShowSettings(); }
            MenuItem Setting(Func<string> label, Action change) => new MenuItem(label, null, side => { change(); Apply(); });
            MenuItem Range(Func<string> label, Func<double> get, Action<double> set, double min, double max, double step) =>
                new MenuItem(label, null, side => { set(Math.Round(Math.Max(min, Math.Min(max, get() + side * step)), 3)); Apply(); });
            string YesNo(bool v) => Text[v ? "on" : "off"];
            Screen.ShowMenu(Text["menu.settings"], "", new List<MenuItem>
            {
                new MenuItem(() => Text.Format("settings.calibrate", Profile.LatencyMs), StartCalibration),
                Range(() => Text.Format("settings.music", Profile.MusicVolume * 100), () => Profile.MusicVolume, v => Profile.MusicVolume = v, 0, 1, 0.1),
                Range(() => Text.Format("settings.drums", Profile.DrumVolume * 100), () => Profile.DrumVolume, v => Profile.DrumVolume = v, 0, 1, 0.1),
                Range(() => Text.Format("settings.speed", Profile.NoteSpeed), () => Profile.NoteSpeed, v => Profile.NoteSpeed = v, 0.5, 2, 0.25),
                Range(() => Text.Format("settings.height", Profile.HeightOffset * 100), () => Profile.HeightOffset, v => Profile.HeightOffset = v, -0.3, 0.3, 0.05),
                new MenuItem(() => Text.Format("settings.venue", Text["venue." + Profile.Venue]), null, side => { Profile.Venue = Turn(StageModel.Venues, Profile.Venue, side); Apply(); }),
                Setting(() => Text.Format("settings.left", YesNo(Profile.LeftHanded)), () => Profile.LeftHanded = !Profile.LeftHanded),
                Setting(() => Text.Format("settings.seated", YesNo(Profile.Seated)), () => Profile.Seated = !Profile.Seated),
                Setting(() => Text.Format("settings.effects", YesNo(Profile.ReducedEffects)), () => Profile.ReducedEffects = !Profile.ReducedEffects),
                Setting(() => Text.Format("settings.detail", YesNo(Profile.LowDetail)), () => Profile.LowDetail = !Profile.LowDetail),
                Setting(() => Text["settings.language"], () => { Profile.Language = Profile.Language == "en" ? "ru" : "en"; LoadLanguage(); }),
                Item("settings.keys", () => ShowKeys("")),
                Item("settings.reset", () => Ask("settings.reset", Text["settings.reset.ask"], () => { store.Delete(); Profile = new PlayerProfile(); LoadLanguage(); Apply(); }, ShowSettings)),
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
            StartCoroutine(new QuestDiagnostics(this, library[0]).Run(summary => ShowInfo("menu.diagnostics", summary)));
        }
    }
}
