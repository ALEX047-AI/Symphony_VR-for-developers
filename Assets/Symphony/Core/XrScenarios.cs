using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>
    /// Автоматические сценарии XR Sandbox. Траектории идут через тот же StrikeDetector, что и настоящие контроллеры.
    /// Они проверяют алгоритм, но не заменяют испытания на шлеме.
    /// </summary>
    public sealed class XrScenario
    {
        public string Id { get; private set; }
        public double Duration { get; private set; }
        /// <summary>Ожидаемые инструменты в порядке ударов; при одновременных ударах — сначала левая рука.</summary>
        public string[] Expected { get; private set; }
        /// <summary>Моменты записанных образцов. Повтор идёт ровно по ним, поэтому даёт те же удары. У рассчитанных сценариев — null.</summary>
        public IReadOnlyList<double> Moments { get; private set; }
        private Func<double, Vec3?> left, right;

        /// <summary>Положение кончика палочки; null — трекинг потерян.</summary>
        public Vec3? Left(double t) => left(t);
        public Vec3? Right(double t) => right(t);

        public static IReadOnlyList<XrScenario> All(IReadOnlyList<StrikePad> pads)
        {
            StrikePad snare = pads.Single(p => p.Instrument == InstrumentIds.Snare), tom = pads.Single(p => p.Instrument == InstrumentIds.Tom);
            Func<double, Vec3?> restL = t => new Vec3(-0.3, 1.2, 0.2), restR = t => new Vec3(0.3, 1.2, 0.2);
            Func<double, Vec3?> Hit(StrikePad p, double at, double height = 0.25, double speed = 3, double depth = 0.05) =>
                t => StickTrajectory.Swing(p, t, at, height, speed, depth);
            XrScenario Make(string id, double duration, Func<double, Vec3?> l, Func<double, Vec3?> r, params string[] expected) =>
                new XrScenario { Id = id, Duration = duration, left = l, right = r, Expected = expected };
            const string S = InstrumentIds.Snare, T = InstrumentIds.Tom;
            return new[]
            {
                Make("single", 1, restL, Hit(snare, 0.5), S),
                Make("series", 1.55, restL, t => StickTrajectory.Swing(snare, t % 0.25, 0.12, 0.2, 3, 0.05), S, S, S, S, S, S),
                Make("both-hands", 1, Hit(snare, 0.5), Hit(tom, 0.5), S, T),
                Make("fast", 1, restL, Hit(snare, 0.5, 0.6, 18, 0.25), S),
                Make("touch", 2, restL, Hit(snare, 1, 0.1, 0.2, 0.02)),
                Make("repeat", 1.2, restL, t => t < 0.6 ? Hit(snare, 0.3)(t) : Hit(snare, 0.9)(t), S, S),
                Make("wrong-direction", 0.6, restL, t => snare.Center + snare.Normal * (-0.2 + t)),
                Make("tracking-lost", 1, restL, t => t > 0.4 && t < 0.6 ? null : Hit(snare, 0.5)(t)),
                Make("tracking-recovered", 1.6, restL, t => t > 0.2 && t < 0.5 ? null : Hit(snare, 1)(t), S)
            };
        }

        /// <summary>Повтор движений, записанных в лаборатории. Между образцами положение линейно интерполируется.</summary>
        public static XrScenario FromTake(TrajectoryTake take) => new XrScenario
        {
            Id = "take", Duration = take.Duration, Expected = take.Hits.ToArray(), left = t => take.At(0, t), right = t => take.At(1, t), Moments = take.Moments
        };

        public List<string> Run(IReadOnlyList<StrikePad> pads, double frameRate)
        {
            var hands = new[] { new StrikeDetector(pads), new StrikeDetector(pads) };
            var hits = new List<string>();
            for (int i = 0; Moments != null ? i < Moments.Count : i / frameRate <= Duration; i++)
                for (int h = 0; h < 2; h++)
                {
                    double t = Moments != null ? Moments[i] : i / frameRate;
                    Vec3? tip = h == 0 ? Left(t) : Right(t);
                    if (!tip.HasValue) { hands[h].ResetTracking(); continue; }
                    Strike? s = hands[h].Sample(t, tip.Value);
                    if (s.HasValue) hits.Add(s.Value.Instrument);
                }
            return hits;
        }
    }

    /// <summary>Записанные траектории двух палочек и удары, которые распознал детектор во время записи.</summary>
    public sealed class TrajectoryTake
    {
        public const double MaxDuration = 60;
        private readonly List<(double Time, Vec3? Left, Vec3? Right)> samples = new List<(double, Vec3?, Vec3?)>();
        public readonly List<string> Hits = new List<string>();
        public double Duration => samples.Count == 0 ? 0 : samples[samples.Count - 1].Time;
        public int Count => samples.Count;
        public IReadOnlyList<double> Moments => samples.Select(s => s.Time).ToArray();

        public void Add(double time, Vec3? left, Vec3? right) { if (samples.Count == 0 || time > Duration) samples.Add((time, left, right)); }

        /// <summary>null означает потерю трекинга в этот момент.</summary>
        public Vec3? At(int hand, double time)
        {
            int low = 0, high = samples.Count;
            while (low < high) { int middle = (low + high) / 2; if (samples[middle].Time < time) low = middle + 1; else high = middle; }
            Vec3? Pick(int i) => hand == 0 ? samples[i].Left : samples[i].Right;
            if (low == samples.Count) return samples.Count == 0 ? null : Pick(low - 1);
            Vec3? after = Pick(low), before = low == 0 ? after : Pick(low - 1);
            if (!after.HasValue || !before.HasValue || low == 0) return after;
            double k = (time - samples[low - 1].Time) / (samples[low].Time - samples[low - 1].Time);
            return before.Value + (after.Value - before.Value) * k;
        }
    }

    public enum CheckStatus { NotRun, Passed, Failed, Skipped }

    /// <summary>Отчёт испытаний Quest 3. Не содержит имени пользователя, серийных номеров и сетевых данных.</summary>
    public sealed class DiagnosticReport
    {
        public static readonly IReadOnlyList<string> CheckIds = new[]
        {
            "launch", "openxr", "head", "left-controller", "right-controller", "sticks", "instruments", "simultaneous",
            "sound", "haptics", "calibration", "sync", "pause", "performance", "finish"
        };

        public readonly SortedDictionary<string, string> Environment = new SortedDictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, (CheckStatus Status, string Details, double Time)> checks = new Dictionary<string, (CheckStatus, string, double)>();
        public readonly List<string> Errors = new List<string>();
        public readonly List<GameAction> Strikes = new List<GameAction>();

        public CheckStatus StatusOf(string id) => checks.TryGetValue(id, out var c) ? c.Status : CheckStatus.NotRun;

        public void Set(string id, CheckStatus status, string details, double time)
        {
            if (!CheckIds.Contains(id)) throw new ArgumentException("Неизвестная проверка " + id);
            checks[id] = (status, details ?? "", time);
        }

        /// <summary>Тот же отчёт обычным текстом. Статусы совпадают с программой испытаний.</summary>
        public string WriteText()
        {
            string Word(CheckStatus s) => s == CheckStatus.Passed ? "PASS" : s == CheckStatus.Failed ? "FAIL" : s == CheckStatus.Skipped ? "BLOCKED" : "NOT RUN";
            var lines = new List<string> { "Symphony VR, отчёт проверки на шлеме", "" };
            lines.AddRange(Environment.Select(p => p.Key + ": " + p.Value));
            lines.Add("");
            lines.AddRange(CheckIds.Select(id => Word(StatusOf(id)).PadRight(8) + id + (checks.TryGetValue(id, out var c) && c.Details.Length > 0 ? " — " + c.Details : "")));
            lines.Add("");
            lines.Add("Ударов записано: " + Strikes.Count + ", ошибок: " + Errors.Count);
            lines.AddRange(Errors);
            return string.Join("\n", lines) + "\n";
        }

        public string Write() => Json.Write(new Dictionary<string, object>
        {
            ["reportVersion"] = 1,
            ["environment"] = Environment.ToDictionary(p => p.Key, p => (object)p.Value),
            ["checks"] = CheckIds.Select(id => (object)new Dictionary<string, object>
            {
                ["id"] = id, ["status"] = StatusOf(id).ToString(),
                ["details"] = checks.TryGetValue(id, out var c) ? c.Details : "", ["seconds"] = checks.TryGetValue(id, out c) ? c.Time : 0.0
            }).ToList(),
            ["errors"] = Errors.Cast<object>().ToList(),
            ["strikes"] = Strikes.Select(s => (object)new Dictionary<string, object>
                { ["time"] = s.Time, ["instrument"] = s.Instrument, ["source"] = s.Source, ["velocity"] = s.Velocity }).ToList()
        });
    }

    /// <summary>Статистика длительности кадров по реальным измерениям.</summary>
    public sealed class FrameStats
    {
        private readonly List<double> frames = new List<double>();
        public int Count => frames.Count;
        public void Clear() => frames.Clear();
        public void Add(double seconds) { if (Guard.IsFinite(seconds) && seconds > 0) frames.Add(seconds); }
        public double AverageFps => frames.Count == 0 ? 0 : frames.Count / frames.Sum();

        /// <summary>Длительность кадра в мс, которую не превышает доля p кадров.</summary>
        public double PercentileMs(double p)
        {
            if (frames.Count == 0) return 0;
            List<double> sorted = frames.OrderBy(x => x).ToList();
            return sorted[Math.Max(0, Math.Min(sorted.Count - 1, (int)Math.Ceiling(p * sorted.Count) - 1))] * 1000;
        }
    }
}
