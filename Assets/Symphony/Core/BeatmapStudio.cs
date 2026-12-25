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
        public static List<double> Detect(float[] mono, int sampleRate, double sensitivity = 1.6)
        {
            if (mono == null) throw new ArgumentNullException(nameof(mono));
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            int hop = Math.Max(1, sampleRate / 200); // шаг 5 мс
            int frames = mono.Length / hop;
            var rise = new double[frames];
            double last = Math.Log(1e-4);
            for (int f = 0; f < frames; f++)
            {
                double energy = 0;
                for (int i = f * hop; i < (f + 1) * hop; i++) energy += mono[i] * mono[i];
                double level = Math.Log(1e-4 + energy / hop);
                rise[f] = Math.Max(0, level - last);
                last = level;
            }
            var result = new List<double>();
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
                if (peak && rise[f] > 0.5 && rise[f] > sensitivity * sum / count) result.Add((double)f * hop / sampleRate);
            }
            return result;
        }
    }
}
