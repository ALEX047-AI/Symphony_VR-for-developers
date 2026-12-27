using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Что предлагает создатель сетевой игры: дуэль на одинаковых партиях или номер совместного концерта.</summary>
    public sealed class NetOffer
    {
        public string TrackId = "", Difficulty = "";
        /// <summary>Партии концерта вида «marimba-easy»; в дуэли пустые.</summary>
        public string HostPart = "", GuestPart = "";
        /// <summary>Номер и число номеров концерта; ноль номеров — дуэль.</summary>
        public int Number, Numbers;
        public bool Concert => Numbers > 0;

        public static string Part(string profile, string difficulty) => profile + "-" + difficulty;

        /// <summary>Разбирает партию; false, если пришло что-то неизвестное этой версии.</summary>
        public static bool TryPart(string part, out string profile, out string difficulty)
        {
            string[] p = (part ?? "").Split('-');
            profile = p[0];
            difficulty = p.Length == 2 ? p[1] : "";
            return p.Length == 2 && Melodic.Profiles.Contains(profile) && MapTools.Difficulties.Contains(difficulty);
        }

        /// <summary>Инструмент стороны: в дуэли у обеих барабаны.</summary>
        public string ProfileOf(bool host) => Concert && TryPart(host ? HostPart : GuestPart, out string profile, out _) ? profile : Melodic.Kit;
    }

    /// <summary>Общий итог двух исполнителей. Обе стороны считают его по одним и тем же ударам и получают одно число.</summary>
    public sealed class JointResult
    {
        /// <summary>Награда за каждый миг, который оба сыграли без промаха.</summary>
        public const int TogetherBonus = 100;
        /// <summary>Ноты двух партий ближе этого звучат как одна, с.</summary>
        public const double SameMoment = 0.03;

        public SessionReport First, Second;
        public int Together, TogetherOf;
        public int Total => First.Score + Second.Score + Together * TogetherBonus;
        public double Accuracy => (First.Accuracy * Notes(First) + Second.Accuracy * Notes(Second)) / Math.Max(1, Notes(First) + Notes(Second));

        private static int Notes(SessionReport r) => r.Perfect + r.Good + r.Miss;

        public static JointResult Of(Beatmap first, IEnumerable<GameAction> firstHits, Beatmap second, IEnumerable<GameAction> secondHits)
        {
            (SessionReport report, HashSet<double> played) a = Judge(first, firstHits), b = Judge(second, secondHits);
            var result = new JointResult { First = a.report, Second = b.report };
            List<double> other = second.Notes.Select(n => n.Time).Distinct().OrderBy(t => t).ToList();
            foreach (double time in first.Notes.Select(n => n.Time).Distinct())
            {
                int at = other.BinarySearch(time);
                if (at < 0) at = ~at;
                double near = new[] { at - 1, at }.Where(i => i >= 0 && i < other.Count).Select(i => other[i]).OrderBy(t => Math.Abs(t - time)).DefaultIfEmpty(double.NaN).First();
                if (double.IsNaN(near) || Math.Abs(near - time) > SameMoment) continue;
                result.TogetherOf++;
                if (a.played.Contains(time) && b.played.Contains(near)) result.Together++;
            }
            return result;
        }

        // Мгновение сыграно, если попали во все ноты партии, которые звучат в этот момент.
        private static (SessionReport, HashSet<double>) Judge(Beatmap map, IEnumerable<GameAction> hits)
        {
            var session = new GameSession(map);
            var missed = new HashSet<double>();
            session.Engine.NoteMissed += i => missed.Add(map.Notes[i].Time);
            foreach (GameAction h in hits) session.Submit(new GameAction((float)h.Time, h.Instrument, h.Source, h.Velocity)); // точность та же, что в пакете
            session.Update(map.Duration + map.TimingOffset + 1);
            SessionReport report = session.Finish();
            return (report, new HashSet<double>(map.Notes.Select(n => n.Time).Where(t => !missed.Contains(t))));
        }
    }

    /// <summary>
    /// Партия напарника у себя на компьютере. Его настоящие удары приходят по сети с опозданием, и слышать их в музыке нельзя,
    /// поэтому ноты звучат точно по карте, а громкость следует за тем, как напарник сыграл последние из них.
    /// </summary>
    public sealed class PartnerVoice
    {
        private const int Memory = 4;
        private const double Window = 0.12;
        private readonly Beatmap map;
        private readonly Queue<bool> last = new Queue<bool>();
        private int next, judged, heard;

        public PartnerVoice(Beatmap map) { this.map = map ?? throw new ArgumentNullException(nameof(map)); }

        /// <summary>От 0 (напарник молчит) до 1.</summary>
        public double Presence => last.Count == 0 ? 1 : (double)last.Count(x => x) / last.Count;

        /// <summary>Ноты, которым пора прозвучать.</summary>
        public IEnumerable<BeatmapNote> Due(double songTime)
        {
            while (next < map.Notes.Count && map.Notes[next].Time + map.TimingOffset <= songTime) yield return map.Notes[next++];
        }

        /// <param name="known">До этого момента удары напарника уже должны были прийти.</param>
        public void Listen(IReadOnlyList<GameAction> hits, double known)
        {
            for (; judged < map.Notes.Count && map.Notes[judged].Time + map.TimingOffset + Window <= known; judged++)
            {
                BeatmapNote n = map.Notes[judged];
                double at = n.Time + map.TimingOffset;
                while (heard < hits.Count && hits[heard].Time < at - 1) heard++;
                bool hit = false;
                for (int i = heard; i < hits.Count && hits[i].Time <= at + 1 && !hit; i++) hit = hits[i].Instrument == n.Instrument && Math.Abs(hits[i].Time - at) <= Window;
                last.Enqueue(hit);
                if (last.Count > Memory) last.Dequeue();
            }
        }
    }
}
