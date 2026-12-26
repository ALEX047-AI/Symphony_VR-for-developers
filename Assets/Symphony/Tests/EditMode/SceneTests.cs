using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class SceneTests
    {
        [Test]
        public void Scenarios_ProduceExpectedStrikes()
        {
            foreach (bool leftHanded in new[] { false, true })
            {
                List<StrikePad> pads = StageModel.Pads(leftHanded, -0.1);
                foreach (XrScenario s in XrScenario.All(pads))
                    foreach (double fps in new[] { 72.0, 90, 120 })
                        Assert.AreEqual(s.Id + ":" + string.Join(",", s.Expected), s.Id + ":" + string.Join(",", s.Run(pads, fps)));
            }
        }

        [Test]
        public void PictureScaler_ShrinksOnlyWhenItHelps()
        {
            var fast = new PictureScaler();
            for (int i = 0; i < 1200; i++) fast.Add(i % 100 == 0 ? 0.03 : 1 / 60.0);
            Assert.AreEqual(1.0, fast.Scale);

            // Видеокарта не успевает: доля долгих кадров падает вместе с размером.
            var graphics = new PictureScaler();
            for (int i = 0; i < 3000; i++) graphics.Add(i % 100 < (graphics.Scale - 0.75) * 200 ? 0.025 : 1 / 60.0);
            Assert.IsTrue(Math.Abs(graphics.Scale - 0.8) < 1e-6 || Math.Abs(graphics.Scale - 0.7) < 1e-6);

            // Тормозит не видеокарта: размер возвращается.
            var other = new PictureScaler();
            for (int i = 0; i < 3000; i++) other.Add(0.025);
            Assert.AreEqual(1.0, other.Scale);
            for (int i = 0; i < 20; i++) Assert.IsFalse(other.Add(3));
        }

        [Test]
        public void Pads_DoNotOverlapInPlan()
        {
            List<StrikePad> pads = StageModel.Pads();
            for (int i = 0; i < pads.Count; i++)
                for (int k = i + 1; k < pads.Count; k++)
                {
                    Vec3 d = pads[i].Center - pads[k].Center;
                    Assert.IsTrue(Math.Sqrt(d.X * d.X + d.Z * d.Z) > pads[i].Radius + pads[k].Radius, pads[i].Instrument + "/" + pads[k].Instrument);
                }
        }

        [Test]
        public void Meshes_HaveConsistentFacingAndNoDegenerates()
        {
            foreach (string venue in StageModel.Venues.Append(StageModel.RecordRoom))
            {
                IEnumerable<ModelPart> parts = StageModel.Kit(StageModel.Pads()).Concat(StageModel.Venue(venue)).Concat(StageModel.Conductor()).Concat(StageModel.Pads().SelectMany(StageModel.Lane))
                    .Concat(StageModel.Crowd(venue).SelectMany(g => g)).Concat(StageModel.Ensemble("orchestra").SelectMany(g => g)).Concat(StageModel.Drummer(2)).Concat(StageModel.Kit(StageModel.Pads())).Append(new ModelPart { Name = "stick", Mesh = StageModel.Stick() });
                List<string> turned = Turned(parts, out int triangles);
                Assert.AreEqual(venue + ":", venue + ":" + string.Join(",", turned)); // имена вывернутых или вырожденных деталей
                Assert.IsTrue(triangles < 250000, "слишком много треугольников для одной сцены: " + triangles);
            }
        }

        // Вывернутые или вырожденные детали; по пути считаются треугольники.
        private static List<string> Turned(IEnumerable<ModelPart> parts, out int triangles)
        {
            triangles = 0;
            var turned = new HashSet<string>();
            foreach (ModelPart part in parts)
                for (int i = 0; i < part.Mesh.Triangles.Count; i += 3)
                {
                    MeshData m = part.Mesh;
                    Vec3 a = m.Vertices[m.Triangles[i]], b = m.Vertices[m.Triangles[i + 1]], c = m.Vertices[m.Triangles[i + 2]];
                    Vec3 n = ModelPart.Cross(b - a, c - a);
                    // Нормали сглажены, поэтому с гранью они совпадают не точно, но смотрят в ту же сторону.
                    if (!(n.Length > 1e-11) || !(n.Normalized().Dot(m.Normals[m.Triangles[i]]) > 0.05)) turned.Add(part.Name);
                    triangles++;
                }
            return turned.ToList();
        }

        [Test]
        public void EveryBand_IsBuiltCorrectly()
        {
            foreach (string id in StageModel.Bands)
                Assert.AreEqual(id + ":", id + ":" + string.Join(",", Turned(StageModel.Ensemble(id).SelectMany(g => g), out _)));
            Assert.AreEqual(0, Turned(StageModel.StudioCrew().SelectMany(g => g), out _).Count);
            (List<ModelPart> upper, List<ModelPart> fore) = StageModel.DrummerArm(1);
            Assert.AreEqual(0, Turned(upper.Concat(fore), out _).Count);
        }

        [Test]
        public void Backline_LeavesRoomForPlayerAndRival()
        {
            // Предметы не попадают в зону взмаха палочек; у места соперника остаётся свободный круг.
            foreach (string venue in StageModel.Venues.Append(StageModel.RecordRoom))
                foreach (ModelPart part in StageModel.Venue(venue).Where(p => !p.Name.StartsWith("rug") && !p.Name.StartsWith("riser") && p.Name != "deck" && p.Name != "floor"))
                    foreach (Vec3 v in part.Mesh.Vertices)
                    {
                        Vec3 at = part.ToWorld(v);
                        if (at.Y < 0.05 || at.Y > 2.6) continue;
                        Assert.IsFalse(at.Z > -0.6 && at.Z < 1.0 && Math.Abs(at.X) < 1.25, venue + ": " + part.Name + " мешает играть");
                        double dx = at.X - StageModel.RivalPlace.X, dz = at.Z - StageModel.RivalPlace.Z;
                        if (venue != "studio" && venue != StageModel.RecordRoom) Assert.IsTrue(dx * dx + dz * dz > 0.5 * 0.5, venue + ": " + part.Name + " стоит на месте соперника");
                    }
        }

        [Test]
        public void InstrumentParts_StayAttachedToTheirPad()
        {
            List<StrikePad> pads = StageModel.Pads();
            foreach (ModelPart part in StageModel.Kit(pads).Where(p => p.Instrument.Length > 0))
            {
                StrikePad pad = pads.Single(p => p.Instrument == part.Instrument);
                foreach (Vec3 v in part.Mesh.Vertices)
                    Assert.IsTrue((part.ToWorld(v) - pad.Center).Length < pad.Radius * 1.05 + 0.18, part.Name + " оторвана от зоны удара");
            }
        }

        [Test]
        public void SmoothedTime_RemovesAudioSteps()
        {
            const double Buffer = 1024.0 / 48000;
            var time = new SmoothedAudioTime();
            double previous = 0, worst = 0;
            for (int i = 0; i < 90 * 60; i++)
            {
                double real = 5 + i / 90.0, truth = (real - 5) * 1.0001 + 100; // часы звука чуть быстрее системных
                time.Update(Math.Floor(truth / Buffer) * Buffer, real);
                Assert.IsTrue(time.Now >= previous);
                previous = time.Now;
                if (i > 90) worst = Math.Max(worst, Math.Abs(time.Now - truth));
            }
            Assert.IsTrue(worst < 0.004, "наибольшая ошибка " + worst);
            Assert.AreEqual(0, time.Resyncs);
        }

        [Test]
        public void SmoothedTime_ResyncsAfterDeviceChange()
        {
            var time = new SmoothedAudioTime();
            time.Update(100, 1);
            time.Update(50, 1.01);
            Make.Near(50, time.Now);
            Assert.AreEqual(1, time.Resyncs);
        }

        [Test]
        public void DiagnosticReport_KeepsUnrunChecksVisible()
        {
            var r = new DiagnosticReport();
            r.Set("openxr", CheckStatus.Passed, "ok", 1);
            var root = (Dictionary<string, object>)Json.Parse(r.Write());
            var checks = (List<object>)root["checks"];
            Assert.AreEqual(15, checks.Count);
            Assert.AreEqual("NotRun", ((Dictionary<string, object>)checks[0])["status"]);
            Assert.Throws<ArgumentException>(() => r.Set("unknown", CheckStatus.Passed, "", 0));
        }

        [Test]
        public void FrameStats_UsesRealSamples()
        {
            var s = new FrameStats();
            for (int i = 0; i < 99; i++) s.Add(0.01);
            s.Add(0.05);
            Make.Near(10, s.PercentileMs(0.95));
            Make.Near(50, s.PercentileMs(1));
            Make.Near(100 / 1.04, s.AverageFps, 1e-6);
        }
    }
}

