using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class MusicTests
    {
        [Test]
        public void Melodies_AgreeWithChords()
        {
            foreach (DemoSong song in DemoSong.CreateAll().Where(s => s.Melody.Count > 0))
            {
                int strong = 0, fit = 0, at = 0;
                foreach (MelodyNote n in song.Melody.Where(n => Math.Abs(n.Beat - Math.Round(n.Beat)) < 1e-6 && n.Length >= 0.4))
                {
                    while (at + 1 < song.Chords.Count && song.Chords[at + 1].Beat <= n.Beat + 1e-6) at++;
                    while (at > 0 && song.Chords[at].Beat > n.Beat + 1e-6) at--;
                    int step = ((n.Note - song.Chords[at].Root) % 12 + 12) % 12;
                    strong++;
                    if (step == 0 || step == 7 || step == 10 || step == (song.Chords[at].Minor ? 3 : 4)) fit++;
                }
                Assert.IsTrue(fit >= strong * 0.55, song.Map.TrackId + ": в аккорд попадают " + fit + " из " + strong);
                Assert.IsTrue(song.Melody.All(n => n.Note >= 45 && n.Note <= 100 && n.Beat >= 0), song.Map.TrackId);
            }
        }

        [Test]
        public void MelodyText_IsParsed()
        {
            List<(double Length, int? Note)> tune = DemoSong.ParseMelody("A4/1 C#5/.5 - | Bb3/2");
            Assert.AreEqual("1:69 0.5:73 0.5: 2:58", string.Join(" ", tune.Select(n => n.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + n.Note)));
            List<Chord> chords = DemoSong.ParseChords("Am F | C", 4);
            Assert.AreEqual("0:45:True 2:41:False 4:36:False", string.Join(" ", chords.Select(c => c.Beat + ":" + c.Root + ":" + c.Minor)));
            Assert.Throws<FormatException>(() => DemoSong.ParseMelody("H4/1"));
        }

        [Test]
        public void Songs_UseWholeKitAndLastAboutAMinute()
        {
            IReadOnlyList<DemoSong> songs = DemoSong.CreateAll();
            Assert.IsTrue(songs.Count >= 20);
            Assert.AreEqual(songs.Count, songs.Select(s => s.Map.TrackId).Distinct().Count());
            Assert.AreEqual(7, songs.SelectMany(s => s.Map.Notes).Select(n => n.Instrument).Distinct().Count());
            foreach (DemoSong s in songs) Assert.IsTrue(s.Map.Duration > 40 && s.Map.Duration < 110, s.Map.TrackId + ": " + s.Map.Duration);
        }

        [Test]
        public void MenuMusic_IsQuietVariedAndHasNoClicks()
        {
            var prints = new HashSet<string>();
            for (int mood = 0; mood < MenuMusic.Moods; mood++)
            {
                float[] data = MenuMusic.Render(mood);
                double rms = Math.Sqrt(data.Average(v => (double)v * v)), jump = 0;
                for (int i = 1; i < data.Length; i++) jump = Math.Max(jump, Math.Abs(data[i] - data[i - 1]));
                Assert.IsTrue(rms > 0.02 && rms < 0.25, mood + ": громкость " + rms);
                Assert.IsTrue(jump < 0.25, mood + ": скачок " + jump);
                Assert.IsTrue(Math.Abs(data[data.Length - 1]) < 0.01, mood + ": обрыв в конце");
                Assert.IsTrue(prints.Add(string.Join(",", data.Skip(200000).Take(40).Select(v => Math.Round(v, 3)))));
            }
        }

        [Test]
        public void Listening_AddsDrumsOnTheirBeats()
        {
            Track track = Lesson.All().First(l => l.Id == "backbeat").Track, full = track.WithDrums();
            Assert.IsTrue(track.AudioId != full.AudioId);
            float[] plain = track.Render(), mixed = full.Render();
            Assert.AreEqual(plain.Length, mixed.Length);
            foreach (BeatmapNote n in track.Map.Notes)
            {
                int at = (int)((n.Time + 0.03) * SoundSynth.SampleRate);
                double before = plain.Skip(at).Take(800).Sum(v => Math.Abs(v)), after = mixed.Skip(at).Take(800).Sum(v => Math.Abs(v));
                Assert.IsTrue(after > before + 5, n.Id + ": " + before + " и " + after);
            }
        }

        [Test]
        public void OldFiveDrumMaps_CanUseNewDrums()
        {
            Beatmap map = BeatmapSerializer.Parse("{\"schemaVersion\":2,\"trackId\":\"a\",\"title\":\"A\",\"duration\":5,\"bpm\":120,\"instrumentProfile\":\"basic5\",\"notes\":[{\"id\":\"a\",\"time\":1,\"instrument\":\"kick\"}]}");
            map.Notes.Add(new BeatmapNote { Id = "b", Time = 2, Instrument = InstrumentIds.Ride });
            Assert.AreEqual(0, BeatmapSerializer.Validate(map).Count);
            Assert.AreEqual(2, BeatmapSerializer.Parse(BeatmapSerializer.Write(map)).Notes.Count);
        }

        [Test]
        public void Lessons_CoverChaptersAndEveryDrum()
        {
            IReadOnlyList<Lesson> lessons = Lesson.All();
            Assert.AreEqual("start,groove,fills,styles,melody", string.Join(",", lessons.Select(l => l.Chapter).Distinct()));
            Assert.AreEqual(lessons.Count, lessons.Select(l => l.Id).Distinct().Count());
            // Школа проводит через каждый барабан, каждый брусок и каждую литавру.
            var used = new HashSet<string>(lessons.SelectMany(l => l.Track.Map.Notes).Select(n => n.Instrument));
            foreach (string id in Melodic.Profiles.SelectMany(Melodic.Lanes)) Assert.IsTrue(used.Contains(id), id);
        }
    }
}
