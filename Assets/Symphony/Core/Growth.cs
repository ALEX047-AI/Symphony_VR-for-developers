using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Распределение отклонений засчитанных ударов по интервалам: виден сдвиг и разброс.</summary>
    public static class ErrorHistogram
    {
        public static int[] From(RhythmEngine engine, int bins = 12)
        {
            if (bins < 2) throw new ArgumentOutOfRangeException(nameof(bins));
            var result = new int[bins];
            double window = engine.Rules.GoodWindow * 1000;
            for (int i = 0; i < engine.Map.Notes.Count; i++)
                if (engine.GetState(i) == NoteState.Hit)
                    result[Math.Max(0, Math.Min(bins - 1, (int)((engine.GetErrorMs(i) + window) / (2 * window) * bins)))]++;
            return result;
        }
    }

    /// <summary>
    /// Соперник под уровень игрока. Навык подбирается так, чтобы средняя точность соперника на этой карте
    /// совпала с целевой; его удары по-прежнему оценивает общий движок. При одном seed результат повторяется.
    /// </summary>
    public static class AdaptiveRival
    {
        public const string Name = "adaptive";
        private const int Trials = 3;

        public static RivalLevel WithSkill(double skill)
        {
            skill = Math.Max(0, Math.Min(1, skill));
            double weak = 1 - skill;
            return new RivalLevel(Name, 5 + 95 * weak, 8 * weak, 0.5 * weak * weak);
        }

        /// <summary>Цель — средняя точность последних игр и небольшой запас, чтобы соперник тянул вперёд.</summary>
        public static double TargetFor(IEnumerable<HistoryEntry> history)
        {
            List<double> last = history.Reverse().Take(5).Select(h => h.Accuracy).ToList();
            return last.Count == 0 ? 0.6 : Math.Max(0.3, Math.Min(0.98, last.Average() + 0.03));
        }

        public static RivalLevel For(Beatmap map, double targetAccuracy, ulong seed)
        {
            double low = 0, high = 1;
            for (int step = 0; step < 7; step++)
            {
                double middle = (low + high) / 2;
                if (Accuracy(map, WithSkill(middle), seed) < targetAccuracy) low = middle; else high = middle;
            }
            return WithSkill((low + high) / 2);
        }

        private static double Accuracy(Beatmap map, RivalLevel level, ulong seed) =>
            Enumerable.Range(1, Trials).Average(i => GameSession.Simulate(map, new RecordedInputProvider(VirtualPlayer.Perform(map, level, seed + (ulong)i))).Accuracy);
    }

    public enum PlanKind { NextLesson, Steady, Instrument, Calibrate, Improved, Harder }

    /// <summary>Совет по истории игр. LessonId указывает упражнение, если оно есть.</summary>
    public sealed class PlanItem
    {
        public PlanKind Kind;
        public string LessonId = "", Instrument = "", TrackId = "";
        public double Before, After;
    }

    /// <summary>План занятий: правила над измеренной историей, без языковой модели.</summary>
    public static class TrainingPlan
    {
        private static readonly Dictionary<string, string> Exercises = new Dictionary<string, string>
        {
            [InstrumentIds.Kick] = "backbeat", [InstrumentIds.Snare] = "backbeat", [InstrumentIds.HiHat] = "eighths",
            [InstrumentIds.Tom] = "toms", [InstrumentIds.Crash] = "fill", [InstrumentIds.Floor] = "toms", [InstrumentIds.Ride] = "ride"
        };

        public static List<PlanItem> Build(PlayerProfile profile)
        {
            var plan = new List<PlanItem>();
            List<HistoryEntry> last = Enumerable.Reverse(profile.History).Take(5).ToList();
            if (last.Count >= 3)
            {
                double mean = last.Average(h => h.MeanErrorMs), spread = last.Average(h => h.StdDevMs);
                if (Math.Abs(mean) > 25 && last.All(h => Math.Sign(h.MeanErrorMs) == Math.Sign(mean))) plan.Add(new PlanItem { Kind = PlanKind.Calibrate, After = mean });
                if (spread > 45) plan.Add(new PlanItem { Kind = PlanKind.Steady, LessonId = "snare", After = spread });
                IGrouping<string, HistoryEntry> weak = last.Where(h => h.Weak.Length > 0).GroupBy(h => h.Weak).OrderByDescending(g => g.Count()).FirstOrDefault();
                if (weak != null && weak.Count() >= 2 && Exercises.TryGetValue(weak.Key, out string lesson))
                    plan.Add(new PlanItem { Kind = PlanKind.Instrument, Instrument = weak.Key, LessonId = lesson, After = weak.Count() });
                if (last.Average(h => h.Accuracy) > 0.93) plan.Add(new PlanItem { Kind = PlanKind.Harder, After = last.Average(h => h.Accuracy) });
            }
            Lesson next = Lesson.All().FirstOrDefault(l => !profile.Lessons.Contains(l.Id));
            if (next != null) plan.Add(new PlanItem { Kind = PlanKind.NextLesson, LessonId = next.Id });
            // Изменение результата на одной композиции: первая и последняя игра.
            foreach (IGrouping<string, HistoryEntry> track in profile.History.GroupBy(h => h.TrackId).Where(g => g.Count() >= 2))
                if (track.Last().Accuracy - track.First().Accuracy >= 0.05)
                    plan.Add(new PlanItem { Kind = PlanKind.Improved, TrackId = track.Key, Before = track.First().Accuracy, After = track.Last().Accuracy });
            return plan;
        }
    }

    /// <summary>Парная игра: одна композиция, две партии по инструментам, раздельный и общий счёт.</summary>
    public sealed class DuoSession
    {
        public static readonly IReadOnlyList<string>[] Parts =
        {
            new[] { InstrumentIds.Kick, InstrumentIds.Snare },
            new[] { InstrumentIds.HiHat, InstrumentIds.Tom, InstrumentIds.Crash, InstrumentIds.Floor, InstrumentIds.Ride }
        };

        public GameSession[] Players { get; }
        public bool IsFinished => Players.All(p => p.IsFinished);
        public int Score => Players.Sum(p => p.Engine.Score);

        private readonly IReadOnlyList<string>[] parts;

        public DuoSession(Beatmap map, double latencyMs = 0)
        {
            // Барабаны делятся по инструментам, маримба и литавры — на левую и правую половину.
            IReadOnlyList<string> lanes = Melodic.Lanes(map.InstrumentProfile);
            parts = Melodic.IsMelodic(map.InstrumentProfile) ? new IReadOnlyList<string>[] { lanes.Take(lanes.Count / 2).ToArray(), lanes.Skip(lanes.Count / 2).ToArray() } : Parts;
            Players = parts.Select(part =>
            {
                Beatmap own = MapTools.Copy(map);
                own.Notes.RemoveAll(n => !part.Contains(n.Instrument));
                return new GameSession(own, null, latencyMs);
            }).ToArray();
        }

        public static int PlayerOf(string instrument) => Parts[0].Contains(instrument) ? 0 : 1;
        public void Submit(GameAction action) => Players[parts[0].Contains(action.Instrument) ? 0 : 1].Submit(action);
        public void Update(double time) { foreach (GameSession p in Players) p.Update(time); }
        public SessionReport[] Finish() => Players.Select(p => p.Finish()).ToArray();
    }

    /// <summary>
    /// Музыкальная мастерская: рисунок из шагов на пять инструментов с басом и аккордами. Один такт повторяется,
    /// партии записываются слоями. Результат — звук WAV и карта для игры.
    /// </summary>
    public sealed class PatternSong
    {
        public const int CurrentVersion = 1, StepsPerBeat = 4, MaxBars = 16;
        public string Title = "";
        public double Bpm = 110;
        public int BeatsPerBar = 4, Bars = 2, Repeats = 4;
        public HashSet<(string Instrument, int Step)> Hits = new HashSet<(string, int)>();
        /// <summary>Нота баса на такт в полутонах от ля большой октавы; int.MinValue — пауза.</summary>
        public int[] Bass = { 0, 0 };

        public int StepsPerBar => BeatsPerBar * StepsPerBeat;
        public int Steps => StepsPerBar * Bars;
        public double StepSeconds => 60 / Bpm / StepsPerBeat;

        public void Toggle(string instrument, int step)
        {
            if (step < 0 || step >= Steps || !InstrumentIds.All.Contains(instrument)) throw new ArgumentOutOfRangeException(nameof(step));
            if (!Hits.Remove((instrument, step))) Hits.Add((instrument, step));
        }

        public void SetBars(int bars)
        {
            Bars = Math.Max(1, Math.Min(MaxBars, bars));
            Hits.RemoveWhere(h => h.Step >= Steps);
            Array.Resize(ref Bass, Bars);
        }

        /// <summary>Слой из живой записи: удары привязываются к шагам и добавляются к рисунку.</summary>
        public int Overlay(IEnumerable<GameAction> actions)
        {
            int before = Hits.Count;
            foreach (GameAction a in actions) Hits.Add((a.Instrument, (int)Math.Round(a.Time / StepSeconds) % Steps));
            return Hits.Count - before;
        }

        public Beatmap ToMap(string trackId, string audioSource)
        {
            double bar = StepsPerBar * StepSeconds;
            var map = new Beatmap { TrackId = trackId, Title = Title, AudioSource = audioSource, Bpm = Bpm, BeatsPerBar = BeatsPerBar, Duration = bar * (Bars * Repeats + 1) + 0.5, Tags = { "user" } };
            for (int r = 0; r < Repeats; r++)
                foreach ((string instrument, int step) in Hits.OrderBy(h => h.Step).ThenBy(h => h.Instrument, StringComparer.Ordinal))
                    map.Notes.Add(new BeatmapNote { Id = "p" + (map.Notes.Count + 1), Instrument = instrument, Time = Math.Round(bar + (r * Steps + step) * StepSeconds, 6), Velocity = step % StepsPerBeat == 0 ? 0.9 : 0.7 });
            return map;
        }

        /// <param name="drums">С ударными — для прослушивания и экспорта, без них — фон для карты.</param>
        public float[] Render(bool drums)
        {
            const int Rate = SoundSynth.SampleRate;
            Beatmap map = ToMap("render", "");
            var data = new float[(int)(map.Duration * Rate)];
            double bar = StepsPerBar * StepSeconds;
            for (int b = 0; b < Bars * Repeats; b++)
            {
                int note = Bass[b % Bars];
                if (note == int.MinValue) continue;
                for (int beat = 0; beat < BeatsPerBar; beat++) DemoSong.Tone(data, bar * (b + 1) + beat * 60 / Bpm, 60 / Bpm * 0.9, 33 + note, 0.3, 3, 4, 0.008);
                foreach (int step in new[] { 12, 19, 24 }) DemoSong.Tone(data, bar * (b + 1), bar, 33 + note + step, 0.08, 1, 3, 0.02);
            }
            float[] click = LatencyCalibrator.ClickTrack(60 / Bpm, BeatsPerBar, BeatsPerBar);
            Mix(data, click, 0, 0.6f);
            if (drums)
            {
                Dictionary<string, float[]> sounds = InstrumentIds.All.ToDictionary(id => id, SoundSynth.Drum);
                foreach (BeatmapNote n in map.Notes) Mix(data, sounds[n.Instrument], (int)(n.Time * Rate), (float)n.Velocity * 0.7f);
            }
            return SoundSynth.Normalize(data, 0.8f);
        }

        private static void Mix(float[] data, float[] sound, int at, float gain)
        {
            for (int i = 0; i < sound.Length && at + i < data.Length; i++) data[at + i] += sound[i] * gain;
        }

        public string Write() => Json.Write(new Dictionary<string, object>
        {
            ["patternVersion"] = CurrentVersion, ["title"] = Title, ["bpm"] = Bpm, ["beatsPerBar"] = BeatsPerBar, ["bars"] = Bars, ["repeats"] = Repeats,
            ["bass"] = Bass.Select(b => b == int.MinValue ? null : (object)b).ToList(),
            ["hits"] = Hits.OrderBy(h => h.Step).ThenBy(h => h.Instrument, StringComparer.Ordinal).Select(h => (object)new Dictionary<string, object> { ["step"] = h.Step, ["instrument"] = h.Instrument }).ToList()
        });

        public static PatternSong Parse(string json)
        {
            Dictionary<string, object> o = Json.Obj(Json.Parse(json), "Рисунок");
            if (Json.Int(o, "patternVersion", 0) != CurrentVersion) throw new JsonFormatException("Версия рисунка не поддерживается.");
            var s = new PatternSong
            {
                Title = Json.Str(o, "title"), Bpm = Math.Max(40, Math.Min(240, Json.Num(o, "bpm", 110))), BeatsPerBar = Math.Max(2, Math.Min(7, Json.Int(o, "beatsPerBar", 4))),
                Repeats = Math.Max(1, Math.Min(32, Json.Int(o, "repeats", 4)))
            };
            s.SetBars(Json.Int(o, "bars", 2));
            int i = 0;
            foreach (object b in Json.Arr(o, "bass")) { if (i >= s.Bars) break; s.Bass[i++] = b is double d && d >= -12 && d <= 24 ? (int)d : int.MinValue; }
            foreach (object item in Json.Arr(o, "hits"))
            {
                Dictionary<string, object> h = Json.Obj(item, "Удар");
                int step = Json.Int(h, "step", -1);
                string instrument = Json.Str(h, "instrument");
                if (step >= 0 && step < s.Steps && InstrumentIds.All.Contains(instrument)) s.Hits.Add((instrument, step));
            }
            return s;
        }
    }

    /// <summary>Свой концерт: до восьми номеров, у каждого композиция, инструмент, сложность и площадка.</summary>
    public sealed class ConcertPlan
    {
        public const int MaxItems = 8;
        public sealed class Item { public string TrackId = "", Difficulty = "normal", Venue = "arena", Profile = Melodic.Kit; }
        public readonly List<Item> Items = new List<Item>();

        public static ConcertPlan Default()
        {
            var plan = new ConcertPlan();
            string[] venues = { "hall", "studio", "arena" };
            for (int i = 0; i < ConcertResult.Program.Length; i++)
                plan.Items.Add(new Item { TrackId = ConcertResult.Program[i], Difficulty = i == 0 ? "easy" : "normal", Venue = venues[i] });
            return plan;
        }

        public void Move(int index, int side)
        {
            int to = index + side;
            if (index < 0 || index >= Items.Count || to < 0 || to >= Items.Count) return;
            (Items[index], Items[to]) = (Items[to], Items[index]);
        }

        public List<object> Write() => Items.Select(i => (object)new Dictionary<string, object> { ["trackId"] = i.TrackId, ["difficulty"] = i.Difficulty, ["venue"] = i.Venue, ["instrument"] = i.Profile }).ToList();

        public static ConcertPlan Parse(List<object> items)
        {
            var plan = new ConcertPlan();
            foreach (object item in items.Take(MaxItems))
            {
                Dictionary<string, object> o = Json.Obj(item, "Номер концерта");
                string difficulty = Json.Str(o, "difficulty"), venue = Json.Str(o, "venue"), profile = Json.Str(o, "instrument", Melodic.Kit);
                plan.Items.Add(new Item { TrackId = Json.Str(o, "trackId"), Difficulty = MapTools.Difficulties.Contains(difficulty) ? difficulty : "normal", Venue = VenueTheme.IsVenue(venue) ? venue : "arena", Profile = Melodic.Profiles.Contains(profile) ? profile : Melodic.Kit });
            }
            return plan;
        }
    }
}
