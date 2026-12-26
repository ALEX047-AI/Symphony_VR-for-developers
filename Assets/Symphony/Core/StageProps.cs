using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Обстановка сцены: усилители, микрофоны, перкуссия, рояль, арфа, кейсы, провода, цветы и задник.</summary>
    public static partial class StageModel
    {
        /// <summary>Опора предмета: координаты в метрах, лицом к игроку, поворот turn вокруг вертикали.</summary>
        private static Body Spot(double x, double y, double z, double turn = 0) => new Body { Feet = new Vec3(x, y, z), Height = 1, Turn = turn };

        /// <summary>Чем заставлена сцена. Предметы стоят в стороне от дорожек нот и от места соперника.</summary>
        private static void AddBackline(List<ModelPart> parts, string venue)
        {
            const double D = DeckHeight;
            AddBackdrop(parts, venue == "hall" ? new Vec3(0.3, 0.02, 0.045) : venue == "park" ? new Vec3(0.09, 0.05, 0.2) : new Vec3(0.03, 0.035, 0.085));
            AddCongas(parts, Spot(-1.72, 0, 1.5));
            AddSideTable(parts, Spot(1.72, 0, 1.35, 0.5));
            foreach (int side in new[] { -1, 1 })
            {
                AddCase(parts, Spot(side * 4.55, D, 1.7, side * 1.0), 1.1, 0.62, 0.6);
                AddCase(parts, Spot(side * 4.5, D + 0.62, 1.68, side * 1.15), 0.7, 0.36, 0.46);
                AddCase(parts, Spot(side * 4.75, D, 0.55, side * 1.3), 0.9, 0.95, 0.6);
            }
            AddGong(parts, Spot(-3.35, D, 1.45, -0.85));
            if (venue == "hall")
            {
                AddPiano(parts, new Vec3(-4.1, D, -1.6));
                AddHarp(parts, Spot(3.45, D, 4.15, 0.6));
                foreach ((double x, double z, double r) in new[] { (-2.75, 4.55, 0.36), (-3.45, 4.0, 0.33), (-4.0, 3.3, 0.3) }) AddTimpano(parts, Spot(x, D, z), r);
                for (int i = -4; i <= 4; i++) if (i != 0) AddFlowers(parts, i * 0.13, 5.62, i);
                return;
            }
            // Стеки за музыкантами, провода от них к инструментам и напольные мониторы.
            foreach ((double x, double z, double turn) in new[] { (-2.95, 4.35, -0.45), (2.05, 4.75, 0.25) })
            {
                AddSpeaker(parts, new Vec3(x, D, z), 0.78, 0.78, turn);
                Body top = Spot(x, D + 0.78, z, turn);
                parts.Add(Part("amp", Finish.Rubber, top.At(0, 0.13, 0), MeshData.Bevel(0.74, 0.25, 0.3, 0.02).Turned(turn)));
                parts.Add(Part("amp-panel", Finish.Gold, top.At(0, 0.17, 0.152), MeshData.Bevel(0.66, 0.08, 0.012, 0.004).Turned(turn)));
                for (int k = 0; k < 6; k++) parts.Add(Thin("amp-knob", Finish.Rubber, top.At(-0.25 + k * 0.08, 0.17, 0.158), top.At(-0.25 + k * 0.08, 0.17, 0.176), 0.014, 0.012, 8));
                parts.Add(Part("amp-light", Finish.Glow, top.At(0.27, 0.17, 0.162), MeshData.Sphere(0.012, 8, 6), null, new Vec3(1.8, 0.3, 0.2)));
            }
            AddCable(parts, new Vec3(-2.75, D, 4.1), new Vec3(-2.2, D, 3.75), new Vec3(-2.35, D, 3.2), new Vec3(-2.6, D, 3.0));
            AddCable(parts, new Vec3(2.0, D, 4.5), new Vec3(1.5, D, 4.35), new Vec3(1.2, D, 3.9), new Vec3(1.5, D, 3.62));
            AddCable(parts, new Vec3(2.3, D, 4.5), new Vec3(3.1, D, 4.1), new Vec3(3.5, D, 3.3), new Vec3(3.0, D, 2.7));
            foreach ((double x, double z, double turn) in new[] { (0.95, 2.95, 0.2), (2.05, 2.05, 0.65) }) AddMonitor(parts, Spot(x, D, z, turn + Math.PI));
            if (venue == "park")
            {
                for (int i = -5; i <= 5; i++) if (Math.Abs(i) > 1) AddFlowers(parts, i * 0.11, 5.62, i);
                foreach (int side in new[] { -1, 1 })
                    for (int k = 0; k < 2; k++) AddLantern(parts, Spot(side * (3.45 - k * 0.55), D, 4.35 + k * 0.45));
                return;
            }
            // Световые штыри вдоль края сцены и ферма между башнями.
            for (int i = -6; i <= 6; i++)
            {
                if (Math.Abs(i) < 2) continue;
                double a = i * 0.105;
                var foot = new Vec3(Math.Sin(a) * 5.55, D, Math.Cos(a) * 5.55);
                parts.Add(Part("led-foot", Finish.Rubber, foot + new Vec3(0, 0.03, 0), MeshData.Bevel(0.16, 0.06, 0.16, 0.015)));
                parts.Add(Thin("led-bar", Finish.Glow, foot + new Vec3(0, 0.08, 0), foot + new Vec3(0, 0.52 + 0.1 * (Math.Abs(i) % 2), 0), 0.014, 0.014, 6, i % 2 == 0 ? new Vec3(0.75, 0.75, 0.75) : new Vec3(1.1, 0.35, 0.9)));
            }
            List<Beam> towers = Beams("arena");
            for (int i = 0; i + 1 < towers.Count; i++) AddTruss(parts, towers[i].Position + new Vec3(0, -0.35, 0), towers[i + 1].Position + new Vec3(0, -0.35, 0));
        }

        /// <summary>Задник за спиной игрока: занавес складками и знак. На компьютере его не видно, в шлеме достаточно обернуться.</summary>
        private static void AddBackdrop(List<ModelPart> parts, Vec3 tint)
        {
            for (int i = 0; i <= 44; i++)
            {
                double a = Math.PI - 1.15 + i * 2.3 / 44, r = 5.75 - i % 2 * 0.07;
                var at = new Vec3(Math.Sin(a) * r, DeckHeight, Math.Cos(a) * r);
                parts.Add(Part("curtain", Finish.Cloth, at, MeshData.Smooth(new[,] { { 0.215, 0 }, { 0.17, 2.4 }, { 0.16, 4.6 }, { 0, 4.62 } }, 10), null, tint * (i % 2 == 0 ? 1 : 0.7)));
            }
            var logo = new Vec3(0, 2.6, -5.45);
            parts.Add(Part("emblem", Finish.Glow, logo, MeshData.Smooth(new[,] { { 0.8, -0.03 }, { 0.85, 0 }, { 0.8, 0.03 }, { 0.75, 0 }, { 0.8, -0.03 } }, 56), new Vec3(0, 0, 1)));
            foreach (int side in new[] { -1, 1 }) parts.Add(Tube("emblem", Finish.Glow, logo + new Vec3(side * 0.36, 0.42, 0), logo + new Vec3(side * 0.03, -0.46, 0), 0.032, 0.032, 8));
        }

        private static void AddCongas(List<ModelPart> parts, Body at)
        {
            for (int k = 0; k < 2; k++)
            {
                double r = k == 0 ? 0.155 : 0.14, x = k == 0 ? -0.18 : 0.17, z = k * 0.1;
                Vec3 foot = at.At(x, 0, z);
                parts.Add(Part("conga", Finish.Wood, foot, MeshData.Smooth(new[,] { { 0, 0.1 }, { 0.105, 0.1 }, { 0.12, 0.13 }, { r * 1.18, 0.46 }, { r * 1.16, 0.58 }, { r, 0.78 } }, 32), null, k == 0 ? new Vec3(1.5, 0.42, 0.2) : new Vec3(1.7, 0.95, 0.35)));
                parts.Add(Part("conga-skin", Finish.Skin, foot, MeshData.Lathe(new[,] { { r * 1.02, 0.775 }, { r, 0.79 }, { 0, 0.79 } }, 32)));
                parts.Add(Part("conga-hoop", Finish.Metal, foot, MeshData.Smooth(new[,] { { r * 1.01, 0.755 }, { r * 1.09, 0.76 }, { r * 1.09, 0.775 }, { r * 1.01, 0.78 } }, 32)));
                parts.Add(Part("conga-ring", Finish.Metal, foot, MeshData.Smooth(new[,] { { r * 1.17, 0.4 }, { r * 1.21, 0.405 }, { r * 1.21, 0.43 }, { r * 1.17, 0.435 } }, 32)));
                for (int i = 0; i < 6; i++)
                {
                    double a = i * Math.PI / 3 + 0.3, c = Math.Cos(a), s = Math.Sin(a);
                    parts.Add(Thin("conga-rod", Finish.Metal, foot + new Vec3(c * r * 1.1, 0.77, s * r * 1.1), foot + new Vec3(c * r * 1.2, 0.6, s * r * 1.2), 0.005, 0.005, 6));
                }
                for (int i = 0; i < 3; i++)
                {
                    double a = i * Math.PI * 2 / 3 + 0.5;
                    parts.Add(Thin("conga-leg", Finish.Metal, foot + new Vec3(Math.Cos(a) * r * 1.12, 0.42, Math.Sin(a) * r * 1.12), foot + new Vec3(Math.Cos(a) * r * 1.45, 0.012, Math.Sin(a) * r * 1.45), 0.009, 0.011, 8));
                }
            }
        }

        private static void AddGong(List<ModelPart> parts, Body at)
        {
            foreach (int side in new[] { -1, 1 })
            {
                parts.Add(Tube("gong-frame", Finish.Wood, at.At(side * 0.55, 0.03, 0), at.At(side * 0.55, 1.62, 0), 0.028, 0.024, 10));
                parts.Add(Tube("gong-frame", Finish.Wood, at.At(side * 0.55, 0.03, -0.28), at.At(side * 0.55, 0.03, 0.28), 0.028, 0.028, 10));
                parts.Add(Thin("gong-rope", Finish.Skin, at.At(side * 0.2, 1.6, 0), at.At(side * 0.2, 1.37, 0.01), 0.006, 0.006, 6));
            }
            parts.Add(Tube("gong-frame", Finish.Wood, at.At(-0.62, 1.62, 0), at.At(0.62, 1.62, 0), 0.028, 0.028, 10));
            Vec3 face = at.At(0, 0, 1) - at.At(0, 0, 0);
            parts.Add(Part("gong", Finish.Cymbal, at.At(0, 0.93, 0.01), MeshData.Smooth(new[,] { { 0, -0.02 }, { 0.44, -0.02 }, { 0.46, -0.03 }, { 0.465, 0 }, { 0.43, 0.02 }, { 0.17, 0.024 }, { 0.12, 0.055 }, { 0, 0.065 } }, 48), face));
        }

        private static void AddTimpano(List<ModelPart> parts, Body at, double r)
        {
            parts.Add(Part("timpano", Finish.Gold, at.At(0, 0.78, 0), MeshData.Smooth(new[,] { { 0, -0.42 }, { r * 0.45, -0.38 }, { r * 0.8, -0.26 }, { r * 0.97, -0.1 }, { r, 0 } }, 40), null, new Vec3(1.1, 0.62, 0.4)));
            parts.Add(Part("timpano-skin", Finish.Skin, at.At(0, 0.78, 0), MeshData.Lathe(new[,] { { r * 1.02, 0 }, { r, 0.012 }, { 0, 0.012 } }, 40)));
            parts.Add(Part("timpano-hoop", Finish.Metal, at.At(0, 0.78, 0), MeshData.Smooth(new[,] { { r, -0.025 }, { r * 1.07, -0.022 }, { r * 1.07, 0.008 }, { r, 0.012 } }, 40)));
            for (int i = 0; i < 4; i++)
            {
                double a = i * Math.PI / 2 + 0.4, c = Math.Cos(a), s = Math.Sin(a);
                parts.Add(Thin("timpano-leg", Finish.Metal, at.At(c * r * 1.08, 0.74, s * r * 1.08), at.At(c * r * 0.8, 0.02, s * r * 0.8), 0.013, 0.015, 8));
                parts.Add(Thin("timpano-foot", Finish.Rubber, at.At(c * r * 0.8, 0.025, s * r * 0.8), at.At(c * r * 0.9, 0.025, s * r * 0.9), 0.024, 0.024, 8));
            }
        }

        /// <summary>Концертный рояль: клавиатура обращена к -Z, крышка открыта в сторону игрока.</summary>
        private static void AddPiano(List<ModelPart> parts, Vec3 at)
        {
            var outline = new[] { (-0.75, 0.0), (0.75, 0.0), (0.75, 0.6), (0.7, 0.86), (0.5, 1.12), (0.22, 1.34), (0.0, 1.6), (-0.2, 1.78), (-0.45, 1.84), (-0.66, 1.76), (-0.75, 1.55) };
            var black = new Vec3(0.55, 0.55, 0.6);
            parts.Add(Part("piano", Finish.Rubber, at + new Vec3(0, 0.62, 0), MeshData.Prism(outline, 0.3), null, black));
            parts.Add(Part("piano-frame", Finish.Gold, at + new Vec3(0, 0.922, 0.33), MeshData.Prism(Array.ConvertAll(outline, p => (p.Item1 * 0.93, p.Item2 * 0.78)), 0.012)));
            for (int i = 0; i < 16; i++) parts.Add(Thin("piano-string", Finish.Metal, at + new Vec3(-0.62 + i * 0.08, 0.95, 0.42), at + new Vec3(-0.62 + i * 0.066, 0.95, i < 5 ? 1.6 - i * 0.02 : 1.52 - (i - 5) * 0.075), 0.0022, 0.0022, 4));
            // Крышка вращается вокруг левого края.
            const double Open = 0.62;
            parts.Add(Part("piano-lid", Finish.Rubber, at + new Vec3(-0.75, 0.96, 0.32), MeshData.Prism(Array.ConvertAll(outline, p => (p.Item1 + 0.75, p.Item2 * 0.82)), 0.025), new Vec3(-Math.Sin(Open), Math.Cos(Open), 0), black));
            parts.Add(Tube("piano-prop", Finish.Wood, at + new Vec3(0.55, 0.94, 0.75), at + new Vec3(0.3, 1.72, 0.75), 0.011, 0.011, 8));
            parts.Add(Part("piano-shelf", Finish.Rubber, at + new Vec3(0, 0.66, -0.11), MeshData.Bevel(1.5, 0.09, 0.24, 0.015), null, black));
            parts.Add(Part("piano-keys", Finish.Skin, at + new Vec3(0, 0.715, -0.11), MeshData.Bevel(1.24, 0.022, 0.15, 0.004)));
            for (int i = 0; i < 52; i++)
                if (i % 7 != 2 && i % 7 != 6) parts.Add(Part("piano-black", Finish.Rubber, at + new Vec3(-0.6 + i * 0.0236, 0.731, -0.08), MeshData.Box(0.012, 0.014, 0.09)));
            parts.Add(Part("piano-desk", Finish.Rubber, at + new Vec3(0, 1.06, 0.2), MeshData.Bevel(0.72, 0.24, 0.02, 0.006), new Vec3(0, 1, 0.25), black));
            parts.Add(Part("sheet", Finish.Skin, at + new Vec3(0, 1.07, 0.182), MeshData.Bevel(0.42, 0.2, 0.004, 0.001), new Vec3(0, 1, 0.25)));
            foreach ((double x, double z) in new[] { (-0.62, 0.12), (0.62, 0.12), (-0.42, 1.55) })
            {
                parts.Add(Part("piano-leg", Finish.Rubber, at + new Vec3(x, 0, z), MeshData.Smooth(new[,] { { 0, 0.05 }, { 0.035, 0.05 }, { 0.04, 0.12 }, { 0.055, 0.45 }, { 0.075, 0.6 }, { 0.075, 0.63 }, { 0, 0.63 } }, 16), null, black));
                parts.Add(Part("piano-wheel", Finish.Gold, at + new Vec3(x, 0.03, z), MeshData.Sphere(0.03, 10, 6)));
            }
            parts.Add(Part("bench", Finish.Rubber, at + new Vec3(0, 0.46, -0.62), MeshData.Bevel(0.74, 0.09, 0.34, 0.03)));
            foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) parts.Add(Thin("bench-leg", Finish.Wood, at + new Vec3(x * 0.32, 0.42, -0.62 + z * 0.13), at + new Vec3(x * 0.32, 0.02, -0.62 + z * 0.13), 0.02, 0.016, 8));
        }

        private static void AddHarp(List<ModelPart> parts, Body at)
        {
            Vec3 Neck(double t) => at.At(-0.42 + t * 0.78, 1.72 - 0.3 * Math.Sin(t * Math.PI) * (1 - t) - 0.36 * t, 0);
            parts.Add(Part("harp-base", Finish.Gold, at.At(0, 0.06, 0), MeshData.Bevel(1.0, 0.12, 0.36, 0.04).Turned(at.Turn)));
            parts.Add(Tube("harp-column", Finish.Gold, at.At(-0.42, 0.1, 0), at.At(-0.42, 1.72, 0), 0.034, 0.03, 16));
            parts.Add(Part("harp-crown", Finish.Gold, at.At(-0.42, 1.7, 0), MeshData.Smooth(new[,] { { 0.035, 0 }, { 0.06, 0.03 }, { 0.045, 0.07 }, { 0.065, 0.12 }, { 0.03, 0.16 }, { 0, 0.17 } }, 20)));
            parts.Add(Tube("harp-board", Finish.Wood, at.At(0.02, 0.12, 0), at.At(0.4, 1.36, 0), 0.105, 0.045, 16, new Vec3(1.7, 1.0, 0.4)));
            for (int i = 0; i < 9; i++) parts.Add(Thin("harp-neck", Finish.Gold, Neck(i / 9.0), Neck((i + 1) / 9.0), 0.028, 0.028, 10));
            for (int i = 1; i < 24; i++)
            {
                double t = i / 25.0;
                Vec3 low = at.At(0.02 + 0.36 * t - 0.06, 0.2 + 1.13 * t, 0);
                parts.Add(Thin("harp-string", Finish.Metal, low, Neck(t), 0.0022, 0.0016, 4, i % 7 == 0 ? new Vec3(1.4, 0.2, 0.15) : new Vec3(1, 1, 1)));
            }
        }

        private static void AddMusicStand(List<ModelPart> parts, Body at)
        {
            parts.Add(Part("lectern-stand", Finish.Metal, at.At(0, 0, 0), MeshData.Smooth(new[,] { { 0.17, 0 }, { 0.17, 0.014 }, { 0.02, 0.03 }, { 0.013, 0.06 }, { 0.013, 0.98 }, { 0, 0.98 } }, 24)));
            Vec3 up = at.At(0, 1, -0.55) - at.At(0, 0, 0);
            parts.Add(Part("lectern", Finish.Rubber, at.At(0, 1.05, 0), MeshData.Bevel(0.5, 0.34, 0.018, 0.005), up));
            parts.Add(Part("sheet", Finish.Skin, at.At(0, 1.06, 0.016), MeshData.Bevel(0.42, 0.28, 0.004, 0.001), up));
        }

        /// <summary>Напольный монитор: наклонная решётка смотрит на музыканта.</summary>
        private static void AddMonitor(List<ModelPart> parts, Body at)
        {
            Vec3 face = at.At(0, 0.62, 0.78) - at.At(0, 0, 0);
            parts.Add(Part("monitor", Finish.Rubber, at.At(0, 0.13, 0), MeshData.Bevel(0.5, 0.26, 0.34, 0.03).Turned(at.Turn)));
            parts.Add(Part("monitor-ring", Finish.Metal, at.At(-0.08, 0.24, 0.08), MeshData.Smooth(new[,] { { 0.125, 0 }, { 0.125, 0.02 }, { 0.11, 0.026 }, { 0.105, 0.012 } }, 28), face));
            parts.Add(Part("monitor-cone", Finish.Dark, at.At(-0.08, 0.24, 0.08), MeshData.Lathe(new[,] { { 0.11, 0.016 }, { 0.04, 0.004 }, { 0, 0.012 } }, 28), face));
        }

        /// <summary>Дорожный кейс с металлическими кромками, углами и защёлками.</summary>
        private static void AddCase(List<ModelPart> parts, Body at, double w, double h, double d)
        {
            parts.Add(Part("case", Finish.Rubber, at.At(0, h / 2, 0), MeshData.Bevel(w, h, d, 0.012).Turned(at.Turn), null, new Vec3(1.3, 1.3, 1.5)));
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                {
                    parts.Add(Thin("case-edge", Finish.Metal, at.At(x * w / 2, 0.02, z * d / 2), at.At(x * w / 2, h - 0.01, z * d / 2), 0.012, 0.012, 6));
                    foreach (double y in new[] { 0.02, h - 0.01 }) parts.Add(Part("case-corner", Finish.Metal, at.At(x * w / 2, y, z * d / 2), MeshData.Sphere(0.026, 6, 4)));
                }
            foreach (double y in new[] { 0.02, h * 0.7, h - 0.01 })
            {
                foreach (int z in new[] { -1, 1 }) parts.Add(Thin("case-edge", Finish.Metal, at.At(-w / 2, y, z * d / 2), at.At(w / 2, y, z * d / 2), 0.012, 0.012, 6));
                foreach (int x in new[] { -1, 1 }) parts.Add(Thin("case-edge", Finish.Metal, at.At(x * w / 2, y, -d / 2), at.At(x * w / 2, y, d / 2), 0.012, 0.012, 6));
            }
            foreach (int x in new[] { -1, 1 }) parts.Add(Part("case-latch", Finish.Metal, at.At(x * w * 0.28, h * 0.7, d / 2 + 0.008), MeshData.Bevel(0.09, 0.11, 0.016, 0.005).Turned(at.Turn)));
        }

        /// <summary>Столик барабанщика: вода, полотенце и запасные палочки.</summary>
        private static void AddSideTable(List<ModelPart> parts, Body at)
        {
            parts.Add(Part("table", Finish.Wood, at.At(0, 0.5, 0), MeshData.Smooth(new[,] { { 0, -0.02 }, { 0.21, -0.02 }, { 0.225, -0.01 }, { 0.225, 0.01 }, { 0.21, 0.02 }, { 0, 0.02 } }, 36)));
            parts.Add(Part("table-leg", Finish.Metal, at.At(0, 0, 0), MeshData.Smooth(new[,] { { 0.17, 0 }, { 0.17, 0.014 }, { 0.025, 0.035 }, { 0.016, 0.07 }, { 0.016, 0.48 }, { 0, 0.48 } }, 28)));
            parts.Add(Part("bottle", Finish.Metal, at.At(-0.09, 0.52, 0.03), MeshData.Smooth(new[,] { { 0, 0 }, { 0.032, 0.002 }, { 0.034, 0.02 }, { 0.034, 0.15 }, { 0.014, 0.19 }, { 0.014, 0.21 }, { 0, 0.21 } }, 20), null, new Vec3(0.35, 0.65, 0.95)));
            parts.Add(Tube("bottle-cap", Finish.Cloth, at.At(-0.09, 0.73, 0.03), at.At(-0.09, 0.745, 0.03), 0.016, 0.016, 10, new Vec3(0.1, 0.35, 0.8)));
            parts.Add(Part("towel", Finish.Cloth, at.At(0.07, 0.54, -0.06), MeshData.Bevel(0.2, 0.04, 0.13, 0.016).Turned(at.Turn + 0.3), null, new Vec3(0.75, 0.75, 0.78)));
            for (int i = 0; i < 3; i++) parts.Add(Thin("spare-stick", Finish.Wood, at.At(-0.02 + i * 0.03, 0.53, 0.14), at.At(0.0 + i * 0.045, 0.53, -0.19), 0.0075, 0.005, 8));
        }

        /// <summary>Провод по полу через заданные точки.</summary>
        private static void AddCable(List<ModelPart> parts, params Vec3[] points)
        {
            Vec3 Curve(double u) // сплайн Катмулла — Рома
            {
                int i = Math.Min(points.Length - 2, (int)u);
                double t = u - i;
                Vec3 a = points[Math.Max(0, i - 1)], b = points[i], c = points[i + 1], d = points[Math.Min(points.Length - 1, i + 2)];
                return (b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * (t * t) + (b * 3 - a - c * 3 + d) * (t * t * t)) * 0.5 + new Vec3(0, 0.01, 0);
            }
            int steps = (points.Length - 1) * 8;
            for (int i = 0; i < steps; i++) parts.Add(Thin("cable", Finish.Rubber, Curve(i * (points.Length - 1.0) / steps), Curve((i + 1) * (points.Length - 1.0) / steps), 0.009, 0.009, 6));
        }

        /// <summary>Ящик с цветами у края сцены.</summary>
        private static void AddFlowers(List<ModelPart> parts, double angle, double r, int seed)
        {
            var random = new SeededRandom((ulong)(seed + 40));
            Body at = Spot(Math.Sin(angle) * r, DeckHeight, Math.Cos(angle) * r, angle);
            parts.Add(Part("planter", Finish.Wood, at.At(0, 0.09, 0), MeshData.Bevel(0.6, 0.18, 0.2, 0.015).Turned(angle)));
            Vec3[] tones = { new Vec3(0.8, 0.1, 0.16), new Vec3(0.85, 0.75, 0.68), new Vec3(0.8, 0.42, 0.08), new Vec3(0.55, 0.16, 0.6) };
            for (int i = 0; i < 9; i++)
            {
                double x = (i - 4) * 0.062, z = (random.Next() - 0.5) * 0.12, h = 0.2 + random.Next() * 0.1;
                parts.Add(Part("bush", Finish.Cloth, at.At(x, h - 0.04, z), MeshData.Sphere(0.062, 7, 4), null, new Vec3(0.05, 0.19, 0.05) * (0.8 + random.Next() * 0.5)));
                parts.Add(Part("flower", Finish.Cloth, at.At(x, h + 0.03, z + 0.02), MeshData.Sphere(0.03, 6, 4), null, tones[(i + Math.Abs(seed)) % 4]));
            }
        }

        private static void AddLantern(List<ModelPart> parts, Body at)
        {
            parts.Add(Part("lantern", Finish.Rubber, at.At(0, 0.02, 0), MeshData.Bevel(0.2, 0.04, 0.2, 0.01)));
            parts.Add(Part("lantern", Finish.Rubber, at.At(0, 0.36, 0), MeshData.Smooth(new[,] { { 0.13, 0 }, { 0.04, 0.08 }, { 0, 0.09 } }, 4)));
            foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) parts.Add(Thin("lantern-post", Finish.Rubber, at.At(x * 0.08, 0.04, z * 0.08), at.At(x * 0.08, 0.36, z * 0.08), 0.008, 0.008, 6));
            parts.Add(Part("candle", Finish.Glow, at.At(0, 0.14, 0), MeshData.Sphere(0.045, 10, 8).Scaled(0.8, 1.7, 0.8), null, new Vec3(1.6, 0.95, 0.4)));
        }

        /// <summary>Ферма треугольного сечения с подвешенными прожекторами.</summary>
        private static void AddTruss(List<ModelPart> parts, Vec3 from, Vec3 to)
        {
            Vec3 way = (to - from).Normalized(), side = ModelPart.Cross(way, new Vec3(0, 1, 0)).Normalized() * 0.12;
            Vec3[] rails = { side, side * -1, new Vec3(0, -0.2, 0) };
            foreach (Vec3 rail in rails) parts.Add(Thin("truss", Finish.Metal, from + rail, to + rail, 0.018, 0.018, 6));
            double length = (to - from).Length;
            int bays = Math.Max(2, (int)(length / 0.42));
            for (int i = 0; i < bays; i++)
            {
                Vec3 a = from + way * (length * i / bays), b = from + way * (length * (i + 1) / bays);
                parts.Add(Thin("truss-brace", Finish.Metal, a + rails[i % 2], b + rails[2], 0.009, 0.009, 5));
                parts.Add(Thin("truss-brace", Finish.Metal, a + rails[2], b + rails[(i + 1) % 2], 0.009, 0.009, 5));
                parts.Add(Thin("truss-brace", Finish.Metal, a + rails[0], b + rails[1], 0.009, 0.009, 5));
                if (i % 2 == 0) continue;
                Vec3 lamp = a + new Vec3(0, -0.34, 0), aim = new Vec3(-lamp.X * 0.08, -0.35, -1).Normalized();
                parts.Add(Part("par", Finish.Rubber, lamp, MeshData.Smooth(new[,] { { 0, -0.12 }, { 0.05, -0.11 }, { 0.085, 0 }, { 0.09, 0.1 }, { 0.078, 0.1 } }, 14), aim));
                parts.Add(Part("par-light", Finish.Glow, lamp, MeshData.Lathe(new[,] { { 0.078, 0.085 }, { 0, 0.085 } }, 14), aim, i % 4 == 1 ? new Vec3(1, 1, 1) : new Vec3(1.3, 0.4, 1.1)));
            }
        }

        /// <summary>Микрофон на стойке: head — где капсюль, foot — опора.</summary>
        private static void AddMic(List<ModelPart> parts, Vec3 foot, Vec3 head)
        {
            double top = head.Y + 0.05 - foot.Y;
            parts.Add(Part("mic-stand", Finish.Metal, foot, MeshData.Smooth(new[,] { { 0.13, 0 }, { 0.13, 0.012 }, { 0.014, 0.022 }, { 0.01, 0.05 }, { 0.01, top }, { 0, top } }, 20)));
            Vec3 joint = foot + new Vec3(0, top, 0), way = (head - joint).Normalized();
            parts.Add(Tube("mic-boom", Finish.Metal, joint - way * 0.18, head - way * 0.1, 0.007, 0.006, 8));
            parts.Add(Tube("mic", Finish.Rubber, head - way * 0.12, head - way * 0.02, 0.011, 0.016, 12));
            parts.Add(Part("mic-head", Finish.Metal, head, MeshData.Sphere(0.026, 14, 10)));
        }
    }
}
