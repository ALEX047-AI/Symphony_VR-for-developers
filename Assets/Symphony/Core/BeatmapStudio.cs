using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Модель редактора карт: правки, выделение, буфер, отмена и повтор. Интерфейс строится поверх неё.</summary>
    public sealed class BeatmapStudio
    {
        private const int HistoryLimit = 200;
        private readonly List<List<BeatmapNote>> undo = new List<List<BeatmapNote>>();
        private readonly List<List<BeatmapNote>> redo = new List<List<BeatmapNote>>();
        private readonly HashSet<string> selection = new HashSet<string>();
        private List<BeatmapNote> clipboard = new List<BeatmapNote>();
        private int nextId = 1;

        public Beatmap Map { get; }
        public int GridDivisions { get; set; } = 4;
        public bool SnapToGrid { get; set; } = true;
        public IReadOnlyCollection<string> Selection => selection;
        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;

        public BeatmapStudio(Beatmap map) { Map = map ?? throw new ArgumentNullException(nameof(map)); }

        public BeatmapNote Add(string instrument, double time, double velocity = 0.8)
        {
            time = Place(time);
            if (Map.Notes.Any(n => n.Instrument == instrument && Math.Abs(n.Time - time) < 1e-4)) return null;
            Remember();
            var note = new BeatmapNote { Id = NewId(), Instrument = instrument, Time = time, Velocity = velocity };
            Map.Notes.Add(note);
            Sort();
            return note;
        }

        /// <summary>Много нот одной правкой: отмена убирает их все сразу.</summary>
        public int AddRange(IEnumerable<(string Instrument, double Time)> notes)
        {
            var taken = new HashSet<(string, long)>(Map.Notes.Select(n => (n.Instrument, (long)Math.Round(n.Time * 10000))));
            List<(string Instrument, double Time)> fresh = notes.Select(n => (n.Instrument, Time: Place(n.Time))).Where(n => taken.Add((n.Instrument, (long)Math.Round(n.Time * 10000)))).ToList();
            if (fresh.Count == 0) return 0;
            Remember();
            var ids = new HashSet<string>(Map.Notes.Select(n => n.Id));
            foreach ((string instrument, double time) in fresh)
            {
                string id;
                do id = "n" + nextId++; while (!ids.Add(id));
                Map.Notes.Add(new BeatmapNote { Id = id, Instrument = instrument, Time = time });
            }
            Sort();
            return fresh.Count;
        }

        public void Select(Func<BeatmapNote, bool> filter)
        {
            selection.Clear();
            foreach (BeatmapNote n in Map.Notes) if (filter(n)) selection.Add(n.Id);
        }

        public int DeleteSelected()
        {
            if (selection.Count == 0) return 0;
            Remember();
            int removed = Map.Notes.RemoveAll(n => selection.Contains(n.Id));
            selection.Clear();
            return removed;
        }

        /// <summary>Сдвигает выделение целиком; у края композиции сдвиг ограничивается, интервалы сохраняются.</summary>
        public void MoveSelected(double delta)
        {
            List<BeatmapNote> notes = Map.Notes.Where(n => selection.Contains(n.Id)).ToList();
            if (notes.Count == 0) return;
            double first = notes.Min(n => n.Time), last = notes.Max(n => n.Time + n.Duration);
            double target = Place(first + delta);
            delta = Math.Min(target - first, Map.Duration - last);
            Remember();
            foreach (BeatmapNote n in Map.Notes) if (selection.Contains(n.Id)) n.Time += delta;
            Sort();
        }

        public void Copy() => clipboard = Map.Notes.Where(n => selection.Contains(n.Id)).Select(n => n.Clone()).ToList();

        public int Paste(double time)
        {
            if (clipboard.Count == 0) return 0;
            double shift = Place(time) - clipboard.Min(n => n.Time);
            List<BeatmapNote> fresh = clipboard.Where(n => n.Time + shift + n.Duration <= Map.Duration).Select(n => n.Clone()).ToList();
            foreach (BeatmapNote n in fresh) n.Time += shift;
            fresh.RemoveAll(n => Map.Notes.Any(m => m.Instrument == n.Instrument && Math.Abs(m.Time - n.Time) < 1e-4));
            if (fresh.Count == 0) return 0;
            Remember();
            selection.Clear();
            foreach (BeatmapNote n in fresh)
            {
                n.Id = NewId();
                Map.Notes.Add(n);
                selection.Add(n.Id);
            }
            Sort();
            return fresh.Count;
        }

        public bool Undo() => Swap(undo, redo);
        public bool Redo() => Swap(redo, undo);

        private bool Swap(List<List<BeatmapNote>> from, List<List<BeatmapNote>> to)
        {
            if (from.Count == 0) return false;
            to.Add(Snapshot());
            Map.Notes = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            selection.RemoveWhere(id => Map.Notes.All(n => n.Id != id));
            return true;
        }

        private void Remember()
        {
            undo.Add(Snapshot());
            if (undo.Count > HistoryLimit) undo.RemoveAt(0);
            redo.Clear();
        }

        private List<BeatmapNote> Snapshot() => Map.Notes.Select(n => n.Clone()).ToList();
        private void Sort() => Map.Notes = Map.Notes.OrderBy(n => n.Time).ToList();

        private double Place(double time)
        {
            Guard.Finite(time, nameof(time));
            if (SnapToGrid) time = Map.CreateTempoMap().Snap(time, GridDivisions);
            return Math.Max(0, Math.Min(Map.Duration, time));
        }

        private string NewId()
        {
            string id;
            do id = "n" + nextId++; while (Map.Notes.Any(n => n.Id == id));
            return id;
        }
    }

    /// <summary>
    /// Подсказки расположения нот по росту энергии сигнала. Это помощник автора карты:
    /// метод ошибается на плавных атаках и плотной музыке, результат нужно проверять на слух.
    /// </summary>
    public static class OnsetDetector
    {
        /// <summary>Моменты резкого роста громкости. Подробности — в <see cref="DetectWeighted"/>.</summary>
        public static List<double> Detect(float[] mono, int sampleRate, double sensitivity = 1.6) =>
            DetectWeighted(mono, sampleRate, sensitivity).Select(o => o.Time).ToList();

        /// <summary>
        /// Атаки и их сила. Сигнал сначала дифференцируется: щелчок удара выделяется на фоне баса и аккордов,
        /// а громкость сравнивается окнами по 20 мс, чтобы колебания самой низкой ноты не принимались за удары.
        /// </summary>
        public static List<(double Time, double Strength)> DetectWeighted(float[] mono, int sampleRate, double sensitivity = 1.6)
        {
            if (mono == null) throw new ArgumentNullException(nameof(mono));
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            const int Window = 4;
            int hop = Math.Max(1, sampleRate / 200); // шаг 5 мс
            int frames = mono.Length / hop;
            var energy = new double[frames];
            double last = 0;
            for (int f = 0; f < frames; f++)
            {
                for (int i = f * hop; i < (f + 1) * hop; i++) { double d = mono[i] - last; last = mono[i]; energy[f] += d * d; }
                energy[f] /= hop;
            }
            var rise = new double[frames];
            for (int f = 0; f < frames; f++)
            {
                double before = 0, after = 0;
                for (int k = 0; k < Window; k++) { if (f - 1 - k >= 0) before += energy[f - 1 - k]; if (f + k < frames) after += energy[f + k]; }
                rise[f] = Math.Max(0, Math.Log((1e-7 + after / Window) / (1e-7 + before / Window)));
            }
            var result = new List<(double, double)>();
            for (int f = 0; f < frames; f++)
            {
                double sum = 0;
                int count = 0;
                bool peak = true;
                for (int k = Math.Max(0, f - 20); k <= Math.Min(frames - 1, f + 20); k++)
                {
                    sum += rise[k];
                    count++;
                    if (Math.Abs(k - f) <= 6 && (rise[k] > rise[f] || (rise[k] == rise[f] && k < f))) peak = false;
                }
                if (peak && rise[f] > 0.95 && rise[f] > sensitivity * sum / count) result.Add(((double)f * hop / sampleRate, rise[f]));
            }
            return result;
        }

        /// <summary>
        /// Предполагаемый инструмент атаки по соотношению низких и высоких частот в первые 50 мс.
        /// Это черновая разметка: в плотной музыке ошибки неизбежны, карту правит автор.
        /// </summary>
        public static string Classify(float[] mono, int sampleRate, double time)
        {
            int start = Math.Max(0, (int)(time * sampleRate)), end = Math.Min(mono.Length, start + sampleRate / 20);
            double slow = 0, low = 0, high = 0, total = 0, k = 1 - Math.Exp(-2 * Math.PI * 180 / sampleRate), previous = start > 0 ? mono[start - 1] : 0;
            for (int i = start; i < end; i++)
            {
                slow += (mono[i] - slow) * k;
                double difference = mono[i] - previous; // первая разность выделяет верхние частоты
                previous = mono[i];
                low += slow * slow; high += difference * difference; total += mono[i] * mono[i];
            }
            if (total < 1e-9) return InstrumentIds.Snare;
            return low / total > 0.35 ? InstrumentIds.Kick : high / total > 2 ? InstrumentIds.HiHat : InstrumentIds.Snare;
        }

        /// <summary>
        /// Темп, при котором больше всего атак попадает на сетку восьмых, и время первой доли.
        /// Возвращает false, если атак мало. Удвоенный или половинный темп — обычная ошибка метода.
        /// </summary>
        public static bool TryEstimateTempo(IReadOnlyList<double> onsets, out double bpm, out double firstBeat)
        {
            bpm = firstBeat = 0;
            if (onsets.Count < 8) return false;
            // Длина суммы единичных векторов: 1, если все атаки попали в одну фазу периода, около 0 при случайных фазах.
            (double Length, double Phase) Coherence(double period)
            {
                double x = 0, y = 0;
                foreach (double t in onsets) { x += Math.Cos(2 * Math.PI * t / period); y += Math.Sin(2 * Math.PI * t / period); }
                return (Math.Sqrt(x * x + y * y) / onsets.Count, Math.Atan2(y, x) / (2 * Math.PI) * period);
            }
            // Восьмые важнее долей: при ровных восьмых удары на долю и между долями взаимно гасятся.
            // Небольшое предпочтение темпам около 115 разрешает спор между темпом и его удвоением.
            double Score(double candidate) => Coherence(30 / candidate).Length + 0.5 * Coherence(60 / candidate).Length - Math.Abs(Math.Log(candidate / 115)) * 0.15;
            double bestScore = double.NegativeInfinity;
            void Search(double from, double to, double step, ref double best)
            {
                for (double c = from; c <= to; c += step) { double s = Score(c); if (s > bestScore) { bestScore = s; best = c; } }
            }
            Search(70, 180, 0.25, ref bpm);
            Search(bpm - 0.25, bpm + 0.25, 0.01, ref bpm);
            bpm = Math.Abs(bpm - Math.Round(bpm)) < 0.15 ? Math.Round(bpm) : Math.Round(bpm, 2);
            double beat = 60 / bpm, half = Coherence(beat / 2).Phase, whole = Coherence(beat).Phase;
            // Из двух возможных начал сетки восьмых выбирается ближайшее к фазе долей.
            firstBeat = half + Math.Round((whole - half) / (beat / 2)) * beat / 2;
            firstBeat = (firstBeat + 0.01 + beat) % beat - 0.01;
            firstBeat = Math.Max(0, firstBeat);
            return true;
        }
    }
}
