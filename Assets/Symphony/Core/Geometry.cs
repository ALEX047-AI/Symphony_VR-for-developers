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
        public static MeshData Lathe(double[,] profile, int segments)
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
        public static List<StrikePad> Pads(bool leftHanded = false, double heightOffset = 0)
        {
            double m = leftHanded ? -1 : 1;
            StrikePad Pad(string id, double x, double y, double z, double tiltX, double tiltZ, double r) =>
                new StrikePad(id, new Vec3(x * m, y + heightOffset, z), new Vec3(tiltX * m, 1, tiltZ), r);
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
                    for (int i = 0; i < 8; i++)
                    {
                        ModelPart shell = parts[parts.Count - 1];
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

        /// <summary>Концертная площадка: подиум, задник со световыми колоннами, фермы и акустика.</summary>
        public static List<ModelPart> Venue()
        {
            var parts = new List<ModelPart>
            {
                new ModelPart { Name = "riser", Finish = Finish.Dark, Position = new Vec3(0, 0, 0.5), Mesh = MeshData.Lathe(new[,] { { 2.6, -0.2 }, { 2.6, -0.02 }, { 2.56, 0 }, { 0, 0 } }, 64) },
                new ModelPart { Name = "riser-light", Finish = Finish.Glow, Position = new Vec3(0, 0, 0.5), Mesh = MeshData.Lathe(new[,] { { 2.61, -0.09 }, { 2.62, -0.09 }, { 2.62, -0.06 }, { 2.61, -0.06 } }, 64) },
                new ModelPart { Name = "floor", Finish = Finish.Dark, Position = new Vec3(0, -0.2, 6), Mesh = MeshData.Lathe(new[,] { { 16.0, 0 }, { 0, 0 } }, 64) }
            };
            for (int i = -4; i <= 4; i++)
            {
                double a = i * 0.2;
                var p = new Vec3(Math.Sin(a) * 11, 0, Math.Cos(a) * 11);
                double h = 4.4 - Math.Abs(i) * 0.35;
                parts.Add(new ModelPart { Name = "column", Finish = Finish.Dark, Position = p + new Vec3(0, h / 2 - 0.2, 0), Mesh = MeshData.Box(0.9, h, 0.3) });
                parts.Add(new ModelPart { Name = "column-light", Finish = Finish.Glow, Position = p + new Vec3(0, h / 2 - 0.2, -0.17), Mesh = MeshData.Box(0.08, h * 0.9, 0.03) });
            }
            foreach (int side in new[] { -1, 1 })
            {
                parts.Add(new ModelPart { Name = "truss-post", Finish = Finish.Metal, Position = new Vec3(side * 4.5, 2.3, 5), Mesh = MeshData.Box(0.2, 5, 0.2) });
                for (int k = 0; k < 3; k++)
                    parts.Add(new ModelPart { Name = "speaker", Finish = Finish.Rubber, Position = new Vec3(side * 3.6, 0.25 + k * 0.85, 5.5), Mesh = MeshData.Box(0.9, 0.8, 0.7) });
                for (int k = 0; k < 3; k++)
                    parts.Add(new ModelPart { Name = "speaker-cone", Finish = Finish.Metal, Position = new Vec3(side * 3.6, 0.25 + k * 0.85, 5.14), Up = new Vec3(0, 0, -1), Mesh = MeshData.Lathe(new[,] { { 0.3, 0 }, { 0.3, 0.02 }, { 0.26, 0.02 }, { 0.08, 0.005 }, { 0, 0.02 } }, 32) });
            }
            parts.Add(new ModelPart { Name = "truss-beam", Finish = Finish.Metal, Position = new Vec3(0, 4.7, 5), Mesh = MeshData.Box(9.2, 0.2, 0.2) });
            for (int i = -2; i <= 2; i++)
                parts.Add(new ModelPart { Name = "lamp", Finish = Finish.Rubber, Position = new Vec3(i * 1.7, 4.45, 5), Up = new Vec3(-i * 0.25, 1, 0.8), Mesh = MeshData.Lathe(new[,] { { 0.14, -0.18 }, { 0.16, -0.18 }, { 0.12, 0.12 }, { 0, 0.14 } }, 20) });
            return parts;
        }

        /// <summary>Палочка: ось Y от рукояти к кончику, кончик в точке (0, Length, 0).</summary>
        public const double StickLength = 0.38;
        public static MeshData Stick() => MeshData.Lathe(new[,] { { 0, 0 }, { 0.007, 0.004 }, { 0.0075, 0.26 }, { 0.004, 0.355 }, { 0.006, 0.368 }, { 0, StickLength } }, 14);
    }
}
