using System;
using System.IO;
using System.Text;

namespace SymphonyVR.Core
{
    /// <summary>Программный синтез звуков инструментов. Сторонние записи не используются.</summary>
    public static class SoundSynth
    {
        public const int SampleRate = 44100;
        /// <summary>Общая громкость музыки, дБ: пьесы не нужно подкручивать при переходе от одной к другой.</summary>
        public const double MusicLoudness = -16.5;

        public static float[] Drum(string instrument) => Drum(instrument, null);

        /// <param name="gear">Купленный комплект барабанов или тарелок: меняет высоту, длительность и долю шума.</param>
        /// <param name="force">Сила удара 0..1: слабый удар не только тише, но и темнее.</param>
        public static float[] Drum(string instrument, Gear gear, double force = 1)
        {
            double tune = gear?.Tune ?? 1, hold = gear?.Length ?? 1, noise = (gear?.Noise ?? 1) * (0.35 + 0.65 * force);
            if (gear != null && gear.Electric) return Electronic(instrument, tune, hold);
            double low = 0, slow = 0, crack = 0;
            // Шум без низа: пружины малого барабана и щелчок палочки.
            double Hiss(double n, double cut) { low += cut * (n - low); return n - low; }
            double Stick(double t, double n) { crack += 0.35 * (n - crack); return crack * Math.Exp(-t * 340) * noise; }
            switch (instrument)
            {
                case InstrumentIds.Kick: // пластик, корпус и колотушка; лёгкое насыщение делает удар плотнее
                    return Render(0.5 * hold, 1, (t, n) => Math.Tanh(1.5 * (Sweep(t, 47 * tune, 170 * (0.6 + 0.4 * force), 34) * Math.Exp(-t * 8.5 / hold) + 0.22 * Math.Sin(2 * Math.PI * 83 * tune * t) * Math.Exp(-t * 19 / hold))) * 0.8 + Stick(t, n) * 1.1 + Math.Sin(2 * Math.PI * 2600 * t) * 0.1 * noise * Math.Exp(-t * 420));
                case InstrumentIds.Snare:
                    return Render(0.42 * hold, 2, (t, n) =>
                    {
                        double skin = Sweep(t, 186 * tune, 70, 45) * 0.55 * Math.Exp(-t * 21 / hold) + Math.Sin(2 * Math.PI * 332 * tune * t) * 0.24 * Math.Exp(-t * 28 / hold) + Math.Sin(2 * Math.PI * 505 * tune * t) * 0.09 * Math.Exp(-t * 42 / hold);
                        double wires = Hiss(n, 0.17) * (0.62 * Math.Exp(-t * 26 / hold) + 0.2 * Math.Exp(-t * 9.5 / hold)) * Math.Min(1, t / 0.0025);
                        return skin + wires * noise + Stick(t, n) * 0.8;
                    });
                case InstrumentIds.Tom: return Skin(0.75 * hold, 3, 99 * tune, 6.2 / hold, 0.9);
                case InstrumentIds.Floor: return Skin(1.05 * hold, 10, 67 * tune, 4.3 / hold, 0.8);
                case InstrumentIds.Ride: return Cymbal(Math.Min(2.9, 2.2 * hold), 11, 420 * tune, 34, 2.0 / hold, 0.1 * noise, 0.85, 3050 * tune);
                case InstrumentIds.HiHat: return Cymbal(0.2 * hold, 4, 2700 * tune, 26, 30 / hold, 0.75 * noise, 0.55 + 0.6 * force, 0);
                case InstrumentIds.Crash: return Cymbal(Math.Min(2.9, 2.4 * hold), 5, 330 * tune, 42, 2.1 / hold, 0.42 * noise, 0.45 + 0.5 * force, 0);
                default: throw new ArgumentException("Нет звука для инструмента " + instrument);
            }

            // Натянутый пластик: основной тон и два негармонических призвука, которые гаснут раньше.
            float[] Skin(double seconds, ulong seed, double f, double fall, double strike) => Render(seconds, seed, (t, n) =>
            {
                slow += 0.09 * (n - slow);
                return Sweep(t, f, 0.55 * f * (0.5 + 0.5 * force), 17) * Math.Exp(-t * fall) + 0.3 * Sweep(t, f * 1.59, 0.3 * f, 20) * Math.Exp(-t * fall * 2.1) + 0.14 * Math.Sin(2 * Math.PI * f * 2.14 * t) * Math.Exp(-t * fall * 3.2)
                    + slow * 0.5 * noise * Math.Exp(-t * 34) + Stick(t, n) * strike;
            });
        }

