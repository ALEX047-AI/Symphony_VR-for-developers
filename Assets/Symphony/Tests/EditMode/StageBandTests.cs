using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class StageBandTests
    {
        [Test]
        public void Drummer_ReachesDrumExactlyOnTime()
        {
            List<StrikePad> pads = StageModel.Pads();
            foreach (DemoSong song in DemoSong.CreateAll().Take(6))
            {
                List<GameAction> actions = VirtualPlayer.Perform(song.Map, RivalLevel.Virtuoso, 5);
                var motion = new DrummerMotion(pads, actions);
                Assert.AreEqual(actions.Count(a => a.Instrument != InstrumentIds.Kick), motion.Hits(0).Count + motion.Hits(1).Count);
                for (int hand = 0; hand < 2; hand++)
                {
                    Assert.IsTrue(motion.Hits(hand).Count > 10, song.Map.TrackId + ": рука " + hand + " почти не играет");
                    foreach ((double time, string instrument) in motion.Hits(hand))
                    {
                        StrikePad pad = pads.First(p => p.Instrument == instrument);
                        Vec3 tip = motion.Tip(hand, time);
                        Assert.IsTrue((tip - pad.Center).Length < pad.Radius, song.Map.TrackId + " " + instrument);
                        Assert.IsTrue((DrummerMotion.Hand(hand, tip) - DrummerMotion.Shoulder(hand)).Length < DrummerMotion.UpperArm + DrummerMotion.ForeArm + 0.16, instrument + ": рука не достаёт");
                    }
                }
            }
        }

        [Test]
        public void Drummer_MovesWithoutJumps()
        {
            DemoSong song = DemoSong.CreateAll()[0];
            var motion = new DrummerMotion(StageModel.Pads(), VirtualPlayer.Perform(song.Map, RivalLevel.Musician, 5));
            for (int hand = 0; hand < 2; hand++)
                for (double t = -1; t < song.Map.Duration; t += 0.002)
                    Assert.IsTrue((motion.Tip(hand, t + 0.002) - motion.Tip(hand, t)).Length < 0.04, "Скачок палочки в " + t);
        }

        [Test]
        public void Elbow_KeepsBoneLengths()
        {
            var shoulder = new Vec3(0, 1, 0);
            foreach (Vec3 hand in new[] { new Vec3(0.2, 0.8, 0.4), new Vec3(-0.3, 1.1, 0.2), new Vec3(0.05, 0.9, 0.1) })
            {
                Vec3 elbow = DrummerMotion.Elbow(shoulder, hand, new Vec3(0.3, -1, -0.2));
                Assert.AreEqual(DrummerMotion.UpperArm, (elbow - shoulder).Length, 1e-9);
                Assert.AreEqual(DrummerMotion.ForeArm, (elbow - hand).Length, 1e-9);
            }
        }

        [Test]
        public void EveryBand_HasFiguresAndOwnSound()
        {
            DemoSong song = DemoSong.CreateAll()[0];
            float[] plain = song.RenderBacking();
            Assert.IsTrue(new HashSet<string>(StageModel.Bands).SetEquals(Shop.Of("band").Select(g => g.Id)));
            foreach (string id in StageModel.Bands)
            {
                List<List<ModelPart>> people = StageModel.Ensemble(id);
                Assert.IsTrue(people.Count >= 2, id);
                foreach (List<ModelPart> p in people) Assert.IsTrue(p.Any(x => x.Name.StartsWith("arm-move")), id + ": фигура не движется");
                Track track = Track.From(song).WithEnsemble(id);
                if (id == "duo" || id == "dancers") { Assert.AreEqual(song.Map.TrackId, track.AudioId); continue; }
                float[] sound = track.Render();
                Assert.AreEqual(plain.Length, sound.Length);
                Assert.IsTrue(sound.Max(v => Math.Abs(v)) <= 1 && sound.Where((v, i) => Math.Abs(v - plain[i]) > 0.02).Count() > plain.Length / 20, id + ": партия не слышна");
            }
        }

        [Test]
        public void Recording_KeepsTakesAndRoundTrips()
        {
            Recording r = Recording.Template("rock");
            r.Title = "Проба";
            Assert.AreEqual(3, r.Tracks.Count);
            r.Tracks.Add(new StudioTrack { Voice = "Flute", Octave = 1 });
            Assert.AreEqual(2, r.Add(3, new[] { new StudioHit(0.51, 2, 0.9), new StudioHit(1.02, 4, 0.7), new StudioHit(r.Length + 1, 0, 1), new StudioHit(-1, 0, 1) }));
            r.Quantize(3, 4);
            Assert.AreEqual(r.BeatSeconds, r.Tracks[3].Hits[0].Time, 1e-6);
            Assert.AreEqual(76, r.Midi(r.Tracks[3], 2));
            Recording copy = Recording.Parse(r.Write());
            Assert.AreEqual(r.Write(), copy.Write());
            double beats = r.Tracks[0].Hits.Last().Time / r.BeatSeconds;
            r.SetBpm(60);
            Assert.AreEqual(beats, r.Tracks[0].Hits.Last().Time, 1e-6);
            Assert.Throws<JsonFormatException>(() => Recording.Parse("{\"recordingVersion\":9}"));
        }

        [Test]
        public void Recording_MixesTracksAndBecomesMap()
        {
            foreach (string id in new[] { "empty", "rock", "lofi", "waltz" })
            {
                Recording r = Recording.Template(id);
                r.SetBars(2);
                float[] mix = r.Render(), count = r.Render(true);
                Assert.IsTrue(mix.All(v => Math.Abs(v) <= 0.91f), id);
                Assert.AreEqual(id != "empty", mix.Any(v => Math.Abs(v) > 0.1f), id);
                Assert.AreEqual((r.Length + r.BarSeconds) * SoundSynth.SampleRate, count.Length, 2);
                if (id == "empty") continue;
                Beatmap map = r.ToMap("user-x", "a.wav");
                map.Title = "x";
                Assert.IsTrue(map.Notes.Count > 4 && map.Notes[0].Time >= r.BarSeconds - 1e-6);
                Assert.AreEqual(map.Duration * SoundSynth.SampleRate, r.RenderForMap().Length, 2);
                r.Tracks[1].Solo = true;
                Assert.IsFalse(r.Audible(r.Tracks[0]));
                // Без ударных играют по мелодии: не больше двух нот сразу.
                Beatmap melody = r.ToMap("user-x", "a.wav");
                Assert.AreEqual(r.Tracks[1].Hits.Count, melody.Notes.Count);
                r.Tracks[1].Solo = false; r.Tracks[2].Solo = true;
                Assert.IsTrue(r.ToMap("user-x", "a.wav").Notes.GroupBy(n => n.Time).All(g => g.Count() == 2));
                r.MapId = "user-x";
                Assert.AreEqual("user-x", Recording.Parse(r.Write()).MapId);
            }
        }
    }
}
