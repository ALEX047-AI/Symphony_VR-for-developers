using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    public enum HitGrade { Perfect, Good, Miss }
    public enum NoteState { Pending, Hit, Missed }
    public enum HitOutcome { Scored, Extra, Stale }

    /// <summary>Настраиваемые правила оценки. Формулы описаны в docs/RHYTHM_ENGINE.md.</summary>
    public sealed class ScoreRules
    {
        public const double DefaultGoodMs = 120;
        public double PerfectWindow { get; }
        public double GoodWindow { get; }
        public bool ExtraHitBreaksCombo { get; }

        public ScoreRules(double perfectWindowMs = 50, double goodWindowMs = DefaultGoodMs, bool extraHitBreaksCombo = false)
        {
            if (!Guard.IsFinite(perfectWindowMs) || !Guard.IsFinite(goodWindowMs) || perfectWindowMs < 0 || goodWindowMs < perfectWindowMs)
                throw new ArgumentOutOfRangeException(nameof(goodWindowMs), "Некорректные окна оценки ударов.");
            PerfectWindow = perfectWindowMs / 1000;
            GoodWindow = goodWindowMs / 1000;
            ExtraHitBreaksCombo = extraHitBreaksCombo;
        }

        // Допуск 1 мкс убирает влияние двоичного округления на границе окна.
        private const double Epsilon = 1e-6;
        internal bool IsInside(double error) => Math.Abs(error) <= GoodWindow + Epsilon;
        internal double Deadline(double noteTime) => noteTime + GoodWindow + Epsilon;

        public HitGrade Grade(double errorSeconds)
        {
            Guard.Finite(errorSeconds, nameof(errorSeconds));
            double e = Math.Abs(errorSeconds);
            return e <= PerfectWindow + Epsilon ? HitGrade.Perfect : e <= GoodWindow + Epsilon ? HitGrade.Good : HitGrade.Miss;
        }

        public static int BasePoints(HitGrade grade) => grade == HitGrade.Perfect ? 100 : grade == HitGrade.Good ? 50 : 0;

        /// <summary>Множитель по длине комбо, включая текущий удар.</summary>
        public static int Multiplier(int combo) => combo >= 50 ? 4 : combo >= 25 ? 3 : combo >= 10 ? 2 : 1;
    }

    public readonly struct HitResult
    {
        public HitOutcome Outcome { get; }
        public HitGrade Grade { get; }
        public int Points { get; }
        public double ErrorMs { get; }
        public int NoteIndex { get; }

        public HitResult(HitOutcome outcome, HitGrade grade, int points, double errorMs, int noteIndex)
        {
            Outcome = outcome; Grade = grade; Points = points; ErrorMs = errorMs; NoteIndex = noteIndex;
        }
    }

    /// <summary>
    /// Детерминированное сопоставление ударов и нот. Результат зависит только от последовательности
    /// событий с метками времени и не зависит от частоты вызова Advance.
    /// </summary>
    public sealed class RhythmEngine
    {
        private readonly NoteState[] states;
        private readonly double[] errors;
        private readonly Dictionary<string, List<int>> lanes = new Dictionary<string, List<int>>();
        private int firstPending;
        private double resolvedTime = double.NegativeInfinity;

        public Beatmap Map { get; }
        public ScoreRules Rules { get; }
        public int Score { get; private set; }
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public int PerfectCount { get; private set; }
        public int GoodCount { get; private set; }
        public int MissCount { get; private set; }
        public int ExtraHits { get; private set; }
        public int ResolvedCount => PerfectCount + GoodCount + MissCount;
        public bool IsComplete => ResolvedCount == states.Length;

        /// <summary>Доля набранных базовых очков среди обработанных нот, 0..1.</summary>
        public double Accuracy => ResolvedCount == 0 ? 0 : (PerfectCount * 100.0 + GoodCount * 50.0) / (ResolvedCount * 100.0);

        public event Action<int> NoteMissed;

        public RhythmEngine(Beatmap map, ScoreRules rules = null)
        {
            Map = map ?? throw new ArgumentNullException(nameof(map));
            Rules = rules ?? new ScoreRules();
            states = new NoteState[map.Notes.Count];
            errors = new double[states.Length];
            for (int i = 0; i < states.Length; i++)
            {
                if (i > 0 && map.Notes[i].Time < map.Notes[i - 1].Time) throw new ArgumentException("Ноты должны идти по времени.");
                if (!lanes.TryGetValue(map.Notes[i].Instrument, out List<int> lane)) lanes[map.Notes[i].Instrument] = lane = new List<int>();
                lane.Add(i);
            }
        }

        public NoteState GetState(int index) => states[index];
        public double GetErrorMs(int index) => errors[index];

        /// <summary>Фиксирует пропуски нот, чьё окно закрылось к моменту time. Более раннее время игнорируется.</summary>
        public void Advance(double time)
        {
            Guard.Finite(time, nameof(time));
            if (time <= resolvedTime) return;
            resolvedTime = time;
            while (firstPending < states.Length)
            {
                if (states[firstPending] == NoteState.Pending)
                {
                    if (time <= Rules.Deadline(Map.Notes[firstPending].Time)) break;
                    MarkMiss(firstPending);
                }
                firstPending++;
            }
        }

        public HitResult Hit(string instrument, double time)
        {
            Guard.Finite(time, nameof(time));
            if (time < resolvedTime) return new HitResult(HitOutcome.Stale, HitGrade.Miss, 0, 0, -1);
            Advance(time);

            int best = -1;
            double bestError = 0;
            if (instrument != null && lanes.TryGetValue(instrument, out List<int> lane))
            {
                int k = lane.BinarySearch(firstPending);
                for (k = k < 0 ? ~k : k; k < lane.Count; k++)
                {
                    int i = lane[k];
                    double error = time - Map.Notes[i].Time;
                    if (error < 0 && !Rules.IsInside(error)) break;
                    if (states[i] != NoteState.Pending || !Rules.IsInside(error)) continue;
                    // При равном расстоянии выигрывает более ранняя нота.
                    if (best < 0 || Math.Abs(error) < Math.Abs(bestError)) { best = i; bestError = error; }
                }
            }
            if (best < 0)
            {
                ExtraHits++;
                if (Rules.ExtraHitBreaksCombo) Combo = 0;
                return new HitResult(HitOutcome.Extra, HitGrade.Miss, 0, 0, -1);
            }

            HitGrade grade = Rules.Grade(bestError);
            states[best] = NoteState.Hit;
            errors[best] = bestError * 1000;
            Combo++;
            MaxCombo = Math.Max(MaxCombo, Combo);
            int points = ScoreRules.BasePoints(grade) * ScoreRules.Multiplier(Combo);
            Score += points;
            if (grade == HitGrade.Perfect) PerfectCount++; else GoodCount++;
            return new HitResult(HitOutcome.Scored, grade, points, errors[best], best);
        }

        public void Finish()
        {
            for (; firstPending < states.Length; firstPending++)
                if (states[firstPending] == NoteState.Pending) MarkMiss(firstPending);
        }

        private void MarkMiss(int index)
        {
            states[index] = NoteState.Missed;
            MissCount++;
            Combo = 0;
            NoteMissed?.Invoke(index);
        }
    }

    public sealed class InstrumentStats
    {
        public string Instrument;
        public int Notes, Hits, Early, Late;
        public double MeanErrorMs, StdDevMs;
        public double MissRate => Notes == 0 ? 0 : 1.0 - (double)Hits / Notes;
    }

    /// <summary>Итог сессии. Все значения вычисляются из состояния движка.</summary>
    public sealed class SessionReport
    {
        public string TrackId;
        public int Score, MaxCombo, Perfect, Good, Miss, ExtraHits;
        public double Accuracy, MeanErrorMs, StdDevMs;
        public string Rank;
        public List<InstrumentStats> Instruments = new List<InstrumentStats>();

        public static string RankFor(double accuracy) =>
            accuracy >= 0.95 ? "S" : accuracy >= 0.9 ? "A" : accuracy >= 0.8 ? "B" : accuracy >= 0.7 ? "C" : "D";

        public static SessionReport From(RhythmEngine e)
        {
            var report = new SessionReport
            {
                TrackId = e.Map.TrackId, Score = e.Score, MaxCombo = e.MaxCombo, Perfect = e.PerfectCount, Good = e.GoodCount,
                Miss = e.MissCount, ExtraHits = e.ExtraHits, Accuracy = e.Accuracy, Rank = RankFor(e.Accuracy)
            };
            var all = new List<double>();
            var groups = new SortedDictionary<string, List<double>>(StringComparer.Ordinal);
            var stats = new Dictionary<string, InstrumentStats>();
            for (int i = 0; i < e.Map.Notes.Count; i++)
            {
                string id = e.Map.Notes[i].Instrument;
                if (!stats.TryGetValue(id, out InstrumentStats s))
                {
                    stats[id] = s = new InstrumentStats { Instrument = id };
                    groups[id] = new List<double>();
                }
                s.Notes++;
                if (e.GetState(i) != NoteState.Hit) continue;
                double error = e.GetErrorMs(i);
                s.Hits++;
                if (error < 0) s.Early++; else if (error > 0) s.Late++;
                groups[id].Add(error);
                all.Add(error);
            }
            foreach (KeyValuePair<string, List<double>> g in groups)
            {
                InstrumentStats s = stats[g.Key];
                (s.MeanErrorMs, s.StdDevMs) = MeanStd(g.Value);
                report.Instruments.Add(s);
            }
            (report.MeanErrorMs, report.StdDevMs) = MeanStd(all);
            return report;
        }

        private static (double, double) MeanStd(List<double> v)
        {
            if (v.Count == 0) return (0, 0);
            double mean = 0, sum = 0;
            foreach (double x in v) mean += x;
            mean /= v.Count;
            foreach (double x in v) sum += (x - mean) * (x - mean);
            return (mean, Math.Sqrt(sum / v.Count));
        }
    }
}
