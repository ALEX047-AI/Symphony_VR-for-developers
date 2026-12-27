using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace SymphonyVR.Runtime
{
    /// <summary>Творчество: свободная игра с записью и редактор карт.</summary>
    public sealed partial class SymphonyApp
    {
        private const double MaxTake = 300;
        private FreeRecorder take;
        private double freeBpm = 100, recordFrom = double.NaN, playTakeUntil = double.NaN;
        private bool metronome = true;
        private int takeNumber;
        private Track edited;

        // ---------- Свободная игра ----------

        private void StartFreePlay()
        {
            mode = Mode.FreePlay;
            SetFreeInstrument(Profile.Instrument);
            RestartMetronome();
            HideFreeMenu();
        }

        private void SetFreeInstrument(string profile)
        {
            Profile.Instrument = profile;
            SetInstrument(profile);
            if (Melodic.IsMelodic(profile)) StartCoroutine(Audio.PrepareTuned(profile, Melodic.Lanes(profile).Select(Melodic.DefaultPitch)));
        }

        private void RestartMetronome()
        {
            recordFrom = playTakeUntil = double.NaN;
            double beat = 60 / freeBpm;
            Audio.Prepare("metronome-" + freeBpm, () => LatencyCalibrator.ClickTrack(beat, 4));
            Audio.StartLoop(0.2, metronome, Audio.ClickVolume);
        }

        private void HideFreeMenu()
        {
            Screen.HideMenu();
            goBack = ShowFreeMenu;
        }

        private double Bar => 4 * 60 / freeBpm;
        private bool TakeRunning => !double.IsNaN(recordFrom);

        private void ShowFreeMenu()
        {
            recordFrom = double.NaN;
            mode = Mode.FreePlay;
            goBack = () => { if (!double.IsNaN(playTakeUntil)) RestartMetronome(); HideFreeMenu(); };
            bool has = take != null && take.Actions.Count > 0;
            var items = new List<MenuItem>
            {
                Item("free.resume", goBack),
                Choice(() => Text.Format("song.instrument", Text["profile." + Profile.Instrument]), side => { SetFreeInstrument(Turn(Melodic.Profiles, Profile.Instrument, side)); take = null; Save(); ShowFreeMenu(); }),
                Choice(() => Text.Format("free.metronome", Text[metronome ? "on" : "off"]), side => { metronome = !metronome; if (double.IsNaN(playTakeUntil)) Audio.MusicMuted = !metronome; ShowFreeMenu(); }),
                Choice(() => Text.Format("free.tempo", freeBpm), side => { freeBpm = Math.Max(40, Math.Min(220, freeBpm + side * 5)); RestartMetronome(); ShowFreeMenu(); }),
                Item("free.record", () =>
                {
                    if (!double.IsNaN(playTakeUntil)) RestartMetronome();
                    take = new FreeRecorder { Profile = Stage.Instrument };
                    takeNumber++;
                    recordFrom = (Math.Floor(Math.Max(0, Audio.Clock.Position) / Bar) + 2) * Bar; // остаток такта и ещё такт на подготовку
                    HideFreeMenu();
                })
            };
            if (has)
            {
                items.Add(Item("free.listen", () =>
                {
                    Audio.Prepare("take-" + takeNumber, () => take.Render(freeBpm, metronome));
                    Audio.StartSong(0.2);
                    playTakeUntil = take.Length + 1;
                    ShowFreeMenu();
                }));
                items.Add(Item("free.save", SaveTake));
            }
            items.Add(Item("pause.quit", ShowMain));
            Screen.ShowMenu(Text["menu.free"], has ? Text.Format("free.take", take.Actions.Count, take.Length) : Text["free.empty"], items);
        }

        private void SaveTake()
        {
            int bars = (int)Math.Ceiling((take.Length + 0.01) / Bar) + 2;
            try
            {
                Beatmap map = Library.Create(Text.Format("free.title", DateTime.Now.ToString("dd.MM HH:mm")), LatencyCalibrator.ClickTrack(60 / freeBpm, bars * 4), freeBpm);
                take.FillMap(map, 4);
                Library.Save(map);
                ReloadLibrary();
                ShowInfo("menu.free", Text.Format("free.saved", map.Title), ShowFreeMenu);
            }
            catch (IOException ex) { ShowInfo("error", ex.Message, ShowFreeMenu); }
        }

        private void RecordFree(string instrument, double realTime, double velocity)
        {
            if (!TakeRunning || take == null) return;
            double time = Audio.SongTimeAt(realTime) - recordFrom - Profile.LatencyMs / 1000;
            if (time >= -0.1 && time < MaxTake) take.Add(time, instrument, velocity);
        }

        private void UpdateFreePlay()
        {
            double time = Audio.Clock.Position;
            if (!double.IsNaN(playTakeUntil) && time > playTakeUntil) RestartMetronome();
            if (TakeRunning && time - recordFrom > MaxTake) { ShowFreeMenu(); return; }
            Stage.ShowBeat(Math.Max(0, time) * freeBpm / 60, 4, true);
            string state = !TakeRunning ? Text.Format("free.state", freeBpm) : time < recordFrom ? Text.Format("free.wait", Math.Ceiling((recordFrom - time) * freeBpm / 60)) : Text.Format("free.recording", time - recordFrom, take.Actions.Count);
            Screen.ShowScore(Screen.MenuVisible ? "" : state + "\n" + string.Join("\n", (Melodic.IsMelodic(Stage.Instrument) ? new[] { Text["profile." + Stage.Instrument] + ": " + string.Join(" ", Melodic.Lanes(Stage.Instrument).Select(Desktop.KeyOf)) } : InstrumentIds.All.Select((id, i) => Desktop.KeyName(i) + " — " + Text["instrument." + id]))));
        }

        // ---------- Редактор карт ----------

        private void ShowStudio()
        {
            ClearStage();
            ReloadLibrary();
            goBack = ShowCreate;
            List<string> files;
            try { files = Library.Imports(); }
            catch (IOException ex) { ShowInfo("error", ex.Message, ShowCreate); return; }
            List<MenuItem> items = files.Select(f => new MenuItem(() => Text.Format("studio.import", Path.GetFileName(f)), () => StartCoroutine(Import(f)))).ToList();
            items.AddRange(library.Where(t => t.Demo == null).Select(t => new MenuItem(() => Text.Format("studio.edit", t.Map.Title), () => StartCoroutine(OpenStudio(t)))));
            items.Add(Item("studio.folder", () => Application.OpenURL("file:///" + Library.ImportFolder.Replace('\\', '/'))));
            items.Add(Item("studio.refresh", ShowStudio));
            items.Add(Item("menu.back", ShowCreate));
            Screen.ShowMenu(Text["menu.studio"], Text.Format("studio.start", Shown(Library.ImportFolder)), items);
        }

        private IEnumerator Import(string file)
        {
            mode = Mode.Loading;
            goBack = null;
            Screen.ShowMenu(Path.GetFileNameWithoutExtension(file), Text["loading"], new List<MenuItem>());
            yield return null;
            float[] audio = null;
            string problem = null;
            if (Path.GetExtension(file).ToLowerInvariant() == ".wav")
            {
                Task<float[]> reading = Task.Run(() => UserLibrary.ReadAudio(file));
                while (!reading.IsCompleted) yield return null;
                if (reading.IsFaulted) problem = reading.Exception.GetBaseException().Message; else audio = reading.Result;
            }
            else
            {
                AudioType type = Path.GetExtension(file).ToLowerInvariant() == ".mp3" ? AudioType.MPEG : AudioType.OGGVORBIS;
                using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, type))
                {
                    yield return request.SendWebRequest();
                    AudioClip clip = request.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(request) : null;
                    if (clip == null || clip.samples == 0) problem = request.error ?? Text["studio.unreadable"];
                    else if (clip.length > WavFile.MaxSeconds) problem = Text["studio.toolong"];
                    else
                    {
                        var data = new float[clip.samples * clip.channels];
                        clip.GetData(data, 0);
                        var mono = new float[clip.samples];
                        for (int i = 0; i < data.Length; i++) mono[i / clip.channels] += data[i] / clip.channels;
                        audio = clip.frequency == SoundSynth.SampleRate ? mono : WavFile.Resample(mono, (double)clip.frequency / SoundSynth.SampleRate);
                    }
                    if (clip != null) Destroy(clip);
                }
            }
            if (audio == null) { mode = Mode.Menu; ShowInfo("error", problem, ShowStudio); yield break; }
            Task<(double Bpm, double First)> analysis = Task.Run(() => OnsetDetector.TryEstimateTempo(OnsetDetector.Detect(audio, SoundSynth.SampleRate), out double bpm, out double first) ? (bpm, first) : (120.0, 0.0));
            while (!analysis.IsCompleted) yield return null;
            Beatmap map;
            try
            {
                map = Library.Create(Path.GetFileNameWithoutExtension(file), audio, analysis.Result.Bpm);
                map.TimingOffset = Math.Round(analysis.Result.First, 3);
                map.Duration -= map.TimingOffset; // время карты отсчитывается от первой доли
                Library.Save(map);
            }
            catch (IOException ex) { mode = Mode.Menu; ShowInfo("error", ex.Message, ShowStudio); yield break; }
            ReloadLibrary();
            yield return OpenStudio(library.First(t => t.Map.TrackId == map.TrackId));
        }

        private IEnumerator OpenStudio(Track track)
        {
            mode = Mode.Loading;
            string problem = null;
            yield return Audio.Load(track, p => problem = p);
            if (problem != null) { mode = Mode.Menu; ShowInfo("error", problem, ShowStudio); yield break; }
            edited = track;
            ReturnToStudio();
        }

        private void ReturnToStudio()
        {
            ClearStage();
            Audio.Prepare(edited.AudioId, edited.Render);
            Screen.HideMenu();
            mode = Mode.Studio;
            goBack = null;
            Studio.Show(edited.Map, Audio.ReadMusic());
        }

        private void TestStudioMap()
        {
            if (edited.Map.Notes.Count == 0) return;
            Studio.gameObject.SetActive(false);
            Play(new Performance { Track = new Track(MapTools.Copy(edited.Map), edited.AudioId, edited.Render), Exit = ReturnToStudio, Venue = Profile.Venue });
        }

        /// <summary>Темп участка, в котором стоит курсор редактора.</summary>
        private void ShowStudioTempo(int select)
        {
            BeatmapStudio model = Studio.Model;
            double at = Studio.Cursor, start = model.TempoStart(at), bpm = model.Map.CreateTempoMap().BpmAt(start);
            goBack = () => { Screen.HideMenu(); goBack = null; };
            void Changed(bool done) { if (done) { Studio.MarkDirty(); Studio.Refresh(); } ShowStudioTempo(-1); }
            var items = new List<MenuItem>
            {
                Item("studio.done", goBack),
                Choice(() => Text.Format("tempo.value", bpm), side => Changed(model.SetTempo(start, Math.Round(bpm * 2) / 2 + side * 0.5))),
                Item("tempo.align", () => Changed(model.AlignBeat(at)))
            };
            if (at - start > 0.01) items.Add(Item("tempo.add", () => Changed(model.SetTempo(at, bpm))));
            if (start > 0) items.Add(Item("tempo.remove", () => Changed(model.RemoveTempo(at))));
            Screen.ShowMenu(Text["studio.tempo"], Text.Format("tempo.hint", at, start, model.Map.TempoChanges.Count), items, select);
        }

        private void ShowStudioProperties() => ShowStudioProperties(0);

        private void ShowStudioProperties(int select)
        {
            Beatmap map = edited.Map;
            goBack = () => { Screen.HideMenu(); goBack = null; };
            void Changed() { Studio.MarkDirty(); Studio.Refresh(); ShowStudioProperties(-1); }
            MenuItem Line(string key, Func<string> get, Action<string> set) => new MenuItem(() => Text.Format(key, get()), () => Desktop.Type(get(), s => { set(s); Changed(); }, () => ShowStudioProperties(-1)));
            string[] genres = { "rock", "jazz", "synthwave", "orchestral", "waltz", "pop", "latin", "funk", "lofi", "folk", "classic" };
            string Tag() => map.Tags.FirstOrDefault(t => t != UserTag) ?? genres[0];
            Screen.ShowMenu(Text["studio.properties"], Text["studio.properties.hint"], new List<MenuItem>
            {
                Item("studio.done", goBack),
                Line("studio.title", () => map.Title, s => { if (s.Trim().Length > 0) map.Title = s; }),
                Line("studio.artist", () => map.Artist, s => map.Artist = s),
                Choice(() => Text.Format("studio.bpm", map.Bpm), side => { Studio.Model.SetTempo(0, map.Bpm + side * 0.5); Changed(); }),
                Item("studio.double", () => { Studio.Model.ScaleTempo(map.Bpm * 2 <= 240 ? 2 : 0.5); Changed(); }),
                Choice(() => Text.Format("studio.offset", map.TimingOffset * 1000), side => { map.TimingOffset = Math.Round(Math.Max(-5, Math.Min(5, map.TimingOffset + side * 0.005)), 3); Changed(); }),
                Choice(() => Text.Format("studio.meter", map.BeatsPerBar), side => { map.BeatsPerBar = Mathf.Clamp(map.BeatsPerBar + side, 2, 7); Changed(); }),
                Choice(() => Text.Format("song.difficulty", Text["difficulty." + map.Difficulty]), side => { map.Difficulty = Turn(MapTools.Difficulties, map.Difficulty, side); Changed(); }),
                Choice(() => Text.Format("songs.genre", Genre(Tag())), side => { map.Tags = new List<string> { UserTag, Turn(genres, genres.Contains(Tag()) ? Tag() : genres[0], side) }; Changed(); })
            }, select);
        }
    }
}
