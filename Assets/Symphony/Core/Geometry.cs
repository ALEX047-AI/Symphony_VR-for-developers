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

        /// <summary>Тело вращения с плавными нормалями на стыках поясов: для людей, капсул и хромированных ободов.</summary>
        public static MeshData Smooth(double[,] profile, int segments)
        {
            int n = profile.GetLength(0);
            var normal = new (double R, double Y)[n];
            for (int i = 0; i + 1 < n; i++)
            {
                double dr = profile[i + 1, 0] - profile[i, 0], dy = profile[i + 1, 1] - profile[i, 1], length = Math.Sqrt(dr * dr + dy * dy);
                foreach (int k in new[] { i, i + 1 }) normal[k] = (normal[k].R + dy / length, normal[k].Y - dr / length);
            }
            var mesh = new MeshData();
            for (int i = 0; i < n; i++)
                for (int s = 0; s <= segments; s++)
                {
                    double a = 2 * Math.PI * s / segments, c = Math.Cos(a), d = Math.Sin(a);
                    // На оси горизонтальной составляющей нет: иначе макушка получила бы разные нормали.
                    double r = profile[i, 0] < 1e-9 ? 0 : normal[i].R;
                    double y = r == 0 && Math.Abs(normal[i].Y) < 1e-9 ? (i == 0 ? -1 : 1) : normal[i].Y;
                    mesh.Vertex(new Vec3(profile[i, 0] * c, profile[i, 1], profile[i, 0] * d), new Vec3(r * c, y, r * d).Normalized(), (double)s / segments, (double)i / (n - 1));
                }
            for (int i = 0; i + 1 < n; i++)
                for (int s = 0; s < segments; s++)
                {
                    int k = i * (segments + 1) + s, up = k + segments + 1;
                    if (profile[i + 1, 0] > 1e-9) mesh.Triangles.AddRange(new[] { k, up, up + 1 });
                    if (profile[i, 0] > 1e-9) mesh.Triangles.AddRange(new[] { k, up + 1, k + 1 });
                }
            return mesh;
        }

        /// <summary>Дуга перед игроком: тот же профиль, что у Lathe, но только в секторе ±half радиан от направления +Z.</summary>
        public static MeshData Arc(double[,] profile, double half, int segments)
        {
            var mesh = new MeshData();
            for (int i = 0; i + 1 < profile.GetLength(0); i++)
            {
                double r0 = profile[i, 0], y0 = profile[i, 1], r1 = profile[i + 1, 0], y1 = profile[i + 1, 1], length = Math.Sqrt((r1 - r0) * (r1 - r0) + (y1 - y0) * (y1 - y0));
                int first = mesh.Vertices.Count;
                for (int s = 0; s <= segments; s++)
                {
                    double a = Math.PI / 2 - half + 2 * half * s / segments, c = Math.Cos(a), d = Math.Sin(a);
                    var n = new Vec3((y1 - y0) / length * c, -(r1 - r0) / length, (y1 - y0) / length * d);
                    mesh.Vertex(new Vec3(r0 * c, y0, r0 * d), n, 1 - (double)s / segments, 0);
                    mesh.Vertex(new Vec3(r1 * c, y1, r1 * d), n, 1 - (double)s / segments, 1);
                }
                for (int s = 0; s < segments; s++) { int k = first + s * 2; mesh.Triangles.AddRange(new[] { k, k + 1, k + 3, k, k + 3, k + 2 }); }
            }
            return mesh;
        }

        /// <summary>Копия, повёрнутая вокруг Y: при положительном угле +Z поворачивается к +X.</summary>
        public MeshData Turned(double angle)
        {
            double c = Math.Cos(angle), d = Math.Sin(angle);
            Vec3 Turn(Vec3 v) => new Vec3(v.X * c + v.Z * d, v.Y, v.Z * c - v.X * d);
            var mesh = new MeshData();
            for (int i = 0; i < Vertices.Count; i++) mesh.Vertex(Turn(Vertices[i]), Turn(Normals[i]), U[i], V[i]);
            mesh.Triangles.AddRange(Triangles);
            return mesh;
        }

        /// <summary>Капсула вдоль Y от 0 до length: r0 внизу, r1 вверху. Полусферы выступают за концы.</summary>
        public static MeshData Capsule(double length, double r0, double r1, int segments, int rings = 2)
        {
            var profile = new double[rings * 2 + 2, 2];
            for (int i = 0; i <= rings; i++)
            {
                double a = Math.PI / 2 * i / rings;
                profile[i, 0] = i == 0 ? 0 : r0 * Math.Sin(a); profile[i, 1] = -r0 * Math.Cos(a);
                profile[rings + 1 + i, 0] = i == rings ? 0 : r1 * Math.Cos(a); profile[rings + 1 + i, 1] = length + r1 * Math.Sin(a);
            }
            return Smooth(profile, segments);
        }

        public static MeshData Sphere(double radius, int segments, int rings)
        {
            var profile = new double[rings + 1, 2];
            for (int i = 0; i <= rings; i++)
            {
                double a = Math.PI * i / rings;
                profile[i, 0] = i == 0 || i == rings ? 0 : radius * Math.Sin(a); profile[i, 1] = -radius * Math.Cos(a);
            }
            return Smooth(profile, segments);
        }

        /// <summary>Копия, растянутая по осям. Нормали пересчитываются обратным масштабом.</summary>
        public MeshData Scaled(double x, double y, double z)
        {
            var mesh = new MeshData();
            for (int i = 0; i < Vertices.Count; i++)
                mesh.Vertex(new Vec3(Vertices[i].X * x, Vertices[i].Y * y, Vertices[i].Z * z), new Vec3(Normals[i].X / x, Normals[i].Y / y, Normals[i].Z / z).Normalized(), U[i], V[i]);
            mesh.Triangles.AddRange(Triangles);
            return mesh;
        }

        /// <summary>Короб со скошенными рёбрами: на кромках появляется блик, и предмет перестаёт выглядеть заготовкой.</summary>
        public static MeshData Bevel(double width, double height, double depth, double bevel)
        {
            var mesh = new MeshData();
            var half = new Vec3(width / 2, height / 2, depth / 2);
            Vec3 Point(int face, int[] sign)
            {
                double Side(int axis, double h) => sign[axis] * (axis == face ? h : h - bevel);
                return new Vec3(Side(0, half.X), Side(1, half.Y), Side(2, half.Z));
            }
            void Polygon(Vec3 n, params Vec3[] p)
            {
                bool flip = ModelPart.Cross(p[1] - p[0], p[2] - p[0]).Dot(n) < 0;
                var at = new int[p.Length];
                for (int i = 0; i < p.Length; i++) at[i] = mesh.Vertex(p[i], n, i == 1 || i == 2 ? 1 : 0, i >= 2 ? 1 : 0);
                for (int i = 1; i + 1 < p.Length; i++) mesh.Triangles.AddRange(flip ? new[] { at[0], at[i + 1], at[i] } : new[] { at[0], at[i], at[i + 1] });
            }
            int[] Signs(int a, int sa, int b, int sb, int c, int sc) { var r = new int[3]; r[a] = sa; r[b] = sb; r[c] = sc; return r; }
            for (int a = 0; a < 3; a++)
            {
                int b = (a + 1) % 3, c = (a + 2) % 3;
                foreach (int s in new[] { -1, 1 })
                {
                    Polygon(Axis(a) * s, Point(a, Signs(a, s, b, -1, c, -1)), Point(a, Signs(a, s, b, 1, c, -1)), Point(a, Signs(a, s, b, 1, c, 1)), Point(a, Signs(a, s, b, -1, c, 1)));
                    foreach (int t in new[] { -1, 1 })
                        Polygon((Axis(a) * s + Axis(b) * t).Normalized(), Point(a, Signs(a, s, b, t, c, -1)), Point(a, Signs(a, s, b, t, c, 1)), Point(b, Signs(a, s, b, t, c, 1)), Point(b, Signs(a, s, b, t, c, -1)));
                }
            }
            foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
            {
                var sign = new[] { x, y, z };
                Polygon(new Vec3(x, y, z).Normalized(), Point(0, sign), Point(1, sign), Point(2, sign));
            }
            return mesh;
        }

        /// <summary>Призма по контуру в плоскости XZ высотой height. Контур виден целиком из своей середины.</summary>
        public static MeshData Prism((double X, double Z)[] outline, double height)
        {
            var mesh = new MeshData();
            double cx = 0, cz = 0, area = 0;
            for (int i = 0; i < outline.Length; i++)
            {
                (double X, double Z) a = outline[i], b = outline[(i + 1) % outline.Length];
                double k = a.X * b.Z - b.X * a.Z;
                area += k; cx += (a.X + b.X) * k / 3; cz += (a.Z + b.Z) * k / 3;
            }
            cx /= area; cz /= area;
            void Face(Vec3 a, Vec3 b, Vec3 c, Vec3 n)
            {
                int first = mesh.Vertex(a, n, a.X, a.Z);
                mesh.Vertex(b, n, b.X, b.Z); mesh.Vertex(c, n, c.X, c.Z);
                bool flip = ModelPart.Cross(b - a, c - a).Dot(n) < 0;
                mesh.Triangles.AddRange(flip ? new[] { first, first + 2, first + 1 } : new[] { first, first + 1, first + 2 });
            }
            for (int i = 0; i < outline.Length; i++)
            {
                (double X, double Z) a = outline[i], b = outline[(i + 1) % outline.Length];
                foreach (double y in new[] { 0, height }) Face(new Vec3(cx, y, cz), new Vec3(a.X, y, a.Z), new Vec3(b.X, y, b.Z), new Vec3(0, y > 0 ? 1 : -1, 0));
                var n = new Vec3((b.Z - a.Z) * Math.Sign(area), 0, (a.X - b.X) * Math.Sign(area)).Normalized();
                Face(new Vec3(a.X, 0, a.Z), new Vec3(b.X, 0, b.Z), new Vec3(b.X, height, b.Z), n);
                Face(new Vec3(a.X, 0, a.Z), new Vec3(b.X, height, b.Z), new Vec3(a.X, height, a.Z), n);
            }
            return mesh;
        }

        private static Vec3 Axis(int i) => new Vec3(i == 0 ? 1 : 0, i == 1 ? 1 : 0, i == 2 ? 1 : 0);
    }

    public enum Finish { Shell, Metal, Skin, Cymbal, Rubber, Wood, Dark, Glow, Floor, Parquet, Cloth, Gold, Screen }

    public sealed class ModelPart
    {
        public string Name, Instrument = "";
        public MeshData Mesh;
        public Finish Finish;
        public Vec3 Position, Up = new Vec3(0, 1, 0);
        public Vec3 Tint = new Vec3(1, 1, 1);   // множитель цвета материала: одежда, волосы, кожа
        /// <summary>К какой части живой фигуры относится деталь; у предметов Kind = None.</summary>
        public Life Life;
        /// <summary>Есть у первой детали руки, которая играет.</summary>
        public Gesture Gesture;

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
    public static partial class StageModel
    {
        public static List<StrikePad> Pads(bool leftHanded = false, double heightOffset = 0, double distance = 0, double scale = 1, double drumSize = 1)
        {
            double m = leftHanded ? -1 : 1;
            StrikePad Pad(string id, double x, double y, double z, double tiltX, double tiltZ, double r) =>
                new StrikePad(id, new Vec3(x * m * scale, y + heightOffset, z * scale + distance), new Vec3(tiltX * m, 1, tiltZ), r * scale * (InstrumentIds.IsCymbal(id) ? 1 : drumSize));
            return new List<StrikePad>
            {
                Pad(InstrumentIds.Kick, 0.42, 0.66, 0.44, -0.12, -0.15, 0.17),
                Pad(InstrumentIds.Snare, -0.22, 0.68, 0.42, 0.05, -0.12, 0.17),
                Pad(InstrumentIds.HiHat, -0.58, 0.88, 0.47, 0.1, -0.05, 0.17),
                Pad(InstrumentIds.Tom, 0.08, 0.82, 0.70, 0, -0.35, 0.16),
                Pad(InstrumentIds.Crash, -0.42, 1.12, 0.88, 0.15, -0.35, 0.21),
                Pad(InstrumentIds.Floor, 0.83, 0.62, 0.42, -0.14, -0.08, 0.19),
                Pad(InstrumentIds.Ride, 0.5, 1.02, 0.88, -0.12, -0.32, 0.23)
            };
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

        /// <summary>Палочка: ось Y от рукояти к кончику, кончик в точке (0, Length, 0).</summary>
        public const double StickLength = 0.38;
        public static MeshData Stick() => MeshData.Lathe(new[,] { { 0, 0 }, { 0.007, 0.004 }, { 0.0075, 0.26 }, { 0.004, 0.355 }, { 0.006, 0.368 }, { 0, StickLength } }, 14);
    }
}
