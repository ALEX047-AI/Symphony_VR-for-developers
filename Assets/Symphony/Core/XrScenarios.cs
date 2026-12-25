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

        public List<string> Run(IReadOnlyList<StrikePad> pads, double frameRate)
        {
            var hands = new[] { new StrikeDetector(pads), new StrikeDetector(pads) };
            var hits = new List<string>();
            for (int i = 0; i / frameRate <= Duration; i++)
                for (int h = 0; h < 2; h++)
                {
                    double t = i / frameRate;
                    Vec3? tip = h == 0 ? Left(t) : Right(t);
                    if (!tip.HasValue) { hands[h].ResetTracking(); continue; }
                    Strike? s = hands[h].Sample(t, tip.Value);
                    if (s.HasValue) hits.Add(s.Value.Instrument);
                }
            return hits;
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
