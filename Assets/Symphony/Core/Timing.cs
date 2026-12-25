using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Источник абсолютного времени в секундах. В Unity это AudioSettings.dspTime.</summary>
    public interface ITimeSource
    {
        double Now { get; }
    }

    /// <summary>Управляемое вручную время для тестов и офлайн-симуляции.</summary>
    public sealed class ManualTimeSource : ITimeSource
    {
        public double Now { get; private set; }
        public ManualTimeSource(double start = 0) { Now = start; }

        public void Advance(double seconds)
        {
            Guard.Finite(seconds, nameof(seconds));
            if (seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
            Now += seconds;
        }
    }

    internal static class Guard
    {
        public static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        public static void Finite(double v, string name)
        {
            if (!IsFinite(v)) throw new ArgumentOutOfRangeException(name, "Значение должно быть конечным числом.");
        }
    }

    /// <summary>
    /// Музыкальные часы: переводят абсолютное (DSP) время в позицию композиции.
    /// До запланированного старта позиция отрицательна — это предварительный отсчёт.
    /// </summary>
    public sealed class MusicClock
    {
        private readonly ITimeSource source;
        private double origin;   // абсолютное время, соответствующее позиции 0
        private double pausedAt;

        public bool IsStarted { get; private set; }
        public bool IsPaused { get; private set; }

        public MusicClock(ITimeSource source)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
        }

        /// <summary>Абсолютное время начала композиции — его же передают в PlayScheduled.</summary>
        public double Origin => origin;

        public double Position => PositionAt(source.Now);

        public void Start(double leadIn = 0)
        {
            Guard.Finite(leadIn, nameof(leadIn));
            if (leadIn < 0) throw new ArgumentOutOfRangeException(nameof(leadIn));
            origin = source.Now + leadIn;
            IsPaused = false;
            IsStarted = true;
        }

        /// <summary>Позиция композиции для заданного абсолютного времени, например метки события ввода.</summary>
        public double PositionAt(double absoluteTime)
        {
            Guard.Finite(absoluteTime, nameof(absoluteTime));
            if (!IsStarted) return 0;
            // Событие, произошедшее до нажатия паузы, сохраняет своё время.
            return (IsPaused ? Math.Min(absoluteTime, pausedAt) : absoluteTime) - origin;
        }

        public void Pause()
        {
            if (!IsStarted || IsPaused) return;
            pausedAt = source.Now;
            IsPaused = true;
        }

        /// <param name="delay">Через сколько секунд продолжить: запас для PlayScheduled.</param>
        public void Resume(double delay = 0)
        {
            if (!IsStarted || !IsPaused) return;
            Guard.Finite(delay, nameof(delay));
            origin += source.Now + delay - pausedAt;
            IsPaused = false;
        }

        public void Seek(double position)
        {
            Guard.Finite(position, nameof(position));
            if (!IsStarted) throw new InvalidOperationException("Часы не запущены.");
            origin = (IsPaused ? pausedAt : source.Now) - position;
        }

        public void Stop()
        {
            IsStarted = false;
            IsPaused = false;
        }
    }

    public readonly struct TempoChange
    {
        public double Time { get; }
        public double Bpm { get; }
        public TempoChange(double time, double bpm) { Time = time; Bpm = bpm; }
    }

    /// <summary>Перевод между секундами и долями с учётом смен темпа.</summary>
    public sealed class TempoMap
    {
        public const double MinBpm = 20, MaxBpm = 400;
        private readonly double[] times, beats, bpms;

        public TempoMap(double bpm, IReadOnlyList<TempoChange> changes = null)
        {
            CheckBpm(bpm);
            int n = 1 + (changes?.Count ?? 0);
            times = new double[n];
            beats = new double[n];
            bpms = new double[n];
            bpms[0] = bpm;
            for (int i = 1; i < n; i++)
            {
                TempoChange c = changes[i - 1];
                CheckBpm(c.Bpm);
                Guard.Finite(c.Time, "time");
                if (c.Time <= times[i - 1]) throw new ArgumentException("Смены темпа должны идти по возрастанию времени и быть позже нуля.");
                times[i] = c.Time;
                bpms[i] = c.Bpm;
                beats[i] = beats[i - 1] + (c.Time - times[i - 1]) * bpms[i - 1] / 60;
            }
        }

        public double BpmAt(double time) => bpms[Find(times, time)];

        public double TimeToBeat(double time)
        {
            int i = Find(times, time);
            return beats[i] + (time - times[i]) * bpms[i] / 60;
        }

        public double BeatToTime(double beat)
        {
            int i = Find(beats, beat);
            return times[i] + (beat - beats[i]) * 60 / bpms[i];
        }

        /// <summary>Ближайшая линия сетки; divisions — число делений доли.</summary>
        public double Snap(double time, int divisions)
        {
            if (divisions < 1) throw new ArgumentOutOfRangeException(nameof(divisions));
            return BeatToTime(Math.Round(TimeToBeat(time) * divisions, MidpointRounding.AwayFromZero) / divisions);
        }

        private static int Find(double[] a, double v)
        {
            int i = a.Length - 1;
            while (i > 0 && a[i] > v) i--;
            return i;
        }

        private static void CheckBpm(double bpm)
        {
            if (!(bpm >= MinBpm && bpm <= MaxBpm))
                throw new ArgumentOutOfRangeException(nameof(bpm), "BPM должен быть от " + MinBpm + " до " + MaxBpm + ".");
        }
    }
}

namespace SymphonyVR.Core
{
    /// <summary>
    /// Аудиочасы обновляются ступенями по одному буферу (обычно около 20 мс). Класс восстанавливает плавное
    /// время между ступенями по системным часам и медленно подстраивается под расхождение их скоростей.
    /// </summary>
    public sealed class SmoothedAudioTime : ITimeSource
    {
        private const double DriftPerSecond = 0.002; // быстрее реального расхождения кварцев
        private const double JumpThreshold = 0.25;   // смена аудиоустройства или остановка звука
        private double offset, lastReal, now;
        private bool started;

        public double Now => now;
        public int Resyncs { get; private set; }

        public void Update(double audioTime, double realTime)
        {
            Guard.Finite(audioTime, nameof(audioTime));
            Guard.Finite(realTime, nameof(realTime));
            double sample = audioTime - realTime;
            if (!started || Math.Abs(sample - offset) > JumpThreshold)
            {
                if (started) Resyncs++;
                started = true;
                offset = sample;
                now = audioTime;
            }
            else
            {
                // Ступенчатое время всегда отстаёт от истинного, поэтому истинный сдвиг — верхняя огибающая.
                offset = Math.Max(sample, offset - DriftPerSecond * Math.Max(0, realTime - lastReal));
                now = Math.Max(now, realTime + offset);
            }
            lastReal = realTime;
        }

        /// <summary>Аудиовремя для метки системных часов, например времени события ввода.</summary>
        public double At(double realTime) => realTime + offset;
    }
}
