using System;
using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;

namespace SymphonyVR.Runtime
{
    /// <summary>Турне: список концертов, условия открытия и итог со звёздами.</summary>
    public sealed partial class SymphonyApp
    {
        private static string Stars(int count) => new string('★', count) + new string('☆', Tour.MaxStars - count);

        private void ShowTour(int select = -1)
        {
            RestoreVenue();
            goBack = ShowMain;
            if (select < 0) select = Math.Max(0, Enumerable.Range(0, Tour.Stops.Count).LastOrDefault(i => Tour.IsOpen(Profile.Tour, i)));
            var items = new List<MenuItem>();
            for (int i = 0; i < Tour.Stops.Count; i++)
            {
                TourStop stop = Tour.Stops[i];
                int index = i;
                items.Add(new MenuItem(() => Text.Format("tour.stop", index + 1, Text["tour." + stop.Id]), () => OpenStop(index))
                {
                    Note = Tour.IsOpen(Profile.Tour, i) ? Stars(Tour.StarsAt(Profile.Tour, stop)) : Text["tour.closed"],
                    Focus = () => ShowStopCard(stop)
                });
            }
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.tour"], Text.Format("tour.text", Tour.Total(Profile.Tour), Tour.Stops.Count * Tour.MaxStars, Tour.CoinsPerStar), items, select);
        }

        private void ShowStopCard(TourStop stop) =>
            Screen.ShowPicture(Cover(songs.First(s => s.Map.TrackId == stop.SongId).Map), Text.Format("tour.hint", Text["tour.chapter." + stop.Chapter], TitleOf(stop.SongId) + (Melodic.IsMelodic(stop.Profile) ? ", " + Text["profile." + stop.Profile].ToLowerInvariant() : ""), Text["venue." + stop.Venue]));

        private void OpenStop(int index)
        {
            TourStop stop = Tour.Stops[index];
            string title = Text["tour." + stop.Id];
            goBack = () => ShowTour(index);
            if (!Tour.IsOpen(Profile.Tour, index))
            {
                int total = Tour.Total(Profile.Tour), need = Tour.ChapterStars[stop.Chapter];
                string reason = total < need ? Text.Format("tour.need.stars", Text["tour.chapter." + stop.Chapter], need, total) : Text.Format("tour.need.star", Text["tour." + Tour.Stops[index - 1].Id]);
                Screen.ShowMenu(title, reason, new List<MenuItem> { Item("menu.back", goBack) }, 0);
                return;
            }
            Track track = stop.CreateTrack(songs);
            Audio.Request(track);
            ShowVenue(stop.Venue, Tour.Audience(stop));
            string body = Text.Format("tour.body", Text["tour.chapter." + stop.Chapter], track.Map.Title, Text["difficulty." + stop.Difficulty] + ", " + Text["profile." + stop.Profile].ToLowerInvariant(), Text["venue." + stop.Venue],
                Stars(Tour.StarsAt(Profile.Tour, stop)), Tour.Accuracy[0] * 100, Tour.Accuracy[1] * 100, Tour.Accuracy[2] * 100);
            Screen.ShowMenu(title, body, new List<MenuItem>
            {
                Item("song.play", () => Play(new Performance
                {
                    Track = track, Venue = stop.Venue, Audience = Tour.Audience(stop), Ranked = true, Exit = () => ShowTour(index),
                    Completed = r => FinishStop(stop, r),
                    Next = () => index + 1 < Tour.Stops.Count && Tour.IsOpen(Profile.Tour, index + 1) ? new List<MenuItem> { Item("tour.next", () => OpenStop(index + 1)) } : new List<MenuItem>()
                })),
                Item("menu.back", goBack)
            }, 0);
            ShowStopCard(stop);
        }

        private string FinishStop(TourStop stop, SessionReport r)
        {
            int stars = Tour.Stars(r), fresh = Tour.Submit(Profile.Tour, stop, r);
            Profile.Wardrobe.Add(fresh * Tour.CoinsPerStar);
            string text = Text.Format("tour.result", Stars(stars));
            if (fresh > 0) text += "   " + Text.Format("tour.new", fresh, fresh * Tour.CoinsPerStar);
            if (stars == 0) text += "   " + Text.Format("tour.low", Tour.Accuracy[0] * 100);
            if (fresh > 0 && stop == Tour.Stops[Tour.Stops.Count - 1]) text += "\n" + Text["tour.finished"];
            return text;
        }
    }
}
