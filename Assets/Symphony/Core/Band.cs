using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Голоса аккомпанемента. Все звуки вычисляются, записей нет.</summary>
    public enum Timbre { Piano, SoftPiano, Strings, Brass, Flute, Accordion, Organ, Bell, Bass, Pad, Lead, Nylon, Steel, Harp }

    /// <summary>
    /// Ансамбль: ноты разных голосов сводятся в две шины. Перегруженная шина даёт электрогитару,
    /// чистая проходит через короткий зал. Результат зависит только от нот, поэтому повторяется.
    /// </summary>
    public sealed class Band
    {
        private const int Rate = SoundSynth.SampleRate, TableSize = 2048;
        private static readonly ConcurrentDictionary<(Timbre, int), float[]> Tables = new ConcurrentDictionary<(Timbre, int), float[]>();
        private readonly float[] clean, driven;
        private bool drive;
        private ulong played;

        /// <summary>Громкость исполнения в зависимости от времени, 1 — как записано. С ней ноты слегка неровные, как у живых людей.</summary>
        public Func<double, double> Expression { get; set; }

        public Band(int samples) { clean = new float[samples]; driven = new float[samples]; }

        private struct Shape
        {
            public double Attack, Decay, Release, Vibrato, Detune; // с, 1/с, с, доля частоты, доля частоты
            public Shape(double attack, double decay, double release, double vibrato = 0, double detune = 0) { Attack = attack; Decay = decay; Release = release; Vibrato = vibrato; Detune = detune; }
        }

        private static Shape ShapeOf(Timbre t)
        {
            switch (t)
            {
                case Timbre.Piano: return new Shape(0.004, 1.6, 0.18);
                case Timbre.SoftPiano: return new Shape(0.012, 1.1, 0.35, 0, 0.0009);
                case Timbre.Strings: return new Shape(0.11, 0.06, 0.28, 0.0022, 0.0022);
                case Timbre.Brass: return new Shape(0.05, 0.35, 0.12, 0.0012, 0.0008);
                case Timbre.Flute: return new Shape(0.05, 0.1, 0.12, 0.0035);
                case Timbre.Accordion: return new Shape(0.03, 0.05, 0.07, 0, 0.0035);
                case Timbre.Organ: return new Shape(0.01, 0.02, 0.05, 0.0012);
                case Timbre.Bell: return new Shape(0.002, 2.4, 0.5);
                case Timbre.Bass: return new Shape(0.008, 1.6, 0.06);
                case Timbre.Pad: return new Shape(0.5, 0.03, 0.9, 0.001, 0.0028);
                default: return new Shape(0.015, 0.7, 0.12, 0.0025, 0.0018); // Lead
            }
        }

        private static double Harmonic(Timbre t, int h)
        {
            double[] list = null;
            switch (t)
            {
                case Timbre.Piano: return Math.Pow(h, -1.5) * Math.Exp(-h / 14.0);
                case Timbre.SoftPiano: return Math.Pow(h, -2.6);
                case Timbre.Strings: return 1.0 / h * Math.Exp(-h / 8.0);
                case Timbre.Bass: return Math.Pow(h, -1.5) * Math.Exp(-h / 7.0);
                case Timbre.Pad: return Math.Pow(h, -1.4) * Math.Exp(-h / 5.0);
                case Timbre.Lead: return 1.0 / h * Math.Exp(-h / 12.0);
                case Timbre.Brass: list = new[] { 1, 0.95, 0.75, 0.55, 0.36, 0.22, 0.13, 0.07 }; break;
                case Timbre.Flute: list = new[] { 1, 0.26, 0.09, 0.03 }; break;
                case Timbre.Accordion: list = new[] { 1, 0.5, 0.55, 0.25, 0.3, 0.14, 0.16, 0.08, 0.09 }; break;
                case Timbre.Organ: list = new[] { 1, 0.7, 0.45, 0.32, 0, 0.18, 0, 0.14 }; break;
                case Timbre.Bell: list = new[] { 1, 0.05, 0.12, 0.38, 0, 0.1, 0, 0, 0.07 }; break;
            }
            return list != null && h <= list.Length ? list[h - 1] : 0;
        }

        private static float[] Table(Timbre t, double frequency)
        {
            int top = Math.Max(1, Math.Min(24, (int)(Rate * 0.42 / frequency)));
            return Tables.GetOrAdd((t, top), key =>
            {
                var table = new float[TableSize + 1];
                double peak = 0;
                for (int i = 0; i < TableSize; i++)
                {
                    double v = 0;
                    for (int h = 1; h <= key.Item2; h++) v += Harmonic(key.Item1, h) * Math.Sin(2 * Math.PI * h * i / TableSize);
                    table[i] = (float)v;
                    peak = Math.Max(peak, Math.Abs(v));
                }
                for (int i = 0; i < TableSize; i++) table[i] /= (float)peak;
                table[TableSize] = table[0];
                return table;
            });
        }

        /// <summary>Ноты внутри действия уходят на перегруженную шину.</summary>
        public void Distorted(Action play) { drive = true; play(); drive = false; }

        public void Play(Timbre timbre, double start, double length, int midi, double gain)
        {
            if (length <= 0 || start < 0) return;
            float[] data = drive ? driven : clean;
            if (Expression != null)
            {
                var hand = new SeededRandom(played++ * 7919 + (ulong)midi);
                gain *= Expression(start) * (0.93 + 0.14 * hand.Next());
                if (start > 0.02) start += (hand.Next() - 0.5) * 0.008; // до 4 мс: слышно живое исполнение, но не ошибка
            }
            double f = 440 * Math.Pow(2, (midi - 69) / 12.0);
            if (timbre == Timbre.Nylon || timbre == Timbre.Steel || timbre == Timbre.Harp) { Pluck(data, timbre, start, length, f, gain, midi); return; }
            Shape s = ShapeOf(timbre);
            bool blown = timbre == Timbre.Brass, bowed = timbre == Timbre.Strings, breath = timbre == Timbre.Flute;
            float[] table = Table(timbre, f), dull = timbre == Timbre.Piano || blown ? Table(Timbre.SoftPiano, f) : null;
            var air = new SeededRandom((ulong)midi * 101 + (ulong)(start * 1000));
            double third = 0.67, own = air.Next() * 6.28, puff = 0, chest = Math.Min(1, 0.45 + gain * 4);
            int from = (int)(start * Rate), count = Math.Min(data.Length - from, (int)((length + s.Release) * Rate));
            double fall = Math.Exp(-s.Decay * (0.6 + f / 600) / Rate), level = gain, quick = 1, quickFall = Math.Exp(-5.0 / Rate);
            double phase = 0, second = 0.31, step = f * TableSize / Rate, held = length * Rate, release = s.Release * Rate, attack = Math.Min(s.Attack, length * 0.4) * Rate;
            for (int i = 0; i < count; i++)
            {
                // Вибрато появляется не сразу и у каждой ноты начинается со своего места.
                double bend = s.Vibrato > 0 && i > 0.12 * Rate ? 1 + s.Vibrato * Math.Min(1, (i - 0.12 * Rate) / (0.25 * Rate)) * Math.Sin(2 * Math.PI * 5.4 * i / Rate + own) : 1;
                phase += step * bend * (1 + s.Detune);
                while (phase >= TableSize) phase -= TableSize;
                double v = Read(table, phase);
                if (s.Detune > 0)
                {
                    second += step * bend * (1 - s.Detune);
                    while (second >= TableSize) second -= TableSize;
                    v = (v + Read(table, second)) * 0.62;
                }
                if (bowed) // третий пульт играет чуть в стороне: слышна группа, а не один инструмент
                {
                    third += step * (1 + s.Detune * 1.9 * Math.Sin(own + 2 * Math.PI * 4.7 * i / Rate));
                    while (third >= TableSize) third -= TableSize;
                    v = (v + Read(table, third) * 0.62) * 0.8;
                }
                else if (breath) { puff += 0.3 * (air.Next() * 2 - 1 - puff); v += puff * (0.05 + 0.25 * Math.Exp(-i * 22.0 / Rate)); } // дыхание слышнее в начале
                if (blown) { double open = chest * (1 - Math.Exp(-i * 26.0 / Rate)); v = Read(dull, phase) * (1 - open) + v * open; } // медь раскрывается: сначала глухо, затем ярко
                else if (dull != null) { v = v * quick + Read(dull, phase) * (1 - quick * 0.6); quick *= quickFall; } // верхние обертоны рояля гаснут первыми
                double end = i < held ? 1 : 1 - (i - held) / release;
                data[from + i] += (float)(v * level * Math.Min(1, i / attack) * end * end);
                level *= fall;
            }
        }

        private static double Read(float[] table, double at)
        {
            int i = (int)at;
            return table[i] + (table[i + 1] - table[i]) * (at - i);
        }

        // Щипок струны: шум в линии задержки, который сглаживается при каждом обороте (алгоритм Карплуса — Стронга).
        private static void Pluck(float[] data, Timbre timbre, double start, double length, double f, double gain, int midi)
        {
            double damp = timbre == Timbre.Steel ? 0.9985 : timbre == Timbre.Harp ? 0.9975 : 0.996, period = Rate / f - 0.5;
            int size = Math.Max(2, (int)period);
            double part = period - size;
            var line = new double[size + 1];
            var random = new SeededRandom((ulong)midi * 31 + (ulong)timbre);
            double soft = 0, tone = timbre == Timbre.Nylon ? 0.35 : timbre == Timbre.Harp ? 0.45 : 0.75, mean = 0;
            for (int i = 0; i <= size; i++) { soft += tone * (random.Next() * 2 - 1 - soft); line[i] = soft; mean += soft / (size + 1); }
            for (int i = 0; i <= size; i++) line[i] -= mean;
            int from = (int)(start * Rate), release = Rate / 12, count = Math.Min(data.Length - from, (int)(length * Rate) + release), at = 0;
            double last = 0, ready = 0;
            for (int i = 0; i < count; i++)
            {
                int next = at + 1 > size ? 0 : at + 1;
                double v = line[at] + (line[next] - line[at]) * (1 - part), smooth = (v + last) * 0.5 * damp;
                last = v;
                line[at] = smooth;
                at = next;
                ready += 0.4 * (v - ready);
                double end = i < count - release ? 1 : (count - i) / (double)release;
                data[from + i] += (float)(ready * gain * 1.9 * end);
            }
        }

        /// <param name="room">Доля отзвука зала, 0..1.</param>
        public float[] Mix(double room, double driveGain = 0)
        {
            if (driveGain > 0)
            {
                double low = 0;
                for (int i = 0; i < clean.Length; i++)
                {
                    low += 0.42 * (Math.Tanh(driven[i] * driveGain) - low); // динамик срезает верх
                    clean[i] += (float)(low * 0.34);
                }
            }
            if (room > 0) Reverb(room);
            return clean;
        }

        private void Reverb(double room)
        {
            var wet = new float[clean.Length];
            foreach ((int delay, double back) in new[] { (1557, 0.8), (1617, 0.79), (1491, 0.81), (1422, 0.82) })
            {
                var line = new double[delay];
                double dull = 0;
                for (int i = 0, k = 0; i < clean.Length; i++)
                {
                    double v = line[k];
                    dull += 0.6 * (v - dull);
                    line[k] = clean[i] + dull * back;
                    wet[i] += (float)(v * 0.25);
                    if (++k == delay) k = 0;
                }
            }
            foreach (int delay in new[] { 225, 556 })
            {
                var line = new double[delay];
                for (int i = 0, k = 0; i < wet.Length; i++)
                {
                    double v = line[k], x = wet[i];
                    line[k] = x + v * 0.5;
                    wet[i] = (float)(v - x * 0.5);
                    if (++k == delay) k = 0;
                }
            }
            for (int i = 0; i < clean.Length; i++) clean[i] += (float)(wet[i] * room);
        }
    }

    /// <summary>Спокойная музыка меню: редкие ноты над медленными аккордами, без ударных. У каждого номера своё настроение.</summary>
    public static class MenuMusic
    {
        public const double Seconds = 72;
        public static readonly int Moods = 6;

        public static float[] Render(int number)
        {
            var random = new SeededRandom((ulong)Math.Max(0, number) * 131 + 5);
            var band = new Band((int)(Seconds * SoundSynth.SampleRate));
            int mood = ((number % Moods) + Moods) % Moods, tonic = 45 + (int)(random.Next() * 8);
            int[][] roads = { new[] { 0, 5, 9, 7 }, new[] { 0, 9, 5, 2 }, new[] { 0, 4, 5, 0 }, new[] { 0, 7, 5, 9 }, new[] { 0, 2, 5, 0 }, new[] { 0, 5, 0, 7 } };
            Timbre[] voices = { Timbre.SoftPiano, Timbre.Harp, Timbre.Nylon, Timbre.Bell, Timbre.Flute, Timbre.SoftPiano };
            Timbre bed = mood == 1 || mood == 4 ? Timbre.Strings : Timbre.Pad;
            int[] scale = { 0, 2, 4, 7, 9 };
            double chord = Seconds / 12, step = chord / 8;
            int place = 5 + (int)(random.Next() * 4);
            for (int c = 0; c < 12; c++)
            {
                int degree = roads[mood][c % 4], root = tonic + (degree > 6 ? degree - 12 : degree);
                bool minor = degree == 2 || degree == 4 || degree == 9;
                double at = c * chord, length = c == 11 ? chord - 1.6 : chord;
                foreach (int note in new[] { 0, 7, 12 + (minor ? 3 : 4), 19 }) band.Play(bed, at, length, root + note, 0.05);
                band.Play(Timbre.SoftPiano, at, length, root - 12, 0.1);
                if (c == 11) break;
                for (int s = 0; s < 8; s++)
                {
                    // Пауз больше, чем нот: музыка не должна мешать читать меню.
                    if (random.Next() > (s % 4 == 0 ? 0.62 : 0.27)) continue;
                    place = Math.Max(2, Math.Min(12, place + (int)(random.Next() * 5) - 2));
                    int note = tonic + 12 + scale[place % 5] + 12 * (place / 5);
                    band.Play(voices[mood], at + s * step + 0.02, step * (2 + random.Next() * 2), note, 0.1 + random.Next() * 0.05);
                }
            }
            return SoundSynth.Master(band.Mix(0.55), -21);
        }
    }
}
