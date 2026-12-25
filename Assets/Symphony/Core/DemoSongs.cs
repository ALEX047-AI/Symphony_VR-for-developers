using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>
    /// Оригинальные демонстрационные композиции. Музыка и карта строятся из одного описания,
    /// поэтому совпадают по времени без ручной подгонки.
    /// </summary>
    public enum BackingStyle { Synth, Rock, Jazz, Orchestra }

    public sealed class DemoSong
    {
        public Beatmap Map { get; private set; }
        private readonly int[] chords;     // корни аккордов по тактам, MIDI
        private readonly bool minor;
        private readonly int arpeggioPerBeat;
        private readonly BackingStyle style;

        private DemoSong(int[] chords, bool minor, int arpeggioPerBeat, BackingStyle style)
        {
            this.chords = chords; this.minor = minor; this.arpeggioPerBeat = arpeggioPerBeat; this.style = style;
        }

        /// <summary>Та же композиция в другом темпе. Звук синтезируется заново, поэтому высота тона сохраняется.</summary>
        public DemoSong AtSpeed(double speed) => new DemoSong(chords, minor, arpeggioPerBeat, style) { Map = MapTools.Scale(Map, speed) };

        // Строка рисунка — один такт, символ — шестнадцатая: x удар, X акцент, точка — пауза.
        private static readonly string[] Order = { InstrumentIds.Kick, InstrumentIds.Snare, InstrumentIds.HiHat, InstrumentIds.Tom, InstrumentIds.Crash };

        public static IReadOnlyList<DemoSong> CreateAll() => new[]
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
                new[] { "X.......x.......", "....X.......X.x.", "x.x.x.x.x.......", "..........x.x...", "" },
                new[] { "X.....x.x.......", "....X.......X...", "..x.x.x.x.x.x.x.", "", "X..............." }
            }, "synthwave"),
            Build("north-wind", "Северный ветер", "hard", 132, 3, new[] { 16.0, 150.0 }, new[] { 38, 46, 41, 48 }, true, 2, 36, new[]
            {
                new[] { "X.....x.....", "....x...X...", "x.x.x.x.x.x.", "", "" },
                new[] { "X...x.......", "......x.X...", "x.x.x.x.x.x.", "", "" },
                new[] { "X.....x.....", "....X.......", "x.x.x.......", "......x.x.x.", "" },
                new[] { "X.....x...x.", "....X...X...", "..x.x.x.x.x.", "", "X..........." }
            }, "waltz"),
            Build("granite-reef", "Гранитный риф", "normal", 140, 4, null, new[] { 40, 40, 43, 45, 40, 40, 47, 45 }, true, 2, 28, new[]
            {
                new[] { "X.x.....X.x.....", "....X.......X...", "x...x...x...x...", "", "" },
                new[] { "X.x.....X.......", "....X.......X.x.", "x...x...x...x...", "", "" },
                new[] { "X.x.....X.x.....", "....X.......X...", "x...x...x...x...", "", "X..............." },
                new[] { "X.......X.......", "....X...........", "x...x...x.......", "..........x.x.x.", "" }
            }, "rock", BackingStyle.Rock),
            // Свинг: доля делится на три, в такте 12 шагов.
            Build("midnight-swing", "Полночный свинг", "normal", 126, 4, null, new[] { 38, 43, 36, 45 }, true, 1, 24, new[]
            {
                new[] { "x...........", "........x...", "x..x.xx..x.x", "", "" },
                new[] { "x.....x.....", "..x.........", "x..x.xx..x.x", "", "" },
                new[] { "x...........", "........x..x", "x..x.xx..x.x", "", "" },
                new[] { "X.....x.....", "...X.x......", "x..x.x......", "......x.xx..", "X..........." }
            }, "jazz", BackingStyle.Jazz),
            Build("hall-at-dawn", "Рассвет над залом", "easy", 76, 3, null, new[] { 43, 40, 48, 38, 45, 41, 38, 43 }, false, 1, 24, new[]
            {
                new[] { "X...........", "", "", "....x...x...", "" },
                new[] { "X...........", "....x...x...", "", "", "" },
                new[] { "X...........", "", "", "....x...x.x.", "" },
                new[] { "X.......x...", "....x.......", "", "", "X..........." }
            }, "orchestral", BackingStyle.Orchestra)
        };

        /// <param name="change">Такт и новый темп либо null.</param>
        private static DemoSong Build(string id, string title, string difficulty, double bpm, int beatsPerBar, double[] change,
            int[] chords, bool minor, int arp, int bars, string[][] patterns, string genre, BackingStyle style = BackingStyle.Synth)
        {
            const int IntroBars = 1;
            var map = new Beatmap
            {
                TrackId = id, Title = title, Artist = "Symphony VR", Author = "Symphony VR (генератор DemoSongs)",
                License = "Собственный материал проекта", AudioSource = "Music/" + id + ".wav", Bpm = bpm,
                BeatsPerBar = beatsPerBar, Difficulty = difficulty, PreviewStart = 8, PreviewDuration = 10, Tags = { genre, "demo" }
            };
            if (change != null) map.TempoChanges.Add(new TempoChange(change[0] * beatsPerBar * 60 / bpm, change[1]));
            TempoMap tempo = map.CreateTempoMap();
            map.Duration = Math.Round(tempo.BeatToTime((bars + 1) * beatsPerBar), 6);
            int stepsPerBar = patterns[0][0].Length;
            for (int bar = IntroBars; bar < bars; bar++)
                for (int step = 0; step < stepsPerBar; step++)
                    for (int k = 0; k < Order.Length; k++)
                    {
                        string row = patterns[bar % patterns.Length][k];
                        if (step >= row.Length || row[step] == '.') continue;
                        map.Notes.Add(new BeatmapNote
                        {
                            Id = "n" + (map.Notes.Count + 1), Instrument = Order[k], Velocity = row[step] == 'X' ? 1 : 0.7,
                            Time = Math.Round(tempo.BeatToTime(bar * beatsPerBar + (double)step * beatsPerBar / stepsPerBar), 6)
                        });
                    }
            return new DemoSong(chords, minor, arp, style) { Map = map };
        }

        /// <summary>Аккомпанемент без ударных: их партию исполняет игрок.</summary>
        public float[] RenderBacking()
        {
            const int Rate = SoundSynth.SampleRate;
            var data = new float[(int)Math.Ceiling(Map.Duration * Rate)];
            TempoMap tempo = Map.CreateTempoMap();
            int bars = (int)Math.Round(tempo.TimeToBeat(Map.Duration) / Map.BeatsPerBar);
            int third = minor ? 3 : 4;
            for (int bar = 0; bar < bars; bar++)
            {
                int root = chords[bar % chords.Length];
                double start = tempo.BeatToTime(bar * Map.BeatsPerBar), end = tempo.BeatToTime((bar + 1) * Map.BeatsPerBar);
                if (style != BackingStyle.Synth) { RenderBar(data, tempo, bar, root, third); continue; }
                foreach (int note in new[] { root + 12, root + 12 + third, root + 19 }) Tone(data, start, end - start, note, 0.06, 1.2, 3);
                for (int beat = 0; beat < Map.BeatsPerBar; beat++)
                {
                    double b = bar * Map.BeatsPerBar + beat;
                    Tone(data, tempo.BeatToTime(b), 60 / tempo.BpmAt(start) * 0.9, beat == Map.BeatsPerBar - 1 ? root + 7 : root, 0.22, 4, 4);
                    int[] arp = { root + 24, root + 24 + third, root + 31, root + 36 };
                    for (int a = 0; a < arpeggioPerBeat; a++)
                        Tone(data, tempo.BeatToTime(b + (double)a / arpeggioPerBeat), 0.3, arp[(beat * arpeggioPerBeat + a + bar) % 4], 0.1, 9, 2);
                }
            }
            if (style == BackingStyle.Rock) // мягкое ограничение даёт обертоны перегруженной гитары
                for (int i = 0; i < data.Length; i++) data[i] = (float)Math.Tanh(data[i] * 5);
            return SoundSynth.Normalize(data, style == BackingStyle.Rock ? 0.5f : 0.7f);
        }

        private void RenderBar(float[] data, TempoMap tempo, int bar, int root, int third)
        {
            int beats = Map.BeatsPerBar;
            double At(double beat) => tempo.BeatToTime(bar * beats + beat);
            void Play(double beat, double length, int note, double gain, double decay, int harmonics, double attack = 0.008) =>
                Tone(data, At(beat), At(beat + length) - At(beat), note, gain, decay, harmonics, attack);
            switch (style)
            {
                case BackingStyle.Rock: // квинтаккорды восьмыми, бас и короткая фраза в конце каждого четвёртого такта
                    for (int e = 0; e < beats * 2; e++)
                        foreach (int note in new[] { root, root + 7, root + 12 }) Play(e / 2.0, 0.45, note, e % 4 == 0 ? 0.2 : 0.14, 2.5, 6);
                    int[] lick = { 24, 24 + third, 29, 31 };
                    for (int i = 0; bar % 4 == 3 && i < 4; i++) Play(beats - 2 + i / 2.0, 0.5, root + lick[i], 0.16, 1.5, 5);
                    break;
                case BackingStyle.Jazz: // шагающий бас и септаккорды на слабых триолях
                    int[] walk = { 0, third, 7, 9 };
                    for (int b = 0; b < beats; b++) Play(b, 0.9, root + walk[(b + bar) % 2 == 0 ? b % 4 : (4 - b) % 4], 0.3, 3.5, 3);
                    foreach (double beat in new[] { 2.0 / 3, 2 + 2.0 / 3 })
                        foreach (int note in new[] { 12 + third, 19, 22, 26 }) Play(beat, 0.5, root + note, 0.08, 5, 2);
                    for (int i = 0; bar % 2 == 1 && i < 3; i++) Play(1 + i, 0.6, root + new[] { 31, 29, 24 + third }[i], 0.1, 4, 4);
                    break;
                default: // струнные с медленной атакой, контрабас и мелодия
                    foreach (int note in new[] { root + 12, root + 12 + third, root + 19, root + 24 }) Play(0, beats * 1.02, note, 0.09, 0.15, 5, 0.25);
                    Play(0, beats, root, 0.2, 0.6, 4, 0.05);
                    int[] melody = bar % 2 == 0 ? new[] { 31, 28, 24 } : new[] { 26, 28, 31 };
                    for (int i = 0; i < 3; i++) Play(i * beats / 3.0, beats / 3.0, root + melody[i], 0.13, 0.8, 3, 0.06);
                    break;
            }
        }

        internal static void Tone(float[] data, double start, double length, int midi, double gain, double decay, int harmonics, double attack = 0.008)
        {
            double f = 440 * Math.Pow(2, (midi - 69) / 12.0);
            int from = (int)(start * SoundSynth.SampleRate), count = (int)(length * SoundSynth.SampleRate);
            for (int i = 0; i < count && from + i < data.Length; i++)
            {
                double t = (double)i / SoundSynth.SampleRate, v = 0;
                for (int h = 1; h <= harmonics; h++) v += Math.Sin(2 * Math.PI * f * h * t) / (h * h);
                double envelope = Math.Min(1, t / attack) * Math.Min(1, (length - t) / 0.02) * Math.Exp(-decay * t);
                data[from + i] += (float)(v * envelope * gain);
            }
        }
    }
}
