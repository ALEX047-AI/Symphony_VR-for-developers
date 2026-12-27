using System;

namespace SymphonyVR.Core
{
    /// <summary>Чем управляет шейдер сцены: каждая вершина фигуры знает, к чему она относится.</summary>
    public enum LifeKind { None, Body, Head, Eye, Brow, Mouth, RaisedLeft, RaisedRight, ClapLeft, ClapRight, RestLeft, RestRight }

    /// <summary>
    /// Живая деталь фигуры. Движение считает видеокарта в StageLife.hlsl, поэтому у каждого зрителя свой ритм,
    /// а число вызовов отрисовки не растёт.
    /// </summary>
    public struct Life
    {
        public LifeKind Kind;
        /// <summary>Основание шеи: вокруг него наклоняется голова, от него же отсчитаны плечи и глаза.</summary>
        public Vec3 Neck;
        /// <summary>Поворот фигуры, сдвиг ритма 0..1, рост и высота шеи над полом.</summary>
        public double Turn, Phase, Height, Rise;
        /// <summary>Зритель подпрыгивает и качается; музыкант двигает только головой и лицом.</summary>
        public bool Crowd;
    }

    /// <summary>Движение руки музыканта по доле такта: смычок, медиатор, клавиши, кулиса, дирижёрская сетка.</summary>
    public sealed class Gesture
    {
        public string Kind = "tap";
        public Vec3 Shoulder, Elbow, Hand;
        /// <summary>Куда ходит рука и на сколько, м; Across — второе направление.</summary>
        public Vec3 Along, Across;

        // Сетки на 2, 3 и 4 доли: куда приходит рука на каждую долю, вбок и вверх.
        private static readonly double[][] Two = { new[] { 0, -1.0 }, new[] { 0.25, 0.8 } };
        private static readonly double[][] Three = { new[] { 0, -1.0 }, new[] { 0.9, -0.35 }, new[] { 0.1, 0.8 } };
        private static readonly double[][] Four = { new[] { 0, -1.0 }, new[] { -0.8, -0.4 }, new[] { 0.95, -0.35 }, new[] { 0.1, 0.8 } };

        /// <summary>Смещение кисти от исходного места.</summary>
        public Vec3 Offset(double beat, int beatsPerBar = 4)
        {
            double Wave(double period) => Math.Sin(2 * Math.PI * beat / period);
            double eighth = beat * 2 - Math.Floor(beat * 2), press = Math.Pow(1 - eighth, 3); // быстро вниз, плавно назад
            switch (Kind)
            {
                case "bow": return Along * (0.92 * Wave(2) + 0.08 * Wave(1)) + Across * Math.Cos(Math.PI * beat);
                case "strum": return Along * Math.Cos(2 * Math.PI * beat);
                case "keys": return Across * (0.7 * Wave(8) + 0.3 * Wave(3)) + Along * press;
                case "slide": // кулиса стоит на доле и переезжает к следующей
                    int k = (int)Math.Floor(beat);
                    double Position(int i) => ((i * 5 % 7 + 7) % 7) / 6.0;
                    double move = Ease(Math.Max(0, (beat - k - 0.7) / 0.3));
                    return Along * (Position(k) + (Position(k + 1) - Position(k)) * move);
                case "wave": return Along * Wave(4) + Across * Math.Cos(Math.PI * beat);
                case "conduct": return Conduct(beat, beatsPerBar);
                default: return Along * press;
            }
        }

        private Vec3 Conduct(double beat, int count)
        {
            double[][] grid = count == 2 ? Two : count == 3 ? Three : Four;
            double place = beat - Math.Floor(beat / count) * count;
            int i = Math.Min(count - 1, (int)place);
            double u = place - i;
            double[] a = grid[i % grid.Length], b = grid[(i + 1) % count % grid.Length];
            double way = Ease(u), bounce = Math.Sin(Math.PI * Math.Min(1, u * 1.6)) * 0.45; // отскок сразу после доли
            return Across * (a[0] + (b[0] - a[0]) * way) + Along * (a[1] + (b[1] - a[1]) * way + bounce);
        }

        private static double Ease(double u) => u * u * (3 - 2 * u);

        /// <summary>Локоть и кисть в этот момент; длины плеча и предплечья не меняются.</summary>
        public (Vec3 Elbow, Vec3 Hand) At(double beat, int beatsPerBar, double amount)
        {
            Vec3 hand = Hand + Offset(beat, beatsPerBar) * amount;
            double upper = (Elbow - Shoulder).Length, fore = (Hand - Elbow).Length;
            Vec3 reach = hand - Shoulder;
            double longest = (upper + fore) * 0.999;
            if (reach.Length > longest) hand = Shoulder + reach.Normalized() * longest;
            return (DrummerMotion.Elbow(Shoulder, hand, Elbow - (Shoulder + Hand) * 0.5, upper, fore), hand);
        }
    }

    /// <summary>Настроение зала по игре: растёт с серией попаданий, после концерта становится овацией.</summary>
    public static class CrowdMood
    {
        public static double Of(int combo) => Math.Min(1, Math.Max(0, combo - 8) / 60.0);
    }
}