namespace SymphonyVR.Tests
{
    public class CalibrationTests
    {
        [Test]
        public void Median_IgnoresSingleMistake()
        {
            var c = new LatencyCalibrator(0.5);
            for (int i = 1; i <= 10; i++) c.AddTap(i * 0.5 + (i == 4 ? 0.2 : 0.035 + i % 3 * 0.005));
            Assert.IsTrue(c.TryGetLatency(out double latency, out double spread));
            Make.Near(40, latency, 5);
            Assert.IsTrue(spread < 15);
        }

        [Test]
        public void UnevenOrFewTaps_AreRejected()
        {
            var c = new LatencyCalibrator(0.5);
            for (int i = 0; i < 7; i++) c.AddTap(i * 0.5);
            Assert.IsFalse(c.TryGetLatency(out _, out _));
            for (int i = 0; i < 20; i++) c.AddTap(i * 0.5 + (i % 5 - 2) * 0.08);
            Assert.IsFalse(c.TryGetLatency(out _, out _));
        }

        [Test]
        public void ClickTrack_StartsOnEveryBeat()
        {
            List<double> found = OnsetDetector.Detect(LatencyCalibrator.ClickTrack(0.5, 8), SoundSynth.SampleRate);
            Assert.IsTrue(found.Count >= 7);
            foreach (double t in found) Make.Near(Math.Round(t * 2) / 2, t, 0.015);
        }
    }
}
