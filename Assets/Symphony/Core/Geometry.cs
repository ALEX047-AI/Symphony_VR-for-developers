using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Сетка без зависимости от движка: проверяется тестами и экспортируется в OBJ.</summary>
    public sealed class MeshData
    {
        public readonly List<Vec3> Vertices = new List<Vec3>();
        public readonly List<Vec3> Normals = new List<Vec3>();
        public readonly List<double> U = new List<double>(), V = new List<double>();
        public readonly List<int> Triangles = new List<int>();

        private int Vertex(Vec3 p, Vec3 n, double u, double v)
        {
            Vertices.Add(p); Normals.Add(n); U.Add(u); V.Add(v);
            return Vertices.Count - 1;
        }

        /// <summary>Тело вращения вокруг оси Y. Профиль — пары (радиус, высота) снизу вверх по внешней стороне.</summary>
        /// <param name="flat">Плоские грани вместо сглаженных: для призм и пирамид с малым числом сторон.</param>
        public static MeshData Lathe(double[,] profile, int segments, bool flat = false)
        {
            if (segments < 3) throw new ArgumentOutOfRangeException(nameof(segments));
            var mesh = new MeshData();
            for (int i = 0; i + 1 < profile.GetLength(0); i++)
            {
                double r0 = profile[i, 0], y0 = profile[i, 1], r1 = profile[i + 1, 0], y1 = profile[i + 1, 1];
                double length = Math.Sqrt((r1 - r0) * (r1 - r0) + (y1 - y0) * (y1 - y0));
                if (length < 1e-9) continue;
                double nr = (y1 - y0) / length, ny = -(r1 - r0) / length;
                int first = mesh.Vertices.Count;
                if (flat)
                {
                    for (int s = 0; s < segments; s++)
                    {
                        double a0 = 2 * Math.PI * s / segments, a1 = 2 * Math.PI * (s + 1) / segments, half = Math.Cos(Math.PI / segments), mid = (a0 + a1) / 2;
                        var n = new Vec3((y1 - y0) * Math.Cos(mid), -(r1 - r0) * half, (y1 - y0) * Math.Sin(mid)).Normalized();
                        int k = mesh.Vertex(new Vec3(r0 * Math.Cos(a0), y0, r0 * Math.Sin(a0)), n, 0, 0);
                        mesh.Vertex(new Vec3(r1 * Math.Cos(a0), y1, r1 * Math.Sin(a0)), n, 0, 1);
                        mesh.Vertex(new Vec3(r0 * Math.Cos(a1), y0, r0 * Math.Sin(a1)), n, 1, 0);
                        mesh.Vertex(new Vec3(r1 * Math.Cos(a1), y1, r1 * Math.Sin(a1)), n, 1, 1);
                        if (r1 > 1e-9) mesh.Triangles.AddRange(new[] { k, k + 1, k + 3 });
                        if (r0 > 1e-9) mesh.Triangles.AddRange(new[] { k, k + 3, k + 2 });
                    }
                    continue;
                }
                for (int s = 0; s <= segments; s++)
                {
                    double a = 2 * Math.PI * s / segments, c = Math.Cos(a), d = Math.Sin(a);
                    var n = new Vec3(nr * c, ny, nr * d);
                    mesh.Vertex(new Vec3(r0 * c, y0, r0 * d), n, (double)s / segments, 0);
                    mesh.Vertex(new Vec3(r1 * c, y1, r1 * d), n, (double)s / segments, 1);
                }
                for (int s = 0; s < segments; s++)
                {
                    int k = first + s * 2;
                    // Треугольники нулевой площади на оси не добавляются.
                    if (r1 > 1e-9) mesh.Triangles.AddRange(new[] { k, k + 1, k + 3 });
                    if (r0 > 1e-9) mesh.Triangles.AddRange(new[] { k, k + 3, k + 2 });
                }
            }
            return mesh;
        }

        public static MeshData Box(double width, double height, double depth)
        {
            var mesh = new MeshData();
            var half = new Vec3(width / 2, height / 2, depth / 2);
            foreach (int axis in new[] { 0, 1, 2 })
                foreach (int sign in new[] { -1, 1 })
                {
                    Vec3 n = Axis(axis) * sign, u = Axis((axis + 1) % 3), v = Axis((axis + 2) % 3) * sign;
                    var corner = new int[4];
                    for (int k = 0; k < 4; k++)
                    {
                        double a = k == 1 || k == 2 ? 1 : -1, b = k >= 2 ? 1 : -1;
                        Vec3 p = n + u * a + v * b;
                        corner[k] = mesh.Vertex(new Vec3(p.X * half.X, p.Y * half.Y, p.Z * half.Z), n, (a + 1) / 2, (b + 1) / 2);
                    }
                    mesh.Triangles.AddRange(new[] { corner[0], corner[1], corner[2], corner[0], corner[2], corner[3] });
                }
            return mesh;
        }

        private static Vec3 Axis(int i) => new Vec3(i == 0 ? 1 : 0, i == 1 ? 1 : 0, i == 2 ? 1 : 0);
    }

    public enum Finish { Shell, Metal, Skin, Cymbal, Rubber, Wood, Dark, Glow }

    public sealed class ModelPart
    {
        public string Name, Instrument = "";
        public MeshData Mesh;
        public Finish Finish;
        public Vec3 Position, Up = new Vec3(0, 1, 0);

        /// <summary>Переводит точку сетки в мир: ось Y сетки совмещается с Up.</summary>
        public Vec3 ToWorld(Vec3 p, bool direction = false)
        {
            Vec3 up = Up.Normalized();
            Vec3 helper = Math.Abs(up.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
            Vec3 right = Cross(up, helper).Normalized(), forward = Cross(right, up);
            Vec3 r = right * p.X + up * p.Y + forward * p.Z;
            return direction ? r : r + Position;
        }

        public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }

    /// <summary>Установка и сцена. Игрок находится в начале координат и смотрит вдоль +Z, метры.</summary>
    public static class StageModel
    {
        public static List<StrikePad> Pads(bool leftHanded = false, double heightOffset = 0, double distance = 0)
        {
            double m = leftHanded ? -1 : 1;
            StrikePad Pad(string id, double x, double y, double z, double tiltX, double tiltZ, double r) =>
                new StrikePad(id, new Vec3(x * m, y + heightOffset, z + distance), new Vec3(tiltX * m, 1, tiltZ), r);
            return new List<StrikePad>
            {
                Pad(InstrumentIds.Kick, 0.42, 0.66, 0.44, -0.12, -0.15, 0.17),
                Pad(InstrumentIds.Snare, -0.22, 0.68, 0.42, 0.05, -0.12, 0.17),
                Pad(InstrumentIds.HiHat, -0.58, 0.88, 0.47, 0.1, -0.05, 0.17),
                Pad(InstrumentIds.Tom, 0.08, 0.82, 0.70, 0, -0.35, 0.16),
                Pad(InstrumentIds.Crash, 0.56, 1.12, 0.86, -0.2, -0.35, 0.21)
            };
        }

        public static List<ModelPart> Kit(IEnumerable<StrikePad> pads)
        {
            var parts = new List<ModelPart>();
            foreach (StrikePad p in pads)
            {
                bool cymbal = p.Instrument == InstrumentIds.HiHat || p.Instrument == InstrumentIds.Crash;
                double r = p.Radius;
                void Add(string name, MeshData mesh, Finish finish, double offset) => parts.Add(new ModelPart
                    { Name = p.Instrument + "-" + name, Instrument = p.Instrument, Mesh = mesh, Finish = finish, Up = p.Normal, Position = p.Center + p.Normal * offset });
                if (cymbal)
                {
                    Add("cymbal", MeshData.Lathe(new[,] { { 0, -0.012 }, { r * 0.25, -0.008 }, { r, -0.016 }, { r, -0.013 }, { r * 0.6, -0.004 }, { r * 0.25, 0 }, { r * 0.2, 0.016 }, { 0, 0.022 } }, 48), Finish.Cymbal, 0);
                    if (p.Instrument == InstrumentIds.HiHat)
                        Add("cymbal-lower", MeshData.Lathe(new[,] { { 0, -0.045 }, { r * 0.2, -0.04 }, { r * 0.25, -0.028 }, { r, -0.02 }, { r, -0.018 }, { 0, -0.02 } }, 48), Finish.Cymbal, 0);
                }
                else
                {
                    double depth = p.Instrument == InstrumentIds.Tom ? 0.2 : p.Instrument == InstrumentIds.Snare ? 0.14 : 0.07;
                    Add("shell", MeshData.Lathe(new[,] { { 0, -depth }, { r * 0.97, -depth }, { r * 0.97, -0.01 } }, 40), p.Instrument == InstrumentIds.Kick ? Finish.Rubber : Finish.Shell, 0);
                    Add("skin", MeshData.Lathe(new[,] { { r * 0.97, -0.012 }, { r * 0.95, 0 }, { 0, 0 } }, 40), Finish.Skin, 0);
                    foreach (double y in new[] { -0.004, -depth + 0.004 })
                        Add("hoop", MeshData.Lathe(new[,] { { r * 0.95, y - 0.008 }, { r * 1.02, y - 0.008 }, { r * 1.02, y + 0.012 }, { r * 0.98, y + 0.012 } }, 40), Finish.Metal, 0);
                    ModelPart shell = parts[parts.Count - 1];
                    for (int i = 0; i < 8; i++)
                    {
                        double a = Math.PI * 2 * i / 8;
                        ModelPart lug = new ModelPart
                        {
                            Name = p.Instrument + "-lug", Instrument = p.Instrument, Finish = Finish.Metal, Up = p.Normal,
                            Mesh = MeshData.Lathe(new[,] { { 0, -depth * 0.8 }, { 0.006, -depth * 0.8 }, { 0.006, 0 }, { 0, 0.003 } }, 8)
                        };
                        lug.Position = shell.ToWorld(new Vec3(Math.Cos(a) * r, 0, Math.Sin(a) * r));
                        parts.Add(lug);
                    }
                }
                // Стойка до пола и тренога.
                double foot = p.Center.Y - (cymbal ? 0.03 : 0.1);
                var basePoint = new Vec3(p.Center.X, 0, p.Center.Z);
                parts.Add(new ModelPart { Name = p.Instrument + "-stand", Finish = Finish.Metal, Position = basePoint, Mesh = MeshData.Lathe(new[,] { { 0, 0.02 }, { 0.014, 0.02 }, { 0.014, foot * 0.55 }, { 0.009, foot * 0.55 }, { 0.009, foot }, { 0, foot } }, 12) });
                for (int i = 0; i < 3; i++)
                {
                    double a = Math.PI * 2 * i / 3 + 0.5;
                    var end = new Vec3(Math.Cos(a) * 0.17, 0, Math.Sin(a) * 0.17);
                    var up = new Vec3(-end.X, 0.16, -end.Z);
                    parts.Add(new ModelPart { Name = p.Instrument + "-leg", Finish = Finish.Metal, Position = basePoint + end, Up = up, Mesh = MeshData.Lathe(new[,] { { 0, 0 }, { 0.007, 0 }, { 0.007, up.Length }, { 0, up.Length } }, 8) });
                }
            }
            // Декоративный бас-барабан: зона удара Kick вынесена на пэд, доступный палочке.
            parts.Add(new ModelPart { Name = "bass-drum", Finish = Finish.Shell, Position = new Vec3(0, 0.29, 0.86), Up = new Vec3(0, 0, 1), Mesh = MeshData.Lathe(new[,] { { 0, 0 }, { 0.27, 0 }, { 0.27, 0.36 }, { 0, 0.36 } }, 48) });
            foreach (double z in new[] { 0.86, 1.2 })
                parts.Add(new ModelPart { Name = "bass-hoop", Finish = Finish.Wood, Position = new Vec3(0, 0.29, z), Up = new Vec3(0, 0, 1), Mesh = MeshData.Lathe(new[,] { { 0.26, -0.01 }, { 0.29, -0.01 }, { 0.29, 0.03 }, { 0.26, 0.03 } }, 48) });
            return parts;
        }

        /// <summary>Путь ноты к барабану: длина и подъём на метр. По этим же числам движутся ноты.</summary>
        public const double LaneLength = 6, LaneRise = 0.22;

        /// <summary>Два светящихся рельса, вдоль которых едут ноты одного инструмента.</summary>
        public static List<ModelPart> Lane(StrikePad pad)
        {
            Vec3 along = new Vec3(0, LaneRise, 1);
            double length = LaneLength * along.Length;
            MeshData rail = MeshData.Lathe(new[,] { { 0, 0 }, { 0.006, 0 }, { 0.0015, length }, { 0, length } }, 5, true);
            var parts = new List<ModelPart>();
            foreach (int side in new[] { -1, 1 })
                parts.Add(new ModelPart { Name = "rail", Instrument = pad.Instrument, Finish = Finish.Glow, Mesh = rail, Up = along, Position = pad.Center + new Vec3(side * pad.Radius * 0.86, 0.02, 0) });
            return parts;
        }

        public static readonly string[] Venues = { "arena", "hall", "studio" };

        private static ModelPart Part(string name, Finish finish, Vec3 position, MeshData mesh, Vec3? up = null) =>
            new ModelPart { Name = name, Finish = finish, Position = position, Mesh = mesh, Up = up ?? new Vec3(0, 1, 0) };

        /// <summary>Неподвижная часть площадки. Люди строятся отдельно, потому что движутся.</summary>
        public static List<ModelPart> Venue(string id = "arena")
        {
            switch (id)
            {
                case "arena": return Arena();
                case "hall": return Hall();
                case "studio": return Studio();
                default: throw new ArgumentException("Неизвестная площадка " + id + ".");
            }
        }

        private static void AddRiser(List<ModelPart> parts, Finish top)
        {
            parts.Add(Part("riser", top, new Vec3(0, 0, 0.5), MeshData.Lathe(new[,] { { 2.6, -0.2 }, { 2.6, -0.02 }, { 2.56, 0 }, { 0, 0 } }, 64)));
            parts.Add(Part("riser-light", Finish.Glow, new Vec3(0, 0, 0.5), MeshData.Lathe(new[,] { { 2.61, -0.09 }, { 2.62, -0.09 }, { 2.62, -0.06 }, { 2.61, -0.06 } }, 64)));
        }

        private static List<ModelPart> Arena()
        {
            var parts = new List<ModelPart>();
            AddRiser(parts, Finish.Dark);
            parts.Add(Part("floor", Finish.Dark, new Vec3(0, -0.2, 6), MeshData.Lathe(new[,] { { 16.0, 0 }, { 0, 0 } }, 64)));
            for (int i = -4; i <= 4; i++)
            {
                double a = i * 0.2;
                var p = new Vec3(Math.Sin(a) * 11, 0, Math.Cos(a) * 11);
                double h = 4.4 - Math.Abs(i) * 0.35;
                parts.Add(Part("column", Finish.Dark, p + new Vec3(0, h / 2 - 0.2, 0), MeshData.Box(0.9, h, 0.3)));
                parts.Add(Part("column-light", Finish.Glow, p + new Vec3(0, h / 2 - 0.2, -0.17), MeshData.Box(0.08, h * 0.9, 0.03)));
            }
            foreach (int side in new[] { -1, 1 })
            {
                // Решётчатая ферма: четыре пояса и раскосы вместо сплошного бруса.
                foreach (double dx in new[] { -0.12, 0.12 })
                    foreach (double dz in new[] { -0.12, 0.12 })
                        parts.Add(Part("truss-post", Finish.Metal, new Vec3(side * 4.5 + dx, 2.25, 5 + dz), MeshData.Box(0.035, 4.9, 0.035)));
                for (int k = 0; k < 12; k++)
                    parts.Add(Part("truss-brace", Finish.Metal, new Vec3(side * 4.5, 0.05 + k * 0.4, 4.88), MeshData.Box(0.24, 0.025, 0.025), new Vec3(k % 2 == 0 ? 0.9 : -0.9, 1, 0)));
                for (int k = 0; k < 3; k++)
                {
                    parts.Add(Part("speaker", Finish.Rubber, new Vec3(side * 3.6, 0.25 + k * 0.85, 5.5), MeshData.Box(0.9, 0.8, 0.7)));
                    parts.Add(Part("speaker-cone", Finish.Metal, new Vec3(side * 3.6, 0.25 + k * 0.85, 5.14), MeshData.Lathe(new[,] { { 0.3, 0 }, { 0.3, 0.02 }, { 0.26, 0.02 }, { 0.08, 0.005 }, { 0, 0.02 } }, 32), new Vec3(0, 0, -1)));
                }
            }
            foreach (double dy in new[] { -0.12, 0.12 })
                parts.Add(Part("truss-beam", Finish.Metal, new Vec3(0, 4.7 + dy, 5), MeshData.Box(9.2, 0.035, 0.035)));
            for (int i = -2; i <= 2; i++)
                parts.Add(Part("lamp", Finish.Rubber, new Vec3(i * 1.7, 4.45, 5), MeshData.Lathe(new[,] { { 0.14, -0.18 }, { 0.16, -0.18 }, { 0.12, 0.12 }, { 0, 0.14 } }, 20), new Vec3(-i * 0.25, 1, 0.8)));
            return parts;
        }

        /// <summary>Классический зал: деревянная раковина, два яруса балконов и люстры.</summary>
        private static List<ModelPart> Hall()
        {
            var parts = new List<ModelPart>();
            AddRiser(parts, Finish.Wood);
            parts.Add(Part("floor", Finish.Wood, new Vec3(0, -0.2, 6), MeshData.Lathe(new[,] { { 15.0, 0 }, { 0, 0 } }, 48)));
            for (int i = -6; i <= 6; i++)
            {
                double a = i * 0.19, c = Math.Cos(a), s = Math.Sin(a);
                var wall = new Vec3(s * 12, 2.8, c * 12);
                parts.Add(Part("wall-panel", i % 2 == 0 ? Finish.Wood : Finish.Shell, wall, MeshData.Lathe(new[,] { { 0.0, -3 }, { 1.2, -3 }, { 1.2, 3 }, { 0, 3 } }, 6, true)));
                parts.Add(Part("sconce", Finish.Glow, new Vec3(s * 10.75, 1.2, c * 10.75), MeshData.Lathe(new[,] { { 0, -0.12 }, { 0.06, -0.1 }, { 0.1, 0.1 }, { 0, 0.12 } }, 10)));
            }
            foreach (double y in new[] { 2.4, 4.1 })
                for (int i = -5; i <= 5; i++)
                {
                    double a = i * 0.21;
                    parts.Add(Part("balcony", Finish.Wood, new Vec3(Math.Sin(a) * 10.2, y, Math.Cos(a) * 10.2), MeshData.Box(2.3, 0.5, 0.35)));
                    parts.Add(Part("balcony-rail", Finish.Cymbal, new Vec3(Math.Sin(a) * 10.05, y + 0.3, Math.Cos(a) * 10.05), MeshData.Box(2.3, 0.05, 0.08)));
                }
            foreach (double x in new[] { -3.2, 0, 3.2 })
            {
                parts.Add(Part("chandelier", Finish.Cymbal, new Vec3(x, 4.6, 6.5), MeshData.Lathe(new[,] { { 0, -0.25 }, { 0.2, -0.2 }, { 0.75, 0 }, { 0.7, 0.05 }, { 0.1, 0.1 }, { 0.03, 1.4 }, { 0, 1.4 } }, 24)));
                for (int k = 0; k < 8; k++)
                    parts.Add(Part("candle", Finish.Glow, new Vec3(x + Math.Cos(k * Math.PI / 4) * 0.68, 4.72, 6.5 + Math.Sin(k * Math.PI / 4) * 0.68), MeshData.Lathe(new[,] { { 0, -0.08 }, { 0.035, -0.06 }, { 0.035, 0.05 }, { 0, 0.1 } }, 8)));
            }
            return parts;
        }

        /// <summary>Учебная студия: небольшая комната с акустическими клиньями, мониторами и микрофонами.</summary>
        private static List<ModelPart> Studio()
        {
            var parts = new List<ModelPart>
            {
                Part("floor", Finish.Wood, new Vec3(0, -0.03, 1.4), MeshData.Box(6.4, 0.06, 6.4)),
                Part("carpet", Finish.Shell, new Vec3(0, 0.004, 0.55), MeshData.Lathe(new[,] { { 1.5, 0 }, { 0, 0.004 } }, 48)),
                Part("wall-back", Finish.Dark, new Vec3(0, 1.5, 4.6), MeshData.Box(6.4, 3.1, 0.1)),
                Part("wall-left", Finish.Dark, new Vec3(-3.2, 1.5, 1.4), MeshData.Box(0.1, 3.1, 6.4)),
                Part("wall-right", Finish.Dark, new Vec3(3.2, 1.5, 1.4), MeshData.Box(0.1, 3.1, 6.4)),
                Part("window", Finish.Glow, new Vec3(0, 1.75, 4.53), MeshData.Box(2.2, 0.03, 0.03)),
                Part("window-low", Finish.Glow, new Vec3(0, 0.95, 4.53), MeshData.Box(2.2, 0.03, 0.03)),
                Part("glass", Finish.Metal, new Vec3(0, 1.35, 4.54), MeshData.Box(2.2, 0.78, 0.02))
            };
            for (int row = 0; row < 4; row++) // клинья в шахматном порядке
                foreach (int side in new[] { -1, 1 })
                {
                    for (int k = 0; k < 6; k++)
                        parts.Add(Part("wedge", (row + k) % 2 == 0 ? Finish.Rubber : Finish.Shell, new Vec3(side * 3.13, 0.6 + row * 0.55, 0.4 + k * 0.62), MeshData.Lathe(new[,] { { 0.38, 0 }, { 0, 0.16 } }, 4, true), new Vec3(-side, 0, 0)));
                    for (int k = 0; k < 2; k++)
                        parts.Add(Part("wedge", (row + k) % 2 == 0 ? Finish.Rubber : Finish.Shell, new Vec3(side * (1.75 + k * 0.62), 0.6 + row * 0.55, 4.53), MeshData.Lathe(new[,] { { 0.38, 0 }, { 0, 0.16 } }, 4, true), new Vec3(0, 0, -1)));
                }
            foreach (int side in new[] { -1, 1 })
            {
                parts.Add(Part("monitor-stand", Finish.Metal, new Vec3(side * 1.5, 0, 3.5), MeshData.Lathe(new[,] { { 0.2, 0 }, { 0.2, 0.02 }, { 0.02, 0.03 }, { 0.02, 1.0 }, { 0, 1.0 } }, 20)));
                parts.Add(Part("monitor", Finish.Rubber, new Vec3(side * 1.5, 1.2, 3.5), MeshData.Box(0.28, 0.42, 0.3)));
                parts.Add(Part("monitor-cone", Finish.Metal, new Vec3(side * 1.5, 1.14, 3.345), MeshData.Lathe(new[,] { { 0.11, 0 }, { 0.1, 0.01 }, { 0.03, 0.003 }, { 0, 0.01 } }, 24), new Vec3(0, 0, -1)));
                parts.Add(Part("mic-stand", Finish.Metal, new Vec3(side * 0.95, 0, 1.35), MeshData.Lathe(new[,] { { 0.13, 0 }, { 0.13, 0.015 }, { 0.01, 0.02 }, { 0.01, 1.5 }, { 0, 1.5 } }, 16)));
                parts.Add(Part("mic", Finish.Rubber, new Vec3(side * 0.95, 1.5, 1.35), MeshData.Lathe(new[,] { { 0, -0.02 }, { 0.018, 0 }, { 0.026, 0.12 }, { 0, 0.16 } }, 14), new Vec3(-side * 0.8, -0.4, -0.5)));
            }
            return parts;
        }

        /// <summary>Стилизованная фигура: тело, голова и при необходимости руки. Основание в точке position.</summary>
        private static void AddFigure(List<ModelPart> parts, string name, Vec3 position, double height, Finish body, int segments)
        {
            double h = height;
            parts.Add(Part(name, body, position, MeshData.Lathe(new[,] { { h * 0.09, 0 }, { h * 0.1, h * 0.45 }, { h * 0.14, h * 0.76 }, { h * 0.05, h * 0.83 }, { 0, h * 0.84 } }, segments, segments < 8)));
            parts.Add(Part(name + "-head", Finish.Skin, position + new Vec3(0, h * 0.92, 0), MeshData.Lathe(new[,] { { 0, -h * 0.08 }, { h * 0.045, -h * 0.05 }, { h * 0.062, 0 }, { h * 0.045, h * 0.05 }, { 0, h * 0.08 } }, segments, segments < 8)));
        }

        /// <summary>Группы людей, которые качаются в такт со сдвигом фазы. В студии зрителей нет.</summary>
        public static List<List<ModelPart>> Crowd(string venue)
        {
            var groups = new List<List<ModelPart>>();
            if (venue == "studio") return groups;
            for (int g = 0; g < 4; g++) groups.Add(new List<ModelPart>());
            var random = new SeededRandom(11);
            for (int row = 0; row < 5; row++)
            {
                int count = 13 + row * 2;
                for (int i = 0; i < count; i++)
                {
                    double a = (i - (count - 1) / 2.0) * 0.085 + (random.Next() - 0.5) * 0.03, r = 6.2 + row * 0.75 + (random.Next() - 0.5) * 0.2;
                    if (Math.Abs(a) > 0.52 && r < 6.8) continue; // место занято акустикой
                    AddFigure(groups[(i + row * 2) % 4], "listener", new Vec3(Math.Sin(a) * r, -0.6 + row * 0.12, Math.Cos(a) * r), 1.55 + random.Next() * 0.25, random.Next() < 0.5 ? Finish.Dark : Finish.Shell, 7);
                }
            }
            return groups;
        }

        /// <summary>Дирижёр: тело и две руки с опорой в плече; точка плеча — Position руки.</summary>
        public static List<ModelPart> Conductor()
        {
            var at = new Vec3(-1.75, 0, 3.6);
            var parts = new List<ModelPart> { Part("podium", Finish.Wood, at + new Vec3(0, -0.1, 0), MeshData.Lathe(new[,] { { 0.45, -0.1 }, { 0.45, 0.09 }, { 0.43, 0.1 }, { 0, 0.1 } }, 32)) };
            AddFigure(parts, "conductor", at, 1.75, Finish.Rubber, 18);
            foreach (int side in new[] { -1, 1 })
            {
                var arm = Part("arm" + (side < 0 ? "-left" : "-right"), Finish.Rubber, at + new Vec3(side * 0.24, 1.32, 0), MeshData.Lathe(new[,] { { 0, 0 }, { 0.045, 0.02 }, { 0.03, 0.55 }, { 0, 0.58 } }, 12), new Vec3(side * 0.5, 0.35, -0.8));
                parts.Add(arm);
                if (side > 0) parts.Add(new ModelPart { Name = "arm-right-baton", Finish = Finish.Glow, Position = arm.Position, Up = arm.Up, Mesh = MeshData.Lathe(new[,] { { 0, 0.55 }, { 0.006, 0.56 }, { 0.003, 0.92 }, { 0, 0.92 } }, 8) });
            }
            return parts;
        }

        /// <summary>Басист и клавишник: те же партии слышны в аккомпанементе. Детали с именем arm-move качаются отдельно.</summary>
        public static List<List<ModelPart>> Musicians()
        {
            var bass = new List<ModelPart>();
            var at = new Vec3(1.55, -0.2, 3.6);
            var hip = at + new Vec3(0.04, 0.98, -0.24);
            var neck = new Vec3(0.86, 0.5, 0);
            AddFigure(bass, "bassist", at, 1.8, Finish.Rubber, 18);
            bass.Add(Part("bass-body", Finish.Wood, hip, MeshData.Lathe(new[,] { { 0, -0.03 }, { 0.17, -0.03 }, { 0.185, 0 }, { 0.17, 0.03 }, { 0, 0.03 } }, 28), new Vec3(0, 0, -1)));
            bass.Add(Part("bass-body", Finish.Wood, hip + neck * 0.17, MeshData.Lathe(new[,] { { 0, -0.03 }, { 0.125, -0.03 }, { 0.14, 0 }, { 0.125, 0.03 }, { 0, 0.03 } }, 28), new Vec3(0, 0, -1)));
            bass.Add(Part("bass-neck", Finish.Dark, hip + neck * 0.55 + new Vec3(0, 0, -0.035), MeshData.Box(0.045, 0.72, 0.02), neck));
            bass.Add(Part("bass-head", Finish.Wood, hip + neck * 0.96 + new Vec3(0, 0, -0.03), MeshData.Box(0.09, 0.16, 0.025), neck));
            bass.Add(Part("bass-pickup", Finish.Metal, hip + neck * 0.08 + new Vec3(0, 0, -0.04), MeshData.Box(0.09, 0.03, 0.015), neck));
            AddArm(bass, "arm-neck", at + new Vec3(0.24, 1.34, 0), hip + neck * 0.72 + new Vec3(0, -0.03, -0.05));
            AddArm(bass, "arm-move", at + new Vec3(-0.24, 1.34, 0), hip + neck * 0.04 + new Vec3(0, 0.05, -0.07));

            var keys = new List<ModelPart>();
            at = new Vec3(2.75, -0.2, 2.75);
            var board = at + new Vec3(-0.3, 0.98, -0.3);
            AddFigure(keys, "keyboardist", at, 1.7, Finish.Shell, 18);
            keys.Add(Part("keyboard", Finish.Rubber, board, MeshData.Box(1.1, 0.09, 0.32)));
            keys.Add(Part("keyboard-keys", Finish.Skin, board + new Vec3(0, 0.05, 0.06), MeshData.Box(1.0, 0.02, 0.16)));
            keys.Add(Part("keyboard-light", Finish.Glow, board + new Vec3(0, 0, -0.165), MeshData.Box(0.9, 0.012, 0.01)));
            foreach (int side in new[] { -1, 1 })
                keys.Add(Part("keyboard-stand", Finish.Metal, board + new Vec3(0, -0.5, 0), MeshData.Box(0.035, 1.2, 0.035), new Vec3(side * 0.7, 1, 0)));
            AddArm(keys, "arm-left", at + new Vec3(-0.23, 1.27, 0), board + new Vec3(-0.2, 0.08, 0.05));
            AddArm(keys, "arm-move", at + new Vec3(0.23, 1.27, 0), board + new Vec3(0.25, 0.08, 0.05));
            return new List<List<ModelPart>> { bass, keys };
        }

        private static void AddArm(List<ModelPart> parts, string name, Vec3 shoulder, Vec3 hand)
        {
            Vec3 way = hand - shoulder;
            double length = way.Length;
            parts.Add(Part(name, Finish.Rubber, shoulder, MeshData.Lathe(new[,] { { 0, 0 }, { 0.045, 0.02 }, { 0.03, length }, { 0, length } }, 12), way));
            parts.Add(new ModelPart { Name = name + "-hand", Finish = Finish.Skin, Position = shoulder, Up = way, Mesh = MeshData.Lathe(new[,] { { 0, length - 0.03 }, { 0.038, length }, { 0, length + 0.05 } }, 10) });
        }

        /// <summary>Палочка: ось Y от рукояти к кончику, кончик в точке (0, Length, 0).</summary>
        public const double StickLength = 0.38;
        public static MeshData Stick() => MeshData.Lathe(new[,] { { 0, 0 }, { 0.007, 0.004 }, { 0.0075, 0.26 }, { 0.004, 0.355 }, { 0.006, 0.368 }, { 0, StickLength } }, 14);
    }
}
