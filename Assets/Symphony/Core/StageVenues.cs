using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Точка света: огонёк в зале, свеча или пылинка в луче.</summary>
    public struct LightPoint
    {
        public Vec3 Position, Color;
        public double Size, Phase, Sway;
    }

    /// <summary>Прожектор: откуда светит, куда и насколько широко.</summary>
    public struct Beam
    {
        public Vec3 Position, Direction;
        public double Length, Radius;
        public bool Moving;
    }

    /// <summary>Площадки. Сцена поднята над залом: игрок видит людей поверх её края.</summary>
    public static partial class StageModel
    {
        public static readonly string[] Venues = { "arena", "hall", "studio", "park" };
        /// <summary>Комната звукозаписи: открывается вместе со студией, среди площадок для концерта её нет.</summary>
        public const string RecordRoom = "record";
        public const double DeckHeight = -0.2, HouseFloor = -0.95, CrowdRadius = 6.9;
        private const double DeckRadius = 5.9;

        /// <summary>Неподвижная часть площадки. Люди строятся отдельно, потому что движутся.</summary>
        public static List<ModelPart> Venue(string id = "arena")
        {
            switch (id)
            {
                case "arena": return Arena();
                case "hall": return Hall();
                case "studio": return Studio();
                case "park": return Park();
                case RecordRoom: return ControlRoom();
                default: throw new ArgumentException("Неизвестная площадка " + id + ".");
            }
        }

        private static void AddDeck(List<ModelPart> parts, Finish floor, Finish riser)
        {
            parts.Add(Part("deck", floor, new Vec3(0, DeckHeight, 0), MeshData.Lathe(new[,] { { DeckRadius, 0 }, { 0, 0 } }, 96)));
            parts.Add(Part("deck-side", Finish.Dark, new Vec3(0, DeckHeight, 0), MeshData.Lathe(new[,] { { DeckRadius, HouseFloor - DeckHeight }, { DeckRadius, 0 } }, 96)));
            parts.Add(Part("riser", riser, new Vec3(0, 0, 0.5), MeshData.Smooth(new[,] { { 2.3, DeckHeight }, { 2.3, -0.035 }, { 2.295, -0.012 }, { 2.275, -0.002 }, { 2.24, 0 }, { 0, 0 } }, 96)));
            parts.Add(Part("riser-light", Finish.Glow, new Vec3(0, 0, 0.5), MeshData.Lathe(new[,] { { 2.3, -0.105 }, { 2.312, -0.1 }, { 2.312, -0.08 }, { 2.3, -0.075 } }, 96)));
            AddRug(parts);
        }

        /// <summary>Ковёр под установкой с тремя кольцами узора.</summary>
        private static void AddRug(List<ModelPart> parts)
        {
            void Ring(double outer, double inner, Vec3 tint) => parts.Add(Part("rug", Finish.Cloth, new Vec3(0, 0.004, 0.62), MeshData.Lathe(new[,] { { outer, 0 }, { inner, 0 } }, 72), null, tint));
            Vec3 wine = new Vec3(0.16, 0.03, 0.055), gold = new Vec3(0.42, 0.27, 0.09), night = new Vec3(0.035, 0.035, 0.085);
            parts.Add(Part("rug-edge", Finish.Cloth, new Vec3(0, 0, 0.62), MeshData.Lathe(new[,] { { 1.36, 0 }, { 1.36, 0.004 } }, 72), null, wine));
            Ring(1.36, 1.22, wine); Ring(1.22, 1.19, gold); Ring(1.19, 0.86, night); Ring(0.86, 0.83, gold); Ring(0.83, 0, wine);
        }

        private static void AddSpeaker(List<ModelPart> parts, Vec3 at, double width, double height, double turn)
        {
            MeshData Mesh(MeshData m) => m.Turned(turn);
            double c = Math.Cos(turn), s = Math.Sin(turn);
            Vec3 Local(double x, double y, double z) => at + new Vec3(x * c - z * s, y, -x * s - z * c);
            var face = new Vec3(-s, 0, -c);
            parts.Add(Part("speaker", Finish.Rubber, Local(0, height / 2, 0), Mesh(MeshData.Bevel(width, height, width * 0.72, 0.03))));
            double big = width * 0.36;
            void Cone(double y, double r)
            {
                Vec3 p = Local(0, y, width * 0.36);
                parts.Add(Part("speaker-ring", Finish.Metal, p, MeshData.Smooth(new[,] { { r * 1.1, 0 }, { r * 1.1, 0.012 }, { r * 1.02, 0.018 }, { r, 0.008 } }, 40), face));
                parts.Add(Part("speaker-cone", Finish.Dark, p, MeshData.Smooth(new[,] { { r, 0.008 }, { r * 0.92, 0.014 }, { r * 0.84, 0.006 }, { r * 0.34, 0.001 }, { r * 0.3, 0.012 }, { 0, 0.02 } }, 40), face));
            }
            Cone(height * 0.36, big);
            Cone(height * 0.8, big * 0.42);
        }

        private static readonly (double R, double Y)[] Tiers = { (11.6, 0.0), (12.5, 0.55), (13.4, 1.1), (14.3, 1.65), (15.2, 2.2) };

        private static List<ModelPart> Arena()
        {
            var parts = new List<ModelPart>();
            AddDeck(parts, Finish.Floor, Finish.Dark);
            parts.Add(Part("house", Finish.Dark, new Vec3(0, HouseFloor, 0), MeshData.Lathe(new[,] { { 11.6, 0 }, { DeckRadius, 0 } }, 72)));
            // Трибуны ступенями; профиль идёт сверху вниз, поэтому грани смотрят на сцену.
            var steps = new List<(double, double)> { (17, 2.75), (16.1, 2.75) };
            foreach ((double r, double y) in Tiers.Reverse()) { steps.Add((r + 0.9, y)); steps.Add((r, y)); }
            steps.Add((11.6, HouseFloor));
            var profile = new double[steps.Count, 2];
            for (int i = 0; i < steps.Count; i++) { profile[i, 0] = steps[i].Item1; profile[i, 1] = steps[i].Item2; }
            parts.Add(Part("stands", Finish.Dark, new Vec3(0, 0, 0), MeshData.Arc(profile, 1.35, 64)));
            parts.Add(Part("stands-light", Finish.Glow, new Vec3(0, 0, 0), MeshData.Arc(new[,] { { 11.57, 0.0 }, { 11.57, -0.04 } }, 1.35, 64)));
            AddFarCrowd(parts, Tiers.Select(t => (t.R + 0.45, t.Y)), 1.05, 0.052, ArenaCloth);
            // Светодиодный экран над трибунами и ободок под ним.
            parts.Add(Part("screen", Finish.Screen, new Vec3(0, 0, 0), MeshData.Arc(new[,] { { 16.4, 7.2 }, { 16.4, 3.85 } }, 0.62, 48)));
            parts.Add(Part("screen-frame", Finish.Rubber, new Vec3(0, 0, 0), MeshData.Arc(new[,] { { 16.35, 7.35 }, { 16.35, 7.2 } }, 0.63, 48)));
            parts.Add(Part("screen-frame", Finish.Rubber, new Vec3(0, 0, 0), MeshData.Arc(new[,] { { 16.35, 3.85 }, { 16.35, 3.7 } }, 0.63, 48)));
            foreach (double y in new[] { 3.4, 5.4 })
                foreach (int side in new[] { -1, 1 })
                    parts.Add(Part("wall-light", Finish.Glow, new Vec3(0, 0, 0), SideArc(16.6, y, y - 0.06, side), null, new Vec3(0.7, 0.7, 0.7)));
            // Световые башни в проходах: на них стоят прожекторы.
            foreach (Beam b in Beams("arena"))
            {
                double top = b.Position.Y - 0.18;
                foreach (double dx in new[] { -0.13, 0.13 }) foreach (double dz in new[] { -0.13, 0.13 })
                    parts.Add(Thin("tower", Finish.Metal, new Vec3(b.Position.X + dx, HouseFloor, b.Position.Z + dz), new Vec3(b.Position.X + dx, top, b.Position.Z + dz), 0.018, 0.018, 6));
                for (int k = 0; k < 11; k++)
                    parts.Add(Thin("tower-brace", Finish.Metal, new Vec3(b.Position.X + (k % 2 == 0 ? -0.13 : 0.13), HouseFloor + k * 0.42, b.Position.Z - 0.13), new Vec3(b.Position.X + (k % 2 == 0 ? 0.13 : -0.13), HouseFloor + (k + 1) * 0.42, b.Position.Z - 0.13), 0.01, 0.01, 6));
                parts.Add(Part("tower-light", Finish.Glow, new Vec3(b.Position.X, (top + HouseFloor) / 2 + 0.7, b.Position.Z), MeshData.Bevel(0.05, top - HouseFloor - 1.5, 0.05, 0.008)));
                parts.Add(Part("tower-top", Finish.Rubber, new Vec3(b.Position.X, top, b.Position.Z), MeshData.Bevel(0.42, 0.06, 0.42, 0.012)));
            }
            foreach (int side in new[] { -1, 1 })
            {
                for (int k = 0; k < 3; k++) AddSpeaker(parts, new Vec3(side * 4.25, DeckHeight + k * 0.98, 3.75 + k * 0.05), 1.0, 0.95, side * 0.6);
            }
            AddBackline(parts, "arena");
            for (int i = -8; i <= 8; i++) // рампа
            {
                double a = i * 0.11;
                parts.Add(Part("footlight", Finish.Glow, new Vec3(Math.Sin(a) * 5.8, DeckHeight + 0.025, Math.Cos(a) * 5.8), MeshData.Sphere(0.028, 10, 6)));
            }
            return parts;
        }

        /// <summary>Боковые отрезки дуги за пределами экрана.</summary>
        private static MeshData SideArc(double r, double top, double low, int side) => MeshData.Arc(new[,] { { r, top }, { r, low } }, 0.33, 16).Turned(side * 1.0);

        /// <summary>Дальние зрители: голова и плечи без деталей, которых с такого расстояния не видно.</summary>
        private static void AddFarCrowd(List<ModelPart> parts, IEnumerable<(double R, double Y)> rows, double half, double step, Vec3[] cloth)
        {
            var random = new SeededRandom(29);
            foreach ((double r, double y) in rows)
                for (double a = -half; a <= half; a += step)
                {
                    if (random.Next() < 0.12) continue;
                    double turn = a + (random.Next() - 0.5) * 0.02, h = 0.95 + random.Next() * 0.2;
                    var at = new Vec3(Math.Sin(turn) * r, y, Math.Cos(turn) * r);
                    Look look = RandomLook(random, cloth);
                    int first = parts.Count;
                    parts.Add(Part("far", Finish.Cloth, at, MeshData.Smooth(new[,] { { 0.17, 0 }, { 0.2, h * 0.55 }, { 0.17, h * 0.7 }, { 0.06, h * 0.79 }, { 0, h * 0.8 } }, 6).Scaled(1, 1, 0.65).Turned(turn), null, look.Top * 0.7));
                    parts.Add(Part("far-head", Finish.Cloth, at + new Vec3(0, h * 0.93, 0), MeshData.Sphere(1, 6, 4).Scaled(0.082, 0.11, 0.09), null, look.Skin * 0.7));
                    parts.Add(Part("far-hair", Finish.Cloth, at + new Vec3(Math.Sin(turn) * 0.025, h * 0.93 + 0.032, Math.Cos(turn) * 0.025), MeshData.Sphere(1, 6, 3).Scaled(0.09, 0.1, 0.095), null, look.Hair));
                    // Рост 1,2 от высоты шеи даёт плечи там же, где у ближних зрителей.
                    double size = h * 1.05;
                    var body = new Body { Feet = at, Height = size, Turn = turn };
                    bool up = cloth == ArenaCloth && random.Next() < 0.3;
                    if (up)
                        foreach (int side in new[] { -1, 1 })
                            parts.Add(Thin("far-arm" + (side < 0 ? "-left" : "-right"), Finish.Cloth, body.At(side * 0.15, 0.68, 0), body.At(side * 0.21, 1.03, 0.05), 0.045, 0.035, 5, look.Top * 0.7));
                    Enliven(parts, first, body, -0.1, up ? Pose.Raised : Pose.Rest, true);
                }
        }

        /// <summary>Классический зал: орган, ложи с позолотой, люстры и кресла.</summary>
        private static List<ModelPart> Hall()
        {
            var parts = new List<ModelPart>();
            var cream = new Vec3(0.5, 0.4, 0.29);
            var velvet = new Vec3(0.3, 0.025, 0.045);
            AddDeck(parts, Finish.Parquet, Finish.Wood);
            parts.Add(Part("house", Finish.Cloth, new Vec3(0, HouseFloor, 0), MeshData.Lathe(new[,] { { 15.5, 0 }, { DeckRadius, 0 } }, 72), null, new Vec3(0.13, 0.03, 0.035)));
            // Стена: панели и пилястры с золотыми капителями.
            parts.Add(Part("wall", Finish.Cloth, new Vec3(0, 0, 0), MeshData.Arc(new[,] { { 15.4, 9 }, { 15.4, HouseFloor } }, 1.45, 72), null, cream * 0.75));
            for (int i = -7; i <= 7; i++)
            {
                double a = i * 0.185, c = Math.Cos(a), s = Math.Sin(a);
                if (Math.Abs(i) < 2) continue; // место органа
                parts.Add(Part("pilaster", Finish.Cloth, new Vec3(s * 15.2, 3.5, c * 15.2), MeshData.Bevel(0.5, 9, 0.3, 0.05).Turned(a), null, cream));
                parts.Add(Part("capital", Finish.Gold, new Vec3(s * 15.1, 6.2, c * 15.1), MeshData.Bevel(0.66, 0.35, 0.4, 0.09).Turned(a)));
            }
            // Две ложи: тумба с позолотой, над ней зрители.
            foreach (double y in new[] { 1.15, 3.45 })
            {
                parts.Add(Part("balcony", Finish.Cloth, new Vec3(0, y, 0), MeshData.Arc(new[,] { { 14.6, 0 }, { 13.2, 0 }, { 13.05, -0.05 }, { 12.98, -0.3 }, { 13.12, -0.62 }, { 13.4, -0.75 }, { 15.4, -0.78 } }, 1.4, 72), null, cream * 1.15));
                parts.Add(Part("balcony-rail", Finish.Gold, new Vec3(0, y, 0), MeshData.Arc(new[,] { { 13.24, 0.02 }, { 13.2, 0.07 }, { 13.02, 0.07 }, { 12.98, 0.03 }, { 13.0, -0.04 } }, 1.4, 72)));
                parts.Add(Part("balcony-trim", Finish.Gold, new Vec3(0, y, 0), MeshData.Arc(new[,] { { 13.1, -0.58 }, { 13.05, -0.61 }, { 13.12, -0.67 } }, 1.4, 72)));
                for (int i = -17; i <= 17; i++)
                {
                    double a = i * 0.078;
                    parts.Add(Part("rosette", Finish.Gold, new Vec3(Math.Sin(a) * 12.98, y - 0.31, Math.Cos(a) * 12.98), MeshData.Sphere(0.085, 10, 6).Scaled(1, 1, 0.4).Turned(a)));
                    if (i % 4 == 0) parts.Add(Part("sconce", Finish.Glow, new Vec3(Math.Sin(a) * 12.9, y - 0.02, Math.Cos(a) * 12.9), MeshData.Sphere(0.055, 12, 8)));
                }
            }
            AddFarCrowd(parts, new[] { (13.75, 0.75), (13.75, 3.05) }, 1.1, 0.062, HallCloth);
            // Орган в центре: трубы стоят волной, самые высокие по краям групп.
            for (int i = -10; i <= 10; i++)
            {
                double x = i * 0.27, wave = 0.5 + 0.5 * Math.Cos(i * Math.PI / 5), height = 2.2 + wave * 1.7, r = 0.1 + wave * 0.02, z = 12.75 - wave * 0.12;
                parts.Add(Part("organ-pipe", i % 5 == 0 ? Finish.Gold : Finish.Metal, new Vec3(x, 3.6, z), MeshData.Smooth(new[,] { { 0, 0 }, { 0.025, 0.02 }, { r, 0.42 }, { r, height }, { r * 0.86, height + 0.01 }, { 0, height - 0.05 } }, 18)));
                parts.Add(Part("organ-mouth", Finish.Rubber, new Vec3(x, 4.1, z - r), MeshData.Bevel(r * 1.1, 0.09, 0.02, 0.006)));
            }
            parts.Add(Part("organ-case", Finish.Wood, new Vec3(0, 3.35, 12.85), MeshData.Bevel(6.4, 0.5, 0.7, 0.08)));
            foreach (int side in new[] { -1, 1 }) parts.Add(Part("organ-tower", Finish.Wood, new Vec3(side * 3.15, 5.0, 12.85), MeshData.Bevel(0.32, 4.2, 0.6, 0.06)));
            // Люстры: ярусы рожков вокруг золотого стержня.
            foreach (double x in new[] { -3.6, 3.6 })
            {
                var at = new Vec3(x, 4.05, 9.3);
                parts.Add(Part("chandelier", Finish.Gold, at, MeshData.Smooth(new[,] { { 0, -0.42 }, { 0.05, -0.38 }, { 0.12, -0.26 }, { 0.05, -0.14 }, { 0.09, 0.05 }, { 0.03, 0.2 }, { 0.02, 4 }, { 0, 4 } }, 20)));
                for (int tier = 0; tier < 2; tier++)
                    for (int k = 0; k < 10 - tier * 4; k++)
                    {
                        double a = 2 * Math.PI * k / (10 - tier * 4), r = 0.78 - tier * 0.33;
                        Vec3 cup = at + new Vec3(Math.Cos(a) * r, tier * 0.36, Math.Sin(a) * r);
                        parts.Add(Tube("chandelier-arm", Finish.Gold, at + new Vec3(0, tier * 0.36 - 0.15, 0), cup + new Vec3(0, -0.03, 0), 0.012, 0.009, 6));
                        parts.Add(Part("candle", Finish.Glow, cup, MeshData.Sphere(0.045, 10, 8).Scaled(0.7, 1.5, 0.7)));
                    }
            }
            AddBackline(parts, "hall");
            // Кресла стоят там же, где сидят зрители.
            for (int row = 0; row < 5; row++)
            {
                int count = 11 + row * 2;
                for (int i = 0; i < count; i++)
                {
                    double a = (i - (count - 1) / 2.0) * 0.098, r = CrowdRadius + row * 0.95 + 0.17;
                    var at = new Vec3(Math.Sin(a) * r, HouseFloor + row * 0.16, Math.Cos(a) * r);
                    parts.Add(Part("seat-back", Finish.Cloth, at + new Vec3(0, 0.62, 0), MeshData.Bevel(0.52, 0.78, 0.09, 0.035).Turned(a), null, velvet));
                    parts.Add(Part("seat-trim", Finish.Gold, at + new Vec3(0, 1.02, 0), MeshData.Bevel(0.5, 0.028, 0.06, 0.008).Turned(a)));
                }
                parts.Add(Part("row", Finish.Cloth, new Vec3(0, HouseFloor + row * 0.16, 0), MeshData.Arc(new[,] { { CrowdRadius + row * 0.95 + 0.5, 0 }, { CrowdRadius + row * 0.95 - 0.45, 0 }, { CrowdRadius + row * 0.95 - 0.45, -0.17 } }, 1.1, 48), null, new Vec3(0.13, 0.03, 0.035)));
            }
            return parts;
        }

        /// <summary>Учебная студия: акустические клинья, окно аппаратной, усилитель, гитары и растение.</summary>
        private static List<ModelPart> Studio()
        {
            Vec3 wall = new Vec3(0.13, 0.15, 0.19);
            var parts = new List<ModelPart>
            {
                Part("floor", Finish.Parquet, new Vec3(0, -0.03, 1.4), MeshData.Box(7.2, 0.06, 7.4)),
                Part("wall-back", Finish.Cloth, new Vec3(0, 1.6, 4.9), MeshData.Box(7.2, 3.3, 0.1), null, wall),
                Part("wall-left", Finish.Cloth, new Vec3(-3.6, 1.6, 1.4), MeshData.Box(0.1, 3.3, 7.4), null, wall),
                Part("wall-right", Finish.Cloth, new Vec3(3.6, 1.6, 1.4), MeshData.Box(0.1, 3.3, 7.4), null, wall),
                Part("skirting", Finish.Wood, new Vec3(0, 0.06, 4.83), MeshData.Bevel(7.1, 0.12, 0.03, 0.008)),
                Part("strip", Finish.Glow, new Vec3(0, 3.05, 4.8), MeshData.Bevel(7.0, 0.03, 0.03, 0.006)),
                Part("glass", Finish.Metal, new Vec3(0, 1.55, 4.84), MeshData.Box(2.5, 1.0, 0.02), null, new Vec3(0.12, 0.17, 0.22)),
                Part("sign", Finish.Glow, new Vec3(2.55, 2.0, 4.78), MeshData.Smooth(new[,] { { 0.3, -0.012 }, { 0.324, 0 }, { 0.3, 0.012 }, { 0.276, 0 }, { 0.3, -0.012 } }, 48), new Vec3(0, 0, -1), new Vec3(2.2, 0.55, 1.4)),
                Tube("sign", Finish.Glow, new Vec3(2.44, 2.16, 4.78), new Vec3(2.54, 1.86, 4.78), 0.011, 0.011, 8), Tube("sign", Finish.Glow, new Vec3(2.66, 2.16, 4.78), new Vec3(2.56, 1.86, 4.78), 0.011, 0.011, 8)
            };
            AddRug(parts);
            foreach (double y in new[] { 1.02, 2.08 }) parts.Add(Part("window-frame", Finish.Wood, new Vec3(0, y, 4.82), MeshData.Bevel(2.66, 0.08, 0.1, 0.014)));
            foreach (double x in new[] { -1.29, 1.29 }) parts.Add(Part("window-frame", Finish.Wood, new Vec3(x, 1.55, 4.82), MeshData.Bevel(0.08, 1.14, 0.1, 0.014)));
            for (int row = 0; row < 4; row++) // клинья в шахматном порядке
                foreach (int side in new[] { -1, 1 })
                {
                    for (int k = 0; k < 7; k++)
                        parts.Add(Part("wedge", Finish.Cloth, new Vec3(side * 3.54, 0.75 + row * 0.56, 0.55 + k * 0.62), MeshData.Lathe(new[,] { { 0.38, 0 }, { 0, 0.16 } }, 4, true), new Vec3(-side, 0, 0), (row + k) % 2 == 0 ? new Vec3(0.05, 0.055, 0.07) : new Vec3(0.12, 0.09, 0.22)));
                    if (side < 0) for (int k = 0; k < 3; k++)
                        parts.Add(Part("wedge", Finish.Cloth, new Vec3(-1.75 - k * 0.62, 0.75 + row * 0.56, 4.84), MeshData.Lathe(new[,] { { 0.38, 0 }, { 0, 0.16 } }, 4, true), new Vec3(0, 0, -1), (row + k) % 2 == 0 ? new Vec3(0.05, 0.055, 0.07) : new Vec3(0.12, 0.09, 0.22)));
                }
            foreach (int side in new[] { -1, 1 })
            {
                parts.Add(Part("monitor-stand", Finish.Metal, new Vec3(side * 1.62, 0, 3.7), MeshData.Smooth(new[,] { { 0.2, 0 }, { 0.2, 0.015 }, { 0.03, 0.03 }, { 0.022, 0.06 }, { 0.022, 1.0 }, { 0.12, 1.01 }, { 0.12, 1.025 }, { 0, 1.025 } }, 28)));
                AddSpeaker(parts, new Vec3(side * 1.62, 1.03, 3.7), 0.32, 0.48, side * 0.3);
                parts.Add(Part("mic-stand", Finish.Metal, new Vec3(side * 0.98, 0.004, 1.45), MeshData.Smooth(new[,] { { 0.13, 0 }, { 0.13, 0.012 }, { 0.014, 0.022 }, { 0.01, 0.05 }, { 0.01, 1.42 }, { 0, 1.42 } }, 20)));
                parts.Add(Tube("mic-boom", Finish.Metal, new Vec3(side * 1.1, 1.36, 1.5), new Vec3(side * 0.62, 1.55, 1.25), 0.007, 0.006, 8));
                parts.Add(Tube("mic", Finish.Rubber, new Vec3(side * 0.62, 1.55, 1.25), new Vec3(side * 0.55, 1.49, 1.2), 0.013, 0.021, 14));
                // Подвесные лампы.
                parts.Add(Tube("lamp-cord", Finish.Rubber, new Vec3(side * 1.25, 3.2, 2.9), new Vec3(side * 1.25, 2.5, 2.9), 0.004, 0.004, 6));
                parts.Add(Part("lamp", Finish.Gold, new Vec3(side * 1.25, 2.3, 2.9), MeshData.Smooth(new[,] { { 0.2, 0 }, { 0.17, 0.08 }, { 0.07, 0.17 }, { 0.02, 0.22 }, { 0, 0.22 } }, 28)));
                parts.Add(Part("bulb", Finish.Glow, new Vec3(side * 1.25, 2.33, 2.9), MeshData.Sphere(0.055, 14, 10), null, new Vec3(1.6, 1.0, 0.45)));
            }
            // Гитарный усилитель и две гитары на стойке.
            AddSpeaker(parts, new Vec3(2.55, 0, 4.2), 0.75, 0.72, 0.35);
            parts.Add(Part("amp-head", Finish.Rubber, new Vec3(2.55, 0.84, 4.2), MeshData.Bevel(0.7, 0.22, 0.3, 0.02).Turned(0.35)));
            for (int i = 0; i < 2; i++)
            {
                var low = new Vec3(-2.45 + i * 0.5, 0.42, 4.35);
                Vec3 tone = i == 0 ? new Vec3(1.7, 1.0, 0.35) : new Vec3(0.35, 0.9, 1.5), lean = new Vec3(0, 1, 0.16);
                MeshData Plate(double r) => MeshData.Smooth(new[,] { { 0, -0.025 }, { r * 0.92, -0.025 }, { r, -0.015 }, { r, 0.015 }, { r * 0.92, 0.025 }, { 0, 0.025 } }, 32);
                var face = new Vec3(0, 0.16, -1);
                parts.Add(Part("guitar", Finish.Wood, low, Plate(0.19), face, tone));
                parts.Add(Part("guitar", Finish.Wood, low + lean * 0.22, Plate(0.14), face, tone));
                parts.Add(Part("guitar-neck", Finish.Wood, low + lean * 0.62 + new Vec3(0, 0, -0.03), MeshData.Bevel(0.05, 0.66, 0.022, 0.005), lean));
                parts.Add(Part("guitar-head", Finish.Wood, low + lean * 1.02 + new Vec3(0, 0, -0.025), MeshData.Bevel(0.08, 0.16, 0.02, 0.005), lean, tone));
                parts.Add(Tube("guitar-stand", Finish.Metal, low + new Vec3(0, -0.4, 0.1), low + new Vec3(0, 0.25, 0.1), 0.011, 0.011, 8));
                foreach (int side in new[] { -1, 1 }) parts.Add(Tube("guitar-stand", Finish.Metal, low + new Vec3(0, -0.25, 0.1), low + new Vec3(side * 0.17, -0.41, -0.05), 0.01, 0.01, 8));
            }
            AddPlant(parts, new Vec3(-3.0, 0, 3.6));
            return parts;
        }

        /// <summary>Растение в кадке.</summary>
        private static void AddPlant(List<ModelPart> parts, Vec3 pot)
        {
            parts.Add(Part("pot", Finish.Cloth, pot, MeshData.Smooth(new[,] { { 0, 0 }, { 0.14, 0.005 }, { 0.2, 0.34 }, { 0.17, 0.36 }, { 0, 0.33 } }, 28), null, new Vec3(0.5, 0.36, 0.2)));
            for (int i = 0; i < 13; i++)
            {
                double a = i * 2.4, lift = 0.55 + i % 4 * 0.16, reach = 0.32 + i % 3 * 0.08;
                Vec3 stem = pot + new Vec3(0, 0.34, 0), leaf = pot + new Vec3(Math.Cos(a) * reach, 0.34 + lift, Math.Sin(a) * reach);
                parts.Add(Tube("stem", Finish.Cloth, stem, leaf, 0.008, 0.005, 6, new Vec3(0.09, 0.2, 0.06)));
                parts.Add(Part("leaf", Finish.Cloth, leaf, MeshData.Sphere(1, 10, 6).Scaled(0.075, 0.17, 0.014), new Vec3(Math.Cos(a) * 0.9, 0.5, Math.Sin(a) * 0.9), new Vec3(0.08, 0.27, 0.09)));
            }
        }

        /// <summary>Вечерний парк: сцена под открытым небом, колесо обозрения, гирлянды, деревья и палатки.</summary>
        private static List<ModelPart> Park()
        {
            var parts = new List<ModelPart>();
            var random = new SeededRandom(83);
            AddDeck(parts, Finish.Parquet, Finish.Wood);
            // Лужайка поднимается от сцены, поэтому задние ряды видны.
            parts.Add(Part("grass", Finish.Cloth, new Vec3(0, 0, 0), MeshData.Lathe(new[,] { { 38.5, -0.3 }, { 10.2, -0.5 }, { 6.7, -0.96 }, { DeckRadius, -0.96 } }, 72), null, new Vec3(0.05, 0.17, 0.035)));
            // Небо полосами: у горизонта закат, выше ночь.
            const int Bands = 30;
            Vec3 low = new Vec3(1.0, 0.36, 0.2), middle = new Vec3(0.3, 0.13, 0.38), top = new Vec3(0.025, 0.035, 0.13);
            for (int i = 0; i < Bands; i++)
            {
                double t = (i + 0.5) / Bands, bottom = -0.5 + 27.0 * i / Bands;
                Vec3 tint = t < 0.3 ? low + (middle - low) * (t / 0.3) : middle + (top - middle) * Math.Min(1, (t - 0.3) / 0.45);
                parts.Add(Part("sky", Finish.Cloth, new Vec3(0, 0, 0), MeshData.Arc(new[,] { { 38, bottom + 27.0 / Bands }, { 38, bottom } }, Math.PI, 48), null, tint));
            }
            foreach ((double r, double height, double step, Vec3 tint) in new[] { (36.0, 3.4, 0.7, new Vec3(0.09, 0.05, 0.12)), (33.0, 1.9, 1.3, new Vec3(0.04, 0.045, 0.07)) })
                for (int i = 0; i < 26; i++) // холмы
                {
                    double a = (i - 12.5) * 0.24, lift = height * (0.62 + 0.38 * Math.Sin(i * step + r));
                    parts.Add(Part("hill", Finish.Cloth, new Vec3(Math.Sin(a) * r, -0.6, Math.Cos(a) * r), MeshData.Sphere(1, 10, 6).Scaled(6.5, lift, 1.6).Turned(a), null, tint));
                }
            Vec3 Around(double angle, double r, double y) => new Vec3(Math.Sin(angle) * r, y, Math.Cos(angle) * r);
            parts.Add(Part("moon", Finish.Cloth, Around(0.12, 35, 8.6), MeshData.Sphere(0.85, 24, 14), null, new Vec3(6, 5.6, 4.6)));
            // Деревья за спинами зрителей.
            for (int i = 0; i < 30; i++)
            {
                double a = (i - 14.5) * 0.105 + (random.Next() - 0.5) * 0.05, r = 17 + random.Next() * 8, height = 2.3 + random.Next() * 1.3;
                if (Math.Abs(a + 0.42) < 0.17) continue; // просвет, в котором видно колесо
                Vec3 foot = Around(a, r, -0.45);
                parts.Add(Tube("trunk", Finish.Wood, foot, foot + new Vec3(0, height * 0.6, 0), 0.16, 0.1, 8));
                for (int k = 0; k < 4; k++)
                {
                    var shift = new Vec3((random.Next() - 0.5) * 1.5, height * 0.62 + k * 0.42, (random.Next() - 0.5) * 1.2);
                    double size = 1.05 - k * 0.14 + random.Next() * 0.3, shade = 0.7 + random.Next() * 0.6;
                    parts.Add(Part("crown", Finish.Cloth, foot + shift, MeshData.Sphere(size, 10, 7).Scaled(1, 0.82, 1), null, new Vec3(0.035, 0.13, 0.04) * shade));
                }
            }
            AddWheel(parts, Around(-0.42, 27, 4.6), 4.3);
            // Столбы с прожекторами и гирлянды между ними.
            List<Vec3> posts = ParkPosts();
            foreach (Vec3 post in posts)
            {
                parts.Add(Tube("post", Finish.Rubber, new Vec3(post.X, -0.7, post.Z), post, 0.06, 0.045, 10));
                parts.Add(Part("post-top", Finish.Metal, post, MeshData.Sphere(0.09, 12, 8)));
            }
            foreach (LightPoint p in Garland(posts))
                parts.Add(Part("garland", Finish.Glow, p.Position, MeshData.Sphere(0.042, 8, 6), null, p.Color));
            for (int i = 0; i + 1 < posts.Count; i++)
                for (int k = 0; k < 12; k++)
                    parts.Add(Thin("garland-wire", Finish.Rubber, Hang(posts[i], posts[i + 1], k / 12.0), Hang(posts[i], posts[i + 1], (k + 1) / 12.0), 0.008, 0.008, 5));
            // Палатки с полосатыми навесами.
            foreach (double a in new[] { -0.72, 0.5, 0.74 })
            {
                Vec3 at = Around(a, 13.2, -0.5);
                Vec3 Local(double x, double y, double z) => at + new Vec3(x * Math.Cos(a) - z * Math.Sin(a), y, -x * Math.Sin(a) - z * Math.Cos(a));
                parts.Add(Part("stall", Finish.Wood, Local(0, 0.5, 0), MeshData.Bevel(2.1, 1.0, 0.8, 0.03).Turned(a)));
                parts.Add(Part("stall-back", Finish.Cloth, Local(0, 1.15, -0.5), MeshData.Box(2.1, 2.3, 0.06).Turned(a), null, new Vec3(0.5, 0.3, 0.16)));
                foreach (int side in new[] { -1, 1 }) parts.Add(Tube("stall-post", Finish.Wood, Local(side * 1.05, 0, 0.45), Local(side * 1.05, 2.05, 0.45), 0.035, 0.035, 8));
                for (int k = 0; k < 7; k++)
                    parts.Add(Part("awning", Finish.Cloth, Local((k - 3) * 0.33, 2.2, 0.05), MeshData.Bevel(0.33, 0.05, 1.5, 0.01).Turned(a), null, k % 2 == 0 ? new Vec3(0.75, 0.12, 0.1) : new Vec3(0.8, 0.74, 0.62)));
                for (int k = 0; k < 3; k++) parts.Add(Part("bulb", Finish.Glow, Local((k - 1) * 0.6, 1.98, 0.5), MeshData.Sphere(0.05, 10, 6), null, new Vec3(1.6, 1.0, 0.45)));
            }
            foreach (int side in new[] { -1, 1 })
                for (int k = 0; k < 2; k++) AddSpeaker(parts, new Vec3(side * 4.25, DeckHeight + k * 0.98, 3.75), 1.0, 0.95, side * 0.6);
            AddBackline(parts, "park");
            return parts;
        }

        private static List<Vec3> ParkPosts() => new[] { -0.78, -0.47, -0.16, 0.16, 0.47, 0.78 }.Select(a => new Vec3(Math.Sin(a) * 11.4, 3.7, Math.Cos(a) * 11.4)).ToList();

        // Провод провисает параболой.
        private static Vec3 Hang(Vec3 a, Vec3 b, double t) => a + (b - a) * t + new Vec3(0, -2.6 * t * (1 - t), 0);

        private static List<LightPoint> Garland(List<Vec3> posts)
        {
            var bulbs = new List<LightPoint>();
            var colors = new[] { new Vec3(1.5, 0.95, 0.4), new Vec3(1.5, 0.45, 0.35), new Vec3(0.45, 1.1, 1.3) };
            for (int i = 0; i + 1 < posts.Count; i++)
                for (int k = 1; k < 12; k++)
                    bulbs.Add(new LightPoint { Position = Hang(posts[i], posts[i + 1], k / 12.0) + new Vec3(0, -0.05, 0), Color = colors[(i * 11 + k) % 3] });
            return bulbs;
        }

        /// <summary>Колесо обозрения вдали: обод, спицы, кабинки и огни.</summary>
        private static void AddWheel(List<ModelPart> parts, Vec3 centre, double radius)
        {
            const int Spokes = 16;
            double turn = Math.Atan2(centre.X, centre.Z);
            Vec3 Rim(int i, double r, double depth) => centre + new Vec3(Math.Cos(i * 2 * Math.PI / Spokes) * r * Math.Cos(turn) + Math.Sin(turn) * depth, Math.Sin(i * 2 * Math.PI / Spokes) * r, -Math.Cos(i * 2 * Math.PI / Spokes) * r * Math.Sin(turn) + Math.Cos(turn) * depth);
            var cabins = new[] { new Vec3(0.7, 0.16, 0.14), new Vec3(0.75, 0.5, 0.12), new Vec3(0.12, 0.4, 0.6) };
            for (int i = 0; i < Spokes; i++)
            {
                parts.Add(Tube("wheel-rim", Finish.Metal, Rim(i, radius, 0), Rim(i + 1, radius, 0), 0.06, 0.06, 6));
                parts.Add(Tube("wheel-rim", Finish.Metal, Rim(i, radius * 0.6, 0), Rim(i + 1, radius * 0.6, 0), 0.035, 0.035, 6));
                parts.Add(Thin("wheel-spoke", Finish.Metal, centre, Rim(i, radius, 0), 0.035, 0.03, 6));
                parts.Add(Part("wheel-cabin", Finish.Cloth, Rim(i, radius, 0) + new Vec3(0, -0.42, 0), MeshData.Bevel(0.52, 0.56, 0.5, 0.1).Turned(turn), null, cabins[i % 3]));
                parts.Add(Part("wheel-light", Finish.Glow, Rim(i, radius, -0.12), MeshData.Sphere(0.09, 8, 6), null, i % 2 == 0 ? new Vec3(1.4, 0.7, 1.2) : new Vec3(1.4, 1.1, 0.5)));
                parts.Add(Part("wheel-light", Finish.Glow, Rim(i, radius * 0.6, -0.12), MeshData.Sphere(0.06, 8, 6), null, new Vec3(1.4, 1.1, 0.5)));
            }
            foreach (int side in new[] { -1, 1 })
                parts.Add(Tube("wheel-leg", Finish.Metal, centre, new Vec3(centre.X + side * 2.1 * Math.Cos(turn), -0.5, centre.Z - side * 2.1 * Math.Sin(turn)), 0.09, 0.12, 8));
            parts.Add(Part("wheel-hub", Finish.Metal, centre, MeshData.Sphere(0.3, 14, 8)));
        }

        /// <summary>Лучи прожекторов: на арене они и в парке движутся в такт, в зале и студии стоят.</summary>
        public static List<Beam> Beams(string venue)
        {
            var beams = new List<Beam>();
            if (venue == "arena")
                foreach (double a in new[] { -0.74, -0.5, -0.25, 0.25, 0.5, 0.74 })
                {
                    var at = new Vec3(Math.Sin(a) * 11.2, 3.75, Math.Cos(a) * 11.2);
                    beams.Add(new Beam { Position = at, Direction = new Vec3(-Math.Sin(a) * 0.55, 0.12, -Math.Cos(a)), Length = 9, Radius = 0.95, Moving = true });
                }
            else if (venue == "park")
                foreach (Vec3 post in ParkPosts())
                    beams.Add(new Beam { Position = post, Direction = new Vec3(-post.X * 0.05, 0.12, -1), Length = 8, Radius = 0.85, Moving = true });
            else if (venue == "hall")
                foreach (double x in new[] { -1.75, 1.55, 2.75 })
                    beams.Add(new Beam { Position = new Vec3(x * 1.9, 6.2, 7.6), Direction = new Vec3(x - x * 1.9, -6.2, 3.3 - 7.6), Length = 7.8, Radius = 1.0 });
            else if (venue == RecordRoom)
                foreach (int side in new[] { -1, 1 })
                    beams.Add(new Beam { Position = new Vec3(side * 1.55, 2.9, 2.3), Direction = new Vec3(side * -0.1, -1, 0.1), Length = 2.6, Radius = 0.8 });
            else
                foreach (int side in new[] { -1, 1 })
                    beams.Add(new Beam { Position = new Vec3(side * 1.25, 2.32, 2.9), Direction = new Vec3(0, -1, 0), Length = 2.3, Radius = 0.95 });
            return beams;
        }

        /// <summary>Огоньки в зале и пылинки в воздухе.</summary>
        public static List<LightPoint> Lights(string venue)
        {
            var points = new List<LightPoint>();
            var random = new SeededRandom(47);
            Vec3 a = venue == "arena" ? new Vec3(0.3, 0.75, 1) : new Vec3(1, 0.7, 0.35), b = venue == "arena" ? new Vec3(0.95, 0.35, 0.9) : new Vec3(1, 0.85, 0.6);
            if (venue == "arena")
                foreach ((double r, double y) in Tiers)
                    for (int i = 0; i < 95; i++)
                    {
                        double turn = (random.Next() - 0.5) * 2.2;
                        points.Add(new LightPoint { Position = new Vec3(Math.Sin(turn) * (r + 0.35), y + 1.05 + random.Next() * 0.3, Math.Cos(turn) * (r + 0.35)), Color = random.Next() < 0.6 ? a : b, Size = 0.05 + random.Next() * 0.04, Phase = random.Next(), Sway = 0.12 });
                    }
            if (venue == "park")
            {
                foreach (LightPoint bulb in Garland(ParkPosts())) points.Add(new LightPoint { Position = bulb.Position, Color = bulb.Color * 0.7, Size = 0.15, Phase = random.Next() });
                for (int i = 0; i < 260; i++) // звёзды выше заката
                {
                    double turn = (random.Next() - 0.5) * 2 * Math.PI, y = 6.5 + random.Next() * 18;
                    points.Add(new LightPoint { Position = new Vec3(Math.Sin(turn) * 36.5, y, Math.Cos(turn) * 36.5), Color = new Vec3(0.8, 0.85, 1) * Math.Min(1, (y - 5) / 8), Size = 0.06 + random.Next() * 0.08, Phase = random.Next() });
                }
            }
            foreach (ModelPart lamp in Venue(venue).Where(p => p.Name == "candle" || p.Name == "sconce" || p.Name == "bulb" || p.Name == "wheel-light" || p.Name == "footlight"))
                points.Add(new LightPoint { Position = lamp.Position, Color = venue == "arena" ? a : new Vec3(1, 0.72, 0.38), Size = lamp.Name == "footlight" ? 0.16 : 0.34, Phase = random.Next() });
            foreach (Beam beam in Beams(venue))
                points.Add(new LightPoint { Position = beam.Position, Color = venue == "arena" ? a : new Vec3(1, 0.8, 0.5), Size = venue == "studio" || venue == RecordRoom ? 0.3 : 0.75, Phase = random.Next() });
            for (int i = 0; i < 90; i++)
                points.Add(new LightPoint { Position = new Vec3((random.Next() - 0.5) * 7, 0.2 + random.Next() * 3, 1.2 + random.Next() * (venue == "studio" || venue == RecordRoom ? 2.4 : 6)), Color = b * 0.22, Size = 0.012 + random.Next() * 0.012, Phase = random.Next(), Sway = 0.35 });
            return points;
        }
    }
}
