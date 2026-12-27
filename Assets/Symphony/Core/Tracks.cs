using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SymphonyVR.Core
{
    /// <summary>Карта вместе со звуком. Один тип для готовых композиций, уроков, фрагментов и карт игрока.</summary>
    public sealed class Track
    {
        public Beatmap Map { get; }
        /// <summary>Одинаковый AudioId означает одинаковый звук: он подготавливается один раз.</summary>
        public string AudioId { get; }
        public Func<float[]> Render { get; }
        /// <summary>Готовая композиция, из которой получен трек; null у карт игрока.</summary>
        public DemoSong Demo { get; }
        /// <summary>Партия напарника в концерте вдвоём; её тоже нет в сопровождении.</summary>
        public Beatmap Partner { get; private set; }

        public Track(Beatmap map, string audioId, Func<float[]> render, DemoSong demo = null)
        {
            Map = map ?? throw new ArgumentNullException(nameof(map));
            AudioId = audioId ?? throw new ArgumentNullException(nameof(audioId));
            Render = render ?? throw new ArgumentNullException(nameof(render));
            Demo = demo;
        }

        public static Track From(DemoSong song, string difficulty = null) =>
            new Track(MapTools.Arrange(song.Map, difficulty ?? song.Map.Difficulty), song.Map.TrackId, song.RenderBacking, song);

        /// <summary>Партия для выбранного инструмента: барабаны, маримба, колокольчики или литавры.</summary>
        public static Track From(DemoSong song, string difficulty, string profile)
        {
            if (!Melodic.IsMelodic(profile)) return From(song, difficulty);
            Beatmap map = Melodic.Part(song, profile, difficulty ?? song.Map.Difficulty);
            return new Track(map, map.TrackId, () => song.RenderFor(map), song);
        }

        /// <summary>Партия для концерта вдвоём: в сопровождении нет нот обоих исполнителей.</summary>
        public static Track Together(DemoSong song, string difficulty, string profile, string partnerDifficulty, string partnerProfile)
        {
            Beatmap map = From(song, difficulty, profile).Map, partner = From(song, partnerDifficulty, partnerProfile).Map;
            return new Track(map, map.TrackId + "&" + partner.TrackId, () => song.RenderFor("", map, partner), song) { Partner = partner };
        }

        /// <summary>Находит трек по идентификатору из истории: с нужными сложностью и инструментом. Нет такого — null.</summary>
        public static Track Find(IEnumerable<Track> library, string trackId)
        {
            List<Track> all = library.ToList();
            Track own = all.FirstOrDefault(t => t.Map.TrackId == trackId);
            if (own != null) return own;
            int part = trackId.IndexOf('~');
            string head = part < 0 ? trackId : trackId.Substring(0, part);
            string[] tail = part < 0 ? new string[0] : trackId.Substring(part + 1).Split('-');
            if (part >= 0 && (tail.Length != 2 || !Melodic.IsMelodic(tail[0]) || !MapTools.Difficulties.Contains(tail[1]))) return null;
            DemoSong composed = Composer.FromId(head);
            IEnumerable<DemoSong> demos = all.Where(t => t.Demo != null).Select(t => t.Demo).Concat(composed == null ? new DemoSong[0] : new[] { composed });
            if (part >= 0) return demos.Where(d => d.Map.TrackId == head).Select(d => From(d, tail[1], tail[0])).FirstOrDefault();
            return demos.Where(d => trackId.StartsWith(d.Map.TrackId)).SelectMany(d => MapTools.Difficulties.Select(x => From(d, x))).FirstOrDefault(t => t.Map.TrackId == trackId);
        }

        /// <summary>
        /// Другой темп. Готовые композиции синтезируются заново и сохраняют высоту тона;
        /// звук карт игрока передискретизируется, поэтому вместе с темпом меняется и высота.
        /// </summary>
        public Track AtSpeed(double speed)
        {
            if (speed == 1) return this;
            Beatmap map = MapTools.Scale(Map, speed);
            string id = AudioId + "@" + speed.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            if (Demo == null) return new Track(map, id, () => WavFile.Resample(Render(), speed));
            DemoSong demo = Demo.AtSpeed(speed);
            return new Track(map, id, () => demo.RenderFor(map), demo);
        }

        /// <summary>С партией выбранного состава. Записи игрока и фрагменты для тренировки остаются прежними.</summary>
        public Track WithEnsemble(string id) =>
            Demo == null || id == "duo" || id == "dancers" ? this : new Track(Map, AudioId + "+" + id, () => Partner == null ? Demo.RenderFor(Map, id) : Demo.RenderFor(id, Map, Partner), Demo) { Partner = Partner };

        /// <summary>Та же музыка с партией ударных: для прослушивания, показа урока и концерта без игры.</summary>
        public Track WithDrums() => new Track(Map, AudioId + "+drums/" + Map.Notes.Count, () =>
        {
            float[] data = Render();
            var result = new float[data.Length];
            for (int i = 0; i < data.Length; i++) result[i] = data[i] * 0.8f;
            var sounds = new HitSounds(Map.InstrumentProfile);
            foreach (BeatmapNote n in Map.Notes) Mix(result, sounds.For(n), n.Time + Map.TimingOffset, 0.2 + 0.4 * n.Velocity);
            return SoundSynth.Normalize(result, 0.85f);
        }, Demo);

        internal static void Mix(float[] data, float[] sound, double time, double gain)
        {
            int at = (int)(time * SoundSynth.SampleRate);
            for (int i = Math.Max(0, -at); i < sound.Length && at + i < data.Length; i++) data[at + i] += sound[i] * (float)gain;
        }

        public int Bars => Math.Max(1, (int)Math.Round(Map.CreateTempoMap().TimeToBeat(Map.Duration) / Map.BeatsPerBar));

        /// <summary>Фрагмент из тактов [from; to), повторённый несколько раз. Перед каждым повтором — такт счёта.</summary>
        public Track Practice(int from, int to, double speed, int repeats)
        {
            if (from < 0 || to <= from || to > Bars) throw new ArgumentOutOfRangeException(nameof(from), "Неверный диапазон тактов.");
            if (repeats < 1) throw new ArgumentOutOfRangeException(nameof(repeats));
            Track slow = AtSpeed(speed);
            TempoMap tempo = slow.Map.CreateTempoMap();
            int beats = Map.BeatsPerBar;
            double start = tempo.BeatToTime(from * beats), end = Math.Min(slow.Map.Duration, tempo.BeatToTime(to * beats));
            double beat = 60 / tempo.BpmAt(start), count = beat * beats, period = count + end - start;
            Beatmap map = MapTools.Copy(slow.Map);
            map.TrackId += "#practice";
            map.TempoChanges.Clear();
            map.Bpm = tempo.BpmAt(start);
            map.Duration = period * repeats;
            map.Notes.Clear();
            for (int r = 0; r < repeats; r++)
                foreach (BeatmapNote n in slow.Map.Notes.Where(n => n.Time >= start - 1e-6 && n.Time < end - 1e-6))
                {
                    BeatmapNote copy = n.Clone();
                    copy.Id = "r" + r + "-" + n.Id;
                    copy.Time = Math.Max(0, n.Time - start) + r * period + count;
                    copy.Duration = 0;
                    map.Notes.Add(copy);
                }
            return new Track(map, slow.AudioId + "#" + from + "-" + to + "x" + repeats, () =>
            {
                const int Rate = SoundSynth.SampleRate;
                float[] full = slow.Render(), clicks = LatencyCalibrator.ClickTrack(beat, beats, beats);
                var data = new float[(int)Math.Ceiling(map.Duration * Rate)];
                int first = (int)(start * Rate), length = (int)((end - start) * Rate), fade = Rate / 200;
                for (int r = 0; r < repeats; r++)
                {
                    int at = (int)(r * period * Rate), music = at + (int)(count * Rate);
                    for (int i = 0; i < clicks.Length && at + i < data.Length; i++) data[at + i] += clicks[i];
                    for (int i = 0; i < length && first + i < full.Length && music + i < data.Length; i++)
                        data[music + i] = full[first + i] * Math.Min(1f, Math.Min(i, length - i) / (float)fade); // без щелчков на стыках
                }
                return data;
            });
        }
    }

    public static class MapTools
    {
        /// <summary>Точность каждого повтора фрагмента: видно, помогает ли тренировка.</summary>
        public static List<double> LoopAccuracy(RhythmEngine engine)
        {
            var loops = new SortedDictionary<int, (double Points, int Notes)>();
            for (int i = 0; i < engine.Map.Notes.Count; i++)
            {
                string id = engine.Map.Notes[i].Id;
                int dash = id.IndexOf('-');
                if (dash < 2 || id[0] != 'r' || !int.TryParse(id.Substring(1, dash - 1), out int loop)) continue;
                loops.TryGetValue(loop, out var sum);
                double points = engine.GetState(i) != NoteState.Hit ? 0 : engine.Rules.Grade(engine.GetErrorMs(i) / 1000) == HitGrade.Perfect ? 1 : 0.5;
                loops[loop] = (sum.Points + points, sum.Notes + 1);
            }
            return loops.Values.Select(v => v.Points / v.Notes).ToList();
        }

        private const double EasyDensity = 3.6; // нот в секунду на лёгкой сложности
        public static readonly string[] Difficulties = { "easy", "normal", "hard" };

        public static Beatmap Copy(Beatmap m) => new Beatmap
        {
            TrackId = m.TrackId, Title = m.Title, Artist = m.Artist, Author = m.Author, License = m.License, AudioSource = m.AudioSource,
            Duration = m.Duration, Bpm = m.Bpm, TempoChanges = m.TempoChanges.ToList(), BeatsPerBar = m.BeatsPerBar, BeatUnit = m.BeatUnit,
            Difficulty = m.Difficulty, InstrumentProfile = m.InstrumentProfile, TimingOffset = m.TimingOffset, PreviewStart = m.PreviewStart,
            PreviewDuration = m.PreviewDuration, Tags = m.Tags.ToList(), Notes = m.Notes.Select(n => n.Clone()).ToList()
        };

        public static Beatmap Scale(Beatmap source, double speed)
        {
            if (!(speed >= 0.25 && speed <= 2)) throw new ArgumentOutOfRangeException(nameof(speed));
            Beatmap m = Copy(source);
            m.Bpm *= speed;
            m.Duration /= speed;
            m.PreviewStart /= speed;
            m.TempoChanges = source.TempoChanges.Select(c => new TempoChange(c.Time / speed, c.Bpm * speed)).ToList();
            foreach (BeatmapNote n in m.Notes) { n.Time = Math.Min(m.Duration, n.Time / speed); n.Duration = 0; }
            return m;
        }

        /// <summary>
        /// Другая сложность той же композиции. Проще — остаются опорные доли; сложнее — добавляются
        /// хай-хэт на слабых долях, призрачные удары малого и сбивка в каждом четвёртом такте.
        /// </summary>
        public static Beatmap Arrange(Beatmap source, string difficulty)
        {
            int from = Array.IndexOf(Difficulties, source.Difficulty), to = Array.IndexOf(Difficulties, difficulty);
            if (to < 0) throw new ArgumentException("Неизвестная сложность " + difficulty + ".");
            Beatmap m = Copy(source);
            if (from < 0 || from == to) return m;
            m.Difficulty = difficulty;
            m.TrackId += "-" + difficulty;
            TempoMap tempo = m.CreateTempoMap();
            double Fraction(double beat) => beat - Math.Floor(beat + 1e-4);
            bool Keeps(BeatmapNote n) => n.Instrument == InstrumentIds.HiHat || n.Instrument == InstrumentIds.Ride; // тарелка, которая держит счёт
            bool OnBeat(double beat) => Math.Abs(Fraction(beat)) < 1e-3;
            if (to < from)
            {
                var original = new HashSet<(string, long)>(m.Notes.Select(n => (n.Instrument, (long)Math.Round(tempo.TimeToBeat(n.Time) * 2))));
                // Второй удар того же барабана через полдоли — самое трудное место для новичка.
                bool Doubled(BeatmapNote n, double beat) => original.Contains((n.Instrument, (long)Math.Round(beat * 2) - 1));
                m.Notes.RemoveAll(n =>
                {
                    double beat = tempo.TimeToBeat(n.Time);
                    if (!OnBeat(beat)) return Keeps(n) || from - to > 1 || Math.Abs(Fraction(beat) - 0.5) > 1e-3 || Doubled(n, beat);
                    return Keeps(n) && from - to > 1 && (int)Math.Round(beat) % m.BeatsPerBar % 2 == 1;
                });
                // В быстрой музыке для новичка счёт держит только каждая вторая доля.
                if (to == 0 && m.Notes.Count > EasyDensity * m.Duration) m.Notes.RemoveAll(n => Keeps(n) && (int)Math.Round(tempo.TimeToBeat(n.Time)) % 2 == 1);
                if (to == 0 && m.Notes.Count > EasyDensity * m.Duration) m.Notes.RemoveAll(n => n.Instrument == InstrumentIds.Kick && (int)Math.Round(tempo.TimeToBeat(n.Time)) % 2 == 1);
                return m;
            }
            var taken = new HashSet<(string, long)>(m.Notes.Select(n => (n.Instrument, (long)Math.Round(n.Time * 10000))));
            bool swing = m.Notes.Any(n => Math.Abs(Fraction(tempo.TimeToBeat(n.Time)) - 1.0 / 3) < 0.02 || Math.Abs(Fraction(tempo.TimeToBeat(n.Time)) - 2.0 / 3) < 0.02);
            double off = swing ? 2.0 / 3 : 0.5, last = swing ? 1.0 / 3 : 0.75;
            int bars = (int)Math.Round(tempo.TimeToBeat(m.Duration) / m.BeatsPerBar), id = 1;
            void Add(double beat, string instrument, double velocity)
            {
                double time = Math.Round(tempo.BeatToTime(beat), 6);
                if (time < m.Duration && taken.Add((instrument, (long)Math.Round(time * 10000))))
                    m.Notes.Add(new BeatmapNote { Id = "a" + id++, Instrument = instrument, Time = time, Velocity = velocity });
            }
            var rideBars = new HashSet<int>(source.Notes.Where(n => n.Instrument == InstrumentIds.Ride).Select(n => (int)Math.Floor(tempo.TimeToBeat(n.Time) / m.BeatsPerBar + 1e-4)));
            for (int bar = 1; bar < bars - 1; bar++)
                for (int b = 0; b < m.BeatsPerBar; b++)
                {
                    double beat = bar * m.BeatsPerBar + b;
                    string cymbal = rideBars.Contains(bar) ? InstrumentIds.Ride : InstrumentIds.HiHat;
                    Add(beat, cymbal, 0.6);
                    Add(beat + off, cymbal, 0.5);
                    if (to == 2 && b == m.BeatsPerBar - 1) Add(beat + last, InstrumentIds.Snare, 0.4);
                    if (to == 2 && bar % 4 == 0 && b == m.BeatsPerBar - 1)
                        for (int s = 0; s < (swing ? 3 : 4); s++) Add(beat + s / (swing ? 3.0 : 4.0), s < 2 ? InstrumentIds.Tom : InstrumentIds.Floor, 0.7);
                }
            m.Notes = m.Notes.OrderBy(n => n.Time).ToList();
            return m;
        }

        /// <summary>
        /// Карта из рисунка: по строке на инструмент в порядке InstrumentIds.All. Первый такт — счёт.
        /// Черта «|» разделяет такты строки: они чередуются по кругу.
        /// </summary>
        public static Beatmap FromPattern(string id, double bpm, int beatsPerBar, int bars, string[] rows)
        {
            var map = new Beatmap { TrackId = id, Title = id, Bpm = bpm, BeatsPerBar = beatsPerBar, Duration = (bars + 1) * beatsPerBar * 60 / bpm };
            for (int bar = 1; bar <= bars; bar++)
                for (int k = 0; k < rows.Length; k++)
                {
                    string[] variants = rows[k].Split('|');
                    string row = variants[(bar - 1) % variants.Length];
                    for (int step = 0; step < row.Length; step++)
                        if (row[step] != '.')
                            map.Notes.Add(new BeatmapNote { Id = "n" + map.Notes.Count, Instrument = InstrumentIds.All[k], Velocity = row[step] == 'X' ? 1 : row[step] == 'o' ? 0.35 : 0.7, Time = (bar + (double)step / row.Length) * beatsPerBar * 60 / bpm });
                }
            map.Notes = map.Notes.OrderBy(n => n.Time).ToList();
            return map;
        }
    }

    /// <summary>Урок: короткое упражнение под метроном. Зачёт — по точности и пропускам настоящего исполнения.</summary>
    public sealed class Lesson
    {
        public const double PassAccuracy = 0.6;
        public string Id { get; private set; }
        public Track Track { get; private set; }

        public static bool Passed(SessionReport r) => r.Accuracy >= PassAccuracy && r.Perfect + r.Good > 0;

        /// <summary>Раздел школы: start, groove, fills, styles, melody.</summary>
        public string Chapter { get; private set; }

        private static Lesson Make(string chapter, string id, double bpm, int bars, params string[] rows) => Make(chapter, id, bpm, 4, bars, rows);

        private static Lesson Make(string chapter, string id, double bpm, int beats, int bars, string[] rows)
        {
            Beatmap map = MapTools.FromPattern("lesson-" + id, bpm, beats, bars, rows);
            return new Lesson { Id = id, Chapter = chapter, Track = new Track(map, map.TrackId, () => LatencyCalibrator.ClickTrack(60 / bpm, (bars + 1) * beats, beats)) };
        }

        /// <summary>Урок на маримбе или литаврах: своя мелодия под счёт.</summary>
        private static Lesson Tune(string id, string profile, double bpm, int beats, string melody)
        {
            var notes = DemoSong.ParseMelody(melody);
            int bars = (int)Math.Round(notes.Sum(n => n.Length) / beats);
            IReadOnlyList<string> lanes = Melodic.Lanes(profile);
            var map = new Beatmap { TrackId = "lesson-" + id, Title = id, Bpm = bpm, BeatsPerBar = beats, Duration = (bars + 1) * beats * 60 / bpm, InstrumentProfile = profile };
            double beat = beats;
            foreach ((double length, int? note) in notes)
            {
                if (note is int pitch) map.Notes.Add(new BeatmapNote { Id = "n" + map.Notes.Count, Instrument = lanes.First(l => Melodic.DefaultPitch(l) == pitch), Pitch = pitch, Time = beat * 60 / bpm, Velocity = beat % beats == 0 ? 0.95 : 0.7 });
                beat += length;
            }
            return new Lesson { Id = id, Chapter = "melody", Track = new Track(map, map.TrackId, () => LatencyCalibrator.ClickTrack(60 / bpm, (bars + 1) * beats, beats)) };
        }

        public static IReadOnlyList<Lesson> All() => new[]
        {
            Make("start", "snare", 70, 4, "", "x.x.x.x."),
            Make("start", "tour", 70, 5, "x.......", "..x.....", "....x...", "......x.", ""),
            Make("start", "around", 70, 5, "", "x.......", "", "..x.....", "", "....x...", "......x."),
            Make("start", "rests", 72, 6, "", "x.x.x.x.|x...x...|x.x...x.|x.....x."),
            Make("start", "eighths", 75, 4, "", "", "xxxxxxxx"),
            Make("groove", "backbeat", 80, 5, "x...x...", "..x...x."),
            Make("groove", "together", 80, 5, "x...x...", "..x...x.", "x.x.x.x."),
            Make("groove", "accents", 85, 5, "X...x...", "..X...X.", "xxxxxxxx"),
            Make("groove", "kick", 82, 8, "X...x...|X..xx...|X...xx..|X..xx..x", "..x...x.", "x.x.x.x."),
            Make("groove", "offbeat", 92, 6, "x.x.x.x.", "..x...x.", ".x.x.x.x"),
            Make("groove", "ride", 88, 6, "X...x...", "..X...X.", "", "", "X.......|........", "", "xxxxxxxx"),
            Make("groove", "sixteenths", 68, 5, "X.......x.......", "....X.......X...", "xxxxxxxxxxxxxxxx"),
            Make("fills", "fill", 85, 6, "X...x...........", "....X.......xx..", "x.x.x.x.x.......", "..........x.....", "..............X."),
            Make("fills", "toms", 78, 6, "x.......x.......", "xx..............", "", "....xx..........|....xxxx........", "", "........xx......|........xxxx....", "............x..."),
            Make("fills", "ghost", 76, 6, "X.......x.......", "....X..o.o..X..o", "x.x.x.x.x.x.x.x."),
            Make("fills", "phrase", 88, 8, "X...x...|X...x...|X...x...|X.......", "..X...X.|..X...X.|..X...X.|..X.xx..", "x.x.x.x.|x.x.x.x.|x.x.x.x.|x.x.....", "|||......x.", "X.......|||", "|||.......x"),
            Make("styles", "waltz", 96, 3, 6, new[] { "X.....", "..x.x.", "x.x.x." }),
            Make("styles", "swing", 104, 6, "x...........", "...x.....x..", "", "", "", "", "x..x.xx..x.x"),
            Make("styles", "shuffle", 88, 6, "X.....x.....", "...X.....X..", "x.xx.xx.xx.x"),
            Make("styles", "disco", 112, 6, "X...X...X...X...", "....x.......x...", "..x...x...x...x."),
            Make("styles", "bossa", 104, 6, "x..xx..x", "x..x..x.|..x..x..", "xxxxxxxx"),
            Make("styles", "exam", 92, 12, "X...x...|X..xx...|X...x...|X.......", "..X...X.|..X...X.|..X...X.|..X.xx..", "xxxxxxxx|xxxxxxxx|xxxxxxxx|xxxx....|||||||", "|||......x.|||||||", "X.......|||||||", "|||.......x|||||||", "||||xxxxxxxx|xxxxxxxx|xxxxxxxx|xxxx...."),
            Tune("scale", Melodic.Marimba, 72, 4, "C4/1 D4 E4 F4 | G4 A4 B4 C5 | C5 B4 A4 G4 | F4 E4 D4 C4"),
            Tune("steps", Melodic.Marimba, 76, 4, "C4/1 E4 D4 F4 | E4 G4 F4 A4 | G4 B4 A4 C5 | C5 G4 E4 C4"),
            Tune("twinkle", Melodic.Marimba, 84, 4, "C4/1 C4 G4 G4 | A4 A4 G4/2 | F4/1 F4 E4 E4 | D4 D4 C4/2 | G4/1 G4 F4 F4 | E4 E4 D4/2 | C4/1 C4 G4 G4 | A4 A4 G4/2 | F4/1 F4 E4 E4 | D4 D4 C4/2"),
            Tune("chime", Melodic.Bells, 80, 4, "C5/1 G4/.5 G4 E4/1 G4 | C5 G4/.5 G4 E4/1 C4 | D4/.5 E4 F4 G4 A4/1 F4 | G4/.5 F4 E4 D4 C4/2 | C5/1 G4/.5 G4 E4/1 G4 | C5/.5 B4 A4 G4 C5/2"),
            Tune("timpani", Melodic.Timpani, 80, 4, "F2/1 C3 F2 C3 | F2 F2/.5 F2 C3/1 C3 | A2 C3 A2 F2 | F3 C3 A2 F2 | F2/.5 F2 C3/1 F2/.5 F2 C3/1 | F3/.5 F3 C3 C3 A2/1 F2"),
        };
    }

    public enum ChallengeGoal { Combo, Accuracy, Instrument, Score, Steady }

    /// <summary>Испытание: композиция, темп и измеримое условие.</summary>
    public sealed class Challenge
    {
        public string Id { get; private set; }
        public string SongId { get; private set; }
        public string Difficulty { get; private set; }
        public double Speed { get; private set; } = 1;
        public ChallengeGoal Goal { get; private set; }
        public double Target { get; private set; }
        public string Instrument { get; private set; } = "";

        public bool Met(SessionReport r)
        {
            switch (Goal)
            {
                case ChallengeGoal.Combo: return r.MaxCombo >= Target;
                case ChallengeGoal.Accuracy: return r.Accuracy >= Target;
                case ChallengeGoal.Score: return r.Score >= Target;
                case ChallengeGoal.Steady: return r.StdDevMs <= Target && r.Miss <= (r.Perfect + r.Good) * 0.1 && r.Perfect + r.Good > 0;
                default:
                    InstrumentStats s = r.Instruments.FirstOrDefault(i => i.Instrument == Instrument);
                    return s != null && s.Hits == s.Notes;
            }
        }

        public Track CreateTrack(IEnumerable<DemoSong> songs) => Track.From(songs.First(s => s.Map.TrackId == SongId), Difficulty).AtSpeed(Speed);

        public static IReadOnlyList<Challenge> All() => new[]
        {
            new Challenge { Id = "combo", SongId = "first-step", Difficulty = "easy", Goal = ChallengeGoal.Combo, Target = 50 },
            new Challenge { Id = "precision", SongId = "hall-at-dawn", Difficulty = "easy", Goal = ChallengeGoal.Accuracy, Target = 0.9 },
            new Challenge { Id = "snare", SongId = "granite-reef", Difficulty = "normal", Goal = ChallengeGoal.Instrument, Instrument = InstrumentIds.Snare },
            new Challenge { Id = "steady", SongId = "midnight-swing", Difficulty = "normal", Goal = ChallengeGoal.Steady, Target = 30 },
            new Challenge { Id = "speed", SongId = "neon-avenue", Difficulty = "normal", Speed = 1.25, Goal = ChallengeGoal.Accuracy, Target = 0.75 },
            new Challenge { Id = "endurance", SongId = "north-wind", Difficulty = "hard", Goal = ChallengeGoal.Combo, Target = 150 }
        };
    }

    /// <summary>Концерт: несколько композиций подряд и общий итог.</summary>
    public sealed class ConcertResult
    {
        public readonly List<SessionReport> Songs = new List<SessionReport>();
        public int Score => Songs.Sum(r => r.Score);
        public double Accuracy
        {
            get
            {
                int notes = Songs.Sum(r => r.Perfect + r.Good + r.Miss);
                return notes == 0 ? 0 : Songs.Sum(r => r.Perfect + r.Good * 0.5) / notes;
            }
        }
        public static readonly string[] Program = { "hall-at-dawn", "midnight-swing", "granite-reef" };
    }

    /// <summary>Чтение WAV: PCM 16/24/32 бита и float, любое число каналов сводится в моно 44100 Гц.</summary>
    public static class WavFile
    {
        public const long MaxBytes = 200L * 1024 * 1024;
        public const double MaxSeconds = 900;

        public static float[] Read(Stream stream)
        {
            if (stream.Length > MaxBytes) throw new InvalidDataException("Файл больше 200 МБ.");
            using (var r = new BinaryReader(stream, Encoding.ASCII, true))
            {
                string Tag() { byte[] b = r.ReadBytes(4); return Encoding.ASCII.GetString(b); }
                try
                {
                    if (Tag() != "RIFF") throw new InvalidDataException("Это не файл WAV.");
                    r.ReadInt32();
                    if (Tag() != "WAVE") throw new InvalidDataException("Это не файл WAV.");
                    int format = 0, channels = 0, rate = 0, bits = 0;
                    while (stream.Position + 8 <= stream.Length)
                    {
                        string tag = Tag();
                        long size = r.ReadUInt32(), next = stream.Position + size + (size & 1);
                        if (tag == "fmt ")
                        {
                            format = r.ReadUInt16(); channels = r.ReadUInt16(); rate = r.ReadInt32(); r.ReadInt32(); r.ReadUInt16(); bits = r.ReadUInt16();
                            if (format == 0xFFFE && size >= 26) { r.ReadBytes(8); format = r.ReadUInt16(); } // расширенный заголовок
                        }
                        else if (tag == "data")
                        {
                            if (channels < 1 || channels > 8 || rate < 8000 || rate > 192000) throw new InvalidDataException("Неподдерживаемые параметры WAV.");
                            if (!(format == 1 && (bits == 16 || bits == 24 || bits == 32)) && !(format == 3 && bits == 32))
                                throw new InvalidDataException("Поддерживается PCM 16, 24, 32 бита и float 32.");
                            int frame = channels * bits / 8;
                            long frames = Math.Min(size, stream.Length - stream.Position) / frame;
                            if (frames == 0) throw new InvalidDataException("В файле нет звука.");
                            if ((double)frames / rate > MaxSeconds) throw new InvalidDataException("Композиция длиннее 15 минут.");
                            byte[] raw = r.ReadBytes((int)(frames * frame));
                            var mono = new float[frames];
                            for (int i = 0; i < mono.Length; i++)
                            {
                                double sum = 0;
                                for (int c = 0; c < channels; c++) sum += Sample(raw, i * frame + c * bits / 8, bits, format);
                                mono[i] = (float)(sum / channels);
                            }
                            return rate == SoundSynth.SampleRate ? mono : Resample(mono, (double)rate / SoundSynth.SampleRate);
                        }
                        stream.Position = Math.Min(next, stream.Length);
                    }
                }
                catch (EndOfStreamException) { throw new InvalidDataException("Файл WAV обрезан."); }
                throw new InvalidDataException("В файле нет блока data.");
            }
        }

        private static double Sample(byte[] b, int i, int bits, int format)
        {
            double v = format == 3 ? BitConverter.ToSingle(b, i) : bits == 16 ? BitConverter.ToInt16(b, i) / 32768.0
                : bits == 24 ? ((b[i] << 8 | b[i + 1] << 16 | b[i + 2] << 24) >> 8) / 8388608.0 : BitConverter.ToInt32(b, i) / 2147483648.0;
            return Guard.IsFinite(v) ? Math.Max(-1, Math.Min(1, v)) : 0;
        }

        /// <summary>Линейная передискретизация: step больше единицы ускоряет звук и повышает тон.</summary>
        public static float[] Resample(float[] data, double step)
        {
            var result = new float[Math.Max(1, (int)(data.Length / step))];
            for (int i = 0; i < result.Length; i++)
            {
                double at = i * step;
                int k = Math.Min(data.Length - 1, (int)at);
                result[i] = (float)(data[k] + (data[Math.Min(data.Length - 1, k + 1)] - data[k]) * (at - k));
            }
            return result;
        }
    }

    /// <summary>Карты игрока: каталог с парами «карта.json» и «карта.wav».</summary>
    public sealed class UserLibrary
    {
        private readonly string folder;
        public List<string> Problems { get; } = new List<string>();
        public string ImportFolder => Path.Combine(folder, "Import");

        public UserLibrary(string path) { folder = path ?? throw new ArgumentNullException(nameof(path)); }

        public List<Track> Load()
        {
            Problems.Clear();
            var tracks = new List<Track>();
            if (!Directory.Exists(folder)) return tracks;
            foreach (string file in Directory.GetFiles(folder, "*.json").OrderBy(f => f, StringComparer.Ordinal))
                try
                {
                    Beatmap map = BeatmapSerializer.Parse(File.ReadAllText(file, Encoding.UTF8));
                    string audio = Path.Combine(folder, map.AudioSource);
                    if (map.AudioSource.Length == 0 || !File.Exists(audio)) throw new FileNotFoundException("нет звука " + map.AudioSource);
                    tracks.Add(new Track(map, "user:" + map.AudioSource, () => ReadAudio(audio)));
                }
                catch (Exception ex) when (ex is BeatmapException || ex is IOException) { Problems.Add(Path.GetFileName(file) + ": " + ex.Message); }
            return tracks;
        }

        /// <summary>Звуковые файлы, которые игрок положил в каталог Import.</summary>
        public List<string> Imports()
        {
            Directory.CreateDirectory(ImportFolder);
            return Directory.GetFiles(ImportFolder).Where(f => new[] { ".wav", ".mp3", ".ogg" }.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.Ordinal).ToList();
        }

        /// <summary>Удаляет карту игрока и её звук, если он больше никому не нужен.</summary>
        public void Delete(Beatmap map)
        {
            CheckId(map.TrackId);
            foreach (string end in new[] { ".json", ".json.bak" }) File.Delete(Path.Combine(folder, map.TrackId + end));
            if (ContentPath.IsSafeRelative(map.AudioSource) && Load().All(t => t.Map.AudioSource != map.AudioSource)) File.Delete(Path.Combine(folder, map.AudioSource));
        }

        private static void CheckId(string id)
        {
            if (!ContentPath.IsSafeRelative(id) || id.Contains("/")) throw new ArgumentException("Недопустимый идентификатор карты.");
        }

        public static float[] ReadAudio(string file) { using (FileStream s = File.OpenRead(file)) return WavFile.Read(s); }

        /// <summary>Файл звука карты как есть.</summary>
        public byte[] AudioBytes(Beatmap map)
        {
            if (!ContentPath.IsSafeRelative(map.AudioSource)) throw new ArgumentException("Недопустимый путь к звуку.");
            return File.ReadAllBytes(Path.Combine(folder, map.AudioSource));
        }

        /// <summary>Добавляет чужую карту. Такая же уже есть — возвращает её имя; занято имя — даёт новое.</summary>
        public string Add(Beatmap map, byte[] audio, out bool fresh)
        {
            Beatmap copy = MapTools.Copy(map);
            if (!copy.Tags.Contains("user")) copy.Tags.Insert(0, "user");
            string Body(Beatmap m) { Beatmap x = MapTools.Copy(m); x.TrackId = x.AudioSource = "same"; return BeatmapSerializer.Write(x); }
            fresh = false;
            foreach (Track t in Load()) if (Body(t.Map) == Body(copy) && AudioBytes(t.Map).SequenceEqual(audio)) return t.Map.TrackId;
            string name = new string(map.TrackId.ToLowerInvariant().Select(c => c < 128 && char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
            if (name.StartsWith("user-", StringComparison.Ordinal)) name = name.Substring(5);
            string stem = "user-" + (name.Length > 60 ? name.Substring(0, 60) : name), id = stem;
            for (int i = 2; File.Exists(Path.Combine(folder, id + ".json")) || File.Exists(Path.Combine(folder, id + ".wav")); i++) id = stem + "-" + i;
            copy.TrackId = id;
            copy.AudioSource = id + ".wav";
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, copy.AudioSource), audio);
            Save(copy);
            fresh = true;
            return id;
        }

        /// <summary>Новая карта для записи: имя файла превращается в безопасный идентификатор.</summary>
        public Beatmap Create(string title, float[] audio, double bpm)
        {
            string stem = "user-" + new string(title.ToLowerInvariant().Select(c => c < 128 && char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-'), id = stem;
            for (int i = 2; File.Exists(Path.Combine(folder, id + ".json")) || File.Exists(Path.Combine(folder, id + ".wav")); i++) id = stem + "-" + i;
            Directory.CreateDirectory(folder);
            using (FileStream wav = File.Create(Path.Combine(folder, id + ".wav"))) SoundSynth.WriteWav(wav, audio);
            return new Beatmap { TrackId = id, Title = title, AudioSource = id + ".wav", Bpm = bpm, Duration = (double)audio.Length / SoundSynth.SampleRate, Tags = { "user" } };
        }

        /// <summary>Заменяет звук существующей карты.</summary>
        public void WriteAudio(string source, float[] audio)
        {
            if (!ContentPath.IsSafeRelative(source)) throw new ArgumentException("Недопустимый путь к звуку.");
            using (FileStream wav = File.Create(Path.Combine(folder, source))) SoundSynth.WriteWav(wav, audio);
        }

        public void Save(Beatmap map)
        {
            CheckId(map.TrackId);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, map.TrackId + ".json"), temp = path + ".tmp";
            File.WriteAllText(temp, BeatmapSerializer.Write(map), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak"); else File.Move(temp, path);
        }
    }

    /// <summary>Запись свободной игры: удары относительно начала, привязка к сетке и превращение в карту.</summary>
    public sealed class FreeRecorder
    {
        public readonly List<GameAction> Actions = new List<GameAction>();
        /// <summary>На чём сыграна запись.</summary>
        public string Profile = Melodic.Kit;
        public double Length => Actions.Count == 0 ? 0 : Actions.Max(a => a.Time);

        public void Add(double time, string instrument, double velocity) => Actions.Add(new GameAction(Math.Max(0, time), instrument, "free", velocity));

        /// <summary>Звук записи: удары ставятся с точностью до отсчёта, при желании — вместе с метрономом.</summary>
        public float[] Render(double bpm, bool clicks)
        {
            double beat = 60 / bpm;
            int beats = (int)Math.Ceiling((Length + 1) / beat);
            float[] data = clicks ? LatencyCalibrator.ClickTrack(beat, beats) : new float[(int)(beats * beat * SoundSynth.SampleRate)];
            var sounds = new HitSounds(Profile);
            foreach (GameAction a in Actions)
            {
                float[] drum = sounds.For(a.Instrument, 0);
                int at = (int)(a.Time * SoundSynth.SampleRate);
                for (int i = 0; i < drum.Length && at + i < data.Length; i++) data[at + i] += drum[i] * (float)(0.35 + 0.65 * a.Velocity);
            }
            return SoundSynth.Normalize(data, 0.8f);
        }

        /// <summary>Карта из записи: такт счёта, затем удары на сетке.</summary>
        public Beatmap FillMap(Beatmap map, int divisions)
        {
            double bar = map.BeatsPerBar * 60 / map.Bpm;
            map.InstrumentProfile = Profile;
            map.Notes = ToNotes(map.Bpm, divisions);
            foreach (BeatmapNote n in map.Notes) n.Time = Math.Min(map.Duration, Math.Round(n.Time + bar, 6));
            return map;
        }

        public List<BeatmapNote> ToNotes(double bpm, int divisions)
        {
            var tempo = new TempoMap(bpm);
            var used = new HashSet<(string, double)>();
            var notes = new List<BeatmapNote>();
            foreach (GameAction a in Actions.OrderBy(a => a.Time))
            {
                double time = Math.Round(tempo.Snap(a.Time, divisions), 6);
                if (used.Add((a.Instrument, time))) notes.Add(new BeatmapNote { Id = "f" + (notes.Count + 1), Instrument = a.Instrument, Pitch = Melodic.IsMelodic(Profile) ? Melodic.DefaultPitch(a.Instrument) : 0, Time = time, Velocity = Math.Max(0.05, Math.Min(1, a.Velocity)) });
            }
            return notes.OrderBy(n => n.Time).ToList();
        }
    }
}
