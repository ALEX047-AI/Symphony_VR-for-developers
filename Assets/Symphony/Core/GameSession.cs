using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Игровое действие — единый контракт для клавиатуры, геймпада, VR, записи и соперника.</summary>
    public readonly struct GameAction
    {
        /// <summary>Позиция композиции в секундах до поправки на калибровку.</summary>
        public double Time { get; }
        public string Instrument { get; }
        public string Source { get; }
        public double Velocity { get; }

        public GameAction(double time, string instrument, string source, double velocity = 0.8)
        {
            Guard.Finite(time, nameof(time));
            Time = time;
            Instrument = instrument ?? throw new ArgumentNullException(nameof(instrument));
            Source = source ?? "";
            Velocity = velocity;
        }
    }

    /// <summary>Поставщик действий, известных заранее: запись или виртуальный исполнитель.</summary>
    public interface IActionProvider
    {
        /// <summary>Выдаёт ещё не выданные действия с временем не позже time.</summary>
        void Collect(double time, List<GameAction> output);
    }

    public sealed class RecordedInputProvider : IActionProvider
    {
        private readonly List<GameAction> actions;
        private int next;

        public RecordedInputProvider(IEnumerable<GameAction> source)
        {
            actions = source.OrderBy(a => a.Time).ToList(); // OrderBy устойчив: порядок равных меток сохраняется
        }

        public void Collect(double time, List<GameAction> output)
        {
            while (next < actions.Count && actions[next].Time <= time) output.Add(actions[next++]);
        }
    }

    public sealed class Replay
    {
        public const int Version = 1;
        public string TrackId = "";
        public double LatencyMs;
        public List<GameAction> Actions = new List<GameAction>();
        /// <summary>Итог исполнения и отпечаток нот, на которых оно сыграно.</summary>
        public int Score;
        public double Accuracy;
        public string MapKey = "", Date = "";

        /// <summary>Отпечаток нот и темпа: меняется вместе с ними, но не зависит от названия.</summary>
        public static string KeyOf(Beatmap map)
        {
            ulong hash = 14695981039346656037;
            void Add(string s) { foreach (char c in s) hash = unchecked((hash ^ c) * 1099511628211); }
            foreach (BeatmapNote n in map.Notes) Add(Math.Round(n.Time * 1000) + n.Instrument);
            Add("/" + Math.Round(map.Duration * 1000) + "/" + Math.Round(map.TimingOffset * 1000));
            return hash.ToString("x16");
        }

        /// <summary>Удары без задержки звука, на которой была сыграна запись: так их можно повторить на любом устройстве.</summary>
        public List<GameAction> Aligned() => Actions.Select(a => new GameAction(a.Time - LatencyMs / 1000, a.Instrument, a.Source, a.Velocity)).ToList();

        public string Write() => Json.Write(new Dictionary<string, object>
        {
            ["replayVersion"] = Version, ["trackId"] = TrackId, ["latencyMs"] = LatencyMs, ["score"] = Score, ["accuracy"] = Accuracy, ["mapKey"] = MapKey, ["date"] = Date,
            ["actions"] = Actions.Select(a => (object)new Dictionary<string, object>
            {
                ["time"] = a.Time, ["instrument"] = a.Instrument, ["source"] = a.Source, ["velocity"] = a.Velocity
            }).ToList()
        });

        public static Replay Parse(string json)
        {
            Dictionary<string, object> o = Json.Obj(Json.Parse(json), "Запись");
            if (Json.Int(o, "replayVersion", 0) != Version) throw new JsonFormatException("Версия записи не поддерживается.");
            var replay = new Replay { TrackId = Json.Str(o, "trackId"), LatencyMs = Json.Num(o, "latencyMs", 0), Score = Json.Int(o, "score", 0), Accuracy = Json.Num(o, "accuracy", 0), MapKey = Json.Str(o, "mapKey"), Date = Json.Str(o, "date") };
            foreach (object item in Json.Arr(o, "actions"))
            {
                Dictionary<string, object> a = Json.Obj(item, "Действие");
                if (!a.ContainsKey("time")) throw new JsonFormatException("Действие без времени.");
                replay.Actions.Add(new GameAction(Json.Num(a, "time", 0), Json.Str(a, "instrument"), Json.Str(a, "source"), Json.Num(a, "velocity", 0.8)));
            }
            return replay;
        }
    }

    /// <summary>
    /// Игровая сессия: принимает действия, упорядочивает их по времени и передаёт движку.
    /// Пропуски фиксируются с запасом InputGrace, чтобы событие, доставленное кадром позже, не потерялось.
    /// </summary>
    public sealed class GameSession
    {
        public const double InputGrace = 0.05;
        private readonly List<GameAction> pending = new List<GameAction>();
        private readonly double shift;

        public RhythmEngine Engine { get; }
        public Replay Recording { get; }
        public bool IsFinished { get; private set; }
        public event Action<GameAction, HitResult> Judged;

        /// <param name="latencyMs">Положительная задержка вычитается из времени удара.</param>
        public GameSession(Beatmap map, ScoreRules rules = null, double latencyMs = 0)
        {
            Guard.Finite(latencyMs, nameof(latencyMs));
            Engine = new RhythmEngine(map, rules);
            Recording = new Replay { TrackId = map.TrackId, LatencyMs = latencyMs };
            shift = latencyMs / 1000 + map.TimingOffset;
        }

        public void Submit(GameAction action)
        {
            if (IsFinished) return;
            int i = pending.Count;
            while (i > 0 && pending[i - 1].Time > action.Time) i--;
            pending.Insert(i, action);
        }

        public void Update(double songTime)
        {
            if (IsFinished) return;
            int n = 0;
            while (n < pending.Count && pending[n].Time <= songTime) Process(pending[n++]);
            pending.RemoveRange(0, n);
            Engine.Advance(songTime - shift - InputGrace);
            if (songTime - shift - InputGrace > Engine.Map.Duration) Finish();
        }

        public SessionReport Finish()
        {
            if (!IsFinished)
            {
                foreach (GameAction a in pending) Process(a);
                pending.Clear();
                Engine.Finish();
                IsFinished = true;
            }
            return SessionReport.From(Engine);
        }

        private void Process(GameAction action)
        {
            HitResult result = Engine.Hit(action.Instrument, action.Time - shift);
            Recording.Actions.Add(action);
            Judged?.Invoke(action, result);
        }

        /// <summary>Полный прогон без реального времени — для повторов, соперника и тестов.</summary>
        public static SessionReport Simulate(Beatmap map, IActionProvider provider, double frameRate = 90, double latencyMs = 0, ScoreRules rules = null)
        {
            if (!(frameRate > 0)) throw new ArgumentOutOfRangeException(nameof(frameRate));
            var session = new GameSession(map, rules, latencyMs);
            var buffer = new List<GameAction>();
            for (long frame = 0; !session.IsFinished; frame++)
            {
                double time = -1 + frame / frameRate;
                buffer.Clear();
                provider.Collect(time, buffer);
                foreach (GameAction a in buffer) session.Submit(a);
                session.Update(time);
            }
            return session.Finish();
        }
    }
}
