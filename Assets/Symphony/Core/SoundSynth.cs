using System;
using System.IO;
using System.Text;

namespace SymphonyVR.Core
{
    /// <summary>Программный синтез звуков инструментов. Сторонние записи не используются.</summary>
    public static class SoundSynth
    {
        public const int SampleRate = 44100;

        public static float[] Drum(string instrument) => Drum(instrument, null);

        /// <param name="gear">Купленный комплект барабанов или тарелок: меняет высоту, длительность и долю шума.</param>
        public static float[] Drum(string instrument, Gear gear)
        {
            double tune = gear?.Tune ?? 1, hold = gear?.Length ?? 1, noise = gear?.Noise ?? 1;
            if (gear != null && gear.Electric) return Electronic(instrument, tune, hold);
            switch (instrument)
            {
                case InstrumentIds.Kick: return Render(0.45 * hold, 1, (t, n) => Sweep(t, 48 * tune, 150, 28) * Math.Exp(-t * 9 / hold) + n * 0.25 * noise * Math.Exp(-t * 220));
                case InstrumentIds.Snare: return Render(0.32 * hold, 2, (t, n) => Sweep(t, 185 * tune, 60, 40) * 0.55 * Math.Exp(-t * 22 / hold) + n * 0.7 * noise * Math.Exp(-t * 17 / hold));
                case InstrumentIds.Tom: return Render(0.55 * hold, 3, (t, n) => Sweep(t, 98 * tune, 60, 16) * Math.Exp(-t * 7 / hold) + n * 0.12 * noise * Math.Exp(-t * 90));
                case InstrumentIds.Floor: return Render(0.8 * hold, 10, (t, n) => Sweep(t, 66 * tune, 48, 13) * Math.Exp(-t * 4.8 / hold) + n * 0.1 * noise * Math.Exp(-t * 80));
                case InstrumentIds.Ride: return HighPass(Render(1.6 * hold, 11, (t, n) => Metal(t * 0.83 * tune) * (0.55 * Math.Exp(-t * 16) + 0.3 * Math.Exp(-t * 2.6 / hold)) + n * 0.12 * Math.Exp(-t * 3 / hold) + Math.Sin(2 * Math.PI * 3120 * tune * t) * 0.4 * Math.Exp(-t * 9)));
                case InstrumentIds.HiHat: return HighPass(Render(0.14 * hold, 4, (t, n) => (n * 0.7 + Metal(t * tune) * 0.4) * Math.Exp(-t * 38 / hold)));
                case InstrumentIds.Crash: return HighPass(Render(1.8 * hold, 5, (t, n) => (n * 0.6 + Metal(t * 0.7 * tune) * 0.45) * Math.Exp(-t * 2.6 / hold)));
                default: throw new ArgumentException("Нет звука для инструмента " + instrument);
            }
        }

        // Электронная установка: чистые тоны с быстрым падением высоты и короткий шум.
        private static float[] Electronic(string instrument, double tune, double hold)
        {
            switch (instrument)
            {
                case InstrumentIds.Kick: return Render(0.7 * hold, 21, (t, n) => Sweep(t, 43 * tune, 210, 32) * Math.Exp(-t * 5.5 / hold));
                case InstrumentIds.Snare: return Render(0.26 * hold, 22, (t, n) => (Math.Sin(2 * Math.PI * 196 * tune * t) + Math.Sin(2 * Math.PI * 332 * tune * t)) * 0.3 * Math.Exp(-t * 30 / hold) + n * 0.6 * Math.Exp(-t * 20 / hold));
                case InstrumentIds.Tom: return Render(0.5 * hold, 23, (t, n) => Sweep(t, 120 * tune, 180, 11) * Math.Exp(-t * 8 / hold));
                case InstrumentIds.Floor: return Render(0.65 * hold, 24, (t, n) => Sweep(t, 74 * tune, 130, 10) * Math.Exp(-t * 6.5 / hold));
                case InstrumentIds.HiHat: return HighPass(Render(0.12 * hold, 25, (t, n) => Metal(t * tune) * Math.Exp(-t * 42 / hold)));
                case InstrumentIds.Ride: return HighPass(Render(0.9 * hold, 26, (t, n) => Metal(t * 0.6 * tune) * Math.Exp(-t * 7 / hold)));
                case InstrumentIds.Crash: return HighPass(Render(1.7 * hold, 27, (t, n) => (n * 0.5 + Metal(t * 0.9 * tune) * 0.6) * Math.Exp(-t * 3.4 / hold)));
                default: throw new ArgumentException("Нет звука для инструмента " + instrument);
            }
        }

