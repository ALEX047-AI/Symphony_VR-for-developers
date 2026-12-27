using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>
    /// Мелодические инструменты: маримба и колокольчики из восьми брусков и четыре литавры.
    /// Брусок — это дорожка, а высоту звука задаёт нота карты: брусок звучит той нотой, которая сейчас нужна мелодии.
    /// </summary>
    public static class Melodic
    {
        public const string Kit = "kit7", Marimba = "marimba", Bells = "bells", Timpani = "timpani";
        public static readonly IReadOnlyList<string> Profiles = new[] { Kit, Marimba, Bells, Timpani };
        public static readonly IReadOnlyList<string> Bars = Enumerable.Range(1, 8).Select(i => "bar" + i).ToArray();
        public static readonly IReadOnlyList<string> Drums = Enumerable.Range(1, 4).Select(i => "timp" + i).ToArray();
        private static readonly int[] Scale = { 60, 62, 64, 65, 67, 69, 71, 72 }, Tuning = { 41, 45, 48, 53 };

        public static bool IsMelodic(string profile) => profile == Marimba || profile == Bells || profile == Timpani;

        /// <summary>Дорожки инструмента слева направо; у барабанов — порядок клавиш.</summary>
        public static IReadOnlyList<string> Lanes(string profile) => profile == Timpani ? Drums : profile == Marimba || profile == Bells ? Bars : InstrumentIds.All;

        public static int LaneOf(string instrument)
        {
            foreach (string profile in Profiles)
            {
                IReadOnlyList<string> lanes = Lanes(profile);
                for (int i = 0; i < lanes.Count; i++) if (lanes[i] == instrument) return i;
            }
            return -1;
        }

        /// <summary>Высота бруска вне мелодии: до мажор, у литавр — фа, ля, до, фа.</summary>
        public static int DefaultPitch(string instrument)
        {
            int lane = LaneOf(instrument);
            return instrument.StartsWith("timp") ? Tuning[lane] : Scale[lane];
        }

        /// <summary>Высота, которой брусок звучит в этот момент: по ближайшей ноте его дорожки.</summary>
        public static int PitchAt(Beatmap map, string instrument, double time)
        {
            int pitch = 0;
            double nearest = double.PositiveInfinity;
            if (map != null)
                foreach (BeatmapNote n in map.Notes)
                {
                    if (n.Instrument != instrument || n.Pitch == 0) continue;
                    double far = Math.Abs(n.Time - time);
                    if (far >= nearest) break; // ноты идут по времени: дальше только удаляемся
                    nearest = far;
                    pitch = n.Pitch;
                }
            return pitch > 0 ? pitch : DefaultPitch(instrument);
        }

        /// <summary>Наименьший промежуток между нотами, с.</summary>
        private static double Gap(string profile, string difficulty) => difficulty == "easy" ? 0.55 : difficulty == "normal" ? 0.29 : profile == Timpani ? 0.16 : 0.11;

        /// <summary>
        /// Партия композиции для маримбы, колокольчиков или литавр. На сложном уровне играется вся мелодия,
        /// на лёгких остаются опорные ноты; пропущенные доигрывает сопровождение.
        /// </summary>
        public static Beatmap Part(DemoSong song, string profile, string difficulty)
        {
            if (!IsMelodic(profile)) throw new ArgumentException("Не мелодический инструмент: " + profile + ".");
            if (Array.IndexOf(MapTools.Difficulties, difficulty) < 0) throw new ArgumentException("Неизвестная сложность " + difficulty + ".");
            Beatmap map = MapTools.Copy(song.Map);
            map.TrackId = song.Map.TrackId + "~" + profile + "-" + difficulty;
            map.Difficulty = difficulty;
            map.InstrumentProfile = profile;
            map.Notes.Clear();
            TempoMap tempo = map.CreateTempoMap();
            List<(double Beat, double Length, int Pitch, string Id)> source = profile == Timpani ? Low(song) : song.Tune.Select((m, i) => (m.Beat, m.Length, m.Note, "m" + i)).ToList();
            if (source.Count == 0) return map;
            Dictionary<int, string> lanes = Assign(source.Select(s => s.Pitch), Lanes(profile));
            double gap = Gap(profile, difficulty);
            var taken = new SortedSet<double>();
            // Сначала берутся сильные доли и долгие ноты, поэтому упрощённая мелодия остаётся узнаваемой.
            foreach (var s in source.OrderByDescending(s => Weight(s.Beat, s.Length, map.BeatsPerBar)).ThenBy(s => s.Beat))
            {
                double time = Math.Round(tempo.BeatToTime(s.Beat), 6);
                if (time < 0 || time >= map.Duration - 0.05 || taken.GetViewBetween(time - gap + 1e-4, time + gap - 1e-4).Count > 0) continue;
                taken.Add(time);
                map.Notes.Add(new BeatmapNote { Id = s.Id, Instrument = lanes[s.Pitch], Pitch = s.Pitch, Time = time, Velocity = Whole(s.Beat, map.BeatsPerBar) ? 0.95 : Whole(s.Beat, 1) ? 0.75 : 0.6 });
            }
            map.Notes = map.Notes.OrderBy(n => n.Time).ToList();
            return map;
        }

        private static bool Whole(double beat, double grid) { double r = beat / grid; return Math.Abs(r - Math.Round(r)) < 1e-3; }

        private static double Weight(double beat, double length, int beatsPerBar) =>
            (Whole(beat, beatsPerBar) ? 4 : Whole(beat, 1) ? 2.5 : Whole(beat, 0.5) ? 1 : 0) + Math.Min(2, length);

        /// <summary>
        /// Высоты по брускам слева направо. Если высот больше, чем брусков, соседние высоты делят один брусок:
        /// мелодия вверх всегда ведёт руку вправо или оставляет на месте.
        /// </summary>
        private static Dictionary<int, string> Assign(IEnumerable<int> pitches, IReadOnlyList<string> lanes)
        {
            List<int> all = pitches.Distinct().OrderBy(p => p).ToList();
            int shift = Math.Max(0, (lanes.Count - all.Count) / 2);
            return Enumerable.Range(0, all.Count).ToDictionary(i => all[i], i => lanes[all.Count <= lanes.Count ? i + shift : i * lanes.Count / all.Count]);
        }

        // Литавры держат бас: удары бас-барабана дают основной тон аккорда, томы — квинту.
        private static List<(double, double, int, string)> Low(DemoSong song)
        {
            TempoMap tempo = song.Map.CreateTempoMap();
            var result = new List<(double, double, int, string)>();
            foreach (BeatmapNote n in song.Map.Notes)
            {
                bool root = n.Instrument == InstrumentIds.Kick;
                if (!root && n.Instrument != InstrumentIds.Tom && n.Instrument != InstrumentIds.Floor) continue;
                double beat = tempo.TimeToBeat(n.Time);
                Chord chord = song.Chords.Last(c => c.Beat <= beat + 1e-3);
                int pitch = chord.Root + (root ? 0 : 7);
                while (pitch < 41) pitch += 12;
                while (pitch > 52) pitch -= 12;
                result.Add((beat, root ? 1 : 0.5, pitch, "l" + result.Count));
            }
            return result;
        }

        // ---------- Звук ----------

        /// <summary>
        /// Звук бруска или литавры. Обертоны заданы физикой: у маримбы второй тон настроен на две октавы выше основного,
        /// у стального бруска они негармонические, у литавры близки к 1 : 1,5 : 2.
        /// </summary>
        public static float[] Tone(string profile, int midi)
        {
            double f = 440 * Math.Pow(2, (midi - 69) / 12.0);
            if (profile == Marimba)
            {
                double fall = 2.6 * Math.Pow(f / 262, 0.7); // низкие бруски поют дольше
                return Render(Math.Min(2.2, 4.2 / fall), 31, (t, n) => Wave(f, t) * Math.Exp(-t * fall) + 0.3 * Wave(f * 3.93, t) * Math.Exp(-t * fall * 4) + 0.1 * Wave(f * 9.2, t) * Math.Exp(-t * 40) + n * 0.18 * Math.Exp(-t * 260));
            }
            if (profile == Bells)
            {
                double high = f * 2; // колокольчики звучат октавой выше записи
                return Render(2.2, 32, (t, n) => Wave(high, t) * Math.Exp(-t * 2.2) + 0.32 * Wave(high * 2.756, t) * Math.Exp(-t * 5) + 0.14 * Wave(high * 5.404, t) * Math.Exp(-t * 11) + n * 0.1 * Math.Exp(-t * 400));
            }
            if (profile == Timpani)
                return Render(1.9, 33, (t, n) =>
                {
                    double bent = t + 0.0022 * (1 - Math.Exp(-t * 30)); // после удара пластик на миг натянут сильнее
                    return Wave(f, bent) * Math.Exp(-t * 2.1) + 0.55 * Wave(f * 1.504, bent) * Math.Exp(-t * 2.9) + 0.32 * Wave(f * 1.983, bent) * Math.Exp(-t * 3.8) + 0.18 * Wave(f * 2.44, bent) * Math.Exp(-t * 5) + 0.35 * Wave(f * 0.85, bent) * Math.Exp(-t * 14) + n * 0.3 * Math.Exp(-t * 130);
                });
            throw new ArgumentException("Нет звука для инструмента " + profile + ".");
        }

        private static double Wave(double f, double t) => f > 16000 ? 0 : Math.Sin(2 * Math.PI * f * t);

        private static float[] Render(double seconds, ulong seed, Func<double, double, double> voice) => SoundSynth.Render(seconds, seed, (t, n) => voice(t, n) * Math.Min(1, t / 0.0008));
    }

    /// <summary>Звуки всех ударов карты: барабаны или настроенные бруски, каждый вычисляется один раз.</summary>
    public sealed class HitSounds
    {
        private readonly string profile;
        private readonly Dictionary<string, float[]> ready = new Dictionary<string, float[]>();
        public HitSounds(string profile) { this.profile = profile; }

        public float[] For(string instrument, int pitch)
        {
            bool tuned = Melodic.IsMelodic(profile) && InstrumentIds.IndexOf(instrument) < 0;
            if (tuned && pitch == 0) pitch = Melodic.DefaultPitch(instrument);
            string key = tuned ? pitch.ToString() : instrument;
            if (!ready.TryGetValue(key, out float[] sound)) ready[key] = sound = tuned ? Melodic.Tone(profile, pitch) : SoundSynth.Drum(instrument);
            return sound;
        }

        public float[] For(BeatmapNote note) => For(note.Instrument, note.Pitch);
    }

    public sealed partial class DemoSong
    {
        private IReadOnlyList<MelodyNote> tune;

        /// <summary>Мелодия для маримбы и колокольчиков. Если в композиции её нет, она сочиняется по аккордам и всегда одинакова.</summary>
        public IReadOnlyList<MelodyNote> Tune => tune ?? (tune = melody.Count > 0 ? melody : Improvise());

        private List<MelodyNote> Improvise()
        {
            ulong seed = 17;
            foreach (char c in Map.TrackId) seed = unchecked(seed * 31 + c);
            var random = new SeededRandom(seed);
            int beats = Map.BeatsPerBar;
            var themes = new[] { Composer.Theme(random, beats, style == BackingStyle.Jazz), Composer.Theme(random, beats, style == BackingStyle.Jazz) };
            var result = new List<MelodyNote>();
            Timbre voice = LeadOf(style);
            for (int bar = 1; bar < chords.Count - 1; bar++)
            {
                Chord chord = chords[bar];
                int[] scale = chord.Minor ? new[] { 0, 3, 5, 7, 10 } : new[] { 0, 2, 4, 7, 9 };
                int place = (bar - 1) % 4, low = chord.Root + 24;
                if (low > 66) low -= 12;
                foreach (var (beat, length, step) in themes[(bar - 1) / 8 % 2].Where(t => (int)(t.Beat / beats) == place % 2))
                {
                    // Сильная доля берёт звук аккорда, остальные — пентатонику от него; каждый четвёртый такт приходит в основной тон.
                    int s = place == 3 && beat - beats >= beats - 1.01 ? 0 : step, octave = s / 5, note = scale[s % 5];
                    if (beat % beats < 1e-6 && note != 0 && note != 7) note = chord.Minor ? 3 : 4;
                    result.Add(new MelodyNote(bar * beats + beat % beats, length, low + note + 12 * octave, voice));
                }
            }
            return result;
        }

        /// <summary>Сопровождение для карты: без нот, которые играет сам игрок. Барабаны в мелодической партии играет программа.</summary>
        public float[] RenderFor(Beatmap part, string ensemble = "") => RenderFor(ensemble, part);

        /// <summary>Сопровождение для одного или двух исполнителей: их ноты программа не играет.</summary>
        public float[] RenderFor(string ensemble, params Beatmap[] parts)
        {
            bool Has(string profile) => parts.Any(p => p.InstrumentProfile == profile);
            bool tuned = Has(Melodic.Marimba) || Has(Melodic.Bells), low = Has(Melodic.Timpani), drums = !parts.All(p => Melodic.IsMelodic(p.InstrumentProfile));
            var mine = new HashSet<string>(parts.Where(p => p.InstrumentProfile == Melodic.Marimba || p.InstrumentProfile == Melodic.Bells).SelectMany(p => p.Notes).Select(n => n.Id));
            float[] music = tuned ? RenderBacking(ensemble, Tune.Where((m, i) => !mine.Contains("m" + i)).ToList(), true) : RenderBacking(ensemble);
            if (drums) return music;
            var result = new float[music.Length];
            for (int i = 0; i < music.Length; i++) result[i] = music[i] * 0.72f;
            var sounds = new HitSounds(Melodic.Kit);
            foreach (BeatmapNote n in Map.Notes)
                if (!low || (n.Instrument != InstrumentIds.Kick && n.Instrument != InstrumentIds.Tom && n.Instrument != InstrumentIds.Floor))
                    Track.Mix(result, sounds.For(n), n.Time + Map.TimingOffset, 0.12 + 0.24 * n.Velocity);
            return SoundSynth.Normalize(result, 0.7f);
        }
    }
}
