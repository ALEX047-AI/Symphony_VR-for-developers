using System;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Обложки и логотип, нарисованные расчётом. Пиксели RGBA, строки снизу вверх, как в текстурах Unity.</summary>
    public static class CoverArt
    {
        /// <summary>Кольцо — один круг композиции: такты идут по часовой стрелке, лучи показывают настоящие ноты карты.</summary>
        public static byte[] Cover(Beatmap map, int size)
        {
            uint hash = 2166136261;
            foreach (char c in map.TrackId) hash = (hash ^ c) * 16777619;
            double hue = hash * 273616753u / 4294967296.0; // множитель подобран так, чтобы шесть встроенных обложек различались цветом
            const int Sectors = 96;
            System.Collections.Generic.IReadOnlyList<string> lanes = Melodic.Lanes(map.InstrumentProfile);
            var density = new double[Math.Min(7, lanes.Count), Sectors];
            foreach (BeatmapNote n in map.Notes)
            {
                int row = Math.Min(density.GetLength(0) - 1, Melodic.LaneOf(n.Instrument)), at = Math.Min(Sectors - 1, (int)(n.Time / map.Duration * Sectors));
                if (row >= 0) density[row, at] = Math.Min(1, density[row, at] + 0.34);
            }
            return Paint(size, (x, y) =>
            {
                double r = Math.Sqrt(x * x + y * y), angle = Math.Atan2(x, y) / (2 * Math.PI);
                if (angle < 0) angle += 1;
                (double, double, double) back = Hsv(hue, 0.65, 0.16 + 0.1 * (y + 1));
                if (r < 0.2) return Mix(back, Hsv(hue + 0.08, 0.5, 0.95), Edge(0.2 - r, size) * (r < 0.05 ? 0.2 : 1));
                double ring = (r - 0.28) / 0.13;
                if (ring < 0 || ring >= density.GetLength(0) || ring % 1 > 0.8) return back;
                double sector = angle * Sectors;
                return sector % 1 > 0.75 ? back : Mix(back, Hsv(hue + 0.08 + (int)ring * 0.07, 0.6, 1), 0.08 + 0.85 * density[(int)ring, (int)sector % Sectors]);
            });
        }

        /// <summary>Знак проекта: барабан сверху и две палочки, образующие букву V.</summary>
        public static byte[] Logo(int size) => Paint(size, (x, y) =>
        {
            (double, double, double) color = Mix((0.03, 0.035, 0.075), (0.09, 0.05, 0.2), (y + 1) / 2);
            double r = Math.Sqrt(x * x + y * y);
            color = Mix(color, (0.25, 0.8, 0.95), Edge(0.035 - Math.Abs(r - 0.78), size));
            color = Mix(color, (0.55, 0.35, 1), Edge(0.018 - Math.Abs(r - 0.66), size));
            foreach (int side in new[] { -1, 1 })
            {
                double stick = Segment(x, y, side * 0.06, -0.42, side * 0.4, 0.46), tip = Math.Sqrt(Math.Pow(x - side * 0.06, 2) + Math.Pow(y + 0.42, 2));
                color = Mix(color, (1, 0.8, 0.42), Math.Max(Edge(0.05 - stick, size), Edge(0.085 - tip, size)));
            }
            return color;
        });

        /// <summary>Знак проекта без фона: круг с прозрачными углами.</summary>
        public static byte[] Mark(int size)
        {
            byte[] data = Logo(size);
            for (int j = 0, p = 3; j < size; j++)
                for (int i = 0; i < size; i++, p += 4)
                    data[p] = (byte)(255 * Edge(0.86 - Math.Sqrt(Math.Pow((i + 0.5) / size * 2 - 1, 2) + Math.Pow((j + 0.5) / size * 2 - 1, 2)), size));
            return data;
        }

        internal static double Edge(double distance, int size) => Math.Max(0, Math.Min(1, distance * size / 2 + 0.5));

        internal static double Segment(double x, double y, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay, t = Math.Max(0, Math.Min(1, ((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)));
            return Math.Sqrt(Math.Pow(x - ax - dx * t, 2) + Math.Pow(y - ay - dy * t, 2));
        }

        internal static byte[] Paint(int size, Func<double, double, (double, double, double)> color)
        {
            var data = new byte[size * size * 4];
            for (int j = 0, p = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    (double r, double g, double b) = color((i + 0.5) / size * 2 - 1, (j + 0.5) / size * 2 - 1);
                    foreach (double v in new[] { r, g, b, 1 }) data[p++] = (byte)(Math.Max(0, Math.Min(1, v)) * 255);
                }
            return data;
        }

        internal static (double, double, double) Mix((double R, double G, double B) a, (double R, double G, double B) b, double k) =>
            (a.R + (b.R - a.R) * k, a.G + (b.G - a.G) * k, a.B + (b.B - a.B) * k);

        private static (double, double, double) Hsv(double h, double s, double v)
        {
            double Channel(double n) { double k = (n + (h - Math.Floor(h)) * 6) % 6; return v - v * s * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))); }
            return (Channel(5), Channel(3), Channel(1));
        }
    }
}
