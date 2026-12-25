using System;
using System.Collections.Generic;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class StrikeTests
    {
        private static readonly StrikePad Pad = new StrikePad("snare", new Vec3(0, 0.8, 0.4), new Vec3(0, 1, -0.3), 0.18);

        private static List<Strike> Run(Func<double, Vec3> tip, double duration, double fps = 90, StrikeDetector detector = null, params StrikePad[] pads)
        {
            detector = detector ?? new StrikeDetector(pads.Length > 0 ? pads : new[] { Pad });
            var strikes = new List<Strike>();
            for (int i = 0; i / fps <= duration; i++)
            {
                Strike? s = detector.Sample(i / fps, tip(i / fps));
                if (s.HasValue) strikes.Add(s.Value);
            }
            return strikes;
        }

        [Test]
        public void SingleStrike_TimeIsMorePreciseThanFrame()
        {
            foreach (double fps in new[] { 72.0, 90, 120 })
                foreach (double hit in new[] { 0.5, 0.5037, 0.5091 })
                {
                    List<Strike> s = Run(t => StickTrajectory.Swing(Pad, t, hit, 0.25, 3, 0.06), 1, fps);
                    Assert.AreEqual(1, s.Count);
                    Make.Near(hit, s[0].Time, 0.0005);
                    Make.Near(3, s[0].Speed, 0.01);
                    Make.Near(0.6, s[0].Velocity, 0.01);
                }
        }

        [Test]
        public void FastSwing_DoesNotTunnel()
        {
            // 20 м/с при 72 Гц — 28 см за кадр: точечная проверка положения такой удар теряет.
            List<Strike> s = Run(t => StickTrajectory.Swing(Pad, t, 0.5, 0.6, 20, 0.25), 1, 72);
            Assert.AreEqual(1, s.Count);
            Make.Near(1, s[0].Velocity);
        }

        [Test]
        public void ReboundInsideOneFrame_IsKnownLimitation()
        {
            // Заход на 5 мм с отскоком длится 3 мс: между кадрами 72 Гц его не видно.
            // Тест фиксирует ограничение дискретного трекинга, описанное в KNOWN_ISSUES.
            int found = 0;
            for (int i = 0; i < 100; i++)
                found += Run(t => StickTrajectory.Swing(Pad, t, 0.5 + i * 0.01 / 72, 0.2, 3, 0.005), 1, 72).Count;
            Assert.IsTrue(found > 0 && found < 100);
        }

        [Test]
        public void SeriesOfStrikes_AllCounted()
        {
            Func<double, Vec3> tip = t =>
            {
                double local = t % 0.125; // 8 ударов в секунду
                return StickTrajectory.Swing(Pad, local, 0.06, 0.12, 3);
            };
            Assert.AreEqual(16, Run(tip, 1.99).Count);
        }

        [Test]
        public void SlowTouch_IsRejected()
        {
            var d = new StrikeDetector(new[] { Pad });
            Assert.AreEqual(0, Run(t => StickTrajectory.Swing(Pad, t, 0.5, 0.1, 0.2), 1, 90, d).Count);
            Assert.AreEqual(1, d.RejectedTouches);
        }

        [Test]
        public void UpwardCrossing_IsNotStrike() =>
            Assert.AreEqual(0, Run(t => Pad.Center + Pad.Normal * (-0.2 + 2 * t), 0.4).Count);

        [Test]
        public void JitterNearSurface_DoesNotRepeat() =>
            Assert.AreEqual(1, Run(t => t < 0.103 ? StickTrajectory.Swing(Pad, t, 0.1, 0.2, 3, 0.01)
                : Pad.Center + Pad.Normal * (0.008 * Math.Sin(t * 250)), 1).Count);

        [Test]
        public void OutsideRadius_IsNotStrike() =>
            Assert.AreEqual(0, Run(t => StickTrajectory.Swing(Pad, t, 0.5, 0.2, 3) + new Vec3(0.2, 0, 0), 1).Count);

        [Test]
        public void TwoSticks_StrikeSimultaneously()
        {
            var other = new StrikePad("tom", new Vec3(0.5, 0.8, 0.4), new Vec3(0, 1, 0), 0.18);
            var pads = new[] { Pad, other };
            List<Strike> left = Run(t => StickTrajectory.Swing(Pad, t, 0.5, 0.2, 3), 1, 90, null, pads);
            List<Strike> right = Run(t => StickTrajectory.Swing(other, t, 0.5, 0.2, 3), 1, 90, null, pads);
            Assert.AreEqual("snare", left[0].Instrument);
            Assert.AreEqual("tom", right[0].Instrument);
            Make.Near(left[0].Time, right[0].Time, 1e-6);
        }

        [Test]
        public void StackedPads_OnlyFirstSounds()
        {
            var top = new StrikePad("crash", new Vec3(0, 1.0, 0), new Vec3(0, 1, 0), 0.2);
            var bottom = new StrikePad("tom", new Vec3(0, 0.9, 0), new Vec3(0, 1, 0), 0.2);
            List<Strike> s = Run(t => new Vec3(0, 1.3 - 18 * t, 0), 0.03, 60, null, bottom, top);
            Assert.AreEqual(1, s.Count);
            Assert.AreEqual("crash", s[0].Instrument);
        }

        [Test]
        public void TrackingLoss_DoesNotCreateStrikeAndRecovers()
        {
            var d = new StrikeDetector(new[] { Pad });
            Vec3 above = Pad.Center + Pad.Normal * 0.2, below = Pad.Center - Pad.Normal * 0.1;
            Assert.IsNull(d.Sample(0, above));
            Assert.IsNull(d.Sample(0.5, below));          // разрыв во времени
            Assert.IsNull(d.Sample(0.51, above));
            Assert.IsNull(d.Sample(0.511, below));        // скачок 300 м/с
            Assert.IsNull(d.Sample(0.52, new Vec3(double.NaN, 0, 0)));
            Assert.IsNull(d.Sample(0.53, above));
            Assert.IsNotNull(d.Sample(0.58, below));      // после восстановления удар засчитан
        }
    }
}
