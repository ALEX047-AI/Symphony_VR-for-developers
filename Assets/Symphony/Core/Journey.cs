using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    public enum StepKind { Meet, Lesson, Tour, Daily, Song }

    /// <summary>
    /// Что предложить игроку на главном экране: знакомство, первые уроки, следующий концерт турне,
    /// остальные уроки, ритм дня, концерт без трёх звёзд и, наконец, композицию с самым слабым результатом.
    /// </summary>
    public readonly struct NextStep
    {
        public const int FirstLessons = 3;
        public readonly StepKind Kind;
        /// <summary>Урок, концерт турне или композиция; для знакомства и ритма дня пусто.</summary>
        public readonly string Id;

        private NextStep(StepKind kind, string id = "") { Kind = kind; Id = id; }

        public static NextStep For(PlayerProfile p, DateTime today)
        {
            if (!p.Met) return new NextStep(StepKind.Meet);
            Lesson lesson = Lesson.All().FirstOrDefault(l => !p.Lessons.Contains(l.Id));
            bool newcomer = p.Tour.Count == 0 && p.Lessons.Count < FirstLessons;
            if (newcomer && lesson != null) return new NextStep(StepKind.Lesson, lesson.Id);
            TourStop stop = Tour.Stops.Where((s, i) => Tour.IsOpen(p.Tour, i) && Tour.StarsAt(p.Tour, s) == 0).FirstOrDefault();
            if (stop != null) return new NextStep(StepKind.Tour, stop.Id);
            if (lesson != null) return new NextStep(StepKind.Lesson, lesson.Id);
            (string style, int number) = Composer.OfDay(today);
            if (!p.Best.ContainsKey(Composer.Compose(style, number).Map.TrackId + "-normal") && !p.Best.ContainsKey(Composer.Compose(style, number).Map.TrackId)) return new NextStep(StepKind.Daily);
            stop = Tour.Stops.Where((s, i) => Tour.IsOpen(p.Tour, i) && Tour.StarsAt(p.Tour, s) < Tour.MaxStars).OrderBy(s => Tour.StarsAt(p.Tour, s)).FirstOrDefault();
            if (stop != null) return new NextStep(StepKind.Tour, stop.Id);
            return p.Best.Count == 0 ? new NextStep(StepKind.Daily) : new NextStep(StepKind.Song, p.Best.OrderBy(b => b.Value.Accuracy).ThenBy(b => b.Key, StringComparer.Ordinal).First().Key);
        }
    }

    /// <summary>Главный экран: первая плитка во всю ширину, остальные рядами по три.</summary>
    public static class TileGrid
    {
        public const int Columns = 3;
        public static int RowsFor(int count) => (count - 1 + Columns - 1) / Columns;

        /// <summary>Выбор после стрелки: вверх и вниз — по рядам, влево и вправо — по порядку.</summary>
        public static int Move(int count, int selected, int step, int side)
        {
            if (count <= 1) return 0;
            if (side != 0) return (selected + side + count) % count;
            if (step == 0) return selected;
            int row = selected == 0 ? 0 : (selected - 1) / Columns + 1, column = selected == 0 ? 0 : (selected - 1) % Columns, rows = RowsFor(count) + 1;
            row = (row + step + rows) % rows;
            return row == 0 ? 0 : Math.Min(count - 1, 1 + (row - 1) * Columns + column);
        }
    }

    /// <summary>Конфетти после удачного концерта: путь каждого листка вычисляется от времени, без накопления по кадрам.</summary>
    public static class Confetti
    {
        public const int Count = 180;
        public const double Duration = 8, MinAccuracy = 0.78;

        public static (Vec3 Place, double Turn, double Flip, double Size, int Tint) At(int index, double time)
        {
            double R(int k) { double x = Math.Sin(index * 127.1 + k * 311.7) * 43758.5453; return x - Math.Floor(x); }
            double start = R(1) * 0.7, t = Math.Max(0, time - start), side = index % 2 == 0 ? -1 : 1;
            const double Drag = 1.5, Fall = 0.62;
            double Reach(double v) => v / Drag * (1 - Math.Exp(-Drag * t));
            double y = 0.25 + Reach(6.2 + R(2) * 3.4 + Fall) - Fall * t;
            double x = side * (3.1 - Reach(1.2 + R(3) * 3.6)) + Math.Sin(t * (1.5 + R(4)) + index) * 0.12 * Math.Min(1, t);
            double z = 3.2 - Reach((R(5) - 0.45) * 2.6);
            bool landed = y <= 0.02;
            double shown = time < start ? 0 : Math.Min(1, (Duration - time) * 1.2);
            return (new Vec3(x, Math.Max(0.02, y), z), t * (landed ? 0 : 2 + R(6) * 3) + index, landed ? 0 : t * (4 + R(7) * 5), 0.035 * Math.Max(0, shown), index % 5);
        }
    }
}
