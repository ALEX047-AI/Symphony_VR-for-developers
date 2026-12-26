using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Предмет магазина. Меняет вид и звук, но не правила оценки: купить преимущество нельзя.</summary>
    public sealed class Gear
    {
        public string Id = "", Kind = "";
        public int Price;
        /// <summary>Доступен только с премиумом.</summary>
        public bool Premium;
        /// <summary>Цвет, металличность и рисунок поверхности (номер в шейдере сцены).</summary>
        public Vec3 Color = new Vec3(1, 1, 1);
        public double Metallic, Smoothness = 0.8;
        public int Pattern;
        /// <summary>Звук: высота, длительность, доля шума; Electric заменяет корпус электронным тоном.</summary>
        public double Tune = 1, Length = 1, Noise = 1;
        public bool Electric;
        /// <summary>Пропорции корпусов: радиус и глубина.</summary>
        public double Size = 1, Depth = 1;
        /// <summary>Набор цветов: дорожки по инструментам или два цвета света.</summary>
        public Vec3[] Palette = Array.Empty<Vec3>();
    }

    public static class Shop
    {
        public static readonly string[] Kinds = { "drums", "cymbals", "sticks", "notes", "light", "band" };
        public const int StartCoins = 120;

        public static readonly IReadOnlyList<Gear> Items = new[]
        {
            // Первый предмет каждого вида есть у всех.
            Drums("violet", 0, new Vec3(0.1, 0.035, 0.3), 0.55, 4),
            Drums("maple", 200, new Vec3(0.52, 0.27, 0.11), 0, 2, tune: 1.03, length: 1.1, noise: 0.8),
            Drums("ivory", 320, new Vec3(0.78, 0.74, 0.66), 0.05, 4, tune: 1.22, length: 0.8, size: 0.92, depth: 0.85),
            Drums("cherry", 420, new Vec3(0.42, 0.012, 0.03), 0.35, 4, tune: 0.88, length: 1.2, size: 1.05, depth: 1.15),
            Drums("steel", 560, new Vec3(0.62, 0.66, 0.72), 1, 1, tune: 1.1, length: 1.45, noise: 1.3),
            Drums("electro", 700, new Vec3(0.012, 0.014, 0.02), 0.2, 0, tune: 1, length: 0.95, size: 1, depth: 0.42, electric: true),
            Drums("gold", 0, new Vec3(1, 0.62, 0.2), 1, 1, tune: 0.94, length: 1.3, depth: 1.1, premium: true),
            Cymbals("bronze", 0, new Vec3(0.95, 0.64, 0.22)),
            Cymbals("dark", 240, new Vec3(0.3, 0.19, 0.11), tune: 0.8, length: 0.6),
            Cymbals("silver", 320, new Vec3(0.86, 0.9, 0.96), tune: 1.12, length: 1.3),
            Cymbals("electric", 480, new Vec3(0.03, 0.05, 0.07), tune: 1.3, length: 0.45, electric: true),
            Cymbals("rose", 0, new Vec3(0.98, 0.42, 0.4), tune: 0.94, length: 1.5, premium: true),
            Sticks("oak", 0, new Vec3(0.62, 0.29, 0.11), 0),
            Sticks("black", 90, new Vec3(0.02, 0.02, 0.025), 0),
            Sticks("red", 120, new Vec3(0.6, 0.02, 0.03), 0),
            Sticks("chrome", 260, new Vec3(0.8, 0.83, 0.88), 1),
            Sticks("golden", 0, new Vec3(1, 0.66, 0.22), 1, premium: true),
            Colors("notes", "classic", 0),
            Colors("notes", "pastel", 160, 0xFF9E8F, 0x8FD0FF, 0xFFE08F, 0xC7A8FF, 0x9FF0C0, 0xFFA8D8, 0xE4EEFF),
            Colors("notes", "ember", 220, 0xFF3B1F, 0xFFB020, 0xFFE95C, 0xFF7A2E, 0xFFF6D0, 0xD9268A, 0xFFFFFF),
            Colors("notes", "ocean", 220, 0x2563FF, 0x22D3EE, 0xB8F7FF, 0x6D5BFF, 0x3DFFB5, 0x1FA2A8, 0xF0FFFF),
            Colors("light", "house", 0),
            Colors("light", "sunset", 180, 0xFF6A2B, 0xFF2D78),
            Colors("light", "emerald", 180, 0x19E68C, 0x2BB7FF),
            Colors("light", "ruby", 240, 0xFF2030, 0xFFB060),
            Premium(Colors("light", "aurora", 0, 0x39FFB0, 0xB44DFF)),
            Colors("band", "duo", 0),
            Colors("band", "dancers", 260),
            Colors("band", "strings", 300),
            Colors("band", "folk", 340),
            Colors("band", "brass", 380),
            Premium(Colors("band", "orchestra", 0))
        };

        private static Gear Drums(string id, int price, Vec3 color, double metallic, int pattern, double tune = 1, double length = 1, double noise = 1, double size = 1, double depth = 1, bool electric = false, bool premium = false) =>
            new Gear { Id = id, Kind = "drums", Price = price, Color = color, Metallic = metallic, Smoothness = 0.88, Pattern = pattern, Tune = tune, Length = length, Noise = noise, Size = size, Depth = depth, Electric = electric, Premium = premium };
        private static Gear Cymbals(string id, int price, Vec3 color, double tune = 1, double length = 1, bool electric = false, bool premium = false) =>
            new Gear { Id = id, Kind = "cymbals", Price = price, Color = color, Metallic = electric ? 0.2 : 1, Smoothness = 0.74, Pattern = electric ? 0 : 1, Tune = tune, Length = length, Electric = electric, Premium = premium };
        private static Gear Sticks(string id, int price, Vec3 color, double metallic, bool premium = false) =>
            new Gear { Id = id, Kind = "sticks", Price = price, Color = color, Metallic = metallic, Smoothness = metallic > 0 ? 0.85 : 0.6, Pattern = id == "oak" ? 2 : 0, Premium = premium };
        private static Gear Colors(string kind, string id, int price, params int[] palette) =>
            new Gear { Id = id, Kind = kind, Price = price, Palette = palette.Select(c => new Vec3((c >> 16) / 255.0, (c >> 8 & 255) / 255.0, (c & 255) / 255.0)).ToArray() };
        private static Gear Premium(Gear gear) { gear.Premium = true; return gear; }

        public static IEnumerable<Gear> Of(string kind) => Items.Where(g => g.Kind == kind);
        public static Gear Find(string kind, string id) => Items.FirstOrDefault(g => g.Kind == kind && g.Id == id) ?? Of(kind).First();
    }

    public enum BuyResult { Done, AlreadyOwned, NotEnough, NeedsPremium }

    /// <summary>Монеты за игру, купленные предметы и то, что сейчас стоит на сцене.</summary>
    public sealed class Wardrobe
    {
        public int Coins { get; private set; } = Shop.StartCoins;
        /// <summary>Пробный премиум. Включается проверочной покупкой: деньги не списываются и карта не запрашивается.</summary>
        public bool Premium { get; set; }
        private readonly HashSet<string> owned = new HashSet<string>();
        private readonly Dictionary<string, string> equipped = new Dictionary<string, string>();

        private static string Key(Gear gear) => gear.Kind + "/" + gear.Id;

        public bool Owns(Gear gear) => gear.Premium ? Premium : gear.Price == 0 || owned.Contains(Key(gear));

        /// <summary>Предмет премиума после его отключения сам заменяется обычным.</summary>
        public Gear Equipped(string kind)
        {
            Gear gear = Shop.Find(kind, equipped.TryGetValue(kind, out string id) ? id : "");
            return Owns(gear) ? gear : Shop.Of(kind).First();
        }

        public bool Equip(Gear gear)
        {
            if (!Owns(gear)) return false;
            equipped[gear.Kind] = gear.Id;
            return true;
        }

        public BuyResult Buy(Gear gear)
        {
            if (gear.Premium && !Premium) return BuyResult.NeedsPremium;
            if (Owns(gear)) return BuyResult.AlreadyOwned;
            if (Coins < gear.Price) return BuyResult.NotEnough;
            Coins -= gear.Price;
            owned.Add(Key(gear));
            return BuyResult.Done;
        }

        /// <summary>
        /// Награда за исполнение: растёт с точностью и числом сыгранных нот, поэтому пустое прохождение ничего не даёт.
        /// Премиум добавляет половину.
        /// </summary>
        public static int Reward(SessionReport r, bool premium)
        {
            int hits = r.Perfect + r.Good;
            if (r.Accuracy < 0.3 || hits < 8) return 0;
            double coins = 5 + r.Accuracy * r.Accuracy * Math.Min(60, hits / 5.0) + (r.Rank == "S" ? 15 : r.Rank == "A" ? 8 : 0);
            return (int)Math.Round(premium ? coins * 1.5 : coins);
        }

        public void Add(int coins) => Coins = Math.Min(999999, Coins + Math.Max(0, coins));

        public Dictionary<string, object> Write() => new Dictionary<string, object>
        {
            ["coins"] = Coins, ["premium"] = Premium, ["owned"] = owned.OrderBy(k => k, StringComparer.Ordinal).Cast<object>().ToList(),
            ["equipped"] = equipped.ToDictionary(p => p.Key, p => (object)p.Value)
        };

        public static Wardrobe Parse(Dictionary<string, object> o)
        {
            var w = new Wardrobe { Coins = Math.Max(0, Math.Min(999999, Json.Int(o, "coins", Shop.StartCoins))), Premium = Json.Bool(o, "premium", false) };
            foreach (string key in Json.Arr(o, "owned").OfType<string>()) if (Shop.Items.Any(g => Key(g) == key)) w.owned.Add(key);
            if (o.TryGetValue("equipped", out object value) && value is Dictionary<string, object> set)
                foreach (KeyValuePair<string, object> pair in set)
                    if (pair.Value is string id && Shop.Items.Any(g => g.Kind == pair.Key && g.Id == id)) w.equipped[pair.Key] = id;
            return w;
        }
    }
}
