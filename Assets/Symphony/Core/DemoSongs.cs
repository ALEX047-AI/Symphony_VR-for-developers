using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Стиль сопровождения: какие голоса играют и в каком ритме.</summary>
    public enum BackingStyle { Synth, Rock, Jazz, Orchestra, Folk, Piano, Latin, Funk, Lofi }

    /// <summary>Нота мелодии: доля от начала композиции, длина в долях, высота MIDI, голос.</summary>
    public readonly struct MelodyNote
    {
        public readonly double Beat, Length;
        public readonly int Note;
        public readonly Timbre Voice;
        public MelodyNote(double beat, double length, int note, Timbre voice) { Beat = beat; Length = length; Note = note; Voice = voice; }
    }

    /// <summary>Аккорд: доля от начала композиции, длина, бас MIDI и лад.</summary>
    public readonly struct Chord
    {
        public readonly double Beat, Length;
        public readonly int Root;
        public readonly bool Minor;
        public Chord(double beat, double length, int root, bool minor) { Beat = beat; Length = length; Root = root; Minor = minor; }
    }

    /// <summary>
    /// Встроенные композиции. Музыка и карта строятся из одного описания,
    /// поэтому совпадают по времени без ручной подгонки.
    /// </summary>
    public sealed partial class DemoSong
    {
        public Beatmap Map { get; private set; }
        private readonly IReadOnlyList<Chord> chords;
        private readonly int arpeggioPerBeat;
        private readonly BackingStyle style;
        private readonly IReadOnlyList<MelodyNote> melody;

        private DemoSong(IReadOnlyList<Chord> chords, int arpeggioPerBeat, BackingStyle style, IReadOnlyList<MelodyNote> melody)
        {
            this.chords = chords; this.arpeggioPerBeat = arpeggioPerBeat; this.style = style; this.melody = melody;
        }

        /// <summary>Трезвучие на ступени своей тональности: мажорное или минорное.</summary>
        public static bool IsMinorChord(int root, int tonic, bool minorKey)
        {
            int degree = ((root - tonic) % 12 + 12) % 12;
            return minorKey ? degree == 0 || degree == 2 || degree == 5 || degree == 7 : degree == 2 || degree == 4 || degree == 9;
        }

        /// <summary>Та же композиция в другом темпе. Звук синтезируется заново, поэтому высота тона сохраняется.</summary>
        public DemoSong AtSpeed(double speed) => new DemoSong(chords, arpeggioPerBeat, style, melody) { Map = MapTools.Scale(Map, speed) };

        // Строка рисунка — один такт, символ — шестнадцатая: x удар, X акцент, точка — пауза.
        // Строки идут в порядке InstrumentIds.All; недостающие последние строки означают паузу.
        public static IReadOnlyList<DemoSong> CreateAll() => Originals().Concat(Classics()).ToList();

        private static DemoSong[] Originals() => new[]
        {
            Build("first-step", "Первый шаг", "easy", 90, 4, null, new[] { 45, 41, 48, 43 }, true, 1, 16, new[]
            {
                new[] { "X.......x.......", "....x.......x...", "", "", "" },
                new[] { "X.......x.......", "....x.......x...", "x...x...x...x...", "", "" },
                new[] { "X.......x.......", "....x...........", "x...x...x.......", "........x...x...", "" },
                new[] { "X.......x.......", "....x.......x...", "x...x...x...x...", "", "X..............." }
            }, "pop"),
            Build("neon-avenue", "Неоновый проспект", "normal", 120, 4, null, new[] { 40, 43, 38, 45 }, true, 2, 24, new[]
            {
                new[] { "X.....x.x.......", "....X.......X...", "x.x.x.x.x.x.x.x.", "", "" },
                new[] { "X.....x.x.x.....", "....X.......X...", "x.x.x.x.x.x.x.x.", "", "" },
                new[] { "X.......x.......", "....X.......X.x.", "x.x.x.x.x.......", "..........x.....", "", "............x.x." },
                new[] { "X.....x.x.......", "....X.......X...", "..x.x.x.x.x.x.x.", "", "X..............." }
            }, "synthwave"),
            Build("north-wind", "Северный ветер", "hard", 132, 3, new[] { 16.0, 150.0 }, new[] { 38, 46, 41, 48 }, true, 2, 36, new[]
            {
                new[] { "X.....x.....", "....x...X...", "x.x.x.x.x.x.", "", "" },
                new[] { "X...x.......", "......x.X...", "x.x.x.x.x.x.", "", "" },
                new[] { "X.....x.....", "....X.......", "x.x.x.......", "......x.....", "", "........x.x." },
                new[] { "X.....x...x.", "....X...X...", "..x.x.x.x.x.", "", "X..........." }
            }, "waltz"),
            Build("granite-reef", "Гранитный риф", "normal", 140, 4, null, new[] { 40, 40, 43, 45, 40, 40, 47, 45 }, true, 2, 28, new[]
            {
                new[] { "X.x.....X.x.....", "....X.......X...", "x...x...x...x...", "", "" },
                new[] { "X.x.....X.......", "....X.......X.x.", "x...x...x...x...", "", "" },
                new[] { "X.x.....X.x.....", "....X.......X...", "x...x...x...x...", "", "X..............." },
                new[] { "X.......X.......", "....X...........", "x...x...x.......", "..........x.....", "", "............X.x." }
            }, "rock", BackingStyle.Rock),
            // Свинг: доля делится на три, в такте 12 шагов.
            Build("midnight-swing", "Полночный свинг", "normal", 126, 4, null, new[] { 38, 43, 36, 45 }, false, 1, 24, new[]
            {
                new[] { "x...........", "........x...", "...x.....x..", "", "", "", "x..x.xx..x.x" },
                new[] { "x.....x.....", "..x.........", "...x.....x..", "", "", "", "x..x.xx..x.x" },
                new[] { "x...........", "........x..x", "...x.....x..", "", "", "", "x..x.xx..x.x" },
                new[] { "X.....x.....", "...X.x......", "", "......x.x...", "X...........", ".........x..", "x..x.x......" }
            }, "jazz", BackingStyle.Jazz, 36),
            Build("hall-at-dawn", "Рассвет над залом", "easy", 76, 3, null, new[] { 43, 40, 48, 38, 45, 41, 38, 43 }, false, 1, 24, new[]
            {
                new[] { "X...........", "", "", "....x...x...", "" },
                new[] { "X...........", "", "", "", "", "", "x...x...x..." },
                new[] { "X...........", "", "", "....x...x.x.", "" },
                new[] { "X.......x...", "....x.......", "", "", "X..........." }
            }, "orchestral", BackingStyle.Orchestra),
            Build("salty-breeze", "Солёный бриз", "normal", 124, 4, null, new[] { 38, 43, 36, 45 }, false, 1, 28, new[]
            {
                new[] { "x.....x.x.....x.", "...x..x...x.x...", "x.x.x.x.x.x.x.x.", "", "" },
                new[] { "x.....x.x.....x.", "...x..x...x.x...", "x.x.x.x.x.x.x.x.", "", "" },
                new[] { "x.....x.x.....x.", "...x..x...x.x...", "", "", "", "", "x.xxx.x.x.xxx.x." },
                new[] { "x.....x.x.......", "...x..x.........", "x.x.x.x.........", "........x.x.....", "X...............", "............x.x." }
            }, "latin", BackingStyle.Latin, 36),
            Build("subway-line", "Последний вагон", "normal", 104, 4, null, new[] { 40, 40, 45, 43 }, true, 1, 24, new[]
            {
                new[] { "X..x..x...x.....", "....X..x.x..X...", "x.x.x.x.x.x.x.x.", "", "" },
                new[] { "X..x..x...x.....", "....X..x.x..X..x", "x.x.x.x.x.x.x.x.", "", "" },
                new[] { "X..x..x...x.....", "....X..x.x..X...", "x.x.x.x.x.x.x.x.", "", "" },
                new[] { "X..x..x.........", "....X.....xx....", "x.x.x.x.........", "............x...", "X...............", "..............x." }
            }, "funk", BackingStyle.Funk),
            Build("rain-window", "Дождь за окном", "easy", 78, 4, null, new[] { 41, 40, 45, 43 }, false, 1, 20, new[]
            {
                new[] { "X.......x.......", "....x.......x...", "x...x...x...x...", "", "" },
                new[] { "X.......x.......", "....x.......x...", "x...x...x...x...", "", "" },
                new[] { "X.......x.......", "....x.......x...", "", "", "", "", "x...x...x...x..." },
                new[] { "X.......x.......", "....x...........", "x...x...........", "............x...", "", "" }
            }, "lofi", BackingStyle.Lofi, 36),
            Build("no-brakes", "Без тормозов", "hard", 172, 4, null, new[] { 45, 41, 36, 43 }, true, 2, 40, new[]
            {
                new[] { "X...x.....x.....", "....X...x...X...", "x.x.x.x.x.x.x.x.", "", "" },
                new[] { "X.........x.x...", "....X..x....X...", "x.x.x.x.x.x.x.x.", "", "" },
                new[] { "X...x.....x.....", "....X...x...X...", "", "", "", "", "x...x...x...x..." },
                new[] { "X.........x.....", "....X...x.......", "x.x.x.x.........", "............x...", "X...............", "..............x." }
            }, "synthwave")
        };

        /// <param name="change">Пары «такт, новый темп» либо null.</param>
        internal static DemoSong Build(string id, string title, string difficulty, double bpm, int beatsPerBar, double[] change,
            int[] roots, bool minor, int arp, int bars, string[][] patterns, string genre, BackingStyle style = BackingStyle.Synth, int? tonic = null, (double, double, int)[] melody = null)
        {
            var chords = new List<Chord>();
            for (int bar = 0; bar <= bars; bar++)
            {
                int root = roots[bar % roots.Length];
                chords.Add(new Chord(bar * beatsPerBar, beatsPerBar, root, IsMinorChord(root, tonic ?? roots[0], minor)));
            }
            Timbre voice = LeadOf(style);
            return Build(id, title, "Symphony VR", difficulty, bpm, beatsPerBar, change, chords, arp, bars, patterns, genre, style, (melody ?? new (double, double, int)[0]).Select(m => new MelodyNote(m.Item1, m.Item2, m.Item3, voice)).ToList());
        }

        private static DemoSong Build(string id, string title, string artist, string difficulty, double bpm, int beatsPerBar, double[] change,
            IReadOnlyList<Chord> chords, int arp, int bars, string[][] patterns, string genre, BackingStyle style, IReadOnlyList<MelodyNote> melody)
        {
            var map = new Beatmap
            {
                TrackId = id, Title = title, Artist = artist, Author = "Symphony VR (генератор DemoSongs)",
                License = "Собственный материал проекта", AudioSource = "Music/" + id + ".wav", Bpm = bpm,
                BeatsPerBar = beatsPerBar, Difficulty = difficulty, PreviewStart = 8, PreviewDuration = 10, Tags = { genre, "demo" }
            };
            for (int i = 0; change != null && i < change.Length; i += 2)
                map.TempoChanges.Add(new TempoChange(map.CreateTempoMap().BeatToTime(change[i] * beatsPerBar), change[i + 1]));
            TempoMap tempo = map.CreateTempoMap();
            map.Duration = Math.Round(tempo.BeatToTime((bars + 1) * beatsPerBar), 6);
            for (int bar = 1; bar < bars; bar++) // первый такт — вступление
            {
                string[] rows = patterns[bar % patterns.Length];
                int steps = rows.Max(r => r.Length);
                for (int step = 0; step < steps; step++)
                    for (int k = 0; k < rows.Length; k++)
                    {
                        if (step >= rows[k].Length || rows[k][step] == '.') continue;
                        map.Notes.Add(new BeatmapNote
                        {
                            Id = "n" + (map.Notes.Count + 1), Instrument = InstrumentIds.All[k], Velocity = rows[k][step] == 'X' ? 1 : 0.7,
                            Time = Math.Round(tempo.BeatToTime(bar * beatsPerBar + (double)step * beatsPerBar / steps), 6)
                        });
                    }
            }
            return new DemoSong(chords, arp, style, melody) { Map = map };
        }

        internal static Timbre LeadOf(BackingStyle style) => style == BackingStyle.Orchestra ? Timbre.Flute : style == BackingStyle.Folk ? Timbre.Accordion : style == BackingStyle.Latin ? Timbre.Nylon
            : style == BackingStyle.Jazz || style == BackingStyle.Piano ? Timbre.Piano : style == BackingStyle.Lofi ? Timbre.SoftPiano : style == BackingStyle.Funk ? Timbre.Brass : Timbre.Lead;

        /// <summary>Аккомпанемент без ударных: их партию исполняет игрок.</summary>
        public float[] RenderBacking() => RenderBacking("");

        /// <param name="ensemble">Состав, чья партия добавляется; пустая строка — обычный аккомпанемент.</param>
        public float[] RenderBacking(string ensemble) => RenderBacking(ensemble, melody, melody.Count > 0);

        /// <param name="lead">Ноты мелодии, которые играет сопровождение.</param>
        /// <param name="tuned">У композиции есть своя мелодия: готовые фразы стиля не нужны.</param>
        private float[] RenderBacking(string ensemble, IReadOnlyList<MelodyNote> lead, bool tuned)
        {
            var band = new Band((int)Math.Ceiling(Map.Duration * SoundSynth.SampleRate));
            TempoMap tempo = Map.CreateTempoMap();
            // Музыканты дышат фразами по восемь тактов: к середине громче, к концу тише. Сильная доля чуть заметнее.
            double phrase = Map.BeatsPerBar * 8;
            band.Expression = at =>
            {
                double beat = tempo.TimeToBeat(at), place = beat / phrase - Math.Floor(beat / phrase), strong = Math.Abs(beat / Map.BeatsPerBar - Math.Round(beat / Map.BeatsPerBar));
                return 0.86 + 0.22 * Math.Sin(Math.PI * place) + (strong < 0.02 ? 0.06 : 0);
            };
            foreach (MelodyNote m in lead)
                band.Play(m.Voice, tempo.BeatToTime(m.Beat), tempo.BeatToTime(m.Beat + m.Length) - tempo.BeatToTime(m.Beat), m.Note, m.Voice == Timbre.Flute || m.Voice == Timbre.Bell ? 0.24 : m.Voice == Timbre.Steel || m.Voice == Timbre.Nylon ? 0.26 : 0.2);
            for (int i = 0; i < chords.Count; i++) RenderChord(band, tempo, chords[i], i, tuned);
            RenderEnsemble(band, tempo, ensemble);
            double room = style == BackingStyle.Orchestra ? 0.6 : style == BackingStyle.Synth || style == BackingStyle.Piano || style == BackingStyle.Lofi ? 0.35 : style == BackingStyle.Funk ? 0.12 : 0.22;
            return SoundSynth.Master(band.Mix(room, style == BackingStyle.Rock ? 5 : 0));
        }

        private void RenderChord(Band band, TempoMap tempo, Chord c, int index, bool tuned)
        {
            int root = c.Root, third = c.Minor ? 3 : 4, beats = Math.Max(1, (int)Math.Round(c.Length)), bar = (int)Math.Floor(c.Beat / Map.BeatsPerBar + 1e-6);
            bool last = c.Beat >= tempo.TimeToBeat(Map.Duration) - Map.BeatsPerBar - 1e-3; // в последнем такте звучит только аккорд
            void Play(Timbre voice, double beat, double length, int note, double gain)
            {
                double at = tempo.BeatToTime(c.Beat + beat);
                band.Play(voice, at, tempo.BeatToTime(c.Beat + beat + length) - at, note, gain);
            }
            int[] triad = { root + 12, root + 12 + third, root + 19 };
            if (last)
            {
                Timbre end = style == BackingStyle.Orchestra ? Timbre.Strings : style == BackingStyle.Folk ? Timbre.Accordion : style == BackingStyle.Latin ? Timbre.Nylon : Timbre.Piano;
                foreach (int note in triad) Play(end, 0, c.Length * 0.6, note, 0.13);
                Play(Timbre.Bass, 0, c.Length * 0.6, root, 0.3);
                return;
            }
            switch (style)
            {
                case BackingStyle.Synth:
                    foreach (int note in triad) Play(Timbre.Pad, 0, c.Length, note, 0.07);
                    int[] arp = { root + 24, root + 24 + third, root + 31, root + 36 };
                    for (int b = 0; b < beats; b++)
                    {
                        Play(Timbre.Bass, b, 0.9, b == beats - 1 ? root + 7 : root, 0.3);
                        for (int a = 0; a < arpeggioPerBeat; a++) Play(Timbre.Bell, b + (double)a / arpeggioPerBeat, 0.4, arp[(b * arpeggioPerBeat + a + bar) % 4], 0.09);
                    }
                    break;
                case BackingStyle.Rock: // квинтаккорды восьмыми на перегруженной шине, бас и короткая фраза в конце четвёртого такта
                    band.Distorted(() =>
                    {
                        for (int e = 0; e < beats * 2; e++)
                            foreach (int note in new[] { root, root + 7, root + 12 }) Play(Timbre.Lead, e / 2.0, 0.44, note, e % 4 == 0 ? 0.2 : 0.14);
                    });
                    for (int e = 0; e < beats * 2; e++) Play(Timbre.Bass, e / 2.0, 0.45, root - (root > 40 ? 12 : 0), 0.2);
                    int[] lick = { 24, 24 + third, 29, 31 };
                    for (int i = 0; !tuned && bar % 4 == 3 && beats >= 4 && i < 4; i++) Play(Timbre.Lead, beats - 2 + i / 2.0, 0.5, root + lick[i], 0.16);
                    break;
                case BackingStyle.Jazz: // шагающий бас и септаккорды на слабых триолях
                    int[] walk = { 0, third, 7, 9 };
                    for (int b = 0; b < beats; b++) Play(Timbre.Bass, b, 0.9, root + walk[(b + bar) % 2 == 0 ? b % 4 : (4 - b % 4) % 4], 0.34);
                    foreach (double beat in new[] { 2.0 / 3, 2 + 2.0 / 3 })
                        if (beat < c.Length) foreach (int note in new[] { 12 + third, 19, c.Minor ? 22 : 23, 26 }) Play(Timbre.Piano, beat, 0.45, root + note, 0.1);
                    for (int i = 0; !tuned && bar % 2 == 1 && i < 3; i++) Play(Timbre.Piano, 1 + i, 0.6, root + new[] { 31, 29, 24 + third }[i], 0.15);
                    break;
                case BackingStyle.Folk: // бас на сильную, аккорд на слабую и тремоло струн
                    for (int b = 0; b < beats; b++)
                    {
                        Play(Timbre.Bass, b, 0.45, b % 2 == 0 ? root : root - 5, 0.32);
                        foreach (int note in triad) Play(Timbre.Accordion, b + 0.5, 0.3, note, 0.07);
                        for (int s = 0; s < 4; s++) Play(Timbre.Steel, b + s / 4.0, 0.24, root + 24 + (s % 2 == 0 ? 0 : third), 0.05);
                    }
                    break;
                case BackingStyle.Piano: // левая рука — разложенный аккорд
                    int[] hand = { 0, 7, 12, 12 + third };
                    for (int e = 0; e < beats * 2; e++) Play(Timbre.Piano, e / 2.0, 0.9, root + hand[e % 4], e == 0 ? 0.2 : 0.11);
                    foreach (int note in triad) Play(Timbre.Pad, 0, c.Length, note, 0.03);
                    break;
                case BackingStyle.Latin:
                    foreach (double b in new[] { 0, 1.5, 2, 3.5 }) if (b < c.Length) Play(Timbre.Bass, b, 0.45, b % 2 == 0 ? root : root + 7, 0.32);
                    foreach (double b in new[] { 0, 1, 1.5, 2.5, 3.5 })
                        if (b < c.Length) foreach (int note in new[] { 12 + third, 19, c.Minor ? 22 : 23 }) Play(Timbre.Nylon, b, 0.42, root + note, 0.12);
                    int[] breeze = { 26, 24, 19, 21, 24 };
                    for (int i = 0; !tuned && bar % 2 == 0 && i < 5; i++) Play(Timbre.Flute, new[] { 0, 0.5, 1, 2, 2.5 }[i], i == 4 ? 1.4 : 0.45, root + breeze[i] + (i == 0 && c.Minor ? 1 : 0), 0.15);
                    break;
                case BackingStyle.Funk:
                    foreach ((double at, int step) in new[] { (0.0, 0), (0.75, 0), (1.5, 12), (2.0, 0), (2.5, 7), (3.25, 10), (3.5, 12) }) if (at < c.Length) Play(Timbre.Bass, at, 0.22, root + step, 0.38);
                    foreach (double at in new[] { 0.5, 1.25, 1.75, 2.25, 3.0, 3.75 }) if (at < c.Length) foreach (int note in new[] { 12 + third, 19, 22 }) Play(Timbre.Steel, at, 0.12, root + note, 0.12);
                    if (!tuned && bar % 2 == 1) foreach (double at in new[] { 1.5, 1.75, 3.0 }) foreach (int note in new[] { 24, 24 + third, 31 }) Play(Timbre.Brass, at, 0.2, root + note, 0.11);
                    break;
                case BackingStyle.Lofi:
                    foreach (int note in new[] { 12, 12 + third, 19, c.Minor ? 22 : 23 }) { Play(Timbre.SoftPiano, 0, c.Length * 0.55, root + note, 0.12); if (c.Length >= 3) Play(Timbre.SoftPiano, 2.5, 1.3, root + note, 0.08); }
                    Play(Timbre.Bass, 0, 1.4, root, 0.3);
                    if (c.Length >= 3) Play(Timbre.Bass, 2.5, 1.2, root + 7, 0.24);
                    for (int i = 0; !tuned && bar % 2 == 0 && i < 3; i++) Play(Timbre.Bell, 1 + i * 0.75, 0.9, root + new[] { 31, 29, 24 + third }[i] - (i == 1 && !c.Minor ? 1 : 0), 0.08);
                    break;
                default: // струнные с медленной атакой, контрабас, арфа и мелодия
                    foreach (int note in new[] { root + 12, root + 12 + third, root + 19, root + 24 }) Play(Timbre.Strings, 0, c.Length, note, 0.075);
                    Play(Timbre.Strings, 0, c.Length, root, 0.13);
                    int[] harp = { 12, 19, 24, 24 + third };
                    for (int e = 0; e < beats * 2; e++) Play(Timbre.Harp, e / 2.0, 0.9, root + harp[e % 4], 0.12);
                    int[] song = bar % 2 == 0 ? new[] { 31, 24 + third, 24 } : new[] { 24, 24 + third, 31 };
                    for (int i = 0; !tuned && i < 3; i++) Play(Timbre.Flute, i * c.Length / 3.0, c.Length / 3.0, root + song[i], 0.17);
                    break;
            }
        }

        /// <summary>Ноты мелодии и аккорды: по ним проверяется согласие мелодии с сопровождением.</summary>
        public IReadOnlyList<MelodyNote> Melody => melody;
        public IReadOnlyList<Chord> Chords => chords;

        public static void Tone(float[] data, double start, double length, int midi, double gain, double decay, int harmonics, double attack = 0.008)
        {
            double f = 440 * Math.Pow(2, (midi - 69) / 12.0), w = 2 * Math.PI * f / SoundSynth.SampleRate;
            int from = (int)(start * SoundSynth.SampleRate), count = (int)(length * SoundSynth.SampleRate);
            // Синус и затухание считаются рекуррентно: на шлеме это экономит секунды загрузки.
            double sin = 0, cos = 1, stepSin = Math.Sin(w), stepCos = Math.Cos(w), fall = 1, stepFall = Math.Exp(-decay / SoundSynth.SampleRate);
            for (int i = 0; i < count && from + i < data.Length; i++)
            {
                double t = (double)i / SoundSynth.SampleRate, v = sin, before = 0, now = sin;
                for (int h = 2; h <= harmonics; h++)
                {
                    double next = 2 * cos * now - before; // sin(hx) через два предыдущих обертона
                    before = now; now = next;
                    v += now / (h * h);
                }
                data[from + i] += (float)(v * Math.Min(1, t / attack) * Math.Min(1, (length - t) / 0.02) * fall * gain);
                double s = sin * stepCos + cos * stepSin;
                cos = cos * stepCos - sin * stepSin;
                sin = s;
                fall *= stepFall;
            }
        }
    }
}
