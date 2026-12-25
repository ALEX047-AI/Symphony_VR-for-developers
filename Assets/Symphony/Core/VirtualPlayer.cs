using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Собственный генератор: одинаковая последовательность на всех версиях .NET и Unity.</summary>
    public sealed class SeededRandom
    {
        private ulong state;
        public SeededRandom(ulong seed) { state = seed; }

        public double Next() // SplitMix64
        {
            ulong z = unchecked(state += 0x9E3779B97F4A7C15UL);
            z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
            return ((z ^ (z >> 31)) >> 11) * (1.0 / (1UL << 53));
        }

        public double Gaussian() =>
            Math.Sqrt(-2 * Math.Log(1 - Next())) * Math.Cos(2 * Math.PI * Next());
    }

    public sealed class RivalLevel
    {
        public string Name { get; }
        public double JitterMs { get; }       // независимая ошибка каждого удара
        public double DriftMs { get; }        // шаг медленного ухода ритма
        public double SkipChance { get; }
        public RivalLevel(string name, double jitterMs, double driftMs, double skipChance)
        {
            if (!(jitterMs >= 0) || !(driftMs >= 0) || !(skipChance >= 0 && skipChance <= 1)) throw new ArgumentOutOfRangeException(nameof(skipChance));
            Name = name; JitterMs = jitterMs; DriftMs = driftMs; SkipChance = skipChance;
        }

        public static readonly RivalLevel Novice = new RivalLevel("novice", 55, 6, 0.15);
        public static readonly RivalLevel Musician = new RivalLevel("musician", 30, 3, 0.05);
        public static readonly RivalLevel Virtuoso = new RivalLevel("virtuoso", 14, 1, 0.01);
        public static readonly IReadOnlyList<RivalLevel> All = new[] { Novice, Musician, Virtuoso };
    }

    /// <summary>
    /// Виртуальный соперник. Это статистическая модель исполнителя, а не нейросеть. Он создаёт обычные
    /// игровые действия, и их оценивает тот же RhythmEngine, что и действия игрока.
    /// </summary>
    public static class VirtualPlayer
    {
        public static List<GameAction> Perform(Beatmap map, RivalLevel level, ulong seed)
        {
            var random = new SeededRandom(seed);
            var actions = new List<GameAction>();
            double drift = 0;
            foreach (BeatmapNote note in map.Notes)
            {
                // Числа берутся для каждой ноты, чтобы пропуск не сдвигал остальные случайные значения.
                double skip = random.Next(), jitter = random.Gaussian(), step = random.Gaussian();
                drift = drift * 0.95 + step * level.DriftMs;
                if (skip < level.SkipChance) continue;
                actions.Add(new GameAction(note.Time + map.TimingOffset + (jitter * level.JitterMs + drift) / 1000, note.Instrument, "rival", note.Velocity));
            }
            return actions;
        }
    }

    public enum AdviceKind { WeakInstrument, PlaysEarly, PlaysLate, UnevenRhythm, HardSection, LostRhythm, SlowDown, SpeedUp }

    public sealed class Advice
    {
        public AdviceKind Kind;
        public string Instrument = "";
        public double From, To;   // фрагмент композиции, с
        public double Value;      // измеренное значение, на котором основан совет
    }

    /// <summary>Тренер на измеримых правилах. Каждый совет ссылается на конкретное число.</summary>
    public static class Coach
    {
        public const int MinNotes = 8;
        public const double SectionSeconds = 4;

        public static List<Advice> Analyze(RhythmEngine e)
        {
            var result = new List<Advice>();
            SessionReport report = SessionReport.From(e);
            int hits = report.Perfect + report.Good;
            if (e.ResolvedCount < MinNotes) return result; // данных мало — советы не выдаются

            foreach (InstrumentStats s in report.Instruments)
                if (s.Notes >= MinNotes && s.MissRate >= 0.25)
                    result.Add(new Advice { Kind = AdviceKind.WeakInstrument, Instrument = s.Instrument, Value = s.MissRate });
            if (hits >= MinNotes && Math.Abs(report.MeanErrorMs) >= 15)
                result.Add(new Advice { Kind = report.MeanErrorMs < 0 ? AdviceKind.PlaysEarly : AdviceKind.PlaysLate, Value = report.MeanErrorMs });
            if (hits >= MinNotes && report.StdDevMs >= 45)
                result.Add(new Advice { Kind = AdviceKind.UnevenRhythm, Value = report.StdDevMs });

            for (double from = 0; from < e.Map.Duration; from += SectionSeconds)
            {
                int total = 0, missed = 0;
                for (int i = 0; i < e.Map.Notes.Count; i++)
                {
                    double t = e.Map.Notes[i].Time;
                    if (t < from || t >= from + SectionSeconds) continue;
                    total++;
                    if (e.GetState(i) == NoteState.Missed) missed++;
                }
                double rate = total == 0 ? 0 : (double)missed / total;
                if (total >= 4 && rate >= 0.5)
                    result.Add(new Advice { Kind = AdviceKind.HardSection, From = from, To = Math.Min(from + SectionSeconds, e.Map.Duration), Value = rate });
            }

            int run = 0, start = 0;
            for (int i = 0; i <= e.Map.Notes.Count; i++)
            {
                if (i < e.Map.Notes.Count && e.GetState(i) == NoteState.Missed) { if (run++ == 0) start = i; continue; }
                if (run >= 5) result.Add(new Advice { Kind = AdviceKind.LostRhythm, From = e.Map.Notes[start].Time, To = e.Map.Notes[i - 1].Time, Value = run });
                run = 0;
            }

            if (report.Accuracy < 0.6) result.Add(new Advice { Kind = AdviceKind.SlowDown, Value = report.Accuracy });
            else if (report.Accuracy >= 0.95) result.Add(new Advice { Kind = AdviceKind.SpeedUp, Value = report.Accuracy });
            return result;
        }
    }
}
