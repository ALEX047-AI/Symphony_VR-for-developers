using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Комната звукозаписи: зал с микрофонами, окно аппаратной, пульт и звукорежиссёр за ним.</summary>
    public static partial class StageModel
    {
        private const double GlassZ = 3.8, BoothFloor = 0.25;

        /// <summary>Место надписи «Запись» над окном; лампа вокруг неё состоит из деталей с именем rec-lamp.</summary>
        public static readonly Vec3 RecordSign = new Vec3(0, 2.63, GlassZ - 0.13);

        private static List<ModelPart> ControlRoom()
        {
            var parts = new List<ModelPart>();
            Vec3 plaster = new Vec3(0.17, 0.13, 0.11), oak = new Vec3(1.5, 0.95, 0.5), night = new Vec3(0.07, 0.08, 0.11);
            void Wall(string name, double x, double y, double z, double w, double h, double d, Vec3 tint, Finish finish = Finish.Cloth) =>
                parts.Add(Part(name, finish, new Vec3(x, y, z), MeshData.Box(w, h, d), null, tint));

            // Зал: пол, стены вокруг окна, потолок со звуковыми панелями.
            Wall("floor", 0, -0.03, 0.4, 7.2, 0.06, 7.0, new Vec3(1, 1, 1), Finish.Parquet);
            AddRug(parts);
            foreach (int side in new[] { -1, 1 })
            {
                Wall("wall-front", side * 2.8, 1.6, GlassZ + 0.05, 1.7, 3.3, 0.1, plaster);
                Wall("wall-side", side * 3.6, 1.6, 0.4, 0.1, 3.3, 7.0, plaster);
            }
            Wall("wall-low", 0, 0.45, GlassZ + 0.05, 3.9, 0.96, 0.1, plaster);
            Wall("wall-high", 0, 2.83, GlassZ + 0.05, 3.9, 0.86, 0.1, plaster);
            Wall("wall-back", 0, 1.6, -3.05, 7.2, 3.3, 0.1, plaster);
            Wall("ceiling", 0, 3.28, 0.4, 7.2, 0.06, 7.0, new Vec3(0.08, 0.08, 0.09));
            for (int i = 0; i < 3; i++)
            {
                double z = 2.55 - i * 1.7;
                parts.Add(Part("cloud", Finish.Cloth, new Vec3(0, 3.02, z), MeshData.Bevel(3.6, 0.1, 1.15, 0.03), null, new Vec3(0.3, 0.26, 0.22)));
                foreach (int side in new[] { -1, 1 }) parts.Add(Part("cloud-light", Finish.Glow, new Vec3(side * 1.86, 3.05, z), MeshData.Bevel(0.03, 0.03, 1.1, 0.006), null, new Vec3(1.2, 0.8, 0.45)));
            }
            // Деревянные рейки разной глубины рассеивают звук.
            var random = new SeededRandom(61);
            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < 26; i++)
                {
                    double depth = 0.04 + Math.Floor(random.Next() * 4) * 0.035, z = 3.55 - i * 0.24;
                    parts.Add(Part("slat", Finish.Wood, new Vec3(side * (3.55 - depth / 2), 1.62, z), MeshData.Bevel(depth, 2.5, 0.15, 0.008), null, oak * (0.75 + random.Next() * 0.4)));
                }
            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < 5; i++) parts.Add(Part("panel", Finish.Cloth, new Vec3(side * (2.15 + i * 0.27), 1.75, GlassZ - 0.03), MeshData.Bevel(0.24, 2.0, 0.08, 0.02), null, i % 2 == 0 ? new Vec3(0.2, 0.09, 0.07) : new Vec3(0.12, 0.1, 0.1)));
            parts.Add(Part("skirting", Finish.Wood, new Vec3(0, 0.07, GlassZ - 0.02), MeshData.Bevel(7.1, 0.14, 0.03, 0.008)));

            // Окно аппаратной и табло над ним.
            foreach (double y in new[] { 0.93, 2.4 }) parts.Add(Part("window-frame", Finish.Wood, new Vec3(0, y, GlassZ), MeshData.Bevel(4.1, 0.09, 0.2, 0.02)));
            foreach (double x in new[] { -2.0, 2.0 }) parts.Add(Part("window-frame", Finish.Wood, new Vec3(x, 1.66, GlassZ), MeshData.Bevel(0.09, 1.52, 0.2, 0.02)));
            parts.Add(Part("sign-case", Finish.Rubber, RecordSign + new Vec3(0, 0, 0.05), MeshData.Bevel(1.0, 0.26, 0.09, 0.02)));
            Vec3 a = RecordSign + new Vec3(-0.46, 0.1, 0), b = RecordSign + new Vec3(0.46, 0.1, 0), c = RecordSign + new Vec3(0.46, -0.1, 0), d = RecordSign + new Vec3(-0.46, -0.1, 0);
            foreach ((Vec3 from, Vec3 to) in new[] { (a, b), (b, c), (c, d), (d, a) }) parts.Add(Thin("rec-lamp", Finish.Glow, from, to, 0.009, 0.009, 8));

            AddBooth(parts, night);
            AddLiveRoom(parts);
            return parts;
        }

        /// <summary>Аппаратная за стеклом: пульт, мониторы, стойки с приборами, полка с плёнками.</summary>
        private static void AddBooth(List<ModelPart> parts, Vec3 night)
        {
            const double F = BoothFloor;
            parts.Add(Part("booth-floor", Finish.Cloth, new Vec3(0, F, 5.3), MeshData.Box(4.8, 0.06, 2.9), null, new Vec3(0.09, 0.05, 0.05)));
            parts.Add(Part("booth-wall", Finish.Cloth, new Vec3(0, 1.8, 6.75), MeshData.Box(4.8, 3.2, 0.1), null, new Vec3(0.2, 0.12, 0.09)));
            foreach (int side in new[] { -1, 1 }) parts.Add(Part("booth-wall", Finish.Cloth, new Vec3(side * 2.4, 1.8, 5.3), MeshData.Box(0.1, 3.2, 2.9), null, night * 2));
            parts.Add(Part("booth-ceiling", Finish.Cloth, new Vec3(0, 3.2, 5.3), MeshData.Box(4.8, 0.06, 2.9), null, night));
            parts.Add(Part("booth-light", Finish.Glow, new Vec3(0, 2.86, 6.66), MeshData.Bevel(4.4, 0.03, 0.03, 0.006), null, new Vec3(1.3, 0.75, 0.35)));
            // Пульт: корпус, фейдеры, ручки и полоса индикаторов, которую видно из зала.
            var up = new Vec3(0, 1, -0.22);
            parts.Add(Part("console", Finish.Wood, new Vec3(0, F + 0.4, 4.62), MeshData.Bevel(2.7, 0.8, 0.5, 0.03)));
            parts.Add(Part("console-desk", Finish.Rubber, new Vec3(0, F + 0.86, 4.66), MeshData.Bevel(2.6, 0.08, 0.72, 0.015), up));
            parts.Add(Part("console-meters", Finish.Rubber, new Vec3(0, F + 0.93, 4.36), MeshData.Bevel(2.5, 0.16, 0.07, 0.015)));
            for (int i = 0; i < 24; i++)
            {
                double x = (i - 11.5) * 0.1;
                var desk = new Vec3(x, F + 0.905, 4.66);
                parts.Add(Part("fader", Finish.Metal, desk + new Vec3(0, 0.03 + i * 7 % 5 * 0.002, 0.1 + i * 7 % 5 * 0.02), MeshData.Bevel(0.02, 0.018, 0.034, 0.004), up));
                for (int k = 0; k < 3; k++) parts.Add(Thin("knob", Finish.Metal, desk + new Vec3(0, -0.015, -0.05 - k * 0.06), desk + new Vec3(0, 0.005, -0.055 - k * 0.06), 0.011, 0.009, 6));
                for (int k = 0; k < 2 + i * 5 % 4; k++) parts.Add(Part("meter", Finish.Glow, new Vec3(x, F + 0.885 + k * 0.024, 4.322), MeshData.Box(0.05, 0.015, 0.006), null, k < 3 ? new Vec3(0.35, 1.3, 0.5) : new Vec3(1.5, 0.75, 0.2)));
            }
            foreach (int side in new[] { -1, 1 })
            {
                AddSpeaker(parts, new Vec3(side * 0.98, F + 0.95, 4.72), 0.26, 0.4, side * 0.35 + Math.PI); // мониторы обращены к звукорежиссёру
                for (int k = 0; k < 9; k++) // стойки с приборами
                {
                    double y = F + 0.35 + k * 0.17;
                    parts.Add(Part("rack", Finish.Rubber, new Vec3(side * 1.95, y, 6.3), MeshData.Bevel(0.62, 0.155, 0.5, 0.008), null, new Vec3(1.6, 1.6, 1.8)));
                    for (int i = 0; i < 7; i++)
                        parts.Add(i < 3 + k % 3 ? Thin("rack-knob", Finish.Metal, new Vec3(side * 1.95 - 0.22 + i * 0.07, y, 6.05), new Vec3(side * 1.95 - 0.22 + i * 0.07, y, 6.03), 0.015, 0.012, 6)
                            : Part("rack-light", Finish.Glow, new Vec3(side * 1.95 - 0.22 + i * 0.07, y, 6.045), MeshData.Sphere(0.011, 6, 4), null, (i + k) % 3 == 0 ? new Vec3(1.6, 0.4, 0.2) : new Vec3(0.4, 1.3, 0.6)));
                }
            }
            // Полка с коробками плёнок и пластинками, экран с волной.
            for (int row = 0; row < 2; row++)
            {
                parts.Add(Part("shelf", Finish.Wood, new Vec3(-0.75, F + 1.35 + row * 0.42, 6.55), MeshData.Bevel(1.5, 0.035, 0.28, 0.006)));
                for (int i = 0; i < 17; i++)
                    parts.Add(Part("tape", Finish.Cloth, new Vec3(-1.42 + i * 0.083, F + 1.51 + row * 0.42, 6.55), MeshData.Bevel(0.066, 0.26 + i * 3 % 4 * 0.012, 0.22, 0.006), null,
                        new[] { new Vec3(0.45, 0.12, 0.08), new Vec3(0.1, 0.2, 0.32), new Vec3(0.5, 0.42, 0.3), new Vec3(0.12, 0.12, 0.13), new Vec3(0.42, 0.27, 0.07) }[(i * 3 + row) % 5]));
            }
            parts.Add(Part("booth-screen", Finish.Rubber, new Vec3(0.85, F + 1.62, 6.62), MeshData.Bevel(1.3, 0.74, 0.05, 0.015)));
            var wave = new SeededRandom(5);
            for (int i = 0; i < 40; i++)
                parts.Add(Part("wave", Finish.Glow, new Vec3(0.85 + (i - 19.5) * 0.029, F + 1.62, 6.59), MeshData.Box(0.013, 0.05 + 0.5 * wave.Next() * (0.35 + 0.65 * Math.Abs(Math.Sin(i * 0.27))), 0.006), null, new Vec3(0.4, 0.9, 1.2)));
        }

        /// <summary>Зал: микрофоны над установкой и у голоса, пианино, гитары, ширмы, растение и провода.</summary>
        private static void AddLiveRoom(List<ModelPart> parts)
        {
            AddMic(parts, new Vec3(-1.12, 0, 1.45), new Vec3(-0.5, 1.72, 1.15));
            AddMic(parts, new Vec3(1.12, 0, 1.5), new Vec3(0.55, 1.68, 1.15));
            AddMic(parts, new Vec3(0.42, 0, 1.75), new Vec3(0.08, 0.36, 1.42));
            foreach (Vec3 end in new[] { new Vec3(-1.12, 0, 1.45), new Vec3(1.12, 0, 1.5), new Vec3(0.42, 0, 1.75) })
                AddCable(parts, end, new Vec3(end.X * 1.2, 0, 2.3), new Vec3(end.X * 0.6 + 0.5, 0, 3.0), new Vec3(0.9 + end.X * 0.08, 0, 3.7));
            parts.Add(Part("stage-box", Finish.Metal, new Vec3(0.9, 0.12, 3.68), MeshData.Bevel(0.4, 0.22, 0.08, 0.012), null, new Vec3(0.4, 0.4, 0.45)));

            // Место вокалиста: большой микрофон в подвесе, поп-фильтр, пюпитр и наушники.
            Vec3 voice = new Vec3(-2.3, 1.5, 2.55);
            parts.Add(Part("mic-stand", Finish.Metal, new Vec3(voice.X - 0.3, 0, voice.Z), MeshData.Smooth(new[,] { { 0.17, 0 }, { 0.17, 0.016 }, { 0.018, 0.03 }, { 0.013, 0.06 }, { 0.013, 1.75 }, { 0, 1.75 } }, 20)));
            parts.Add(Tube("mic-boom", Finish.Metal, new Vec3(voice.X - 0.3, 1.73, voice.Z), voice + new Vec3(0, 0.23, 0), 0.01, 0.008, 8));
            parts.Add(Tube("mic-boom", Finish.Metal, voice + new Vec3(0, 0.23, 0), voice + new Vec3(0, 0.12, 0), 0.006, 0.006, 6));
            parts.Add(Part("studio-mic", Finish.Metal, voice, MeshData.Smooth(new[,] { { 0, -0.11 }, { 0.026, -0.105 }, { 0.029, -0.02 }, { 0.029, 0.0 } }, 20), null, new Vec3(0.5, 0.5, 0.55)));
            parts.Add(Part("studio-mic", Finish.Gold, voice, MeshData.Smooth(new[,] { { 0.029, 0 }, { 0.031, 0.01 }, { 0.031, 0.07 }, { 0.018, 0.095 }, { 0, 0.1 } }, 20)));
            for (int i = 0; i < 2; i++) parts.Add(Part("shock-mount", Finish.Rubber, voice + new Vec3(0, -0.02 - i * 0.06, 0), MeshData.Smooth(new[,] { { 0.062, -0.004 }, { 0.067, 0 }, { 0.062, 0.004 }, { 0.057, 0 }, { 0.062, -0.004 } }, 24)));
            parts.Add(Part("pop-filter", Finish.Rubber, voice + new Vec3(0.05, 0.04, -0.16), MeshData.Smooth(new[,] { { 0.075, -0.005 }, { 0.08, 0 }, { 0.075, 0.005 }, { 0.07, 0 }, { 0.075, -0.005 } }, 28), new Vec3(-0.25, 0, 1)));
            AddMusicStand(parts, Spot(-1.95, 0, 2.05, Math.PI + 0.6));

            // Пианино у правой стены с лампой.
            Body piano = Spot(3.05, 0, 1.9, Math.PI / 2);
            MeshData Box(double w, double h, double d) => MeshData.Bevel(w, h, d, 0.015).Turned(piano.Turn);
            var walnut = new Vec3(0.75, 0.42, 0.25);
            parts.Add(Part("upright", Finish.Wood, piano.At(0, 0.64, 0), Box(1.45, 1.26, 0.32), null, walnut));
            parts.Add(Part("upright-lid", Finish.Wood, piano.At(0, 1.285, 0.01), Box(1.5, 0.035, 0.38), null, walnut));
            parts.Add(Part("upright-shelf", Finish.Wood, piano.At(0, 0.68, 0.26), Box(1.42, 0.09, 0.26), null, walnut));
            parts.Add(Part("upright-keys", Finish.Skin, piano.At(0, 0.732, 0.29), Box(1.24, 0.02, 0.15)));
            for (int i = 0; i < 52; i++) if (i % 7 != 2 && i % 7 != 6) parts.Add(Part("upright-black", Finish.Rubber, piano.At(-0.6 + i * 0.0236, 0.748, 0.26), MeshData.Box(0.012, 0.014, 0.09).Turned(piano.Turn)));
            foreach (int side in new[] { -1, 1 }) parts.Add(Tube("upright-leg", Finish.Wood, piano.At(side * 0.64, 0.63, 0.34), piano.At(side * 0.64, 0.02, 0.34), 0.035, 0.026, 10, walnut));
            parts.Add(Part("sheet", Finish.Skin, piano.At(0, 0.93, 0.172), Box(0.42, 0.28, 0.006)));
            parts.Add(Part("stool", Finish.Rubber, piano.At(0, 0.48, 0.78), MeshData.Smooth(new[,] { { 0, -0.04 }, { 0.17, -0.035 }, { 0.18, 0 }, { 0.16, 0.035 }, { 0, 0.045 } }, 28)));
            parts.Add(Part("stool-leg", Finish.Metal, piano.At(0, 0, 0.78), MeshData.Smooth(new[,] { { 0.16, 0 }, { 0.16, 0.014 }, { 0.03, 0.04 }, { 0.024, 0.45 }, { 0, 0.45 } }, 24)));
            Vec3 lamp = piano.At(0.52, 1.3, 0);
            parts.Add(Part("lamp-foot", Finish.Gold, lamp, MeshData.Smooth(new[,] { { 0.07, 0 }, { 0.065, 0.015 }, { 0.012, 0.03 }, { 0.01, 0.24 }, { 0, 0.24 } }, 20)));
            parts.Add(Part("lamp-shade", Finish.Cloth, lamp + new Vec3(0, 0.2, 0), MeshData.Smooth(new[,] { { 0.13, 0 }, { 0.075, 0.15 } }, 24), null, new Vec3(1.5, 0.95, 0.5)));
            parts.Add(Part("bulb", Finish.Glow, lamp + new Vec3(0, 0.215, 0), MeshData.Sphere(0.03, 10, 6), null, new Vec3(1.6, 1.0, 0.45)));

            // Золотые диски на стене, усилитель с гитарами слева, ширмы и растение.
            foreach (int side in new[] { -1, 1 })
            {
                var disc = new Vec3(side * 2.75, 1.95, GlassZ - 0.09);
                parts.Add(Part("frame", Finish.Rubber, disc, MeshData.Bevel(0.56, 0.62, 0.03, 0.01)));
                parts.Add(Part("gold-disc", Finish.Gold, disc + new Vec3(0, 0.04, -0.018), MeshData.Smooth(new[,] { { 0, 0 }, { 0.05, 0.004 }, { 0.055, 0.001 }, { 0.2, 0.002 }, { 0.205, 0 } }, 40), new Vec3(0, 0, -1)));
                parts.Add(Part("plate", Finish.Metal, disc + new Vec3(0, -0.24, -0.018), MeshData.Bevel(0.2, 0.05, 0.006, 0.002)));
            }
            AddSpeaker(parts, new Vec3(-3.0, 0, 3.3), 0.62, 0.6, -0.5);
            parts.Add(Part("amp", Finish.Rubber, new Vec3(-3.0, 0.71, 3.3), MeshData.Bevel(0.58, 0.2, 0.26, 0.02).Turned(-0.5)));
            for (int k = 0; k < 3; k++) // ширма из трёх створок отделяет место вокалиста
                parts.Add(Part("gobo", Finish.Cloth, new Vec3(-3.05 + k * 0.05, 0.85, 1.75 - k * 0.62), MeshData.Bevel(0.1, 1.55, 0.6, 0.03).Turned((k - 1) * 0.35), null, new Vec3(0.13, 0.2, 0.24)));
            AddPlant(parts, new Vec3(2.95, 0, 3.3));
            foreach (int side in new[] { -1, 1 }) AddCase(parts, Spot(side * 2.7, 0, -2.45, Math.PI), 1.1, 0.6, 0.6);
        }

        /// <summary>Кто работает в аппаратной: звукорежиссёр за пультом и продюсер рядом. Рука arm-move ведёт фейдер.</summary>
        public static List<List<ModelPart>> StudioCrew()
        {
            const double F = BoothFloor;
            var body = new Body { Feet = new Vec3(0.12, F, 5.28), Height = 1.8, Turn = 0.03 };
            var look = new Look { Skin = SkinTones[0], Hair = HairTones[2], Top = new Vec3(0.09, 0.14, 0.24), Bottom = new Vec3(0.05, 0.06, 0.09) };
            List<ModelPart> engineer = Player("engineer", body, look, Pose.Seated);
            Body upper = Lowered(body, Pose.Seated);
            foreach (int side in new[] { -1, 1 })
            {
                engineer.Add(Tube("headphones", Finish.Rubber, upper.At(side * 0.046, 0.922, 0.004), upper.At(side * 0.058, 0.922, 0.004), 0.036, 0.031, 16));
                engineer.Add(Tube("headphones", Finish.Rubber, upper.At(side * 0.056, 0.935, 0), upper.At(side * 0.03, 1.0, -0.004), 0.008, 0.008, 8));
            }
            engineer.Add(Tube("headphones", Finish.Rubber, upper.At(-0.03, 1.0, -0.004), upper.At(0.03, 1.0, -0.004), 0.008, 0.008, 8));
            Enliven(engineer, engineer.Count - 5, upper, 0, Pose.Rest, false);
            engineer.Add(Part("chair-back", Finish.Rubber, body.At(0, 0.42, -0.13), MeshData.Bevel(0.46, 0.6, 0.07, 0.03).Turned(body.Turn)));
            engineer.Add(Part("chair", Finish.Rubber, body.At(0, 0.235, -0.01), MeshData.Bevel(0.46, 0.07, 0.44, 0.025).Turned(body.Turn)));
            engineer.Add(Tube("chair-leg", Finish.Metal, body.At(0, 0.22, 0), body.At(0, 0.03, 0), 0.03, 0.03, 10));
            AddReach(engineer, "arm-hold", upper, 1, new Vec3(0.42, F + 0.95, 4.86), look);
            AddReach(engineer, "arm-move", upper, -1, new Vec3(-0.2, F + 0.95, 4.86), look);
            Play(engineer, "arm-move", "wave", new Vec3(0, 0, -0.05), new Vec3(0.02, 0, 0)); // ведёт фейдер

            body = new Body { Feet = new Vec3(-1.15, F, 5.45), Height = 1.72, Turn = -0.2 };
            look = new Look { Skin = SkinTones[2], Hair = HairTones[0], Top = new Vec3(0.4, 0.1, 0.12), Bottom = new Vec3(0.06, 0.06, 0.08), LongHair = true };
            List<ModelPart> producer = Player("producer", body, look, Pose.Rest);
            AddReach(producer, "arm-hold", body, 1, body.At(0.07, 0.68, 0.17), look);
            producer.Add(Part("cup", Finish.Skin, body.At(0.05, 0.68, 0.19), MeshData.Smooth(new[,] { { 0, 0 }, { 0.03, 0 }, { 0.036, 0.085 }, { 0.031, 0.083 }, { 0, 0.07 } }, 18)));
            AddReach(producer, "arm-move", body, -1, body.At(-0.13, 0.5, 0.06), look);
            return new List<List<ModelPart>> { engineer, producer };
        }
    }
}
