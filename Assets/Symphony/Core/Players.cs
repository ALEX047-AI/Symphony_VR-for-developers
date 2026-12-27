using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SymphonyVR.Core
{
    public sealed class Player
    {
        /// <summary>Пустой идентификатор — первый игрок: его файлы лежат там же, где в прежних версиях.</summary>
        public string Id = "";
        public string Name = "";
    }

    /// <summary>
    /// Игроки одного компьютера. У каждого свои настройки, рекорды, монеты и записи выступлений; карты и студия общие.
    /// </summary>
    public sealed class PlayerStore
    {
        public const int MaxPlayers = 8;
        private readonly string root;
        private readonly List<Player> players = new List<Player>();

        public IReadOnlyList<Player> Players => players;
        public Player Current { get; private set; }

        public PlayerStore(string dataFolder)
        {
            root = dataFolder ?? throw new ArgumentNullException(nameof(dataFolder));
            string current = "";
            try
            {
                if (File.Exists(IndexFile))
                {
                    Dictionary<string, object> o = Json.Obj(Json.Parse(File.ReadAllText(IndexFile, Encoding.UTF8)), "Игроки");
                    foreach (object item in Json.Arr(o, "players"))
                    {
                        Dictionary<string, object> p = Json.Obj(item, "Игрок");
                        string id = Json.Str(p, "id");
                        if (IsId(id) && players.All(x => x.Id != id)) players.Add(new Player { Id = id, Name = NetPeer.Clean(Json.Str(p, "name")) });
                    }
                    current = Json.Str(o, "current");
                }
            }
            catch (Exception ex) when (ex is JsonFormatException || ex is IOException) { players.Clear(); }
            if (players.All(p => p.Id.Length > 0)) players.Insert(0, new Player());
            // Список мог потеряться, а папки остаться: такие игроки возвращаются без имени.
            if (Directory.Exists(PlayersFolder))
                foreach (string folder in Directory.GetDirectories(PlayersFolder).Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal))
                    if (folder.Length > 0 && IsId(folder) && players.All(p => p.Id != folder)) players.Add(new Player { Id = folder });
            Current = players.FirstOrDefault(p => p.Id == current) ?? players[0];
        }

        private string IndexFile => Path.Combine(root, "players.json");
        private string PlayersFolder => Path.Combine(root, "Players");
        // Идентификатор становится именем папки, поэтому допускаются только «p» и число.
        private static bool IsId(string id) => id.Length == 0 || (id.Length <= 6 && id[0] == 'p' && id.Length > 1 && id.Skip(1).All(c => c >= '0' && c <= '9'));

        public string FolderOf(Player player) => player.Id.Length == 0 ? root : Path.Combine(PlayersFolder, player.Id);

        public Player Add(string name)
        {
            if (players.Count >= MaxPlayers) throw new InvalidOperationException("Больше " + MaxPlayers + " игроков создать нельзя.");
            int number = 2;
            while (players.Any(p => p.Id == "p" + number)) number++;
            var player = new Player { Id = "p" + number, Name = NetPeer.Clean(name) };
            Directory.CreateDirectory(FolderOf(player));
            players.Add(player);
            Save();
            return player;
        }

        public void Rename(Player player, string name) { player.Name = NetPeer.Clean(name); Save(); }

        public void Select(Player player)
        {
            if (!players.Contains(player)) throw new ArgumentException("Игрока нет в списке.");
            Current = player;
            Save();
        }

        /// <summary>Удаляет игрока и его файлы. Первого игрока удалить нельзя: в его папке лежат общие карты.</summary>
        public void Remove(Player player)
        {
            if (player.Id.Length == 0 || !players.Contains(player)) throw new InvalidOperationException("Этого игрока удалить нельзя.");
            if (Current == player) Current = players[0];
            players.Remove(player);
            Save();
            string folder = FolderOf(player);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private void Save()
        {
            Directory.CreateDirectory(root);
            string temp = IndexFile + ".tmp";
            File.WriteAllText(temp, Json.Write(new Dictionary<string, object>
            {
                ["current"] = Current.Id,
                ["players"] = players.Select(p => (object)new Dictionary<string, object> { ["id"] = p.Id, ["name"] = p.Name }).ToList()
            }), new UTF8Encoding(false));
            if (File.Exists(IndexFile)) File.Delete(IndexFile);
            File.Move(temp, IndexFile);
        }
    }

    /// <summary>Лучшая запись каждой композиции: её можно посмотреть и вызвать на дуэль.</summary>
    public sealed class ReplayStore
    {
        private readonly string folder;
        public ReplayStore(string folder) { this.folder = folder ?? throw new ArgumentNullException(nameof(folder)); }

        private string FileOf(string trackId)
        {
            uint hash = 2166136261;
            foreach (char c in trackId) hash = unchecked((hash ^ c) * 16777619);
            string name = new string(trackId.Where(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-').Take(40).ToArray());
            return Path.Combine(folder, name + "-" + hash.ToString("x8") + ".json");
        }

        /// <summary>Сохраняет исполнение, если оно лучше прежнего или прежнее относится к другой версии карты.</summary>
        public bool Offer(Replay replay)
        {
            Replay old = Find(replay.TrackId);
            if (old != null && old.MapKey == replay.MapKey && old.Score >= replay.Score) return false;
            Directory.CreateDirectory(folder);
            File.WriteAllText(FileOf(replay.TrackId), replay.Write(), new UTF8Encoding(false));
            return true;
        }

        public Replay Find(string trackId)
        {
            Replay replay = Read(FileOf(trackId));
            return replay != null && replay.TrackId == trackId ? replay : null;
        }

        /// <summary>Запись именно этой карты: после правки нот старое исполнение уже не соперник.</summary>
        public Replay Find(Beatmap map) => Find(map.TrackId) is Replay r && r.MapKey == Replay.KeyOf(map) ? r : null;

        /// <summary>Все записи, новые первыми. Повреждённые файлы пропускаются.</summary>
        public List<Replay> All() => !Directory.Exists(folder) ? new List<Replay>()
            : Directory.GetFiles(folder, "*.json").Select(Read).Where(r => r != null).OrderByDescending(r => r.Date, StringComparer.Ordinal).ThenBy(r => r.TrackId, StringComparer.Ordinal).ToList();

        public void Clear()
        {
            if (!Directory.Exists(folder)) return;
            foreach (string file in Directory.GetFiles(folder, "*.json")) File.Delete(file);
        }

        private static Replay Read(string file)
        {
            if (!File.Exists(file)) return null;
            try { return Replay.Parse(File.ReadAllText(file, Encoding.UTF8)); }
            catch (Exception ex) when (ex is JsonFormatException || ex is IOException) { return null; }
        }
    }

    /// <summary>Как меняется точность игрока.</summary>
    public static class Progress
    {
        public static List<HistoryEntry> Of(PlayerProfile profile, string trackId, int last = 30)
        {
            List<HistoryEntry> list = profile.History.Where(h => trackId.Length == 0 || h.TrackId == trackId).ToList();
            return list.Skip(Math.Max(0, list.Count - last)).ToList();
        }

        /// <summary>Средняя точность в начале и в конце ряда; null, если игр меньше четырёх.</summary>
        public static (double Before, double After)? Trend(IReadOnlyList<HistoryEntry> games)
        {
            if (games.Count < 4) return null;
            int part = Math.Min(5, games.Count / 2);
            return (games.Take(part).Average(g => g.Accuracy), games.Skip(games.Count - part).Average(g => g.Accuracy));
        }

        /// <summary>График точности от 0 до 100 %: линии через каждые 25 %, точка на каждую игру.</summary>
        public static byte[] Chart(IReadOnlyList<double> values, int size)
        {
            const double Left = -0.88, Right = 0.88, Low = -0.8, High = 0.8;
            var points = values.Select((v, i) => (X: values.Count == 1 ? 0 : Left + (Right - Left) * i / (values.Count - 1), Y: Low + (High - Low) * Math.Max(0, Math.Min(1, v)))).ToList();
            double dot = values.Count > 20 ? 0.02 : 0.035;
            return CoverArt.Paint(size, (x, y) =>
            {
                (double, double, double) color = CoverArt.Mix((0.035, 0.045, 0.1), (0.07, 0.07, 0.17), (y + 1) / 2);
                for (int k = 0; k <= 4; k++) color = CoverArt.Mix(color, (0.35, 0.42, 0.62), CoverArt.Edge(0.004 - Math.Abs(y - (Low + (High - Low) * k / 4)), size) * (Math.Abs(x) < 0.93 ? 0.55 : 0));
                double line = 9, near = 9;
                for (int i = 0; i < points.Count; i++)
                {
                    near = Math.Min(near, Math.Sqrt(Math.Pow(x - points[i].X, 2) + Math.Pow(y - points[i].Y, 2)));
                    if (i > 0) line = Math.Min(line, CoverArt.Segment(x, y, points[i - 1].X, points[i - 1].Y, points[i].X, points[i].Y));
                }
                color = CoverArt.Mix(color, (0.25, 0.8, 0.95), CoverArt.Edge(0.011 - line, size));
                return CoverArt.Mix(color, (1, 0.8, 0.42), CoverArt.Edge(dot - near, size));
            });
        }
    }

    /// <summary>Камеры для просмотра выступления. Игрок сидит в начале координат лицом к +Z, метры.</summary>
    public static class ReplayCamera
    {
        public static readonly string[] Views = { "auto", "front", "side", "top", "shoulder", "fly" };
        private static readonly string[] Cuts = { "front", "side", "shoulder", "front", "top", "fly" };
        public const int BarsPerCut = 4;

        /// <summary>Ракурс, который показывает режиссёр: смена каждые четыре такта, ровно на первую долю.</summary>
        public static string CutAt(double beat, int beatsPerBar) => Cuts[(int)Math.Floor(Math.Max(0, beat + 1e-6) / (beatsPerBar * BarsPerCut)) % Cuts.Length];

        public static (Vec3 Place, Vec3 Target) At(string view, double beat)
        {
            double sway = Math.Sin(beat / 32 * Math.PI * 2);
            switch (view)
            {
                case "side": return (new Vec3(1.95, 1.3 + sway * 0.06, -0.25), new Vec3(0, 0.85, 0.42));
                case "top": return (new Vec3(sway * 0.12, 2.75, 0.1), new Vec3(0, 0.7, 0.5));
                case "shoulder": return (new Vec3(0.62 + sway * 0.08, 1.72, -1.0), new Vec3(0, 0.75, 0.8));
                case "fly":
                    double a = beat / 48 * Math.PI * 2;
                    return (new Vec3(Math.Sin(a) * 2.1, 1.75, 0.35 - Math.Cos(a) * 1.9), new Vec3(0, 0.85, 0.35));
                default: return (new Vec3(0.55 + sway * 0.25, 1.4, 2.35), new Vec3(0, 0.95, 0.2));
            }
        }
    }
}
