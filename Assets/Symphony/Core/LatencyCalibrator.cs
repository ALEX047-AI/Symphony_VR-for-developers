using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Оценка общей задержки по ударам в такт метронома: медиана отклонений устойчива к отдельным промахам.</summary>
    public sealed class LatencyCalibrator
    {
        public const int MinTaps = 8;
        public const double MaxSpreadMs = 60;
        private readonly double interval;
        private readonly List<double> errors = new List<double>();
        public int Taps => errors.Count;

        public LatencyCalibrator(double beatInterval)
        {
            if (!(beatInterval > 0)) throw new ArgumentOutOfRangeException(nameof(beatInterval));
            interval = beatInterval;
        }

        public void AddTap(double songTime)
        {
            Guard.Finite(songTime, nameof(songTime));
            errors.Add((songTime - Math.Round(songTime / interval) * interval) * 1000);
        }

        /// <summary>Возвращает false, если ударов мало или они слишком неровные для надёжной оценки.</summary>
        public bool TryGetLatency(out double latencyMs, out double spreadMs)
        {
            latencyMs = spreadMs = 0;
            if (errors.Count < MinTaps) return false;
            var sorted = new List<double>(errors);
            sorted.Sort();
            int n = sorted.Count;
            latencyMs = (sorted[(n - 1) / 2] + sorted[n / 2]) / 2;
            spreadMs = sorted[n * 3 / 4] - sorted[n / 4];
            return spreadMs <= MaxSpreadMs;
        }

        public static float[] ClickTrack(double interval, int beats, int beatsPerBar = 4)
        {
            var data = new float[(int)(interval * beats * SoundSynth.SampleRate)];
            for (int b = 0; b < beats; b++)
            {
                float[] click = SoundSynth.Click(b % beatsPerBar == 0);
                int start = (int)(b * interval * SoundSynth.SampleRate);
                for (int i = 0; i < click.Length && start + i < data.Length; i++) data[start + i] += click[i];
            }
            return data;
        }
    }
}
