using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        private MenuItem Item(string key, Action run) => new MenuItem(() => Text[key], run);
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
            goBack = null;
            var items = new List<MenuItem>
            {
                Item("menu.play", () => { chosenRival = null; ShowSongs(); }), Item("menu.training", ShowLessons), Item("menu.challenges", ShowChallenges),
                Item("menu.concert", ShowConcert), Item("menu.rival", ShowRivals), Item("menu.free", StartFreePlay)
            };
            if (!Application.isMobilePlatform && !Hands.HeadsetActive) items.Add(Item("menu.studio", ShowStudio));
            items.Add(Item("menu.progress", ShowProgressScreen));
            items.Add(Item("menu.settings", ShowSettings));
            items.Add(Item("menu.sandbox", () => ShowSandbox("")));
            items.Add(Item("menu.diagnostics", StartDiagnostics));
            items.Add(Item("menu.about", () => ShowInfo("menu.about", Text.Format("about", Application.version), ShowMain)));
            if (!Application.isMobilePlatform) items.Add(Item("menu.quit", Application.Quit));
            Screen.ShowMenu(Text["title"], Text["menu.hint"], items);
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
            string text = Text.Format("progress.body", Profile.History.Count, Profile.Best.Count, Profile.Lessons.Count, Lesson.All().Count,
                Profile.Challenges.Count, Challenge.All().Count, Profile.BestConcert);
            foreach (HistoryEntry h in Enumerable.Reverse(Profile.History).Take(6)) text += "\n" + Text.Format("progress.line", h.Date, TitleOf(h.TrackId), h.Score, h.Accuracy * 100);
            text += "\n\n" + Text["progress.achievements"];
            foreach (string id in new[] { "first", "rank-s", "combo-100", "no-miss", "school", "challenger", "concert" })
                text += "\n" + (Profile.Achievements.Contains(id) ? "★ " : "☆ ") + Text["achievement." + id];
            ShowInfo("menu.progress", text, ShowMain);
        }

        private string TitleOf(string trackId)
        {
            Track found = library.FirstOrDefault(t => t.Map.TrackId == trackId);
            if (found != null) return found.Map.Title;
            foreach (string d in MapTools.Difficulties)
                if (trackId.EndsWith("-" + d) && library.FirstOrDefault(t => t.Map.TrackId + "-" + d == trackId) is Track t2) return t2.Map.Title + " (" + Text["difficulty." + d] + ")";
            return trackId;
        }

        // ---------- Библиотека ----------

        private void ShowRivals()
        {
            goBack = ShowMain;
            List<MenuItem> items = RivalLevel.All.Select(level => Item("level." + level.Name, () => { chosenRival = level; ShowSongs(); })).ToList();
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.rival"], Text["rival.hint"], items);
        }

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
                string label = (Profile.Favorites.Contains(t.Map.TrackId) ? "★ " : "") + Text.Format("song.line", t.Map.Title, Text["difficulty." + t.Map.Difficulty], Math.Round(t.Map.Bpm), Clock(t.Map.Duration));
                if (Profile.Best.TryGetValue(t.Map.TrackId, out BestResult best)) label += ", " + Text.Format("song.best", best.Score);
                items.Add(new MenuItem(() => label, () => OpenSong(track)));
            }
            items.Add(Item("menu.back", ShowMain));
            string text = chosenRival == null ? "" : Text.Format("songs.rival", Text["level." + chosenRival.Name]);
            if (Library.Problems.Count > 0) text += (text.Length > 0 ? "\n" : "") + Text.Format("songs.problems", Library.Problems.Count, Library.Problems[0]);
            Screen.ShowMenu(Text[chosenRival == null ? "menu.play" : "menu.rival"], text, items, select);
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
        private Track Variant(Track track) => track.Demo == null ? track : Track.From(track.Demo, difficulty);

        private void ShowSong(Track track, int select = -1)
        {
            ClearStage();
            goBack = ShowSongs;
            Beatmap map = Variant(track).Map;
            bool user = track.Demo == null, favorite = Profile.Favorites.Contains(track.Map.TrackId);
            string text = Text.Format("song.body", map.Artist.Length == 0 ? "—" : map.Artist, string.Join(", ", map.Tags.Select(Genre)), Math.Round(map.Bpm), map.BeatsPerBar, Clock(map.Duration), map.Notes.Count);
            text += "\n" + (Profile.Best.TryGetValue(map.TrackId, out BestResult best) ? Text.Format("song.best.full", best.Score, SessionReport.RankFor(best.Accuracy), best.Accuracy * 100) : Text["song.best.none"]);
            if (user && speed != 1) text += "\n" + Text["song.pitch"];
            var levels = new RivalLevel[] { null }.Concat(RivalLevel.All).ToList();
            var items = new List<MenuItem>
            {
                Item("song.play", () => Play(new Performance { Track = Variant(track).AtSpeed(speed), Rival = chosenRival, Ranked = speed == 1, Exit = () => ShowSong(track, 0) }))
            };
            if (!user) items.Add(Choice(() => Text.Format("song.difficulty", Text["difficulty." + difficulty]), side => { difficulty = Turn(MapTools.Difficulties, difficulty, side); ShowSong(track); }));
            items.Add(Choice(() => Text.Format("song.speed", speed * 100), side => { speed = Turn(Speeds, speed, side); ShowSong(track); }));
            items.Add(Choice(() => Text.Format("song.rival", chosenRival == null ? Text["off"] : Text["level." + chosenRival.Name]), side => { chosenRival = Turn(levels, chosenRival, side); ShowSong(track); }));
            items.Add(Item("song.practice", () => ShowPractice(track, 0)));
            items.Add(Item("song.preview", () => StartCoroutine(Preview(track))));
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
        }

        private IEnumerator Preview(Track track)
        {
            string problem = null;
            yield return Audio.Load(track, p => problem = p);
            if (problem != null) { ShowInfo("error", problem, () => ShowSong(track)); yield break; }
            double start = track.Map.PreviewStart > 0 ? track.Map.PreviewStart : Math.Min(track.Map.Duration * 0.3, 20);
            Audio.StartAt(start);
            string title = Screen.Title;
            double end = Time.realtimeSinceStartupAsDouble + track.Map.PreviewDuration;
            while (mode == Mode.Menu && Screen.Title == title && Audio.MusicPlaying && Time.realtimeSinceStartupAsDouble < end) yield return null;
            if (mode == Mode.Menu) Audio.StopSong();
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

        private void ShowLessons() => ShowLessons(Math.Max(0, Lesson.All().ToList().FindIndex(l => !Profile.Lessons.Contains(l.Id))));

        private void ShowLessons(int select)
        {
            goBack = ShowMain;
            IReadOnlyList<Lesson> lessons = Lesson.All();
            var items = new List<MenuItem>();
            for (int i = 0; i < lessons.Count; i++)
            {
                int index = i;
                items.Add(new MenuItem(() => index + 1 + ". " + Text["lesson." + lessons[index].Id] + Done(Profile.Lessons.Contains(lessons[index].Id)), () => OpenLesson(index)));
            }
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.training"], Text.Format("training.hint", Lesson.PassAccuracy * 100), items, select);
        }

        private string Done(bool done) => done ? " — " + Text["done"] : "";

        private void OpenLesson(int index)
        {
            Lesson lesson = Lesson.All()[index];
            goBack = () => ShowLessons(index);
            Audio.Request(lesson.Track);
            var titled = new Track(MapTools.Copy(lesson.Track.Map), lesson.Track.AudioId, lesson.Track.Render);
            titled.Map.Title = Text["lesson." + lesson.Id];
            Screen.ShowMenu(titled.Map.Title, Text["lesson." + lesson.Id + ".text"], new List<MenuItem>
            {
                Item("practice.start", () => Play(new Performance
                {
                    Track = titled, Exit = () => ShowLessons(index),
                    Completed = r =>
                    {
                        if (!Lesson.Passed(r)) return Text.Format("lesson.failed", Lesson.PassAccuracy * 100);
                        Profile.Lessons.Add(lesson.Id);
                        return Text["lesson.passed"];
                    },
                    Next = () => Lesson.Passed(LastReport) && index + 1 < Lesson.All().Count ? new List<MenuItem> { Item("lesson.next", () => OpenLesson(index + 1)) } : new List<MenuItem>()
                })),
                Item("menu.back", goBack)
            }, 0);
        }

        private string Goal(Challenge c) => Text.Format("challenge." + c.Goal, c.Goal == ChallengeGoal.Accuracy ? c.Target * 100 : c.Target, c.Instrument.Length > 0 ? Text["instrument." + c.Instrument] : "");

        private void ShowChallenges()
        {
            goBack = ShowMain;
            List<MenuItem> items = Challenge.All().Select(c => new MenuItem(() => Text["challenge.name." + c.Id] + Done(Profile.Challenges.Contains(c.Id)), () => OpenChallenge(c))).ToList();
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

        private void ShowConcert()
        {
            goBack = ShowMain;
            List<Track> program = ConcertResult.Program.Select(id => Track.From(songs.First(s => s.Map.TrackId == id))).ToList();
            Audio.Request(program[0]);
            string list = string.Join("\n", program.Select((t, i) => i + 1 + ". " + t.Map.Title));
            Screen.ShowMenu(Text["menu.concert"], Text.Format("concert.hint", list, Profile.BestConcert), new List<MenuItem>
            {
                Item("concert.start", () => PlayConcert(program, 0, new ConcertResult())), Item("menu.back", ShowMain)
            }, 0);
        }

        private void PlayConcert(List<Track> program, int index, ConcertResult result)
        {
            bool last = index + 1 == program.Count;
            Play(new Performance
            {
                Track = program[index], Ranked = true, Exit = ShowConcert,
                Completed = r =>
                {
                    // Повтор номера заменяет его прежний результат, а не добавляет ещё один.
                    if (result.Songs.Count > index) result.Songs.RemoveRange(index, result.Songs.Count - index);
                    result.Songs.Add(r);
                    if (!last) { Audio.Request(program[index + 1]); return Text.Format("concert.part", index + 1, program.Count, result.Score); }
                    bool best = result.Score > Profile.BestConcert;
                    Profile.BestConcert = Math.Max(Profile.BestConcert, result.Score);
                    return Text.Format("concert.total", result.Score, result.Accuracy * 100) + (best ? " " + Text["results.record"] : "");
                },
                Next = () => last ? new List<MenuItem>() : new List<MenuItem> { Item("concert.next", () => PlayConcert(program, index + 1, result)) }
            });
        }
    }
}
