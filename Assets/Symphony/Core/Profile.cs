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

    public sealed class HistoryEntry
    {
        public string TrackId, Date;
        public int Score;
        public double Accuracy, MeanErrorMs, StdDevMs;
        /// <summary>Инструмент с наибольшей долей пропусков; пусто, если пропусков почти не было.</summary>
        public string Weak = "";
    }

    public sealed class PlayerProfile
    {
        public const int CurrentVersion = 1;
        public string Language = "ru";
        public double MusicVolume = 0.7, DrumVolume = 1;
        public double MasterVolume = 1, ClickVolume = 0.7;
        public double LatencyMs;
        /// <summary>Поправка изображения: на сколько мс ноты показываются раньше или позже звука. На оценку не влияет.</summary>
        public double VisualOffsetMs;
        public double NoteSpeed = 1;
        public bool LeftHanded, ReducedEffects, Seated;
        public double HeightOffset, KitDistance;
        /// <summary>Ракурс на компьютере: player, top или stage.</summary>
        public string CameraView = "player";
        public bool LowQuality;
        /// <summary>Игрок прошёл знакомство с установкой или отказался от него.</summary>
        public bool Met;
        /// <summary>Громкость музыки меню и зрителей; ноль выключает.</summary>
        /// <summary>Имя, которое видит соперник по сети; задаёт сам игрок.</summary>
        public string NetName = "";
        public double MenuVolume = 0.35, CrowdVolume = 0.8, RivalVolume = 0.35;
        /// <summary>Размер установки, приближение и высота камеры на компьютере, яркость дорожек нот.</summary>
        public double KitScale = 1, CameraDistance, CameraHeight, LaneLight = 1;
        /// <summary>Надписи «Отлично» и «Мимо»; пауза, когда окно теряет фокус.</summary>
        public bool Judgements = true, PauseOnFocusLoss = true;
        /// <summary>Наибольшая частота кадров: 0 — как у экрана.</summary>
        public int FrameLimit;
        public static readonly int[] FrameLimits = { 0, 30, 60, 120 };
        /// <summary>Буквы клавиш на барабанах, только на компьютере.</summary>
        public bool KeyHints = true;
        public static readonly string[] CameraViews = { "player", "top", "stage" };
        /// <summary>Инструмент для библиотеки и свободной игры.</summary>
        public string Instrument = Melodic.Kit;
        public string Venue = "arena";
        public bool LowDetail;
        /// <summary>Свет и эффекты: рисунок прожекторов, яркость, размах, дымка и движение зрителей.</summary>
        public string LightStyle = "wave";
        public double LightPower = 1, LightMotion = 1, HazePower = 1, CrowdMotion = 1;
        public HashSet<string> Favorites = new HashSet<string>();
        public HashSet<string> Lessons = new HashSet<string>();
        public HashSet<string> Challenges = new HashSet<string>();
        public HashSet<string> Achievements = new HashSet<string>();
        public int BestConcert;
        public Wardrobe Wardrobe = new Wardrobe();
        /// <summary>Звёзды турне: концерт и число от 1 до 3.</summary>
        public Dictionary<string, int> Tour = new Dictionary<string, int>();
        public ConcertPlan Concert = ConcertPlan.Default();
        public List<HistoryEntry> History = new List<HistoryEntry>();
        public Dictionary<string, BestResult> Best = new Dictionary<string, BestResult>();

        public const int HistoryLimit = 300;

        /// <summary>Дополняет историю и возвращает новые достижения.</summary>
        public List<string> Record(SessionReport r, DateTime utc)
        {
            InstrumentStats weak = r.Instruments.Where(i => i.Notes >= 4 && i.MissRate >= 0.15).OrderByDescending(i => i.MissRate).FirstOrDefault();
            History.Add(new HistoryEntry { TrackId = r.TrackId, Score = r.Score, Accuracy = r.Accuracy, MeanErrorMs = r.MeanErrorMs, StdDevMs = r.StdDevMs, Weak = weak?.Instrument ?? "", Date = utc.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) });
            if (History.Count > HistoryLimit) History.RemoveRange(0, History.Count - HistoryLimit);
            return UpdateAchievements(r);
        }

        /// <summary>Условия достижений проверяются по фактическим результатам и прогрессу.</summary>
        public List<string> UpdateAchievements(SessionReport r = null)
        {
            var rules = new (string Id, bool Done)[]
            {
                ("first", r != null && r.Perfect + r.Good > 0 && r.Miss < r.Perfect + r.Good), ("rank-s", r != null && r.Rank == "S"),
                ("combo-100", r != null && r.MaxCombo >= 100), ("no-miss", r != null && r.Miss == 0 && r.Perfect + r.Good >= 50),
                ("school", Lesson.All().All(l => Lessons.Contains(l.Id))), ("challenger", Challenge.All().All(c => Challenges.Contains(c.Id))),
                ("concert", BestConcert > 0), ("tour", Core.Tour.Stops.All(s => Core.Tour.StarsAt(Tour, s) > 0)), ("tour-gold", Core.Tour.Total(Tour) == Core.Tour.Stops.Count * Core.Tour.MaxStars)
            };
            var fresh = new List<string>();
            foreach ((string id, bool done) in rules) if (done && Achievements.Add(id)) fresh.Add(id);
            return fresh;
        }

        /// <summary>Возвращает true, если установлен новый рекорд по очкам.</summary>
        public int BestScore(string trackId) => Best.TryGetValue(trackId, out BestResult best) ? best.Score : 0;

        public bool Submit(SessionReport r)
        {
            if (Best.TryGetValue(r.TrackId, out BestResult old) && old.Score >= r.Score) return false;
            Best[r.TrackId] = new BestResult { Score = r.Score, Accuracy = r.Accuracy, MaxCombo = r.MaxCombo };
            return true;
        }

        /// <summary>Чистый профиль для нового игрока. Остаётся то, что зависит от компьютера, а не от человека.</summary>
        public PlayerProfile ForNewPlayer()
        {
            PlayerProfile p = Parse(Write());
            var fresh = new PlayerProfile();
            p.NetName = "";
            p.LeftHanded = p.Seated = p.Met = false;
            p.HeightOffset = p.KitDistance = 0;
            p.KitScale = p.NoteSpeed = 1;
            p.BestConcert = 0;
            p.Instrument = fresh.Instrument;
            p.Favorites = fresh.Favorites; p.Lessons = fresh.Lessons; p.Challenges = fresh.Challenges; p.Achievements = fresh.Achievements;
            p.Wardrobe = fresh.Wardrobe; p.Tour = fresh.Tour; p.Concert = fresh.Concert; p.History = fresh.History; p.Best = fresh.Best;
            return p;
        }

        public string Write() => Json.Write(new Dictionary<string, object>
        {
            ["profileVersion"] = CurrentVersion, ["language"] = Language, ["musicVolume"] = MusicVolume, ["drumVolume"] = DrumVolume,
            ["latencyMs"] = LatencyMs, ["masterVolume"] = MasterVolume, ["clickVolume"] = ClickVolume, ["visualOffsetMs"] = VisualOffsetMs, ["noteSpeed"] = NoteSpeed, ["leftHanded"] = LeftHanded, ["reducedEffects"] = ReducedEffects,
            ["seated"] = Seated, ["heightOffset"] = HeightOffset, ["kitDistance"] = KitDistance, ["cameraView"] = CameraView, ["lowQuality"] = LowQuality, ["met"] = Met, ["keyHints"] = KeyHints, ["menuVolume"] = MenuVolume, ["crowdVolume"] = CrowdVolume, ["rivalVolume"] = RivalVolume, ["netName"] = NetName, ["kitScale"] = KitScale, ["cameraDistance"] = CameraDistance, ["cameraHeight"] = CameraHeight, ["laneLight"] = LaneLight,
            ["judgements"] = Judgements, ["pauseOnFocusLoss"] = PauseOnFocusLoss, ["frameLimit"] = FrameLimit, ["venue"] = Venue, ["instrument"] = Instrument, ["lowDetail"] = LowDetail, ["lightStyle"] = LightStyle, ["lightPower"] = LightPower, ["lightMotion"] = LightMotion, ["hazePower"] = HazePower, ["crowdMotion"] = CrowdMotion, ["bestConcert"] = BestConcert, ["concert"] = Concert.Write(), ["wardrobe"] = Wardrobe.Write(), ["tour"] = Tour.ToDictionary(t => t.Key, t => (object)t.Value),
            ["favorites"] = List(Favorites), ["lessons"] = List(Lessons), ["challenges"] = List(Challenges), ["achievements"] = List(Achievements),
            ["history"] = History.Select(h => (object)new Dictionary<string, object>
                { ["trackId"] = h.TrackId, ["score"] = h.Score, ["accuracy"] = h.Accuracy, ["meanErrorMs"] = h.MeanErrorMs, ["stdDevMs"] = h.StdDevMs, ["weak"] = h.Weak, ["date"] = h.Date }).ToList(),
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
                MasterVolume = Clamp(Json.Num(o, "masterVolume", 1), 0, 1), ClickVolume = Clamp(Json.Num(o, "clickVolume", 0.7), 0, 1),
                VisualOffsetMs = Clamp(Json.Num(o, "visualOffsetMs", 0), -200, 200), KitDistance = Clamp(Json.Num(o, "kitDistance", 0), -0.15, 0.25),
                CameraView = CameraViews.Contains(Json.Str(o, "cameraView")) ? Json.Str(o, "cameraView") : "player", LowQuality = Json.Bool(o, "lowQuality", false),
                LatencyMs = Clamp(Json.Num(o, "latencyMs", 0), -300, 300), NoteSpeed = Clamp(Json.Num(o, "noteSpeed", 1), 0.5, 3),
                LeftHanded = Json.Bool(o, "leftHanded", false), ReducedEffects = Json.Bool(o, "reducedEffects", false),
                Seated = Json.Bool(o, "seated", false), HeightOffset = Clamp(Json.Num(o, "heightOffset", 0), -0.6, 0.6),
                Instrument = Melodic.Profiles.Contains(Json.Str(o, "instrument")) ? Json.Str(o, "instrument") : Melodic.Kit,
                Venue = VenueTheme.IsVenue(Json.Str(o, "venue", "arena")) ? Json.Str(o, "venue", "arena") : "arena", LowDetail = Json.Bool(o, "lowDetail", false), LightStyle = LightShow.Styles.Contains(Json.Str(o, "lightStyle")) ? Json.Str(o, "lightStyle") : "wave",
                LightPower = Clamp(Json.Num(o, "lightPower", 1), 0.3, 1.6), LightMotion = Clamp(Json.Num(o, "lightMotion", 1), 0, 1.5), HazePower = Clamp(Json.Num(o, "hazePower", 1), 0, 2), CrowdMotion = Clamp(Json.Num(o, "crowdMotion", 1), 0, 1.5), KeyHints = Json.Bool(o, "keyHints", true), BestConcert = Json.Int(o, "bestConcert", 0),
                NetName = NetPeer.Clean(Json.Str(o, "netName")), MenuVolume = Clamp(Json.Num(o, "menuVolume", 0.35), 0, 1), CrowdVolume = Clamp(Json.Num(o, "crowdVolume", 0.8), 0, 1), RivalVolume = Clamp(Json.Num(o, "rivalVolume", 0.35), 0, 1), KitScale = Clamp(Json.Num(o, "kitScale", 1), 0.8, 1.2),
                CameraDistance = Clamp(Json.Num(o, "cameraDistance", 0), -0.4, 0.8), CameraHeight = Clamp(Json.Num(o, "cameraHeight", 0), -0.3, 0.5), LaneLight = Clamp(Json.Num(o, "laneLight", 1), 0.25, 1.5),
                Judgements = Json.Bool(o, "judgements", true), PauseOnFocusLoss = Json.Bool(o, "pauseOnFocusLoss", true), FrameLimit = FrameLimits.Contains(Json.Int(o, "frameLimit", 0)) ? Json.Int(o, "frameLimit", 0) : 0,
                Favorites = Set(o, "favorites"), Lessons = Set(o, "lessons"), Challenges = Set(o, "challenges"), Achievements = Set(o, "achievements")
            };
            if (o.TryGetValue("wardrobe", out object wardrobe) && wardrobe is Dictionary<string, object> bag) p.Wardrobe = Wardrobe.Parse(bag);
            if (o.TryGetValue("tour", out object tour) && tour is Dictionary<string, object> stars) p.Tour = Core.Tour.Parse(stars);
            ConcertPlan concert = ConcertPlan.Parse(Json.Arr(o, "concert"));
            if (concert.Items.Count > 0) p.Concert = concert;
            foreach (object item in Json.Arr(o, "history"))
            {
                Dictionary<string, object> h = Json.Obj(item, "История");
                p.History.Add(new HistoryEntry { TrackId = Json.Str(h, "trackId"), Score = Json.Int(h, "score", 0), Accuracy = Json.Num(h, "accuracy", 0), MeanErrorMs = Json.Num(h, "meanErrorMs", 0), StdDevMs = Json.Num(h, "stdDevMs", 0), Weak = Json.Str(h, "weak"), Date = Json.Str(h, "date") });
            }
            if (o.TryGetValue("best", out object best) && best != null)
                foreach (KeyValuePair<string, object> pair in Json.Obj(best, "Рекорды"))
                {
                    Dictionary<string, object> r = Json.Obj(pair.Value, "Рекорд");
                    p.Best[pair.Key] = new BestResult { Score = Json.Int(r, "score", 0), Accuracy = Json.Num(r, "accuracy", 0), MaxCombo = Json.Int(r, "maxCombo", 0) };
                }
            p.Met = Json.Bool(o, "met", p.History.Count + p.Lessons.Count > 0); // в старых профилях знакомства не было
            return p;
        }

        private static List<object> List(HashSet<string> set) => set.OrderBy(x => x, StringComparer.Ordinal).Cast<object>().ToList();
        private static HashSet<string> Set(Dictionary<string, object> o, string key) => new HashSet<string>(Json.Arr(o, key).OfType<string>());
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
