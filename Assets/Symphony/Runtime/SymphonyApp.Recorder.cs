using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Студия звукозаписи: список записей, заготовки, сохранение и сведение.</summary>
    public sealed partial class SymphonyApp
    {
        private static readonly string[] Templates = { "empty", "rock", "lofi", "waltz" };
        private string RecordingFolder => Path.Combine(DataFolder, "Recordings");

        private void ShowRecordings()
        {
            ClearStage();
            ShowVenue(StageModel.RecordRoom);
            Stage.ShowRecording(false, Text["rec.lamp.off"]);
            goBack = LeaveRecordings;
            var items = new List<MenuItem> { Item("rec.new", ShowTemplates) };
            string problem = "";
            if (Directory.Exists(RecordingFolder))
                foreach (string file in Directory.GetFiles(RecordingFolder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
                    try
                    {
                        Recording song = Recording.Parse(File.ReadAllText(file));
                        items.Add(new MenuItem(() => song.Title, () => OpenRecording(song, Path.GetFileNameWithoutExtension(file))) { Note = Text.Format("rec.note", song.Tracks.Count, song.Length) });
                    }
                    catch (Exception ex) when (ex is JsonFormatException || ex is IOException) { problem = "\n" + Path.GetFileName(file) + ": " + ex.Message; }
            if (!Hands.HeadsetActive && !Application.isMobilePlatform) items.Add(Item("studio.folder", () => { Directory.CreateDirectory(RecordingFolder); Application.OpenURL("file:///" + RecordingFolder.Replace('\\', '/')); }));
            items.Add(Item("menu.back", LeaveRecordings));
            Screen.ShowMenu(Text["menu.recorder"], Text["rec.about"] + problem, items, 0);
        }

        // В шлеме из творчества доступна только студия: остальным редакторам нужны клавиатура и мышь.
        private void LeaveRecordings()
        {
            if (Hands.HeadsetActive || Application.isMobilePlatform) { ShowMain(); return; }
            RestoreVenue();
            ShowCreate();
        }

        private void ShowTemplates()
        {
            goBack = ShowRecordings;
            List<MenuItem> items = Templates.Select(id => Item("rec.template." + id, () =>
            {
                Recording song = Recording.Template(id);
                song.Title = Text.Format("rec.title", DateTime.Now.ToString("dd.MM HH:mm"));
                OpenRecording(song, "");
            })).ToList();
            items.Add(Item("menu.back", ShowRecordings));
            Screen.ShowMenu(Text["rec.new"], Text["rec.choose"], items, 0);
        }

        private void OpenRecording(Recording song, string id)
        {
            ClearStage();
            Screen.HideMenu();
            ShowVenue(StageModel.RecordRoom);
            mode = Mode.Recorder;
            goBack = null;
            Recorder.Show(song, id);
        }

        private string SaveRecording(Recording song, string id)
        {
            Directory.CreateDirectory(RecordingFolder);
            if (id.Length == 0) id = "recording-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string path = Path.Combine(RecordingFolder, id + ".json"), fresh = path + ".tmp";
            File.WriteAllText(fresh, song.Write());
            if (File.Exists(path)) File.Delete(path);
            File.Move(fresh, path);
            return id;
        }

        private string ExportRecording(Recording song)
        {
            Directory.CreateDirectory(RecordingFolder);
            string name = new string(song.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray()).Trim(' ', '.');
            string path = Path.Combine(RecordingFolder, (name.Length == 0 ? "recording" : name) + ".wav");
            using (FileStream wav = File.Create(path)) SoundSynth.WriteWav(wav, song.Render());
            return path;
        }

        private string RecordingToMap(Recording song)
        {
            float[] audio = song.RenderForMap();
            Beatmap map = Library.Load().Select(t => t.Map).FirstOrDefault(m => song.MapId.Length > 0 && m.TrackId == song.MapId);
            if (map == null) map = Library.Create(song.Title, audio, song.Bpm);
            else Library.WriteAudio(map.AudioSource, audio);
            Library.Save(song.ToMap(map.TrackId, map.AudioSource));
            Audio.Forget("user:" + map.AudioSource);
            ReloadLibrary();
            return map.TrackId;
        }

        private void PerformRecording(Recording song, string id)
        {
            Track track = library.First(t => t.Map.TrackId == song.MapId);
            Play(new Performance { Track = track, Ranked = true, Exit = () => OpenRecording(song, id) });
        }
    }
}
