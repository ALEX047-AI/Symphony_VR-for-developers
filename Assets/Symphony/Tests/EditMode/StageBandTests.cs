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

        private static IEnumerable<Gesture> Gestures() => StageModel.Bands.SelectMany(StageModel.Ensemble).Append(StageModel.Conductor()).Concat(StageModel.StudioCrew()).SelectMany(p => p).Where(p => p.Gesture != null).Select(p => p.Gesture);

        [Test]
        public void Gestures_KeepBonesAndMoveSmoothly()
        {
            Assert.IsTrue(Gestures().Select(g => g.Kind).Distinct().Count() >= 6);
            foreach (Gesture g in Gestures())
                foreach (int bar in new[] { 2, 3, 4, 6 })
                {
                    Vec3 last = g.At(0, bar, 1).Hand;
                    double travelled = 0;
                    for (double beat = 0.01; beat < 12; beat += 0.01)
                    {
                        (Vec3 elbow, Vec3 hand) = g.At(beat, bar, 1);
                        Assert.AreEqual((g.Elbow - g.Shoulder).Length, (elbow - g.Shoulder).Length, 1e-6);
                        Assert.AreEqual((g.Hand - g.Elbow).Length, (hand - elbow).Length, 1e-6);
                        double step = (hand - last).Length;
                        Assert.IsTrue(step < 0.03, g.Kind + ": рывок " + step + " на доле " + beat);
                        travelled += step;
                        last = hand;
                    }
                    Assert.IsTrue(travelled > 0.05, g.Kind + ": рука стоит");
                }
        }

        [Test]
        public void Gesture_AtRestKeepsBuiltPose()
        {
            foreach (Gesture g in Gestures())
            {
                (Vec3 elbow, Vec3 hand) = g.At(1.3, 4, 0);
                Assert.IsTrue((elbow - g.Elbow).Length < 0.02 && (hand - g.Hand).Length < 0.01, g.Kind + ": поза покоя не совпала с моделью");
            }
        }

        [Test]
        public void Conductor_ShowsStrongBeatLowest()
        {
            Gesture right = StageModel.Conductor().Last(p => p.Gesture != null).Gesture;
            foreach (int bar in new[] { 2, 3, 4 })
                for (int beat = 1; beat < bar; beat++) Assert.IsTrue(right.At(beat, bar, 1).Hand.Y > right.At(0, bar, 1).Hand.Y + 0.03, bar + "/" + beat);
        }

        [Test]
        public void People_KnowTheirMovingParts()
        {
            foreach (string venue in new[] { "arena", "hall", "park" })
            {
                List<ModelPart> crowd = StageModel.Crowd(venue).SelectMany(g => g).ToList();
                Assert.IsTrue(crowd.All(p => p.Life.Kind != LifeKind.None && p.Life.Crowd), venue);
                Assert.IsTrue(crowd.Select(p => p.Life.Phase).Distinct().Count() > 40, venue + ": все двигаются одинаково");
                foreach (ModelPart eye in crowd.Where(p => p.Life.Kind == LifeKind.Eye)) // шейдер считает, что глаза на 0,07 роста выше основания шеи
                    Assert.AreEqual(0.07 * eye.Life.Height, eye.Position.Y - eye.Life.Neck.Y, 1e-6);
            }
            foreach (List<ModelPart> person in StageModel.Bands.SelectMany(StageModel.Ensemble).Append(StageModel.Conductor()).Append(StageModel.Drummer(1)))
            {
                Assert.IsTrue(person.Any(p => p.Life.Kind == LifeKind.Head) && person.Any(p => p.Life.Kind == LifeKind.Brow) && person.Any(p => p.Life.Kind == LifeKind.Mouth));
                Assert.IsTrue(person.All(p => !p.Life.Crowd));
            }
            Assert.AreEqual(0.0, CrowdMood.Of(0));
            Assert.IsTrue(CrowdMood.Of(30) > 0 && CrowdMood.Of(30) < CrowdMood.Of(60));
            Assert.AreEqual(1.0, CrowdMood.Of(500));
        }

        [Test]
        public void Music_IsEquallyLoudAndNotClipped()
        {
            foreach (DemoSong song in DemoSong.CreateAll().Where((s, i) => i % 4 == 0))
            {
                float[] data = song.RenderBacking();
                Assert.AreEqual(SoundSynth.MusicLoudness, SoundSynth.Loudness(data), 0.5);
                Assert.IsTrue(data.All(v => Math.Abs(v) <= 0.94f), song.Map.TrackId);
            }
            Assert.AreEqual(0f, SoundSynth.Master(new float[9000])[5]); // тишина остаётся тишиной
        }

        [Test]
        public void WideSound_KeepsMonoSumAndQuietIsDarker()
        {
            float[] mono = SoundSynth.Drum(InstrumentIds.Snare).Select(v => v * 0.6f).ToArray(), wide = SoundSynth.Widen(mono);
            Assert.AreEqual(mono.Length * 2, wide.Length);
            for (int i = 0; i < mono.Length; i += 37) Assert.IsTrue(Math.Abs((wide[i * 2] + wide[i * 2 + 1]) / 2 - mono[i]) < 1e-5);
            Assert.IsTrue(Enumerable.Range(0, mono.Length).Any(i => Math.Abs(wide[i * 2] - wide[i * 2 + 1]) > 0.02), "каналы одинаковы");
            double Edge(float[] x) => Enumerable.Range(1, 2000).Sum(i => Math.Abs(x[i] - x[i - 1])) / Enumerable.Range(1, 2000).Sum(i => Math.Abs(x[i]));
            foreach (string id in new[] { InstrumentIds.Kick, InstrumentIds.Snare, InstrumentIds.Crash })
                Assert.IsTrue(Edge(SoundSynth.Drum(id, null, 0.25)) < Edge(SoundSynth.Drum(id)), id + ": слабый удар не темнее");
        }

        [Test]
        public void PictureScaler_TriesAgainAfterBusyTime()
        {
            var scaler = new PictureScaler();
            for (int i = 0; i < 400; i++) scaler.Add(0.03); // занят процессор: уменьшение не помогло
            Assert.AreEqual(1.0, scaler.Scale, 1e-9);
            for (int i = 0; i < 1200; i++) scaler.Add(1 / 60.0); // прошло время, компьютер свободен
            for (int i = 0; i < 60; i++) scaler.Add(0.03);
            Assert.IsTrue(scaler.Scale < 1, "наблюдение не возобновилось");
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
