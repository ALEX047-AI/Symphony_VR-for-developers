using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public sealed class ComposerTests
    {
        [Test]
        public void Composer_IsRepeatableAndValid()
        {
            foreach (string style in Composer.Styles)
                foreach (int number in new[] { 0, 1, 77, 5000, Composer.MaxNumber })
                {
                    DemoSong song = Composer.Compose(style, number), same = Composer.Compose(style, number);
                    Assert.AreEqual(song.Map.Title, Composer.FromId(Track.From(song, "hard").Map.TrackId).Map.Title);
                    Assert.AreEqual(BeatmapSerializer.Write(song.Map), BeatmapSerializer.Write(same.Map));
                    foreach (string difficulty in MapTools.Difficulties)
                    {
                        Beatmap map = Track.From(song, difficulty).Map;
                        Assert.AreEqual("", string.Join("; ", BeatmapSerializer.Validate(map)));
                        Assert.IsTrue(map.Notes.Count > 20, style + " " + number + " " + difficulty + ": " + map.Notes.Count);
                    }
                    Assert.IsTrue(song.Map.Duration > 40 && song.Map.Duration < 100, style + ": " + song.Map.Duration);
                }
        }

        [Test]
        public void Composer_NumbersGiveDifferentMusic()
        {
            Assert.IsTrue(Composer.FromId("neon-avenue") == null && Composer.FromId("composer-rock-x") == null);
            foreach (string style in Composer.Styles)
            {
                int distinct = Enumerable.Range(0, 40).Select(n => Composer.Compose(style, n).Map).Select(m => m.Title + m.Bpm + string.Join(",", m.Notes.Select(x => x.Instrument + x.Time))).Distinct().Count();
                Assert.AreEqual(40, distinct);
            }
        }

        [Test]
        public void Composer_AudioIsAudibleAndNotClipped()
        {
            foreach (string style in Composer.Styles)
            {
                DemoSong song = Composer.Compose(style, 7);
                float[] audio = song.RenderBacking();
                Assert.IsTrue(Math.Abs(audio.Length / (double)SoundSynth.SampleRate - song.Map.Duration) < 0.01);
                Assert.IsTrue(audio.Max(v => Math.Abs(v)) <= 1 && Math.Sqrt(audio.Average(v => (double)v * v)) > 0.02, style);
            }
        }

        [Test]
        public void Tone_FastFormulaMatchesDefinition()
        {
            var data = new float[SoundSynth.SampleRate * 3];
            DemoSong.Tone(data, 0, 3, 60, 0.2, 0.8, 5, 0.02);
            double f = 440 * Math.Pow(2, (60 - 69) / 12.0), worst = 0;
            for (int i = 0; i < data.Length; i += 37)
            {
                double t = (double)i / SoundSynth.SampleRate, v = 0;
                for (int h = 1; h <= 5; h++) v += Math.Sin(2 * Math.PI * f * h * t) / (h * h);
                worst = Math.Max(worst, Math.Abs(data[i] - v * Math.Min(1, t / 0.02) * Math.Min(1, (3 - t) / 0.02) * Math.Exp(-0.8 * t) * 0.2));
            }
            Assert.IsTrue(worst < 1e-6, "Расхождение " + worst);
        }

        [Test]
        public void ChordQuality_FollowsKey()
        {
            Assert.AreEqual("m,M,M,M", string.Join(",", new[] { 45, 41, 48, 43 }.Select(r => DemoSong.IsMinorChord(r, 45, true) ? "m" : "M")));
            Assert.AreEqual("m,M,M,m", string.Join(",", new[] { 38, 43, 36, 45 }.Select(r => DemoSong.IsMinorChord(r, 36, false) ? "m" : "M")));
        }

        [Test]
        public void SongOfDay_ChangesDailyAndIsShared()
        {
            var seen = new HashSet<string>();
            for (int day = -400; day < 800; day++)
            {
                (string style, int number) = Composer.OfDay(new DateTime(2026, 12, 26, 15, 0, 0).AddDays(day));
                Assert.IsTrue(number >= 0 && number <= Composer.MaxNumber);
                Assert.IsTrue(seen.Add(style + number));
            }
            Assert.IsTrue(Composer.OfDay(new DateTime(2026, 12, 26, 1, 0, 0)) == Composer.OfDay(new DateTime(2026, 12, 26, 23, 0, 0)));
        }

        [Test]
        public void Echo_AnswerRepeatsCallOneBarLater()
        {
            for (int level = 1; level <= EchoGame.Levels; level++)
            {
                EchoGame game = EchoGame.Create(level, 5);
                Assert.AreEqual("", string.Join("; ", BeatmapSerializer.Validate(game.Map)));
                Assert.AreEqual(game.Calls.Count, game.Map.Notes.Count);
                double bar = EchoGame.Beats * 60 / game.Map.Bpm;
                for (int i = 0; i < game.Calls.Count; i++)
                {
                    BeatmapNote call = game.Calls[i], answer = game.Map.Notes[i];
                    Assert.IsTrue(call.Instrument == answer.Instrument && Math.Abs(answer.Time - call.Time - bar) < 1e-5);
                    Assert.IsTrue(EchoGame.TurnAt(call.Time / bar * 4 + 1e-3) == 0 && EchoGame.TurnAt(answer.Time / bar * 4 + 1e-3) == 1);
                }
                Assert.IsTrue(game.Render().Max(v => Math.Abs(v)) <= 1);
            }
            Assert.IsTrue(EchoGame.Create(5, 5).Calls.Count > EchoGame.Create(1, 5).Calls.Count);
        }
    }
}
