using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Удар или нота дорожки: ступень 0..6 — инструмент установки или ступень лада.</summary>
    public struct StudioHit
    {
        public double Time;   // с от начала записи
        public int Step;
        public double Velocity;
        public StudioHit(double time, int step, double velocity) { Time = time; Step = step; Velocity = velocity; }
    }

    public sealed class StudioTrack
    {
        public const string Drums = "drums";
        /// <summary>drums или название голоса из Timbre.</summary>
        public string Voice = Drums;
        public double Volume = 0.8;
        public bool Muted, Solo;
        public int Octave;
        public List<StudioHit> Hits = new List<StudioHit>();
        public bool IsDrums => Voice == Drums;
        public StudioTrack Copy() => new StudioTrack { Voice = Voice, Volume = Volume, Muted = Muted, Solo = Solo, Octave = Octave, Hits = new List<StudioHit>(Hits) };
    }

    /// <summary>
    /// Многодорожечная запись: установка и до пяти мелодических дорожек с выбором голоса, громкостью, отключением
    /// и сольным прослушиванием. Семь клавиш установки на мелодической дорожке — семь ступеней лада, поэтому
    /// мимо тональности сыграть нельзя.
    /// </summary>
    public sealed class Recording
    {
        public const int CurrentVersion = 1, MaxTracks = 6, MaxBars = 32, MaxHits = 4000;
        public static readonly string[] Voices = { StudioTrack.Drums, "Bass", "Piano", "SoftPiano", "Nylon", "Steel", "Strings", "Brass", "Flute", "Accordion", "Organ", "Bell", "Harp", "Lead", "Pad" };
        private static readonly int[] MajorScale = { 0, 2, 4, 5, 7, 9, 11 }, MinorScale = { 0, 2, 3, 5, 7, 8, 10 };

        public string Title = "";
        /// <summary>Карта, уже сделанная из этой записи: следующая заменит её, а не ляжет рядом.</summary>
        public string MapId = "";
        public double Bpm = 100;
        public int BeatsPerBar = 4, Bars = 8, Key;
        public bool Minor;
        /// <summary>Доля отзвука зала, 0..1.</summary>
        public double Room = 0.25;
        public List<StudioTrack> Tracks = new List<StudioTrack> { new StudioTrack() };

        public double BeatSeconds => 60 / Bpm;
        public double BarSeconds => BeatSeconds * BeatsPerBar;
        public double Length => BarSeconds * Bars;

        /// <summary>Новый темп растягивает уже записанное: удары остаются на своих долях.</summary>
        public void SetBpm(double bpm)
        {
            bpm = Math.Max(40, Math.Min(240, bpm));
            double k = Bpm / bpm;
            foreach (StudioTrack t in Tracks) for (int i = 0; i < t.Hits.Count; i++) t.Hits[i] = new StudioHit(t.Hits[i].Time * k, t.Hits[i].Step, t.Hits[i].Velocity);
            Bpm = bpm;
        }

        /// <summary>Меняет длину; то, что не помещается, удаляется.</summary>
        public void SetBars(int bars)
        {
            Bars = Math.Max(1, Math.Min(MaxBars, bars));
            foreach (StudioTrack t in Tracks) t.Hits.RemoveAll(h => h.Time >= Length);
        }

        public int Midi(StudioTrack track, int step)
        {
            int low = track.Voice == "Bass" ? 36 : 60;
            return low + Key + (Minor ? MinorScale : MajorScale)[Math.Max(0, Math.Min(6, step))] + 12 * track.Octave;
        }

        /// <summary>Дубль ложится поверх прежнего. Удары до начала и после конца отбрасываются.</summary>
        public int Add(int track, IEnumerable<StudioHit> hits)
        {
            StudioTrack t = Tracks[track];
            int before = t.Hits.Count;
            foreach (StudioHit h in hits)
                if (t.Hits.Count < MaxHits && h.Time > -0.12 && h.Time < Length && h.Step >= 0 && h.Step < 7)
                    t.Hits.Add(new StudioHit(Math.Max(0, h.Time), h.Step, Math.Max(0.05, Math.Min(1, h.Velocity))));
            t.Hits.Sort((a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.Step.CompareTo(b.Step));
            return t.Hits.Count - before;
        }

        /// <summary>Ставит удары на сетку; совпавшие после этого удары объединяются.</summary>
        public void Quantize(int track, int perBeat)
        {
            double step = BeatSeconds / perBeat;
            StudioTrack t = Tracks[track];
            t.Hits = t.Hits.Select(h => new StudioHit(Math.Round(h.Time / step) * step, h.Step, h.Velocity)).Where(h => h.Time < Length - 1e-6)
                .GroupBy(h => (Math.Round(h.Time / step), h.Step)).Select(g => g.OrderByDescending(h => h.Velocity).First()).OrderBy(h => h.Time).ThenBy(h => h.Step).ToList();
        }

        public bool Audible(StudioTrack track) => !track.Muted && (track.Solo || !Tracks.Any(t => t.Solo && !t.Muted));

        /// <param name="countIn">Такт метронома до начала и метроном под запись.</param>
        /// <param name="drums">Без ударных звук становится фоном для карты.</param>
        public float[] Render(bool countIn = false, bool drums = true)
        {
            const int Rate = SoundSynth.SampleRate;
            double lead = countIn ? BarSeconds : 0;
            var data = new float[(int)((lead + Length + (countIn ? 0 : 1.2)) * Rate)];
            var band = new Band(data.Length);
            var sounds = new Dictionary<string, float[]>();
            foreach (StudioTrack t in Tracks.Where(Audible))
            {
                if (t.IsDrums) continue;
                var voice = (Timbre)Enum.Parse(typeof(Timbre), t.Voice);
                for (int i = 0; i < t.Hits.Count; i++)
                {
                    StudioHit h = t.Hits[i];
                    // Нота тянется до следующей, но не дольше двух долей: ноты одного аккорда звучат вместе.
                    double next = Length;
                    for (int k = i + 1; k < t.Hits.Count; k++) if (t.Hits[k].Time > h.Time + 0.04) { next = t.Hits[k].Time; break; }
                    band.Play(voice, lead + h.Time, Math.Max(0.08, Math.Min(BeatSeconds * 2, next - h.Time) * 0.96), Midi(t, h.Step), 0.32 * t.Volume * (0.4 + 0.6 * h.Velocity));
                }
            }
            float[] mix = band.Mix(Room);
            for (int i = 0; i < data.Length; i++) data[i] = mix[i];
            if (drums)
                foreach (StudioTrack t in Tracks.Where(t => t.IsDrums && Audible(t)))
                    foreach (StudioHit h in t.Hits)
                    {
                        string id = InstrumentIds.All[h.Step];
                        if (!sounds.TryGetValue(id, out float[] sound)) sounds[id] = sound = SoundSynth.Drum(id);
                        int at = (int)((lead + h.Time) * Rate);
                        float gain = (float)(t.Volume * (0.3 + 0.6 * h.Velocity));
                        for (int i = 0; i < sound.Length && at + i < data.Length; i++) data[at + i] += sound[i] * gain;
                    }
            if (countIn)
            {
                float[] click = LatencyCalibrator.ClickTrack(BeatSeconds, BeatsPerBar * (Bars + 1), BeatsPerBar);
                for (int i = 0; i < click.Length && i < data.Length; i++) data[i] += click[i] * (i < lead * Rate ? 0.8f : 0.4f);
            }
            // Громкость пустой записи не растягивается, а громкая не перегружается.
            float peak = data.Length == 0 ? 0 : data.Max(v => Math.Abs(v));
            if (peak > 0.9f) for (int i = 0; i < data.Length; i++) data[i] *= 0.9f / peak;
            return data;
        }

        /// <summary>Дорожка, по которой играют. Без ударных это мелодия: семь ступеней ложатся на семь инструментов.</summary>
        private IEnumerable<StudioHit> Playable()
        {
            List<StudioHit> drums = Tracks.Where(t => t.IsDrums && Audible(t)).SelectMany(t => t.Hits).OrderBy(h => h.Time).ThenBy(h => h.Step).ToList();
            if (drums.Count > 0) return drums;
            StudioTrack lead = Tracks.Where(Audible).OrderByDescending(t => t.Hits.Count).FirstOrDefault();
            // Две палочки берут не больше двух нот аккорда.
            return lead == null ? drums : lead.Hits.GroupBy(h => Math.Round(h.Time, 2)).SelectMany(g => g.OrderBy(h => h.Step).Take(2)).OrderBy(h => h.Time).ThenBy(h => h.Step);
        }

        /// <summary>Карта для игры: ударные становятся нотами, остальное — музыкой. Перед началом такт счёта.</summary>
        public Beatmap ToMap(string trackId, string audioSource)
        {
            var map = new Beatmap { TrackId = trackId, Title = Title, AudioSource = audioSource, Bpm = Bpm, BeatsPerBar = BeatsPerBar, Duration = BarSeconds + Length + 0.5, Tags = { "user" } };
            var used = new HashSet<(string, double)>();
            foreach (StudioHit h in Playable())
            {
                double time = Math.Round(BarSeconds + h.Time, 6);
                if (used.Add((InstrumentIds.All[h.Step], Math.Round(time, 2)))) map.Notes.Add(new BeatmapNote { Id = "r" + (map.Notes.Count + 1), Instrument = InstrumentIds.All[h.Step], Time = time, Velocity = h.Velocity });
            }
            return map;
        }

        /// <summary>Звук карты: такт счёта и музыка без ударных.</summary>
        public float[] RenderForMap()
        {
            float[] body = Render(false, false), click = LatencyCalibrator.ClickTrack(BeatSeconds, BeatsPerBar, BeatsPerBar);
            int lead = (int)(BarSeconds * SoundSynth.SampleRate);
            var data = new float[(int)Math.Ceiling((BarSeconds + Length + 0.5) * SoundSynth.SampleRate)];
            for (int i = 0; i < click.Length && i < data.Length; i++) data[i] = click[i] * 0.7f;
            for (int i = 0; i < body.Length && lead + i < data.Length; i++) data[lead + i] += body[i];
            return data;
        }

        /// <summary>Заготовка, чтобы не начинать с пустого листа: бит, бас и аккорды.</summary>
        public static Recording Template(string id)
        {
            var r = new Recording();
            if (id == "empty") return r;
            bool waltz = id == "waltz", lofi = id == "lofi";
            r.Bpm = waltz ? 150 : lofi ? 78 : 118;
            r.BeatsPerBar = waltz ? 3 : 4;
            r.Minor = lofi;
            r.Room = lofi ? 0.4 : 0.25;
            var drums = r.Tracks[0].Hits;
            var bass = new StudioTrack { Voice = "Bass" };
            var chords = new StudioTrack { Voice = waltz ? "Accordion" : lofi ? "SoftPiano" : "Pad", Volume = 0.55 };
            int[] road = { 0, 5, 3, 4 }; // ступени: первая, шестая, четвёртая, пятая
            double beat = r.BeatSeconds;
            for (int bar = 0; bar < r.Bars; bar++)
            {
                double at = bar * r.BarSeconds;
                int root = road[bar % 4];
                void Drum(double b, int step, double v) => drums.Add(new StudioHit(at + b * beat, step, v));
                if (waltz) { Drum(0, 0, 0.9); Drum(1, 2, 0.6); Drum(2, 2, 0.6); }
                else
                {
                    foreach (double b in lofi ? new[] { 0, 1.75, 2.5 } : new[] { 0.0, 2 }) Drum(b, 0, 0.9);
                    foreach (double b in new[] { 1.0, 3 }) Drum(b, 1, 0.85);
                    for (int k = 0; k < 8; k++) Drum(k * 0.5, 2, k % 2 == 0 ? 0.6 : 0.4);
                }
                bass.Hits.Add(new StudioHit(at, root, 0.8));
                if (!waltz) bass.Hits.Add(new StudioHit(at + 2 * beat, root, 0.7));
                foreach (double b in waltz ? new[] { 1.0, 2 } : new[] { 0.0, 2 })
                    foreach (int step in new[] { root, (root + 2) % 7, (root + 4) % 7 }) chords.Hits.Add(new StudioHit(at + b * beat, step, 0.6));
            }
            r.Tracks.Add(bass);
            r.Tracks.Add(chords);
            foreach (StudioTrack t in r.Tracks) t.Hits = t.Hits.OrderBy(h => h.Time).ThenBy(h => h.Step).ToList();
            return r;
        }

        public Recording Copy() => new Recording { Title = Title, MapId = MapId, Bpm = Bpm, BeatsPerBar = BeatsPerBar, Bars = Bars, Key = Key, Minor = Minor, Room = Room, Tracks = Tracks.Select(t => t.Copy()).ToList() };

        public string Write() => Json.Write(new Dictionary<string, object>
        {
            ["recordingVersion"] = CurrentVersion, ["title"] = Title, ["map"] = MapId, ["bpm"] = Bpm, ["beatsPerBar"] = BeatsPerBar, ["bars"] = Bars, ["key"] = Key, ["minor"] = Minor, ["room"] = Room,
            ["tracks"] = Tracks.Select(t => (object)new Dictionary<string, object>
            {
                ["voice"] = t.Voice, ["volume"] = t.Volume, ["muted"] = t.Muted, ["solo"] = t.Solo, ["octave"] = t.Octave,
                ["hits"] = t.Hits.Select(h => (object)new Dictionary<string, object> { ["time"] = Math.Round(h.Time, 6), ["step"] = h.Step, ["velocity"] = Math.Round(h.Velocity, 3) }).ToList()
            }).ToList()
        });

        public static Recording Parse(string json)
        {
            Dictionary<string, object> o = Json.Obj(Json.Parse(json), "Запись");
            if (Json.Int(o, "recordingVersion", 0) != CurrentVersion) throw new JsonFormatException("Версия записи не поддерживается.");
            double In(double v, double low, double high) => v >= low && v <= high ? v : low;
            var r = new Recording
            {
                Title = Json.Str(o, "title"), MapId = Json.Str(o, "map", ""), Bpm = Math.Max(40, Math.Min(240, Json.Num(o, "bpm", 100))), BeatsPerBar = (int)In(Json.Int(o, "beatsPerBar", 4), 2, 7),
                Bars = (int)In(Json.Int(o, "bars", 8), 1, MaxBars), Key = (int)In(Json.Int(o, "key", 0), 0, 11), Minor = Json.Bool(o, "minor", false), Room = In(Json.Num(o, "room", 0.25), 0, 1), Tracks = new List<StudioTrack>()
            };
            foreach (object item in Json.Arr(o, "tracks").Take(MaxTracks))
            {
                Dictionary<string, object> t = Json.Obj(item, "Дорожка");
                string voice = Json.Str(t, "voice", StudioTrack.Drums);
                r.Tracks.Add(new StudioTrack
                {
                    Voice = Voices.Contains(voice) ? voice : StudioTrack.Drums, Volume = In(Json.Num(t, "volume", 0.8), 0, 1), Muted = Json.Bool(t, "muted", false), Solo = Json.Bool(t, "solo", false),
                    Octave = Math.Max(-2, Math.Min(2, Json.Int(t, "octave", 0)))
                });
                r.Add(r.Tracks.Count - 1, Json.Arr(t, "hits").Select(h => Json.Obj(h, "Удар")).Select(h => new StudioHit(Json.Num(h, "time", -1), Json.Int(h, "step", -1), Json.Num(h, "velocity", 0.8))));
            }
            if (r.Tracks.Count == 0) r.Tracks.Add(new StudioTrack());
            return r;
        }
    }
}
