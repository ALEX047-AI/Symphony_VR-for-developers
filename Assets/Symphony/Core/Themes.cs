using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SymphonyVR.Core
{
    /// <summary>Предмет своей площадки: простая фигура с размером, поворотом и цветом.</summary>
    public sealed class VenueProp
    {
        public static readonly string[] Shapes = { "box", "ball", "column", "cone" }, Materials = { "matte", "metal", "light" };
        public string Shape = "box", Material = "matte";
        public Vec3 At, Size = new Vec3(1, 1, 1), Color = new Vec3(1, 1, 1);
        /// <summary>Поворот вокруг вертикали, градусы.</summary>
        public double Turn;
    }

    /// <summary>
    /// Своя площадка из файла: одна из готовых площадок, перекрашенная и дополненная предметами.
    /// Цвета, которых нет в файле, остаются от основы.
    /// </summary>
    public sealed class VenueTheme
    {
        public const int CurrentVersion = 1, MaxProps = 200, MaxName = 40;
        public const string Prefix = "theme:";
        /// <summary>Радиус вокруг установки, где предметы запрещены: там руки, палочки и ноты.</summary>
        public const double FreeRadius = 1.9;

        public string Name = "", Base = "arena";
        public Vec3? Accent, Accent2, Sky, Ground, Haze, Key;
        /// <summary>Множители густоты дымки и яркости света.</summary>
        public double HazeAmount = 1, Light = 1;
        /// <summary>Сколько групп зрителей из четырёх приходит.</summary>
        public int Crowd = 4;
        public List<VenueProp> Props = new List<VenueProp>();

        public static bool IsVenue(string id) => StageModel.Venues.Contains(id) || (id != null && id.StartsWith(Prefix, StringComparison.Ordinal) && IsStem(id.Substring(Prefix.Length)));
        public static bool IsStem(string stem) => !string.IsNullOrEmpty(stem) && stem.Length <= 80 && ContentPath.IsSafeRelative(stem) && !stem.Contains("/");

        public static string CleanName(string name)
        {
            string s = new string((name ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim();
            return s.Length > MaxName ? s.Substring(0, MaxName).Trim() : s;
        }

        /// <summary>Фигуры площадки в координатах сцены.</summary>
        public List<ModelPart> Parts() => Props.Select((p, i) =>
        {
            double r = p.Size.X / 2, h = p.Size.Y / 2;
            MeshData mesh = p.Shape == "ball" ? MeshData.Sphere(0.5, 28, 16).Scaled(p.Size.X, p.Size.Y, p.Size.Z)
                : p.Shape == "column" ? MeshData.Lathe(new[,] { { 0, -h }, { r, -h }, { r, h }, { 0, h } }, 32)
                : p.Shape == "cone" ? MeshData.Lathe(new[,] { { 0, -h }, { r, -h }, { 0, h } }, 32)
                : MeshData.Bevel(p.Size.X, p.Size.Y, p.Size.Z, Math.Min(0.02, Math.Min(p.Size.X, Math.Min(p.Size.Y, p.Size.Z)) / 5));
            return new ModelPart
            {
                Name = "own-" + i, Position = p.At, Tint = p.Color, Mesh = p.Turn == 0 ? mesh : mesh.Turned(p.Turn * Math.PI / 180),
                Finish = p.Material == "light" ? Finish.Glow : p.Material == "metal" ? Finish.Metal : Finish.Cloth
            };
        }).ToList();

        public string Write()
        {
            var colors = new Dictionary<string, object>();
            void Put(string key, Vec3? c) { if (c.HasValue) colors[key] = Hex(c.Value); }
            Put("accent", Accent); Put("accent2", Accent2); Put("sky", Sky); Put("ground", Ground); Put("haze", Haze); Put("key", Key);
            List<object> Triple(Vec3 v) => new List<object> { v.X, v.Y, v.Z };
            return Json.Write(new Dictionary<string, object>
            {
                ["themeVersion"] = CurrentVersion, ["name"] = Name, ["base"] = Base, ["colors"] = colors, ["haze"] = HazeAmount, ["light"] = Light, ["crowd"] = Crowd,
                ["props"] = Props.Select(p => (object)new Dictionary<string, object>
                    { ["shape"] = p.Shape, ["material"] = p.Material, ["at"] = Triple(p.At), ["size"] = Triple(p.Size), ["turn"] = p.Turn, ["color"] = Hex(p.Color) }).ToList()
            });
        }

        /// <summary>Разбирает файл. Ошибка называет место, чтобы автор мог её исправить.</summary>
        public static VenueTheme Parse(string json)
        {
            Dictionary<string, object> o = Json.Obj(Json.Parse(json), "Площадка");
            if (Json.Int(o, "themeVersion", 0) != CurrentVersion) throw new JsonFormatException("Версия площадки не поддерживается.");
            var t = new VenueTheme
            {
                Name = CleanName(Json.Str(o, "name")), Base = Json.Str(o, "base", "arena"), HazeAmount = Range(Json.Num(o, "haze", 1), 0, 3, "haze"),
                Light = Range(Json.Num(o, "light", 1), 0.2, 2, "light"), Crowd = (int)Range(Json.Num(o, "crowd", 4), 0, 4, "crowd")
            };
            if (t.Name.Length == 0) throw new JsonFormatException("Не указано name.");
            if (!StageModel.Venues.Contains(t.Base)) throw new JsonFormatException("Неизвестная основа base: " + t.Base + ".");
            if (o.TryGetValue("colors", out object value) && value != null)
            {
                Dictionary<string, object> c = Json.Obj(value, "colors");
                Vec3? Get(string key) => c.ContainsKey(key) ? Color(Json.Str(c, key), key) : (Vec3?)null;
                t.Accent = Get("accent"); t.Accent2 = Get("accent2"); t.Sky = Get("sky"); t.Ground = Get("ground"); t.Haze = Get("haze"); t.Key = Get("key");
            }
            List<object> props = Json.Arr(o, "props");
            if (props.Count > MaxProps) throw new JsonFormatException("Предметов больше " + MaxProps + ".");
            for (int i = 0; i < props.Count; i++)
            {
                string where = "Предмет " + (i + 1);
                Dictionary<string, object> p = Json.Obj(props[i], where);
                var prop = new VenueProp
                {
                    Shape = Json.Str(p, "shape", "box"), Material = Json.Str(p, "material", "matte"), At = Triple(p, "at", where, -40, 40), Size = Triple(p, "size", where, 0.02, 20),
                    Turn = Range(Json.Num(p, "turn", 0), -360, 360, where + ", turn"), Color = Color(Json.Str(p, "color", "#FFFFFF"), where + ", color")
                };
                if (!VenueProp.Shapes.Contains(prop.Shape)) throw new JsonFormatException(where + ": неизвестная фигура " + prop.Shape + ".");
                if (!VenueProp.Materials.Contains(prop.Material)) throw new JsonFormatException(where + ": неизвестный материал " + prop.Material + ".");
                if (Blocks(prop)) throw new JsonFormatException(where + " мешает играть: отодвиньте его от установки дальше " + FreeRadius.ToString(CultureInfo.InvariantCulture) + " м или поднимите выше 3 м.");
                t.Props.Add(prop);
            }
            return t;
        }

        /// <summary>Попадает ли предмет туда, где игрок, барабаны и летящие ноты.</summary>
        public static bool Blocks(VenueProp p)
        {
            if (p.At.Y - p.Size.Y / 2 >= 3) return false;
            double radius = p.Shape == "box" ? Math.Sqrt(p.Size.X * p.Size.X + p.Size.Z * p.Size.Z) / 2 : Math.Max(p.Size.X, p.Shape == "ball" ? p.Size.Z : 0) / 2;
            // Ноты летят к игроку по коридору шириной с установку.
            double z = Math.Max(0, Math.Min(6, p.At.Z)), x = p.At.X, away = Math.Sqrt(x * x + (p.At.Z - z) * (p.At.Z - z));
            return away - radius < FreeRadius;
        }

        private static double Range(double v, double min, double max, string what) =>
            v >= min && v <= max ? v : throw new JsonFormatException(what + ": нужно число от " + min.ToString(CultureInfo.InvariantCulture) + " до " + max.ToString(CultureInfo.InvariantCulture) + ".");

        private static Vec3 Triple(Dictionary<string, object> o, string key, string where, double min, double max)
        {
            List<object> a = Json.Arr(o, key);
            if (a.Count != 3) throw new JsonFormatException(where + ": в " + key + " нужны три числа.");
            double At(int i) => Range(Json.Num(new Dictionary<string, object> { ["v"] = a[i] }, "v", double.NaN), min, max, where + ", " + key);
            return new Vec3(At(0), At(1), At(2));
        }

        public static string Hex(Vec3 c)
        {
            int B(double v) => (int)Math.Round(255 * Math.Max(0, Math.Min(1, v)));
            return "#" + B(c.X).ToString("X2") + B(c.Y).ToString("X2") + B(c.Z).ToString("X2");
        }

        public static Vec3 Color(string hex, string what)
        {
            if (hex.Length != 7 || hex[0] != '#' || !int.TryParse(hex.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int c)) throw new JsonFormatException(what + ": цвет записывается как #RRGGBB.");
            return new Vec3((c >> 16) / 255.0, (c >> 8 & 255) / 255.0, (c & 255) / 255.0);
        }

        // ---------- Заготовки для редактора в игре ----------

        /// <summary>Двенадцать тонов по кругу.</summary>
        public const int Hues = 12;
        public static Vec3 Hue(int index)
        {
            double h = ((index % Hues + Hues) % Hues) * 6.0 / Hues;
            double C(double shift) { double k = (shift + h) % 6; return 0.1 + 0.9 * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))); }
            return new Vec3(C(2), C(0), C(4));
        }

        /// <summary>Ближайший тон к цвету; -1, если цвет не задан.</summary>
        public static int HueOf(Vec3? color)
        {
            if (!color.HasValue) return -1;
            return Enumerable.Range(0, Hues).OrderBy(i => (Hue(i) - color.Value).Length).First();
        }

        public static readonly string[] Airs = { "base", "night", "dusk", "dawn", "mist", "ember" };

        /// <summary>Время суток: небо, пол, дымка и основной свет вместе.</summary>
        public void SetAir(string air)
        {
            (string sky, string ground, string haze, string key) = air == "night" ? ("#0A1030", "#06060F", "#02030A", "#B9CCFF") : air == "dusk" ? ("#4A2A4E", "#1A0F14", "#1C0D1C", "#FFC79A")
                : air == "dawn" ? ("#5A6A8C", "#24201C", "#20222E", "#FFE8D0") : air == "mist" ? ("#4C5A60", "#1A1E1E", "#1E2628", "#E6F0F0") : air == "ember" ? ("#451208", "#180704", "#1A0602", "#FFB27A") : ("", "", "", "");
            Vec3? Of(string hex) => hex.Length == 0 ? (Vec3?)null : Color(hex, air);
            Sky = Of(sky); Ground = Of(ground); Haze = Of(haze); Key = Of(key);
        }

        public string Air
        {
            get
            {
                foreach (string air in Airs) { var t = new VenueTheme(); t.SetAir(air); if (Same(t.Sky, Sky) && Same(t.Ground, Ground) && Same(t.Haze, Haze) && Same(t.Key, Key)) return air; }
                return "own";
            }
        }

        private static bool Same(Vec3? a, Vec3? b) => a.HasValue == b.HasValue && (!a.HasValue || Hex(a.Value) == Hex(b.Value));

        public static readonly string[] Decors = { "none", "columns", "orbs", "gates", "pyramids" };

        /// <summary>Готовое оформление: набор предметов, который потом можно править в файле.</summary>
        public static List<VenueProp> Decor(string id)
        {
            var props = new List<VenueProp>();
            void Add(string shape, string material, double x, double y, double z, double w, double h, double d, Vec3 color, double turn = 0) =>
                props.Add(new VenueProp { Shape = shape, Material = material, At = new Vec3(x, y, z), Size = new Vec3(w, h, d), Color = color, Turn = turn });
            Vec3 white = new Vec3(1, 1, 1), stone = new Vec3(0.55, 0.55, 0.6);
            foreach (int side in new[] { -1, 1 })
            {
                if (id == "columns")
                    for (int i = 0; i < 4; i++)
                    {
                        double x = side * (3.6 + i * 0.75), z = 2.2 + i * 1.5;
                        Add("column", "matte", x, 1.9, z, 0.42, 4.6, 0.42, stone);
                        Add("column", "light", x, 3.3 - i * 0.35, z, 0.46, 0.07, 0.46, white);
                    }
                else if (id == "orbs")
                    for (int i = 0; i < 7; i++) Add("ball", "light", side * (2.9 + i * 0.62), 3.7 + 0.55 * Math.Sin(i * 1.9), 1.6 + i * 1.05, 0.34 + i % 3 * 0.12, 0.34 + i % 3 * 0.12, 0.34 + i % 3 * 0.12, white);
                else if (id == "pyramids")
                    for (int i = 0; i < 3; i++) Add("cone", i == 1 ? "metal" : "matte", side * (3.9 + i * 1.3), 0.6 + i * 0.35, 3.1 + i * 1.7, 1.2 + i * 0.5, 1.7 + i * 0.7, 1.2, stone);
                else if (id == "gates")
                    for (int i = 0; i < 3; i++) Add("box", "light", side * (3.4 + i * 0.9), 2.1 + i * 0.35, 3 + i * 2.2, 0.09, 4.6 + i * 0.7, 0.09, white);
            }
            if (id == "gates") for (int i = 0; i < 3; i++) Add("box", "light", 0, 4.4 + i * 0.7, 3 + i * 2.2, 6.8 + i * 1.8, 0.09, 0.09, white);
            return props;
        }

        /// <summary>Какое готовое оформление стоит; own — предметы изменены в файле.</summary>
        public string DecorId => Decors.FirstOrDefault(d => new VenueTheme { Name = "x", Props = Decor(d) }.Write() == new VenueTheme { Name = "x", Props = Props }.Write()) ?? "own";
    }

    /// <summary>Каталог своих площадок: один файл — одна площадка.</summary>
    public sealed class VenueThemes
    {
        public const int MaxThemes = 60;
        public string Folder { get; }
        public List<string> Problems { get; } = new List<string>();
        private readonly Dictionary<string, VenueTheme> themes = new Dictionary<string, VenueTheme>();

        public VenueThemes(string folder) { Folder = folder ?? throw new ArgumentNullException(nameof(folder)); Load(); }

        /// <summary>Готовые площадки и свои по имени файла.</summary>
        public List<string> Ids => StageModel.Venues.Concat(themes.Keys.OrderBy(k => k, StringComparer.Ordinal)).ToList();
        public List<string> Own => themes.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        public VenueTheme Find(string id) => id != null && themes.TryGetValue(id, out VenueTheme t) ? t : null;
        /// <summary>Файл площадки могли удалить: тогда играем на арене.</summary>
        public string BaseOf(string id) => Find(id)?.Base ?? (id == StageModel.RecordRoom || StageModel.Venues.Contains(id) ? id : "arena");

        public void Load()
        {
            themes.Clear();
            Problems.Clear();
            if (!Directory.Exists(Folder)) return;
            foreach (string file in Directory.GetFiles(Folder, "*.json").OrderBy(f => f, StringComparer.Ordinal).Take(MaxThemes))
                try
                {
                    string stem = Path.GetFileNameWithoutExtension(file);
                    if (new FileInfo(file).Length > 1000000) throw new IOException("файл слишком велик");
                    if (VenueTheme.IsStem(stem)) themes[VenueTheme.Prefix + stem] = VenueTheme.Parse(File.ReadAllText(file, Encoding.UTF8));
                }
                catch (Exception ex) when (ex is JsonFormatException || ex is IOException || ex is UnauthorizedAccessException) { Problems.Add(Path.GetFileName(file) + ": " + ex.Message); }
        }

        public string Add(VenueTheme theme)
        {
            string id;
            int n = 1;
            do id = VenueTheme.Prefix + "venue-" + n++; while (File.Exists(FileOf(id)));
            Save(id, theme);
            return id;
        }

        public void Save(string id, VenueTheme theme)
        {
            VenueTheme.Parse(theme.Write()); // негодную площадку не записываем
            Directory.CreateDirectory(Folder);
            string path = FileOf(id), temp = path + ".tmp";
            File.WriteAllText(temp, theme.Write(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            themes[id] = theme;
        }

        public void Delete(string id) { File.Delete(FileOf(id)); themes.Remove(id); }

        private string FileOf(string id)
        {
            string stem = id.StartsWith(VenueTheme.Prefix, StringComparison.Ordinal) ? id.Substring(VenueTheme.Prefix.Length) : "";
            if (!VenueTheme.IsStem(stem)) throw new ArgumentException("Недопустимое имя площадки.");
            return Path.Combine(Folder, stem + ".json");
        }
    }

    /// <summary>Движение и вспышки прожекторов. Всё вычисляется от доли такта, поэтому на паузе свет замирает.</summary>
    public static class LightShow
    {
        public static readonly string[] Styles = { "wave", "sweep", "pulse", "calm", "auto" };
        /// <summary>Больше трёх вспышек в секунду опасно для людей со светочувствительностью.</summary>
        public const double MaxFlashes = 3;

        public struct State { public double Pitch, Yaw, Power, Flash; public bool Second; }

        /// <summary>Вспышка в начале доли; в быстрой музыке — через долю.</summary>
        public static double FlashAt(double beat, double bpm)
        {
            double step = Step(bpm);
            return Math.Pow(1 - (beat / step - Math.Floor(beat / step)), 3);
        }

        private static double Step(double bpm) { double step = 1; while (bpm / 60 / step > MaxFlashes) step *= 2; return step; }

        /// <summary>В режиме auto рисунок меняется каждые восемь тактов.</summary>
        public static string StyleAt(string style, double beat) => style == "auto" ? Styles[(int)(Math.Floor(Math.Max(0, beat) / 32) % 3)] : style;

        public static State At(string style, double beat, int index, int count, double bpm)
        {
            style = StyleAt(style, beat);
            double side = index < count / 2 ? -1 : 1, slow = beat % 16 / 16 * Math.PI * 2, step = Step(bpm), hit = FlashAt(beat, bpm);
            bool second = (index + (int)Math.Floor(beat / 4)) % 2 != 0;
            switch (style)
            {
                case "sweep": // все лучи идут вместе, как стрелка
                    return new State { Pitch = 6 * Math.Cos(slow * 2), Yaw = 30 * Math.Sin(slow), Power = 1, Flash = hit * 0.6, Second = second };
                case "pulse": // лучи стоят веером, загорается то одна половина, то другая
                    bool turn = (index + (int)Math.Floor(beat / step)) % 2 == 0;
                    return new State { Pitch = -4, Yaw = side * 9, Power = turn ? 0.7 + 0.6 * hit : 0.25, Flash = turn ? hit : 0, Second = index % 2 == 1 };
                case "calm":
                    return new State { Pitch = 3 * Math.Sin(slow + index), Yaw = 5 * Math.Sin(slow + index * 0.8), Power = 0.7, Flash = 0, Second = index % 2 == 1 };
                default:
                    return new State { Pitch = Math.Sin(slow * 2 + index * 0.9) * 13, Yaw = side * Math.Sin(slow + index * 0.5) * 24, Power = 1, Flash = hit, Second = second };
            }
        }
    }
}
