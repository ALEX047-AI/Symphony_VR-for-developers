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
                if (args.Length >= 2 && args[0] == "validate") return Validate(args.Skip(1));
                if ((args.Length == 2 || args.Length == 3) && args[0] == "rival") return Rival(args[1], args.Length == 3 ? ulong.Parse(args[2]) : 1);
                if (args.Length == 3 && args[0] == "replay") return PlayReplay(args[1], args[2]);
            }
            catch (Exception ex) when (ex is BeatmapException || ex is JsonFormatException || ex is IOException || ex is FormatException)
            {
                Console.Error.WriteLine("Ошибка: " + ex.Message);
                return 1;
            }
            Console.Error.WriteLine("symphony-cli generate <каталог> | validate <карта.json>... | rival <карта.json> [seed] | replay <карта.json> <запись.json>");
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
            foreach (string id in InstrumentIds.Basic) Wav(Path.Combine(root, "Drums", id + ".wav"), SoundSynth.Drum(id));
            return 0;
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

        private static void Print(string name, SessionReport r) => Console.WriteLine(
            $"{name,-10} очки {r.Score,6}  точность {r.Accuracy * 100,5:F1}%  ранг {r.Rank}  P/G/M {r.Perfect}/{r.Good}/{r.Miss}  комбо {r.MaxCombo}  ошибка {r.MeanErrorMs:F1} ± {r.StdDevMs:F1} мс");
    }
}
