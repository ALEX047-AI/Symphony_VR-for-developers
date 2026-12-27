using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Главное меню, библиотека и игровые режимы.</summary>
    public sealed partial class SymphonyApp
    {
        private enum SortBy { Default, Title, Tempo, Difficulty, Favorites }

        private const string UserTag = "user";
        private static readonly double[] Speeds = { 0.5, 0.6, 0.7, 0.8, 0.9, 1, 1.1, 1.25 };
        private readonly List<Track> library = new List<Track>();
        private SortBy sortBy;
        private string genre = "", search = "";
        private RivalLevel chosenRival;
        private string difficulty;
        private double speed = 1;
        private int fromBar, toBar, repeats = 4;

        // Значок и пояснение находятся по ключу строки: menu.play — значок play, текст hint.play.
        private MenuItem Item(string key, Action run)
        {
            string name = key.StartsWith("menu.") ? key.Substring(5) : "";
            return new MenuItem(() => Text[key], run) { Icon = Icons.Has(name) ? name : "", Hint = Text.Has("hint." + name) ? Text["hint." + name] : "" };
        }

        private MenuItem Choice(Func<string> label, Action<int> side) => new MenuItem(label, null, side);
        private static T Turn<T>(IReadOnlyList<T> list, T value, int side) => list[(list.ToList().IndexOf(value) + side + list.Count) % list.Count];

        private void ReloadLibrary()
        {
            library.Clear();
            library.AddRange(songs.Select(s => Track.From(s)));
            library.AddRange(Library.Load());
            foreach (string problem in Library.Problems) Debug.LogWarning("Карта пропущена: " + problem);
        }

        // ---------- Меню ----------

        public void ShowMain()
        {
            ClearStage();
            StopTrying();
            CloseNet();
            RestoreVenue();
            SetInstrument(Melodic.Kit);
            goBack = null;
            meeting = null;
            var items = new List<MenuItem>
            {
                NextItem(),
                Item("menu.play", () => { chosenRival = null; duoChosen = false; ShowSongs(); }), Item("menu.tour", () => ShowTour()), Item("menu.concert", ShowConcert),
                Item("menu.training", ShowLessons), Item("menu.challenges", ShowChallenges), Item("menu.rival", ShowRivals),
                Item("menu.free", StartFreePlay), Item("menu.composer", ShowComposer)
            };
            if (!Application.isMobilePlatform && !Hands.HeadsetActive) items.Add(Item("menu.create", ShowCreate));
            else items.Add(Item("menu.create", ShowRecordings));
            items.Add(Item("menu.shop", ShowShop));
            items.Add(Item("menu.progress", ShowProgressScreen));
            items.Add(new MenuItem(() => Text.Format("menu.players", NameOf(players.Current)), ShowPlayers) { Icon = "players", Hint = Text["hint.players"] });
            items.Add(Item("menu.settings", ShowSettings));
            items.Add(Item("menu.about", () => { ShowInfo("menu.about", Text.Format("about", Application.version), ShowMain); Screen.ShowPicture(Logo, ""); }));
            if (Hands.HeadsetActive) items.Add(Item("menu.diagnostics", StartDiagnostics));
            if (!Application.isMobilePlatform) items.Add(Item("menu.quit", Application.Quit));
            settingsInPause = false;
            Screen.Footer = Text[Hands.HeadsetActive ? "menu.hint.main.vr" : "menu.hint.main"];
            Screen.ShowMenu(Text["title"], "", items, -1, null, true);
            Screen.Footer = Text[Hands.HeadsetActive ? "menu.hint.vr" : "menu.hint"];
        }

        private const int CoverSize = 256;
        private Texture2D logo;
        private readonly Dictionary<string, Task<byte[]>> coverTasks = new Dictionary<string, Task<byte[]>>();
        private static string CoverKey(Beatmap map) => map.TrackId + "/" + map.Notes.Count;
        private readonly Dictionary<string, Texture2D> covers = new Dictionary<string, Texture2D>();
        private Texture2D Logo => logo != null ? logo : logo = Picture(CoverArt.Logo(256), 256);

        private static Texture2D Picture(byte[] pixels, int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            texture.SetPixelData(pixels, 0);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>Обложка рисуется по нотам карты и хранится до изменения их числа.</summary>
        private Texture2D Cover(Beatmap map)
        {
            string key = CoverKey(map);
            if (covers.TryGetValue(key, out Texture2D texture)) return texture;
            byte[] pixels = coverTasks.TryGetValue(key, out Task<byte[]> task) ? task.GetAwaiter().GetResult() : CoverArt.Cover(map, CoverSize);
            return covers[key] = Picture(pixels, CoverSize);
        }

        private void ShowInfo(string title, string text, Action back)
        {
            goBack = back;
            Screen.ShowMenu(Text[title], text, new List<MenuItem> { Item("menu.back", back) });
        }

        private void ShowInfo(string title, string text) => ShowInfo(title, text, ShowMain);

        private void Ask(string title, string text, Action yes, Action no)
        {
            goBack = no;
            Screen.ShowMenu(Text[title], text, new List<MenuItem> { Item("no", no), Item("yes", yes) }, 0);
        }

        private void ShowProgressScreen()
        {
            var figures = new List<(string, string)>
            {
                (Profile.History.Count.ToString(), Text["tile.played"]), (Profile.Lessons.Count + " / " + Lesson.All().Count, Text["menu.training"]),
                (Challenge.All().Count(c => Profile.Challenges.Contains(c.Id)) + " / " + Challenge.All().Count, Text["menu.challenges"]), (Points(Profile.BestConcert), Text["tile.concert"]),
                (Tour.Total(Profile.Tour) + " / " + Tour.Stops.Count * Tour.MaxStars, Text["menu.tour"])
            };
            string text = Text[Profile.History.Count == 0 ? "progress.empty" : "progress.recent"];
            foreach (HistoryEntry h in Enumerable.Reverse(Profile.History).Take(6)) text += "\n" + Text.Format("progress.line", h.Date, TitleOf(h.TrackId), h.Score, h.Accuracy * 100);
            goBack = ShowMain;
            List<string> played = new[] { "" }.Concat(Enumerable.Reverse(Profile.History).Select(h => h.TrackId).Distinct()).ToList();
            if (!played.Contains(progressTrack)) progressTrack = "";
            var items = new List<MenuItem>();
            if (played.Count > 1) items.Add(Choice(() => Text.Format("progress.track", progressTrack.Length == 0 ? Text["progress.all"] : TitleOf(progressTrack)), side => { progressTrack = Turn(played, progressTrack, side); ShowProgressScreen(); }));
            items.Add(Item("replays", ShowReplays));
            items.Add(new MenuItem(() => Text["progress.achievements"], ShowAchievements) { Note = AchievementIds.Count(Profile.Achievements.Contains) + " / " + AchievementIds.Length });
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.progress"], text, items, -1, figures);
            List<HistoryEntry> games = Progress.Of(Profile, progressTrack);
            if (games.Count == 0) return;
            Destroy(chart);
            chart = Picture(Progress.Chart(games.Select(g => g.Accuracy).ToList(), CoverSize), CoverSize);
            Screen.ShowPicture(chart, Progress.Trend(games) is (double before, double after) ? Text.Format("progress.trend", games.Count, before * 100, after * 100) : Text.Format("progress.few", games.Count));
        }

        private static readonly string[] AchievementIds = { "first", "rank-s", "combo-100", "no-miss", "school", "challenger", "concert", "tour", "tour-gold" };

        private void ShowAchievements()
        {
            goBack = ShowProgressScreen;
            Screen.ShowMenu(Text["progress.achievements"], string.Join("\n", AchievementIds.Select(id => (Profile.Achievements.Contains(id) ? "★ " : "☆ ") + Text["achievement." + id])), new List<MenuItem> { Item("menu.back", ShowProgressScreen) });
        }

        private string progressTrack = "";
        private Texture2D chart;

        private string TitleOf(string trackId)
        {
            Track found = library.FirstOrDefault(t => t.Map.TrackId == trackId);
            if (found != null) return found.Map.Title;
            int part = trackId.IndexOf('~'); // партия маримбы, колокольчиков или литавр
            string[] tail = part < 0 ? new string[0] : trackId.Substring(part + 1).Split('-');
            if (tail.Length == 2 && Melodic.IsMelodic(tail[0])) return TitleOf(trackId.Substring(0, part)) + " (" + Text["profile." + tail[0]].ToLowerInvariant() + ", " + Text["difficulty." + tail[1]] + ")";
            foreach (string d in MapTools.Difficulties)
                if (trackId.EndsWith("-" + d) && library.FirstOrDefault(t => t.Map.TrackId + "-" + d == trackId) is Track t2) return t2.Map.Title + " (" + Text["difficulty." + d] + ")";
            return Composer.FromId(trackId)?.Map.Title ?? trackId;
        }

        // ---------- Библиотека ----------

        private string Genre(string tag) => Text.Has("genre." + tag) ? Text["genre." + tag] : tag;

        private void ShowSongs() => ShowSongs(3);

        private void ShowSongs(int select)
        {
            ClearStage();
            goBack = ShowMain;
            List<string> genres = new[] { "" }.Concat(library.SelectMany(t => t.Map.Tags).Distinct().OrderBy(t => t, StringComparer.Ordinal)).ToList();
            if (!genres.Contains(genre)) genre = "";
            IEnumerable<Track> list = library.Where(t => (genre.Length == 0 || t.Map.Tags.Contains(genre)) &&
                (t.Map.Title + " " + t.Map.Artist).IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0);
            if (sortBy == SortBy.Title) list = list.OrderBy(t => t.Map.Title, StringComparer.CurrentCultureIgnoreCase);
            else if (sortBy == SortBy.Tempo) list = list.OrderBy(t => t.Map.Bpm);
            else if (sortBy == SortBy.Difficulty) list = list.OrderBy(t => Array.IndexOf(MapTools.Difficulties, t.Map.Difficulty));
            else if (sortBy == SortBy.Favorites) list = list.OrderByDescending(t => Profile.Favorites.Contains(t.Map.TrackId));
            var items = new List<MenuItem>
            {
                Choice(() => Text.Format("songs.sort", Text["sort." + sortBy]), side => { sortBy = Turn((SortBy[])Enum.GetValues(typeof(SortBy)), sortBy, side); ShowSongs(0); }),
                Choice(() => Text.Format("songs.genre", genre.Length == 0 ? Text["genre.all"] : Genre(genre)), side => { genre = Turn(genres, genre, side); ShowSongs(1); }),
                new MenuItem(() => Text.Format("songs.search", search.Length == 0 ? "…" : search), () => Desktop.Type(search, s => { search = s; ShowSongs(2); }, () => ShowSongs(2)))
            };
            foreach (Track t in list)
            {
                Track track = t;
                // Знак «меньше» из чужого названия не должен стать разметкой текста.
                string name = t.Map.Title.Replace('<', '‹'), levels = t.Demo == null ? Text["difficulty." + t.Map.Difficulty] : Text["songs.levels"];
                if (name.Length > 34) name = name.Substring(0, 33) + "…";
                string label = (Profile.Favorites.Contains(t.Map.TrackId) ? "★ " : "") + name + "\n<size=15><color=#A3B0D1>" + Text.Format("songs.row", string.Join(", ", t.Map.Tags.Take(1).Select(Genre)).Replace('<', '‹'), Math.Round(t.Map.Bpm), Clock(t.Map.Duration), levels) + "</color></size>";
                string note = Profile.Best.TryGetValue(t.Map.TrackId, out BestResult best) ? Text.Format("song.best", Points(best.Score)) : "";
                items.Add(new MenuItem(() => label, () => OpenSong(track)) { Image = Cover(t.Map), Note = note });
            }
            items.Add(Item("menu.back", ShowMain));
            string text = duoChosen ? Text["duo"] : chosenRival == null ? "" : Text.Format("songs.rival", Text["level." + chosenRival.Name]);
            if (Library.Problems.Count > 0) text += (text.Length > 0 ? "\n" : "") + Text.Format("songs.problems", Library.Problems.Count, Library.Problems[0]);
            Screen.ShowMenu(Text[chosenRival == null && !duoChosen ? "menu.play" : "menu.rival"], text, items, select);
        }

        private static string Clock(double seconds) => (int)seconds / 60 + ":" + ((int)seconds % 60).ToString("00");

        private void OpenSong(Track track)
        {
            difficulty = track.Map.Difficulty;
            speed = 1;
            fromBar = Math.Min(2, track.Bars - 1);
            toBar = Math.Min(track.Bars, fromBar + 4);
            Audio.Request(track);
            ShowSong(track, 0);
        }

        /// <summary>Выбранная сложность: у готовых композиций она аранжируется, у карт игрока — авторская.</summary>
        private Track Variant(Track track) => track.Demo == null ? track : Track.From(track.Demo, difficulty, Profile.Instrument);

        private void ShowSong(Track track, int select = -1)
        {
            ClearStage();
            goBack = ShowSongs;
            Beatmap map = Variant(track).Map;
            SetInstrument(map.InstrumentProfile);
            bool user = track.Demo == null, favorite = Profile.Favorites.Contains(track.Map.TrackId);
            string text = Text.Format("song.body", map.Artist.Length == 0 ? "—" : map.Artist, string.Join(", ", map.Tags.Select(Genre)), Math.Round(map.Bpm), map.BeatsPerBar, Clock(map.Duration), map.Notes.Count);
            text += "\n" + (Profile.Best.TryGetValue(map.TrackId, out BestResult record) ? Text.Format("song.best.full", record.Score, SessionReport.RankFor(record.Accuracy), record.Accuracy * 100) : Text["song.best.none"]);
            if (user && speed != 1) text += "\n" + Text["song.pitch"];
            Replay best = speed == 1 ? Replays.Find(map) : null;
            if (best == null && chosenRival == SelfRival) chosenRival = null;
            var levels = new RivalLevel[] { null }.Concat(Rivals).Concat(best == null ? new RivalLevel[0] : new[] { SelfRival }).ToList();
            var items = new List<MenuItem>
            {
                Item("song.play", () => Play(new Performance { Track = Variant(track).AtSpeed(speed), Rival = chosenRival, Duo = duoChosen, Ranked = speed == 1 && !duoChosen, Exit = () => ShowSong(track, 0) }))
            };
            if (!user) items.Add(Choice(() => Text.Format("song.instrument", Text["profile." + Profile.Instrument]), side => { Profile.Instrument = Turn(Melodic.Profiles, Profile.Instrument, side); Save(); ShowSong(track); }));
            if (!user) items.Add(Choice(() => Text.Format("song.difficulty", Text["difficulty." + difficulty]), side => { difficulty = Turn(MapTools.Difficulties, difficulty, side); ShowSong(track); }));
            items.Add(Choice(() => Text.Format("song.speed", speed * 100), side => { speed = Turn(Speeds, speed, side); ShowSong(track); }));
            if (!duoChosen) items.Add(Choice(() => Text.Format("song.rival", chosenRival == null ? Text["off"] : Text["level." + chosenRival.Name]), side => { chosenRival = Turn(levels, chosenRival, side); ShowSong(track); }));
            items.Add(Item("song.practice", () => ShowPractice(track, 0)));
            items.Add(Item("song.preview", () => ListenTo(Variant(track).AtSpeed(speed), () => ShowSong(track))));
            if (best != null) items.Add(Item("replay.best", () => Watch(Variant(track), best, null, () => ShowSong(track))));
            items.Add(new MenuItem(() => Text[favorite ? "song.unfavorite" : "song.favorite"], () =>
            {
                if (!Profile.Favorites.Remove(track.Map.TrackId)) Profile.Favorites.Add(track.Map.TrackId);
                Save();
                ShowSong(track);
            }));
            if (user)
            {
                if (!Application.isMobilePlatform) items.Add(Item("song.edit", () => StartCoroutine(OpenStudio(track))));
                items.Add(Item("song.delete", () => Ask("song.delete", Text.Format("song.delete.ask", track.Map.Title), () => { Library.Delete(track.Map); Audio.Forget(track.AudioId); ReloadLibrary(); ShowSongs(); }, () => ShowSong(track))));
            }
            items.Add(Item("menu.back", ShowSongs));
            Screen.ShowMenu(track.Map.Title, text, items, select);
            Screen.ShowPicture(Cover(map), Text.Format("song.line", map.Title, Text["difficulty." + map.Difficulty], Math.Round(map.Bpm), Clock(map.Duration)));
        }

        // ---------- Практика ----------

        private void ShowPractice(Track track, int select = -1)
        {
            ClearStage();
            goBack = () => ShowSong(track, 0);
            Track variant = Variant(track);
            void Shift(ref int value, int side, int min, int max) => value = Mathf.Clamp(value + side, min, max);
            var items = new List<MenuItem>
            {
                Item("practice.start", () => Play(new Performance
                {
                    Track = variant.Practice(fromBar, toBar, speed, repeats), Exit = () => ShowPractice(track, 0),
                    Completed = r => Text.Format("practice.loops", string.Join("  ", MapTools.LoopAccuracy(session.Engine).Select(a => Math.Round(a * 100) + "%"))),
                    Next = () => speed >= 1 ? new List<MenuItem>() : new List<MenuItem> { Item("practice.faster", () => { speed = Turn(Speeds, speed, 1); ShowPractice(track, 0); }) }
                })),
                Choice(() => Text.Format("practice.from", fromBar + 1), side => { Shift(ref fromBar, side, 0, toBar - 1); ShowPractice(track); }),
                Choice(() => Text.Format("practice.to", toBar), side => { Shift(ref toBar, side, fromBar + 1, variant.Bars); ShowPractice(track); }),
                Choice(() => Text.Format("practice.repeats", repeats), side => { Shift(ref repeats, side, 1, 16); ShowPractice(track); }),
                Choice(() => Text.Format("song.speed", speed * 100), side => { speed = Turn(Speeds, speed, side); ShowPractice(track); }),
                Item("menu.back", goBack)
            };
            Screen.ShowMenu(Text["song.practice"], Text.Format("practice.hint", track.Map.Title, variant.Bars), items, select);
        }

        // ---------- Уроки, испытания, концерт ----------

        private static List<string> Chapters => Lesson.All().Select(l => l.Chapter).Distinct().ToList();

        /// <summary>Разделы школы. Выбран тот, где есть непройденный урок.</summary>
        private void ShowLessons()
        {
            ClearStage();
            goBack = ShowMain;
            IReadOnlyList<Lesson> lessons = Lesson.All();
            List<string> chapters = Chapters;
            var items = new List<MenuItem>();
            foreach (string chapter in chapters)
            {
                List<Lesson> own = lessons.Where(l => l.Chapter == chapter).ToList();
                int passed = own.Count(l => Profile.Lessons.Contains(l.Id));
                items.Add(new MenuItem(() => Text["chapter." + chapter], () => ShowChapter(chapter, -1)) { Note = passed == own.Count ? Done(true) : passed + " / " + own.Count });
            }
            items.Add(Item("echo", ShowEcho));
            items.Add(Item("plan", ShowPlan));
            items.Add(Item("meet", ShowWelcome));
            items.Add(Item("menu.back", ShowMain));
            Lesson next = lessons.FirstOrDefault(l => !Profile.Lessons.Contains(l.Id));
            Screen.ShowMenu(Text["menu.training"], Text.Format("training.hint", Lesson.PassAccuracy * 100), items, next == null ? 0 : chapters.IndexOf(next.Chapter));
        }

        private void ShowChapter(string chapter, int lesson)
        {
            ClearStage();
            goBack = ShowLessons;
            IReadOnlyList<Lesson> lessons = Lesson.All();
            List<int> own = Enumerable.Range(0, lessons.Count).Where(i => lessons[i].Chapter == chapter).ToList();
            List<MenuItem> items = own.Select(i => new MenuItem(() => i + 1 + ". " + Text["lesson." + lessons[i].Id], () => OpenLesson(i)) { Note = Done(Profile.Lessons.Contains(lessons[i].Id)) }).ToList();
            items.Add(Item("menu.back", ShowLessons));
            int select = lesson >= 0 ? own.IndexOf(lesson) : own.FindIndex(i => !Profile.Lessons.Contains(lessons[i].Id));
            Screen.ShowMenu(Text["chapter." + chapter], Text["chapter." + chapter + ".text"], items, Math.Max(0, select));
        }

        private string Done(bool done) => done ? "✓ " + Text["done"] : "";

        private void OpenLesson(int index)
        {
            Lesson lesson = Lesson.All()[index];
            ClearStage();
            goBack = () => ShowChapter(lesson.Chapter, index);
            Audio.Request(lesson.Track);
            var titled = new Track(MapTools.Copy(lesson.Track.Map), lesson.Track.AudioId, lesson.Track.Render);
            titled.Map.Title = Text["lesson." + lesson.Id];
            Screen.ShowMenu(titled.Map.Title, Text["lesson." + lesson.Id + ".text"], new List<MenuItem>
            {
                Item("practice.start", () => Play(new Performance
                {
                    Track = titled, Exit = () => OpenLesson(index),
                    Completed = r =>
                    {
                        if (!Lesson.Passed(r)) return Text.Format("lesson.failed", Lesson.PassAccuracy * 100);
                        Profile.Lessons.Add(lesson.Id);
                        return Text["lesson.passed"];
                    },
                    Next = () => Lesson.Passed(LastReport) && index + 1 < Lesson.All().Count ? new List<MenuItem> { Item("lesson.next", () => OpenLesson(index + 1)) } : new List<MenuItem>()
                })),
                Item("lesson.show", () => Play(new Performance { Track = titled, Listen = true, ShowNotes = true, Exit = () => OpenLesson(index), Finished = () => OpenLesson(index) })),
                Item("menu.back", goBack)
            }, 0);
        }

        private string Goal(Challenge c) => Text.Format("challenge." + c.Goal, c.Goal == ChallengeGoal.Accuracy ? c.Target * 100 : c.Target, c.Instrument.Length > 0 ? Text["instrument." + c.Instrument] : "");

        private void ShowChallenges()
        {
            goBack = ShowMain;
            List<MenuItem> items = Challenge.All().Select(c => new MenuItem(() => Text["challenge.name." + c.Id], () => OpenChallenge(c)) { Note = Done(Profile.Challenges.Contains(c.Id)) }).ToList();
            items.Insert(0, Item("daily", PlayDaily));
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.challenges"], Text["challenges.hint"], items);
        }

        private void OpenChallenge(Challenge c)
        {
            goBack = ShowChallenges;
            Track track = c.CreateTrack(songs);
            Audio.Request(track);
            Screen.ShowMenu(Text["challenge.name." + c.Id], Text.Format("challenge.body", track.Map.Title, Text["difficulty." + c.Difficulty], c.Speed * 100, Goal(c)), new List<MenuItem>
            {
                Item("song.play", () => Play(new Performance
                {
                    Track = track, Exit = ShowChallenges,
                    Completed = r =>
                    {
                        if (!c.Met(r)) return Text.Format("challenge.failed", Goal(c));
                        Profile.Challenges.Add(c.Id);
                        return Text["challenge.done"];
                    }
                })),
                Item("menu.back", ShowChallenges)
            }, 0);
        }
    }
}