        public static float[] Click(bool accent) =>
            Render(0.05, 6, (t, n) => Math.Sin(2 * Math.PI * (accent ? 1760 : 1175) * t) * Math.Exp(-t * 90) * 0.7);

        /// <summary>Короткий звук интерфейса: переход по строкам или нажатие.</summary>
        public static float[] Ui(bool press) => press
            ? Render(0.16, 7, (t, n) => (Math.Sin(2 * Math.PI * 880 * t) * 0.5 + Math.Sin(2 * Math.PI * 1318.5 * Math.Max(0, t - 0.035)) * 0.6) * Math.Exp(-t * 30))
            : Render(0.05, 8, (t, n) => (Math.Sin(2 * Math.PI * 1480 * t) * 0.7 + n * 0.08) * Math.Exp(-t * 95));

        /// <summary>Аплодисменты: сотни отдельных хлопков разной высоты, которые сгущаются и редеют.</summary>
        public static float[] Applause(double seconds)
        {
            var random = new SeededRandom(9);
            var data = new float[(int)(seconds * SampleRate)];
            int claps = (int)(seconds * 230);
            for (int c = 0; c < claps; c++)
            {
                double at = random.Next(), level = Math.Min(1, at * 7) * Math.Pow(1 - at, 1.3) * (0.25 + 0.75 * random.Next());
                double smooth = 0.25 + random.Next() * 0.45, decay = 120 + random.Next() * 160, low = 0, band = 0;
                int start = (int)(at * (data.Length - 1500));
                for (int i = 0; i < 1400; i++)
                {
                    // Полосовой шум: у каждой пары ладоней своя высота.
                    low += smooth * (random.Next() * 2 - 1 - low);
                    band += 0.08 * (low - band);
                    data[start + i] += (float)((low - band) * level * Math.Exp(-i * decay / SampleRate) * Math.Min(1, i / 12.0));
                }
            }
            return Normalize(data, 0.8f);
        }

        // Частота плавно падает от (low + extra) к low; фаза — интеграл частоты.
        private static double Sweep(double t, double low, double extra, double rate) =>
            Math.Sin(2 * Math.PI * (low * t + extra * (1 - Math.Exp(-rate * t)) / rate));

        private static double Metal(double t)
        {
            double sum = 0;
            foreach (double f in new[] { 2050.0, 3070, 4110, 5430, 6790, 8210 }) sum += Math.Sign(Math.Sin(2 * Math.PI * f * t));
            return sum / 6;
        }

        internal static float[] Render(double seconds, ulong seed, Func<double, double, double> voice)
        {
            var random = new SeededRandom(seed);
            var data = new float[(int)(seconds * SampleRate)];
            int fade = SampleRate / 100;
            for (int i = 0; i < data.Length; i++)
            {
                double end = Math.Min(1, (data.Length - 1 - i) / (double)fade); // без щелчка в конце
                data[i] = (float)(voice((double)i / SampleRate, random.Next() * 2 - 1) * end);
            }
            return Normalize(data, 0.9f);
        }

        private static float[] HighPass(float[] x)
        {
            var y = new float[x.Length];
            for (int i = 1; i < x.Length; i++) y[i] = 0.55f * (y[i - 1] + x[i] - x[i - 1]);
            return Normalize(y, 0.8f);
        }

        internal static float[] Normalize(float[] data, float peak)
        {
            float max = 0;
            foreach (float v in data) max = Math.Max(max, Math.Abs(v));
            if (max > 0) for (int i = 0; i < data.Length; i++) data[i] *= peak / max;
            return data;
        }

        public static void WriteWav(Stream stream, float[] mono)
        {
            using (var w = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + mono.Length * 2);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(SampleRate); w.Write(SampleRate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(mono.Length * 2);
                foreach (float v in mono) w.Write((short)Math.Round(Math.Max(-1f, Math.Min(1f, v)) * 32767));
            }
        }
    }
}
