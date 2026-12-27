using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    public readonly struct Vec3
    {
        public readonly double X, Y, Z;
        public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator *(Vec3 a, double k) => new Vec3(a.X * k, a.Y * k, a.Z * k);
        public double Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;
        public double Length => Math.Sqrt(Dot(this));
        public Vec3 Normalized()
        {
            double l = Length;
            if (!(l > 1e-9)) throw new ArgumentException("Нулевой вектор нельзя нормализовать.");
            return this * (1 / l);
        }
        internal bool IsFinite => Guard.IsFinite(X) && Guard.IsFinite(Y) && Guard.IsFinite(Z);
    }

    /// <summary>Плоская зона удара: круг, а у бруска — круг, вытянутый вдоль него. Нормаль смотрит навстречу палочке.</summary>
    public sealed class StrikePad
    {
        public string Instrument { get; }
        public Vec3 Center { get; }
        public Vec3 Normal { get; }
        public double Radius { get; }
        /// <summary>На сколько зона вытянута от центра в обе стороны по направлению взгляда; 0 — круг.</summary>
        public double HalfLength { get; }

        public StrikePad(string instrument, Vec3 center, Vec3 normal, double radius, double halfLength = 0)
        {
            Instrument = instrument ?? throw new ArgumentNullException(nameof(instrument));
            if (!(radius > 0)) throw new ArgumentOutOfRangeException(nameof(radius));
            Center = center; Normal = normal.Normalized(); Radius = radius; HalfLength = Math.Max(0, halfLength);
        }

        /// <summary>Попадает ли точка плоскости в зону.</summary>
        public bool Contains(Vec3 point)
        {
            Vec3 d = point - Center;
            if (HalfLength > 0)
            {
                Vec3 along = ModelPart.Cross(ModelPart.Cross(Normal, new Vec3(0, 0, 1)).Normalized(), Normal);
                d -= along * Math.Max(-HalfLength, Math.Min(HalfLength, d.Dot(along)));
            }
            return d.Length <= Radius;
        }
    }

    public sealed class StrikeSettings
    {
        public double MinSpeed = 0.5;       // м/с вдоль нормали: более медленное движение — касание
        public double FullSpeed = 5;        // м/с, соответствует силе 1
        public double MaxSpeed = 40;        // быстрее — скачок трекинга, а не удар
        public double RearmHeight = 0.02;   // м, на которые палочка должна подняться
        public double Cooldown = 0.04;      // с между ударами одной палочки по одной зоне
        public double MaxFrameGap = 0.1;    // с; больший разрыв считается потерей трекинга
    }

    public readonly struct Strike
    {
        public string Instrument { get; }
        public double Time { get; }
        public double Speed { get; }
        public double Velocity { get; }
        public Vec3 Point { get; }
        public Strike(string instrument, double time, double speed, double velocity, Vec3 point)
        {
            Instrument = instrument; Time = time; Speed = speed; Velocity = velocity; Point = point;
        }
    }

    /// <summary>
    /// Обнаружение ударов одной палочки. Проверяется отрезок между двумя положениями кончика,
    /// поэтому быстрый взмах не проскакивает сквозь барабан, а время удара точнее длины кадра.
    /// </summary>
    public sealed class StrikeDetector
    {
        private readonly IReadOnlyList<StrikePad> pads;
        private readonly StrikeSettings settings;
        private readonly bool[] armed;
        private readonly double[] lastStrike;
        private Vec3 previous;
        private double previousTime;
        private bool hasPrevious;

        public int RejectedTouches { get; private set; }

        public StrikeDetector(IReadOnlyList<StrikePad> pads, StrikeSettings settings = null)
        {
            this.pads = pads ?? throw new ArgumentNullException(nameof(pads));
            this.settings = settings ?? new StrikeSettings();
            armed = new bool[pads.Count];
            lastStrike = new double[pads.Count];
            ResetTracking();
        }

        /// <summary>Вызывается при потере трекинга: следующий образец начинает траекторию заново.</summary>
        public void ResetTracking()
        {
            hasPrevious = false;
            for (int i = 0; i < armed.Length; i++) { armed[i] = false; lastStrike[i] = double.NegativeInfinity; }
        }

        public Strike? Sample(double time, Vec3 tip)
        {
            if (!Guard.IsFinite(time) || !tip.IsFinite) { ResetTracking(); return null; }
            if (hasPrevious && time <= previousTime) return null;
            double dt = time - previousTime;
            if (hasPrevious && (dt > settings.MaxFrameGap || (tip - previous).Length / dt > settings.MaxSpeed)) ResetTracking();

            Strike? found = null;
            int foundPad = -1;
            for (int i = 0; i < pads.Count; i++)
            {
                StrikePad pad = pads[i];
                double now = (tip - pad.Center).Dot(pad.Normal);
                if (hasPrevious)
                {
                    double before = (previous - pad.Center).Dot(pad.Normal);
                    if (before > 0 && now <= 0)
                    {
                        double t = before / (before - now);
                        Vec3 point = previous + (tip - previous) * t;
                        double hitTime = previousTime + dt * t;
                        double speed = (before - now) / dt;
                        if (pad.Contains(point))
                        {
                            bool ready = armed[i] || before >= settings.RearmHeight;
                            if (speed < settings.MinSpeed || !ready || hitTime - lastStrike[i] < settings.Cooldown) RejectedTouches++;
                            else if (found == null || hitTime < found.Value.Time)
                            {
                                found = new Strike(pad.Instrument, hitTime, speed, Math.Min(1, speed / settings.FullSpeed), point);
                                foundPad = i;
                            }
                        }
                        armed[i] = false;
                    }
                }
                if (now >= settings.RearmHeight) armed[i] = true;
            }
            if (foundPad >= 0) lastStrike[foundPad] = found.Value.Time;
            previous = tip;
            previousTime = time;
            hasPrevious = true;
            return found;
        }
    }

    /// <summary>Искусственные траектории для симулятора XR и автоматических проверок.</summary>
    public static class StickTrajectory
    {
        /// <summary>Вертикальный удар: снижение с height до -depth к моменту hitTime и возврат.</summary>
        public static Vec3 Swing(StrikePad pad, double time, double hitTime, double height, double speed, double depth = 0.03)
        {
            double t = time - hitTime;
            double bottom = depth / speed;
            double h = t <= bottom ? -speed * t : -depth + speed * (t - bottom);
            return pad.Center + pad.Normal * Math.Min(height, h);
        }
    }
}
