using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SymphonyVR.Core
{
    public sealed class BestResult
    {
        public int Score, MaxCombo;
        public double Accuracy;
    }

    public sealed class PlayerProfile
    {
        public const int CurrentVersion = 1;
        public string Language = "ru";
        public double MusicVolume = 0.7, DrumVolume = 1;
        public double LatencyMs;
        public double NoteSpeed = 1;
        public bool LeftHanded, ReducedEffects, Seated;
        public double HeightOffset;
        public Dictionary<string, BestResult> Best = new Dictionary<string, BestResult>();

        /// <summary>Возвращает true, если установлен новый рекорд по очкам.</summary>
        public bool Submit(SessionReport r)
        {
            if (Best.TryGetValue(r.TrackId, out BestResult old) && old.Score >= r.Score) return false;
            Best[r.TrackId] = new BestResult { Score = r.Score, Accuracy = r.Accuracy, MaxCombo = r.MaxCombo };
            return true;
        }

        public string Write() => Json.Write(new Dictionary<string, object>
        {
            ["profileVersion"] = CurrentVersion, ["language"] = Language, ["musicVolume"] = MusicVolume, ["drumVolume"] = DrumVolume,
            ["latencyMs"] = LatencyMs, ["noteSpeed"] = NoteSpeed, ["leftHanded"] = LeftHanded, ["reducedEffects"] = ReducedEffects,
            ["seated"] = Seated, ["heightOffset"] = HeightOffset,
            ["best"] = Best.ToDictionary(p => p.Key, p => (object)new Dictionary<string, object>
                { ["score"] = p.Value.Score, ["accuracy"] = p.Value.Accuracy, ["maxCombo"] = p.Value.MaxCombo })
        });

        public static PlayerProfile Parse(string json)
        {
            Dictionary<string, object> o = Json.Obj(Json.Parse(json), "Профиль");
            if (Json.Int(o, "profileVersion", 0) != CurrentVersion) throw new JsonFormatException("Версия профиля не поддерживается.");
            var p = new PlayerProfile
            {
                Language = Json.Str(o, "language", "ru"),
                MusicVolume = Clamp(Json.Num(o, "musicVolume", 0.7), 0, 1), DrumVolume = Clamp(Json.Num(o, "drumVolume", 1), 0, 1),
                LatencyMs = Clamp(Json.Num(o, "latencyMs", 0), -300, 300), NoteSpeed = Clamp(Json.Num(o, "noteSpeed", 1), 0.5, 3),
                LeftHanded = Json.Bool(o, "leftHanded", false), ReducedEffects = Json.Bool(o, "reducedEffects", false),
                Seated = Json.Bool(o, "seated", false), HeightOffset = Clamp(Json.Num(o, "heightOffset", 0), -0.6, 0.6)
            };
            if (o.TryGetValue("best", out object best) && best != null)
                foreach (KeyValuePair<string, object> pair in Json.Obj(best, "Рекорды"))
                {
                    Dictionary<string, object> r = Json.Obj(pair.Value, "Рекорд");
                    p.Best[pair.Key] = new BestResult { Score = Json.Int(r, "score", 0), Accuracy = Json.Num(r, "accuracy", 0), MaxCombo = Json.Int(r, "maxCombo", 0) };
                }
            return p;
        }

        private static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(max, v));
    }

    /// <summary>Хранилище профиля: запись через временный файл, резервная копия, восстановление после повреждения.</summary>
    public sealed class ProfileStore
    {
        private readonly string path;
        private string Backup => path + ".bak";
        public string LastProblem { get; private set; } = "";

        public ProfileStore(string filePath) { path = filePath ?? throw new ArgumentNullException(nameof(filePath)); }

        public PlayerProfile Load()
        {
            LastProblem = "";
            foreach (string file in new[] { path, Backup })
            {
                if (!File.Exists(file)) continue;
                try { return PlayerProfile.Parse(File.ReadAllText(file, Encoding.UTF8)); }
                catch (Exception ex) when (ex is JsonFormatException || ex is IOException)
                {
                    LastProblem += Path.GetFileName(file) + ": " + ex.Message + " ";
                    // Повреждённый файл сохраняется для разбора и не перезаписывает исправную копию.
                    try { File.Copy(file, file + ".corrupt", true); if (file == path) File.Delete(file); }
                    catch (IOException) { }
                }
            }
            return new PlayerProfile();
        }

        public void Save(PlayerProfile profile)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(directory);
            string temp = path + ".tmp";
            File.WriteAllText(temp, profile.Write(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, Backup);
            else File.Move(temp, path);
        }

        public void Delete()
        {
            foreach (string suffix in new[] { "", ".bak", ".tmp", ".corrupt", ".bak.corrupt" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }
    }
}
