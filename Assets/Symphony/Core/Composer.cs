using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>
    /// Сочиняет новую композицию по стилю и номеру: гармонию, мелодию, партию ударных и сбивки.
    /// Один и тот же номер всегда даёт одну и ту же музыку, поэтому номером можно поделиться.
    /// </summary>
    public static class Composer
    {
        public static readonly string[] Styles = { "synthwave", "rock", "jazz", "orchestral", "latin", "funk", "lofi" };
        private static readonly BackingStyle[] Backings = { BackingStyle.Synth, BackingStyle.Rock, BackingStyle.Jazz, BackingStyle.Orchestra, BackingStyle.Latin, BackingStyle.Funk, BackingStyle.Lofi };
        public const int MaxNumber = 99999;
        private const int Section = 8;

        private static readonly int[][] MinorProgressions = { new[] { 0, 8, 3, 10 }, new[] { 0, 5, 8, 7 }, new[] { 0, 3, 10, 5 }, new[] { 0, 10, 8, 10 }, new[] { 0, 7, 8, 3 }, new[] { 0, 8, 5, 7 } };
        private static readonly int[][] MajorProgressions = { new[] { 0, 7, 9, 5 }, new[] { 0, 9, 5, 7 }, new[] { 0, 4, 5, 7 }, new[] { 0, 5, 9, 7 }, new[] { 0, 9, 2, 7 }, new[] { 0, 5, 2, 7 } };
        private static readonly int[][] JazzProgressions = { new[] { 2, 7, 0, 9 }, new[] { 0, 9, 2, 7 }, new[] { 4, 9, 2, 7 }, new[] { 0, 5, 2, 7 } };

        public static string IdOf(string style, int number) => "composer-" + style + "-" + number;

        /// <summary>Находит сочинённую композицию по идентификатору из истории игр; null, если это другая карта.</summary>
        public static DemoSong FromId(string id)
        {
            string[] parts = (id ?? "").Split('-');
            return parts.Length >= 3 && parts[0] == "composer" && Styles.Contains(parts[1]) && int.TryParse(parts[2], out int number) && number >= 0 && number <= MaxNumber ? Compose(parts[1], number) : null;
        }

        public static DemoSong Compose(string style, int number)
        {
            int kind = Array.IndexOf(Styles, style);
            if (kind < 0) throw new ArgumentException("Неизвестный стиль " + style + ".");
            if (number < 0 || number > MaxNumber) throw new ArgumentOutOfRangeException(nameof(number));
            var random = new SeededRandom(unchecked((ulong)number * 7919 + (ulong)kind));
            int Pick(int count) => Math.Min(count - 1, (int)(random.Next() * count));
            T Any<T>(params T[] list) => list[Pick(list.Length)];

            bool jazz = kind == 2, orchestra = kind == 3;
            int beats = orchestra ? 3 : 4, steps = jazz || orchestra ? 12 : 16;
            double bpm = kind == 0 ? 96 + Pick(17) * 2 : kind == 1 ? 112 + Pick(20) * 2 : jazz ? 108 + Pick(18) * 2 : kind == 3 ? 68 + Pick(13) * 2 : kind == 4 ? 108 + Pick(14) * 2 : kind == 5 ? 92 + Pick(12) * 2 : 80 + Pick(8) * 2;
            bool minor = !jazz && random.Next() < (orchestra ? 0.35 : 0.75);
            int tonic = 36 + Pick(9);

            int[][] pool = jazz ? JazzProgressions : minor ? MinorProgressions : MajorProgressions;
            int[] verse = Any(pool), chorus = Any(pool);
            int Low(int degree) { int note = tonic + degree; return note > tonic + 7 ? note - 12 : note; }
            // Форма: куплет, припев, куплет, припев по восемь тактов (в медленных стилях три раздела) и заключительный такт.
            int sections = orchestra || kind == 6 ? 3 : 4, bars = 1 + sections * Section;
            bool IsChorus(int bar) => (bar - 1) / Section % 2 == 1;
            var chords = new int[bars + 1];
            for (int bar = 0; bar < chords.Length; bar++) chords[bar] = bar == 0 || bar >= bars ? tonic : Low((IsChorus(bar) ? chorus : verse)[(bar - 1) % 4]);

            var grooves = new[] { Groove(kind, false, random), Groove(kind, true, random) };
            var patterns = new string[bars][];
            for (int bar = 0; bar < bars; bar++)
            {
                patterns[bar] = (string[])grooves[bar > 0 && IsChorus(bar) ? 1 : 0].Clone();
                int place = bar == 0 ? 0 : (bar - 1) % Section;
                if (place == 3 || place == 7) Fill(patterns[bar], steps, place == 7, jazz, random);
                if (bar > 1 && place == 0) patterns[bar][4] = "X" + new string('.', steps - 1);
                // Припевы держит райд: слышно, что раздел сменился.
                if (bar > 0 && IsChorus(bar) && kind != 3) { patterns[bar][6] = patterns[bar][2]; patterns[bar][2] = ""; }
            }

            var melody = new List<(double, double, int)>();
            int[] scale = minor ? new[] { 0, 3, 5, 7, 10 } : new[] { 0, 2, 4, 7, 9 };
            var themes = new[] { Theme(random, beats, jazz), Theme(random, beats, jazz) };
            for (int bar = 1; bar < bars; bar++)
            {
                int place = (bar - 1) % 4, answer = place >= 2 ? 1 : 0; // третий и четвёртый такты отвечают первым двум
                foreach (var (beat, length, step) in themes[IsChorus(bar) ? 1 : 0].Where(t => (int)(t.Beat / beats) == place % 2))
                {
                    int s = step + answer;
                    bool last = place == 3 && beat - beats >= beats - 1.01;
                    int octave = (int)Math.Floor(s / 5.0), note = last ? 0 : scale[s - octave * 5] + 12 * octave;
                    melody.Add((bar * beats + beat % beats, length, tonic + 24 + (IsChorus(bar) ? 12 : 0) + note));
                }
            }

            string title = Title(random);
            return DemoSong.Build(IdOf(style, number), title, orchestra ? "easy" : "normal", bpm, beats, null, chords, minor, kind == 0 ? Any(1, 2, 2, 4) : 1, bars, patterns, style,
                Backings[kind], tonic, melody.ToArray());
        }

        /// <summary>Композиция дня: одинакова у всех игроков и не требует сети.</summary>
        public static (string Style, int Number) OfDay(DateTime date)
        {
            int day = (int)(date.Date - new DateTime(2026, 1, 1)).TotalDays;
            return (Styles[(day % Styles.Length + Styles.Length) % Styles.Length], (int)(((long)day * 7717 % (MaxNumber + 1) + MaxNumber + 1) % (MaxNumber + 1)));
        }

        private static string[] Groove(int kind, bool chorus, SeededRandom random)
        {
            string Any(params string[] list) => list[Math.Min(list.Length - 1, (int)(random.Next() * list.Length))];
            switch (kind)
            {
                case 0:
                    return new[] { chorus ? Any("X...x...X...x...", "X...x..xX...x...") : Any("X.......x.......", "X.....x.x.......", "X..x....x.......", "X.......x.x....."),
                        "....X.......X...", chorus ? "..x...x...x...x." : Any("x.x.x.x.x.x.x.x.", "x...x...x...x..."), "", "", "", "" };
                case 1:
                    return new[] { Any("X.......X.x.....", "X.x.....X.......", "X.x.....X.x.....", "X.....x.X......."),
                        chorus ? Any("....X.......X...", "....X..x....X...") : "....X.......X...", chorus ? "x.x.x.x.x.x.x.x." : "x...x...x...x...", "", "", "", "" };
                case 2:
                    return new[] { chorus ? "x.....x....." : Any("x...........", "x.......x..."), Any("........x...", "..x.........", ".....x......", "...........x"), "x..x.xx..x.x", "", "", "", "" };
                case 4:
                    return new[] { Any("x.....x.x.....x.", "x.....x.x.......", "X.....x.X.....x."), chorus ? "x..x..x...x..x.." : Any("...x..x...x.x...", "x..x..x...x..x.."), "x.x.x.x.x.x.x.x.", "", "", "", "" };
                case 5:
                    return new[] { Any("X..x..x...x.....", "X.x...x...x..x..", "X..x....x.x....."), Any("....X..x.x..X...", "....X.......X..x", "....X..x....X..."), "x.x.x.x.x.x.x.x.", "", "", "", "" };
                case 6:
                    return new[] { Any("X.......x.x.....", "X......x..x.....", "X.......x......."), "....x.......x...", chorus ? "x.x.x.x.x.x.x.x." : "x...x...x...x...", "", "", "", "" };
                default:
                    return chorus ? new[] { "X.......x...", Any("....x.......", "....x...x..."), "", Any("........x.x.", ""), "", "", "x...x...x..." }
                        : new[] { "X...........", "", "", Any("....x...x...", "........x...", "....x...x.x."), "", "", "" };
            }
        }

        // Сбивка занимает последнюю долю, перед новым разделом — две.
        private static void Fill(string[] rows, int steps, bool big, bool jazz, SeededRandom random)
        {
            int beat = jazz ? 3 : 4, from = steps - beat * (big ? 2 : 1);
            for (int i = 0; i < rows.Length; i++) if (rows[i].Length > 0) rows[i] = rows[i].Substring(0, from) + new string('.', steps - from);
            var snare = new char[steps]; var tom = new char[steps]; char[] floor = new string('.', steps).ToCharArray();
            string old = rows[1].PadRight(steps, '.'), low = rows[3].PadRight(steps, '.');
            for (int i = 0; i < steps; i++) { snare[i] = old[i]; tom[i] = low[i]; }
            bool startsOnSnare = random.Next() < 0.6;
            int step = jazz ? 1 : 2;
            for (int i = from; i < steps; i += step)
            {
                if (jazz && (i - from) % 3 == 1) continue;
                bool firstHalf = i - from < (steps - from) / 2;
                // Большая сбивка идёт вниз: малый, том, напольный том.
                (big && i - from >= (steps - from) * 3 / 4 ? floor : firstHalf == startsOnSnare ? snare : tom)[i] = i == from ? 'X' : 'x';
            }
            rows[1] = new string(snare); rows[3] = new string(tom); rows[5] = new string(floor);
        }

        /// <summary>Тема на два такта: ритм из готовых фигур, высота — плавный ход по пентатонике.</summary>
        internal static List<(double Beat, double Length, int Step)> Theme(SeededRandom random, int beats, bool swing)
        {
            var figures = beats == 3
                ? new[] { new[] { 2.0, 1 }, new[] { 1.0, 1, 1 }, new[] { 1.5, 0.5, 1 }, new[] { 3.0 } }
                : swing ? new[] { new[] { 2 / 3.0, 1 / 3.0, 1, 2 }, new[] { 1, 2 / 3.0, 1 / 3.0, 2 }, new[] { 5 / 3.0, 1 / 3.0, 2 } }
                : new[] { new[] { 1, 0.5, 0.5, 2 }, new[] { 1.5, 0.5, 1, 1 }, new[] { 0.5, 0.5, 1, 2 }, new[] { 1.5, 1.5, 1 } };
            var theme = new List<(double, double, int)>();
            int step = 2 + (int)(random.Next() * 3);
            for (int bar = 0; bar < 2; bar++)
            {
                double beat = bar * beats;
                foreach (double length in figures[Math.Min(figures.Length - 1, (int)(random.Next() * figures.Length))])
                {
                    theme.Add((beat, length * 0.95, step));
                    beat += length;
                    step = Math.Max(0, Math.Min(7, step + (random.Next() < 0.5 ? -1 : 1) * (random.Next() < 0.75 ? 1 : 2)));
                }
            }
            return theme;
        }

        private static string Title(SeededRandom random)
        {
            string[] first = { "Дальний", "Стеклянный", "Тихий", "Полярный", "Медный", "Быстрый", "Лунный", "Янтарный", "Последний", "Воздушный", "Северный", "Синий" };
            string[] second = { "экспресс", "маяк", "квартал", "сигнал", "прилив", "мост", "горизонт", "двор", "рассвет", "берег", "вокзал", "ветер" };
            return first[(int)(random.Next() * first.Length)] + " " + second[(int)(random.Next() * second.Length)];
        }
    }

    /// <summary>
    /// «Эхо»: такт играет программа, следующий повторяет игрок. Ноты не показываются, рисунок нужно услышать.
    /// </summary>
    public sealed class EchoGame
    {
        public const int Levels = 5, Rounds = 8, Beats = 4;
        public Beatmap Map { get; private set; }
        /// <summary>Удары программы. Они только звучат: на сцене их не видно.</summary>
        public List<BeatmapNote> Calls { get; } = new List<BeatmapNote>();

        public static EchoGame Create(int level, ulong seed)
        {
            if (level < 1 || level > Levels) throw new ArgumentOutOfRangeException(nameof(level));
            var random = new SeededRandom(seed);
            double bpm = 70 + level * 6, beat = 60 / bpm;
            var game = new EchoGame
            {
                Map = new Beatmap
                {
                    TrackId = "echo-" + level, Title = "Echo " + level, Artist = "Symphony VR", Author = "Symphony VR (EchoGame)", License = "Собственный материал проекта",
                    AudioSource = "Music/echo.wav", Bpm = bpm, BeatsPerBar = Beats, Difficulty = MapTools.Difficulties[Math.Min(2, level / 2)], Duration = (1 + Rounds * 2) * Beats * beat
                }
            };
            string[] voices = { InstrumentIds.Snare, InstrumentIds.Kick, InstrumentIds.Tom, InstrumentIds.HiHat, InstrumentIds.Crash, InstrumentIds.Floor, InstrumentIds.Ride };
            int known = level == Levels ? voices.Length : level + 1;
            for (int round = 0; round < Rounds; round++)
            {
                // Внутри игры рисунок тоже постепенно удлиняется.
                int hits = Math.Min(2 + level, 2 + (round + level) / 3);
                var slots = new List<int> { 0 };
                int[] free = level < 3 ? new[] { 2, 4, 6 } : new[] { 1, 2, 3, 4, 5, 6 }; // первые уровни — только целые доли
                while (slots.Count < hits && slots.Count < free.Length + 1)
                {
                    int slot = free[(int)(random.Next() * free.Length)];
                    if (!slots.Contains(slot)) slots.Add(slot);
                }
                slots.Sort();
                double call = (1 + round * 2) * Beats * beat;
                foreach (int slot in slots)
                {
                    string voice = voices[(int)(random.Next() * known)];
                    double time = call + slot * beat / 2;
                    game.Calls.Add(new BeatmapNote { Id = "c" + game.Calls.Count, Instrument = voice, Time = Math.Round(time, 6) });
                    game.Map.Notes.Add(new BeatmapNote { Id = "n" + game.Map.Notes.Count, Instrument = voice, Time = Math.Round(time + Beats * beat, 6) });
                }
            }
            return game;
        }

        /// <summary>Чей сейчас такт: -1 вступление, 0 слушаем, 1 повторяем.</summary>
        public static int TurnAt(double beat) => beat < Beats ? -1 : (int)(beat / Beats) % 2 == 1 ? 0 : 1;

        public float[] Render()
        {
            const int Rate = SoundSynth.SampleRate;
            var data = new float[(int)(Map.Duration * Rate)];
            void Mix(float[] sound, double time, float gain)
            {
                int at = (int)Math.Round(time * Rate);
                for (int i = 0; i < sound.Length && at + i < data.Length; i++) data[at + i] += sound[i] * gain;
            }
            Mix(LatencyCalibrator.ClickTrack(60 / Map.Bpm, (1 + Rounds * 2) * Beats, Beats), 0, 0.35f);
            Dictionary<string, float[]> sounds = InstrumentIds.All.ToDictionary(id => id, SoundSynth.Drum);
            foreach (BeatmapNote n in Calls) Mix(sounds[n.Instrument], n.Time, 0.8f);
            return SoundSynth.Normalize(data, 0.8f);
        }
    }
}
