using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Концерт турне: место, композиция, сложность и площадка.</summary>
    public sealed class TourStop
    {
        public string Id { get; }
        public int Chapter { get; }
        public string SongId { get; }
        public string Difficulty { get; }
        public string Venue { get; }
        /// <summary>На чём играют: барабаны, маримба, колокольчики или литавры.</summary>
        public string Profile { get; }

        public TourStop(string id, int chapter, string songId, string difficulty, string venue, string profile = Melodic.Kit)
        {
            Id = id; Chapter = chapter; SongId = songId; Difficulty = difficulty; Venue = venue; Profile = profile;
        }

        public Track CreateTrack(IEnumerable<DemoSong> songs) => Track.From(songs.First(s => s.Map.TrackId == SongId), Difficulty, Profile);
    }

    /// <summary>
    /// Турне: шестнадцать концертов в четырёх главах; в последней играют на маримбе, колокольчиках и литаврах. За концерт дают до трёх звёзд по точности. Следующий концерт
    /// открывает хотя бы одна звезда на предыдущем, новую главу — ещё и общее число звёзд.
    /// </summary>
    public static class Tour
    {
        public const int MaxStars = 3, CoinsPerStar = 20;
        public static readonly double[] Accuracy = { 0.6, 0.78, 0.92 };
        /// <summary>Сколько звёзд нужно, чтобы открылась глава.</summary>
        public static readonly int[] ChapterStars = { 0, 6, 14, 20 };

        public static readonly IReadOnlyList<TourStop> Stops = new[]
        {
            new TourStop("school", 0, "first-step", "easy", "studio"),
            new TourStop("yard", 0, "ode-to-joy", "easy", "park"),
            new TourStop("club", 0, "rain-window", "easy", "studio"),
            new TourStop("culture", 0, "hall-at-dawn", "easy", "hall"),
            new TourStop("beach", 1, "salty-breeze", "normal", "park"),
            new TourStop("jazz", 1, "midnight-swing", "normal", "hall"),
            new TourStop("city", 1, "subway-line", "normal", "park"),
            new TourStop("lights", 1, "neon-avenue", "normal", "arena"),
            new TourStop("philharmonic", 2, "turkish-march", "normal", "hall"),
            new TourStop("rock", 2, "granite-reef", "normal", "arena"),
            new TourStop("mountain", 2, "mountain-king", "hard", "park"),
            new TourStop("final", 2, "no-brakes", "hard", "arena"),
            new TourStop("garden", 3, "canon", "easy", "park", Melodic.Marimba),
            new TourStop("musicbox", 3, "fur-elise", "normal", "studio", Melodic.Bells),
            new TourStop("symphonic", 3, "kalinka", "normal", "hall", Melodic.Timpani),
            new TourStop("gala", 3, "can-can", "normal", "arena", Melodic.Marimba)
        };

        public static int Stars(SessionReport r) => r.Perfect + r.Good == 0 ? 0 : Accuracy.Count(a => r.Accuracy >= a);

        public static int StarsAt(IReadOnlyDictionary<string, int> progress, TourStop stop) => progress.TryGetValue(stop.Id, out int stars) ? stars : 0;
        public static int Total(IReadOnlyDictionary<string, int> progress) => Stops.Sum(s => StarsAt(progress, s));

        public static bool IsOpen(IReadOnlyDictionary<string, int> progress, int index) =>
            Total(progress) >= ChapterStars[Stops[index].Chapter] && (index == 0 || StarsAt(progress, Stops[index - 1]) > 0);

        /// <summary>Записывает лучший итог концерта и возвращает число новых звёзд. Худшее исполнение звёзд не отнимает.</summary>
        public static int Submit(IDictionary<string, int> progress, TourStop stop, SessionReport r)
        {
            progress.TryGetValue(stop.Id, out int before);
            int stars = Stars(r);
            if (stars <= before) return 0;
            progress[stop.Id] = stars;
            return stars - before;
        }

        /// <summary>Сколько из четырёх групп зрителей пришло: с каждой главой людей больше.</summary>
        public static int Audience(TourStop stop) => Math.Min(4, 2 + stop.Chapter);

        public static Dictionary<string, int> Parse(Dictionary<string, object> o)
        {
            var progress = new Dictionary<string, int>();
            foreach (TourStop stop in Stops)
            {
                int stars = Math.Max(0, Math.Min(MaxStars, Json.Int(o, stop.Id, 0)));
                if (stars > 0) progress[stop.Id] = stars;
            }
            return progress;
        }
    }
}
