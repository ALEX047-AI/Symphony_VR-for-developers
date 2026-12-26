using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SymphonyVR.Core;

namespace SymphonyVR.Cli
{
    /// <summary>Проверка и генерация данных без Unity. Коды выхода: 0 — успех, 1 — ошибка данных, 2 — неверный вызов.</summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            try
            {
                if (args.Length == 2 && args[0] == "generate") return Generate(args[1]);
                if (args.Length == 2 && args[0] == "site") return Site(args[1]);
                if (args.Length >= 2 && args[0] == "validate") return Validate(args.Skip(1));
                if ((args.Length == 2 || args.Length == 3) && args[0] == "rival") return Rival(args[1], args.Length == 3 ? ulong.Parse(args[2]) : 1);
                if (args.Length == 1 && args[0] == "experiments") { Experiments.Run(); return 0; }
                if (args.Length == 2 && args[0] == "scene") return ExportScene(args[1]);
                if (args.Length == 3 && args[0] == "locales") return CompareLocales(args[1], args[2]);
                if (args.Length == 3 && args[0] == "replay") return PlayReplay(args[1], args[2]);
            }
            catch (Exception ex) when (ex is BeatmapException || ex is JsonFormatException || ex is IOException || ex is FormatException)
            {
                Console.Error.WriteLine("Ошибка: " + ex.Message);
                return 1;
            }
            Console.Error.WriteLine("symphony-cli generate <каталог> | site <каталог> | validate <карта.json>... | rival <карта.json> [seed] | replay <карта.json> <запись.json> | locales <ru.json> <en.json> | scene <файл.json> | experiments");
            return 2;
        }

        private static int Generate(string root)
        {
            Directory.CreateDirectory(Path.Combine(root, "Beatmaps"));
            Directory.CreateDirectory(Path.Combine(root, "Music"));
            Directory.CreateDirectory(Path.Combine(root, "Drums"));
            foreach (DemoSong song in DemoSong.CreateAll())
            {
                File.WriteAllText(Path.Combine(root, "Beatmaps", song.Map.TrackId + ".json"), BeatmapSerializer.Write(song.Map));
                Wav(Path.Combine(root, song.Map.AudioSource), song.RenderBacking());
                Console.WriteLine($"{song.Map.TrackId}: {song.Map.Notes.Count} нот, {song.Map.Duration:F1} с");
            }
            foreach (string id in InstrumentIds.All) Wav(Path.Combine(root, "Drums", id + ".wav"), SoundSynth.Drum(id));
            return 0;
        }

        /// <summary>Данные сайта: карты трёх сложностей, звук, обложки и эталонные прогоны движка для проверки его копии на JavaScript.</summary>
        private static int Site(string root)
        {
            Directory.CreateDirectory(root);
            var vectors = new List<object>();
            string[] chosen = { "first-step", "turkish-march", "ode-to-joy", "mountain-king", "korobeiniki", "kalinka", "neon-avenue", "granite-reef", "midnight-swing", "salty-breeze", "rain-window", "no-brakes" };
            foreach (DemoSong song in DemoSong.CreateAll().Where(s => chosen.Contains(s.Map.TrackId)))
            {
                var levels = new Dictionary<string, object>();
                foreach (string difficulty in MapTools.Difficulties)
                {
                    Beatmap map = MapTools.Arrange(song.Map, difficulty);
                    levels[difficulty] = map.Notes.SelectMany(n => new object[] { Math.Round(n.Time, 5), InstrumentIds.IndexOf(n.Instrument), Math.Round(n.Velocity, 2) }).ToList();
                    vectors.Add(Vector(map, song.Map.TrackId, difficulty));
                }
                File.WriteAllText(Path.Combine(root, song.Map.TrackId + ".json"), Json.Write(new Dictionary<string, object>
                {
                    ["id"] = song.Map.TrackId, ["title"] = song.Map.Title, ["style"] = song.Map.Tags.First(t => t != "demo"), ["bpm"] = Math.Round(song.Map.Bpm, 3), ["beats"] = song.Map.BeatsPerBar,
                    ["duration"] = Math.Round(song.Map.Duration, 3), ["levels"] = levels
                }));
                Wav(Path.Combine(root, song.Map.TrackId + ".wav"), song.RenderBacking());
                File.WriteAllBytes(Path.Combine(root, song.Map.TrackId + ".rgba"), CoverArt.Cover(song.Map, 384));
            }
            File.WriteAllBytes(Path.Combine(root, "mark.rgba"), CoverArt.Mark(384));
            foreach (string id in InstrumentIds.All) Wav(Path.Combine(root, "drum-" + id + ".wav"), SoundSynth.Drum(id));
            File.WriteAllText(Path.Combine(root, "vectors.json"), Json.Write(vectors));
            Console.WriteLine($"Композиций: {chosen.Length}, эталонных прогонов: {vectors.Count}");
            return 0;
        }

        // Удары с промахами, лишними и поздними нажатиями: проверяются все ветви оценки.
        private static object Vector(Beatmap map, string id, string difficulty)
        {
            var random = new SeededRandom((ulong)map.Notes.Count + 17);
            var engine = new RhythmEngine(map);
            var hits = new List<(double Time, int Drum)>();
            foreach (BeatmapNote n in map.Notes)
            {
                if (random.Next() < 0.12) continue;
                hits.Add((Math.Round(n.Time + (random.Next() - 0.5) * 0.3, 5), InstrumentIds.IndexOf(n.Instrument)));
                if (random.Next() < 0.05) hits.Add((Math.Round(n.Time + random.Next(), 5), (int)(random.Next() * InstrumentIds.All.Count)));
            }
            hits = hits.OrderBy(h => h.Time).ToList();
            foreach ((double time, int drum) in hits) engine.Hit(InstrumentIds.All[drum], time);
            engine.Finish();
            SessionReport r = SessionReport.From(engine);
            return new Dictionary<string, object>
            {
                ["id"] = id, ["level"] = difficulty, ["hits"] = hits.SelectMany(h => new object[] { h.Time, h.Drum }).ToList(),
                ["score"] = r.Score, ["combo"] = r.MaxCombo, ["perfect"] = r.Perfect, ["good"] = r.Good, ["miss"] = r.Miss, ["extra"] = r.ExtraHits, ["accuracy"] = r.Accuracy, ["rank"] = r.Rank
            };
        }

        private static void Wav(string path, float[] data)
        {
            using (FileStream stream = File.Create(path)) SoundSynth.WriteWav(stream, data);
        }

        private static int Validate(IEnumerable<string> files)
        {
            int failed = 0;
            foreach (string file in files)
            {
                try
                {
                    Beatmap map = BeatmapSerializer.Parse(File.ReadAllText(file));
                    Console.WriteLine($"OK      {file}: {map.Title}, {map.Notes.Count} нот");
                }
                catch (BeatmapException ex)
                {
                    failed++;
                    foreach (string p in ex.Problems) Console.WriteLine($"ОШИБКА  {file}: {p}");
                }
            }
            return failed == 0 ? 0 : 1;
        }

        private static int Rival(string file, ulong seed)
        {
            Beatmap map = BeatmapSerializer.Parse(File.ReadAllText(file));
            foreach (RivalLevel level in RivalLevel.All)
                Print(level.Name, GameSession.Simulate(map, new RecordedInputProvider(VirtualPlayer.Perform(map, level, seed))));
            return 0;
        }

        private static int PlayReplay(string mapFile, string replayFile)
        {
            Beatmap map = BeatmapSerializer.Parse(File.ReadAllText(mapFile));
            Replay replay = Replay.Parse(File.ReadAllText(replayFile));
            if (replay.TrackId != map.TrackId) throw new JsonFormatException("Запись сделана для другой композиции: " + replay.TrackId);
            Print("replay", GameSession.Simulate(map, new RecordedInputProvider(replay.Actions), 90, replay.LatencyMs));
            return 0;
        }

        private static int CompareLocales(string first, string second)
        {
            Localizer a = new Localizer(File.ReadAllText(first)), b = new Localizer(File.ReadAllText(second));
            int problems = 0;
            foreach (string key in a.Keys.Union(b.Keys))
                if (!a.Keys.Contains(key) || !b.Keys.Contains(key) || Slots(a[key]) != Slots(b[key]))
                {
                    Console.WriteLine("ОШИБКА  строка " + key + " отсутствует или отличается подстановками");
                    problems++;
                }
            if (problems == 0) Console.WriteLine($"OK      строк в каждой локализации: {a.Keys.Count()}");
            return problems == 0 ? 0 : 1;
        }

        private static string Slots(string s) => string.Join(",", System.Text.RegularExpressions.Regex.Matches(s, @"\{\d[^}]*\}").Select(m => m.Value).OrderBy(v => v));

        /// <summary>Геометрия сцены в мировых координатах для просмотра без Unity.</summary>
        private static int ExportScene(string file)
        {
            var parts = new List<object>();
            foreach (ModelPart p in StageModel.Venue().Concat(StageModel.Kit(StageModel.Pads())))
                parts.Add(new Dictionary<string, object>
                {
                    ["name"] = p.Name, ["finish"] = p.Finish.ToString(), ["instrument"] = p.Instrument,
                    ["positions"] = Flatten(p.Mesh.Vertices.Select(v => p.ToWorld(v))), ["normals"] = Flatten(p.Mesh.Normals.Select(n => p.ToWorld(n, true))),
                    ["triangles"] = p.Mesh.Triangles.Select(i => (object)i).ToList()
                });
            File.WriteAllText(file, Json.Write(parts));
            Console.WriteLine($"Деталей: {parts.Count}, треугольников: {StageModel.Venue().Concat(StageModel.Kit(StageModel.Pads())).Sum(p => p.Mesh.Triangles.Count / 3)}");
            return 0;
        }

        private static List<object> Flatten(IEnumerable<Vec3> source) =>
            source.SelectMany(v => new object[] { Math.Round(v.X, 5), Math.Round(v.Y, 5), Math.Round(v.Z, 5) }).ToList();

        private static void Print(string name, SessionReport r) => Console.WriteLine(
            $"{name,-10} очки {r.Score,6}  точность {r.Accuracy * 100,5:F1}%  ранг {r.Rank}  P/G/M {r.Perfect}/{r.Good}/{r.Miss}  комбо {r.MaxCombo}  ошибка {r.MeanErrorMs:F1} ± {r.StdDevMs:F1} мс");
    }
}
