using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Значки меню, нарисованные расчётом: белая фигура, прозрачность в альфа-канале. Строки снизу вверх.</summary>
    public static class Icons
    {
        private delegate double Shape(double x, double y); // расстояние до края: меньше нуля внутри

        private static Shape Circle(double cx, double cy, double r) => (x, y) => Length(x - cx, y - cy) - r;
        private static Shape Ring(double cx, double cy, double r, double width) => (x, y) => Math.Abs(Length(x - cx, y - cy) - r) - width / 2;
        private static Shape Box(double cx, double cy, double w, double h, double round = 0.05) => (x, y) =>
        {
            double dx = Math.Abs(x - cx) - w / 2 + round, dy = Math.Abs(y - cy) - h / 2 + round;
            return Length(Math.Max(dx, 0), Math.Max(dy, 0)) + Math.Min(Math.Max(dx, dy), 0) - round;
        };
        private static Shape Line(double ax, double ay, double bx, double by, double width) => (x, y) =>
        {
            double dx = bx - ax, dy = by - ay, t = Math.Max(0, Math.Min(1, ((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)));
            return Length(x - ax - dx * t, y - ay - dy * t) - width / 2;
        };
        private static Shape Any(params Shape[] shapes) => (x, y) => { double d = 9; foreach (Shape s in shapes) d = Math.Min(d, s(x, y)); return d; };
        private static Shape Cut(Shape a, Shape b) => (x, y) => Math.Max(a(x, y), -b(x, y));
        private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

        private static Shape Polygon(params double[] p) => (x, y) =>
        {
            int n = p.Length / 2;
            double best = double.MaxValue;
            bool inside = false;
            for (int i = 0, k = n - 1; i < n; k = i++)
            {
                double ax = p[i * 2], ay = p[i * 2 + 1], bx = p[k * 2], by = p[k * 2 + 1], ex = bx - ax, ey = by - ay;
                double t = Math.Max(0, Math.Min(1, ((x - ax) * ex + (y - ay) * ey) / (ex * ex + ey * ey)));
                best = Math.Min(best, Length(x - ax - ex * t, y - ay - ey * t));
                if (ay > y != by > y && x < ex * (y - ay) / ey + ax) inside = !inside;
            }
            return inside ? -best : best;
        };

        private static Shape Star()
        {
            var p = new double[20];
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? 0.82 : 0.36;
                p[i * 2] = Math.Cos(a) * r; p[i * 2 + 1] = Math.Sin(a) * r;
            }
            return Polygon(p);
        }

        private static readonly Dictionary<string, Shape> Shapes = new Dictionary<string, Shape>
        {
            ["play"] = Polygon(-0.5, 0.72, -0.5, -0.72, 0.74, 0),
            ["training"] = Any(Ring(0, 0, 0.68, 0.15), Ring(0, 0, 0.34, 0.14), Circle(0, 0, 0.1)),
            ["challenges"] = Star(),
            ["tour"] = Any(Line(-0.5, -0.78, -0.5, 0.78, 0.15), Polygon(-0.4, 0.76, 0.72, 0.4, -0.4, 0.02)),
            ["composer"] = Any(Circle(-0.4, -0.52, 0.23), Circle(0.46, -0.38, 0.23), Line(-0.23, -0.5, -0.23, 0.55, 0.13), Line(0.63, -0.36, 0.63, 0.7, 0.13), Line(-0.23, 0.52, 0.63, 0.68, 0.26)),
            ["concert"] = Any(Box(-0.6, -0.25, 0.22, 0.8), Box(-0.2, 0.05, 0.22, 1.4), Box(0.2, -0.12, 0.22, 1.05), Box(0.6, -0.35, 0.22, 0.6)),
            ["rival"] = Any(Circle(-0.38, 0.32, 0.27), Circle(0.38, 0.32, 0.27), Cut(Circle(-0.38, -0.6, 0.46), Box(-0.38, -1, 1.2, 0.9, 0)), Cut(Circle(0.38, -0.6, 0.46), Box(0.38, -1, 1.2, 0.9, 0))),
            ["free"] = Any(Cut(Box(0, -0.3, 1.3, 0.72, 0.16), Box(0, -0.02, 1.06, 0.1, 0.03)), Line(-0.7, 0.78, 0.0, 0.2, 0.12), Line(0.7, 0.78, 0.12, 0.2, 0.12)),
            ["create"] = Any(Polygon(-0.72, -0.76, -0.62, -0.36, -0.32, -0.66), Line(-0.36, -0.38, 0.38, 0.38, 0.4), Line(0.5, 0.5, 0.58, 0.58, 0.4)),
            ["players"] = Any(Circle(-0.3, 0.38, 0.27), Cut(Circle(-0.3, -0.52, 0.52), Box(-0.3, -0.86, 1.3, 0.6)), Circle(0.42, 0.3, 0.21), Cut(Circle(0.46, -0.5, 0.4), Any(Box(0.4, -0.86, 1.3, 0.6), Circle(-0.3, -0.52, 0.62)))),
            ["progress"] = Any(Line(-0.72, -0.5, -0.25, 0.0, 0.17), Line(-0.25, 0.0, 0.1, -0.24, 0.17), Line(0.1, -0.24, 0.66, 0.46, 0.17), Line(0.66, 0.5, 0.26, 0.5, 0.17), Line(0.66, 0.5, 0.66, 0.08, 0.17)),
            ["settings"] = Any(Line(-0.7, 0.46, 0.7, 0.46, 0.13), Line(-0.7, 0, 0.7, 0, 0.13), Line(-0.7, -0.46, 0.7, -0.46, 0.13), Circle(0.28, 0.46, 0.2), Circle(-0.3, 0, 0.2), Circle(0.12, -0.46, 0.2)),
            ["about"] = Any(Ring(0, 0, 0.7, 0.14), Circle(0, 0.32, 0.11), Line(0, 0.04, 0, -0.34, 0.17)),
            ["diagnostics"] = Cut(Any(Box(0, -0.05, 1.5, 0.86, 0.24), Line(-0.5, 0.6, 0.5, 0.6, 0.13)), Any(Circle(-0.36, -0.02, 0.2), Circle(0.36, -0.02, 0.2), Polygon(-0.2, -0.6, 0.2, -0.6, 0, -0.22))),
            ["shop"] = Any(Polygon(-0.6, 0.3, 0.6, 0.3, 0.74, -0.78, -0.74, -0.78), Cut(Ring(0, 0.3, 0.32, 0.14), Box(0, -0.1, 1, 0.8, 0))),
            ["quit"] = Any(Cut(Ring(0, -0.06, 0.6, 0.16), Box(0, 0.6, 0.5, 0.8, 0)), Line(0, 0.72, 0, 0.04, 0.16)),
            ["back"] = Any(Line(-0.62, 0, 0.66, 0, 0.16), Line(-0.62, 0, -0.14, 0.46, 0.16), Line(-0.62, 0, -0.14, -0.46, 0.16))
        };

        public static IEnumerable<string> Names => Shapes.Keys;
        public static bool Has(string name) => Shapes.ContainsKey(name);

        public static byte[] Draw(string name, int size)
        {
            Shape shape = Shapes[name];
            return Mask(size, (x, y) => shape(x, y) * size / 2);
        }

        /// <summary>Прямоугольник со скруглением radius пикселей: растягивается по девяти частям.</summary>
        public static byte[] Rounded(int size, double radius)
        {
            Shape shape = Box(0, 0, 2, 2, radius * 2 / size);
            return Mask(size, (x, y) => shape(x, y) * size / 2 + 0.5);
        }

        private static byte[] Mask(int size, Shape pixels)
        {
            var data = new byte[size * size * 4];
            for (int y = 0, at = 0; y < size; y++)
                for (int x = 0; x < size; x++, at += 4)
                {
                    data[at] = data[at + 1] = data[at + 2] = 255;
                    data[at + 3] = (byte)(255 * Math.Max(0, Math.Min(1, 0.5 - pixels((x + 0.5) * 2 / size - 1, (y + 0.5) * 2 / size - 1))) + 0.5);
                }
            return data;
        }
    }
}