        /// <summary>
        /// Тарелка: десятки негармонических призвуков, у каждого своё затухание — верхние гаснут раньше, поэтому звон темнеет,
        /// как у настоящей. bright — доля верха, bell — частота купола, 0 — без него.
        /// </summary>
        private static float[] Cymbal(double seconds, ulong seed, double lowest, int count, double fall, double noise, double bright, double bell)
        {
            var random = new SeededRandom(seed * 17 + 3);
            var data = new float[(int)(seconds * SampleRate)];
            for (int k = 0; k <= count; k++)
            {
                bool dome = k == count;
                if (dome && bell <= 0) break;
                double place = (k + random.Next() * 0.8) / count, f = dome ? bell : lowest * Math.Pow(13500 / lowest, place);
                double gain = dome ? 0.9 : (0.35 + 0.65 * random.Next()) * (place < 0.25 ? place * 2.4 : 1) * Math.Pow(bright, place * 2.2), rate = dome ? fall * 3.4 : fall * (0.55 + 2.4 * place * place + 0.5 * random.Next());
                double w = 2 * Math.PI * f / SampleRate, twist = 2 * Math.Cos(w), start = random.Next() * 6.28, before = Math.Sin(start - w), now = Math.Sin(start), level = gain / Math.Sqrt(count), step = Math.Exp(-rate / SampleRate);
                for (int i = 0; i < data.Length; i++)
                {
                    data[i] += (float)(now * level);
                    double next = twist * now - before;
                    before = now; now = next;
                    level *= step;
                }
            }
            double low = 0, wash = 0.5 * noise, fade = Math.Exp(-fall * 1.25 / SampleRate), hit = 0.8 * noise, quick = Math.Exp(-(fall * 2 + 45) / SampleRate);
            int end = SampleRate / 50;
            for (int i = 0; i < data.Length; i++)
            {
                double n = random.Next() * 2 - 1;
                low += 0.42 * (n - low);
                data[i] = (float)((data[i] + (n - low) * (wash + hit)) * Math.Min(1, i / 30.0) * Math.Min(1, (data.Length - 1 - i) / (double)end));
                wash *= fade; hit *= quick;
            }
            return Normalize(data, 0.8f);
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

        /// <summary>
        /// Громкость на слух, дБ: низ ослаблен, верх поднят, тихие места не считаются. Упрощение ITU-R BS.1770.
        /// </summary>
        public static double Loudness(float[] data)
        {
            var blocks = new System.Collections.Generic.List<double>();
            double low = 0, smooth = 0, sum = 0, mean = 0;
            int size = SampleRate * 2 / 5, n = 0;
            foreach (float x in data)
            {
                low += 0.0142 * (x - low);
                double high = x - low;
                smooth += 0.21 * (high - smooth);
                double v = smooth + (high - smooth) * 1.58;
                sum += v * v;
                if (++n < size) continue;
                blocks.Add(sum / size); mean += sum / size;
                sum = 0; n = 0;
            }
            if (blocks.Count == 0 || mean <= 0) return -100;
            mean /= blocks.Count;
            double loud = 0; int used = 0;
            foreach (double b in blocks) if (b > mean * 0.1) { loud += b; used++; }
            return 10 * Math.Log10(loud / used);
        }

        /// <summary>Приводит пьесу к одной громкости с остальными. Редкие пики мягко скругляются, а не срезаются.</summary>
        public static float[] Master(float[] data, double target = MusicLoudness)
        {
            double now = Loudness(data);
            if (now < -60) return data;
            double gain = Math.Pow(10, (target - now) / 20);
            const double Knee = 0.66, Room = 0.27;
            for (int i = 0; i < data.Length; i++)
            {
                double v = data[i] * gain, size = Math.Abs(v);
                data[i] = (float)(size <= Knee ? v : Math.Sign(v) * (Knee + Room * Math.Tanh((size - Knee) / Room)));
            }
            return data;
        }

        /// <summary>
        /// Делает из одной дорожки две: задержанный верх складывается в левом ухе и вычитается в правом.
        /// Бас остаётся в центре, а сумма каналов равна исходному звуку. Отсчёты чередуются: левый, правый.
        /// </summary>
        public static float[] Widen(float[] mono, double width = 0.42)
        {
            const int Delay = 617; // 14 мс
            var wide = new float[mono.Length * 2];
            double low = 0;
            for (int i = 0; i < mono.Length; i++)
            {
                double late = i < Delay ? 0 : mono[i - Delay];
                low += 0.045 * (late - low);
                double side = (late - low) * width;
                wide[i * 2] = (float)Math.Max(-1, Math.Min(1, mono[i] + side));
                wide[i * 2 + 1] = (float)Math.Max(-1, Math.Min(1, mono[i] - side));
            }
            return wide;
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
