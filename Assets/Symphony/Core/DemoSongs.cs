using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>
    /// Оригинальные демонстрационные композиции. Музыка и карта строятся из одного описания,
    /// поэтому совпадают по времени без ручной подгонки.
    /// </summary>
    public sealed class DemoSong
    {
        public Beatmap Map { get; private set; }
        private readonly int[] chords;     // корни аккордов по тактам, MIDI
        private readonly bool minor;
        private readonly int arpeggioPerBeat;

        private DemoSong(int[] chords, bool minor, int arpeggioPerBeat)
        {
            this.chords = chords; this.minor = minor; this.arpeggioPerBeat = arpeggioPerBeat;
        }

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
            }, "waltz")
        };

        /// <param name="change">Такт и новый темп либо null.</param>
        private static DemoSong Build(string id, string title, string difficulty, double bpm, int beatsPerBar, double[] change,
            int[] chords, bool minor, int arp, int bars, string[][] patterns, string genre)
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
            for (int bar = IntroBars; bar < bars; bar++)
                for (int step = 0; step < beatsPerBar * 4; step++)
                    for (int k = 0; k < Order.Length; k++)
                    {
                        string row = patterns[bar % patterns.Length][k];
                        if (step >= row.Length || row[step] == '.') continue;
                        map.Notes.Add(new BeatmapNote
                        {
                            Id = "n" + (map.Notes.Count + 1), Instrument = Order[k], Velocity = row[step] == 'X' ? 1 : 0.7,
                            Time = Math.Round(tempo.BeatToTime(bar * beatsPerBar + step / 4.0), 6)
                        });
                    }
            return new DemoSong(chords, minor, arp) { Map = map };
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
            return SoundSynth.Normalize(data, 0.7f);
        }

        private static void Tone(float[] data, double start, double length, int midi, double gain, double decay, int harmonics)
        {
            double f = 440 * Math.Pow(2, (midi - 69) / 12.0);
            int from = (int)(start * SoundSynth.SampleRate), count = (int)(length * SoundSynth.SampleRate);
            for (int i = 0; i < count && from + i < data.Length; i++)
            {
                double t = (double)i / SoundSynth.SampleRate, v = 0;
                for (int h = 1; h <= harmonics; h++) v += Math.Sin(2 * Math.PI * f * h * t) / (h * h);
                double envelope = Math.Min(1, t / 0.008) * Math.Min(1, (length - t) / 0.02) * Math.Exp(-decay * t);
                data[from + i] += (float)(v * envelope * gain);
            }
        }
    }
}
