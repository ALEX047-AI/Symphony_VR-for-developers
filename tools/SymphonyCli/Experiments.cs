using System;
using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;

namespace SymphonyVR.Cli
{
    /// <summary>Воспроизводимые измерения для документации. Данные синтетические, шлем не участвует.</summary>
    internal static class Experiments
    {
        private const int Phases = 200;   // положений удара относительно сетки кадров
        private const double Zone = 0.03; // толщина зоны при точечной проверке, м

        public static void Run()
        {
            var pad = new StrikePad(InstrumentIds.Snare, new Vec3(0, 0, 0), new Vec3(0, 1, 0), 0.17);
            Console.WriteLine($"1. Удары, найденные при 72 Гц, {Phases} фаз на скорость");
            Console.WriteLine("скорость м/с; отрезок %; точка %");
            foreach (double speed in new[] { 1.0, 2, 4, 6, 8, 12, 16 })
            {
                int swept = 0, point = 0;
                for (int k = 0; k < Phases; k++)
                {
                    double hit = 0.5 + k / (72.0 * Phases);
                    var detector = new StrikeDetector(new[] { pad });
                    bool inside = false, found = false;
                    for (int i = 0; i < 72; i++)
                    {
                        Vec3 tip = StickTrajectory.Swing(pad, i / 72.0, hit, 0.4, speed, 0.15);
                        found |= detector.Sample(i / 72.0, tip).HasValue;
                        inside |= tip.Y <= 0 && tip.Y >= -Zone;
                    }
                    if (found) swept++;
                    if (inside) point++;
                }
                Console.WriteLine($"{speed}; {100.0 * swept / Phases:F1}; {100.0 * point / Phases:F1}");
            }

            Console.WriteLine("2. Ошибка времени удара, взмах по синусоиде (скорость у поверхности 2,3 м/с), мс (средняя, наибольшая)");
            Console.WriteLine("частота Гц; интерполяция; время кадра");
            foreach (double fps in new[] { 72.0, 90, 120 })
            {
                var exact = new List<double>();
                var frame = new List<double>();
                for (int k = 0; k < Phases; k++)
                {
                    // Высота h(t) = 0,12 + 0,17·cos(6π(t − t₀)): движение с ускорением, а не равномерное.
                    double hit = 0.5 + k / (fps * Phases), top = hit - Math.Acos(-0.12 / 0.17) / (6 * Math.PI);
                    var detector = new StrikeDetector(new[] { pad });
                    for (int i = 0; i < fps; i++)
                    {
                        double t = i / fps;
                        Strike? s = detector.Sample(t, new Vec3(0, 0.12 + 0.17 * Math.Cos(6 * Math.PI * (t - top)), 0));
                        if (!s.HasValue || Math.Abs(t - hit) > 0.1) continue; // берётся один взмах
                        exact.Add(Math.Abs(s.Value.Time - hit) * 1000);
                        frame.Add(Math.Abs(i / fps - hit) * 1000);
                    }
                }
                Console.WriteLine($"{fps}; {exact.Average():F3}, {exact.Max():F3}; {frame.Average():F2}, {frame.Max():F2}");
            }

            Console.WriteLine("3. Виртуальный соперник, 100 запусков (точность %, среднее ± СКО)");
            foreach (DemoSong song in DemoSong.CreateAll())
                foreach (RivalLevel level in RivalLevel.All)
                {
                    double[] a = Enumerable.Range(1, 100).Select(seed => 100 * GameSession.Simulate(song.Map,
                        new RecordedInputProvider(VirtualPlayer.Perform(song.Map, level, (ulong)seed))).Accuracy).ToArray();
                    double mean = a.Average();
                    Console.WriteLine($"{song.Map.TrackId}; {level.Name}; {mean:F1} ± {Math.Sqrt(a.Average(x => (x - mean) * (x - mean))):F1}");
                }
        }
    }
}
