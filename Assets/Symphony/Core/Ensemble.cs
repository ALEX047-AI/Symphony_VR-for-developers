using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>
    /// Составы, которые выходят с игроком: музыканты, оркестр и танцоры. Состав виден на сцене,
    /// а его партия добавляется к аккомпанементу. На оценку ударов он не влияет.
    /// </summary>
    public static partial class StageModel
    {
        public static readonly string[] Bands = { "duo", "strings", "brass", "folk", "dancers", "orchestra" };

        /// <summary>Фигуры состава. Первая деталь фигуры стоит в её опоре, детали с именем arm-move качаются отдельно.</summary>
        public static List<List<ModelPart>> Ensemble(string band)
        {
            var people = new List<List<ModelPart>>();
            // Угол от центра сцены в градусах и расстояние до игрока.
            Body Place(double degrees, double far, double height)
            {
                double a = degrees * Math.PI / 180;
                return new Body { Feet = new Vec3(Math.Sin(a) * far, DeckHeight, Math.Cos(a) * far), Height = height, Turn = a };
            }
            Look Dress(int i, Vec3 top) => new Look { Skin = SkinTones[i % SkinTones.Length], Hair = HairTones[(i * 2 + 1) % HairTones.Length], Top = top, Bottom = new Vec3(0.03, 0.03, 0.04), LongHair = i % 2 == 0 };
            var black = new Vec3(0.035, 0.035, 0.045);
            switch (band)
            {
                case "strings":
                    people.Add(Violinist(Place(20, 4.3, 1.68), Dress(0, black)));
                    people.Add(Violinist(Place(33, 4.1, 1.76), Dress(1, black)));
                    people.Add(Violinist(Place(46, 4.0, 1.72), Dress(2, new Vec3(0.3, 0.02, 0.06))));
                    people.Add(Cellist(Place(60, 3.8, 1.78), Dress(3, black)));
                    break;
                case "brass":
                    people.Add(Horn(Place(20, 4.3, 1.8), Dress(3, new Vec3(0.05, 0.12, 0.3)), "trumpet"));
                    people.Add(Horn(Place(36, 4.1, 1.74), Dress(1, new Vec3(0.05, 0.12, 0.3)), "saxophone"));
                    people.Add(Horn(Place(53, 4.0, 1.84), Dress(4, new Vec3(0.05, 0.12, 0.3)), "trombone"));
                    break;
                case "folk":
                    people.Add(Balalaika(Place(20, 4.2, 1.72), Dress(4, new Vec3(0.6, 0.05, 0.04))));
                    people.Add(Accordionist(Place(37, 4.0, 1.8), Dress(3, new Vec3(0.65, 0.6, 0.5))));
                    people.Add(Horn(Place(54, 3.9, 1.68), Dress(0, new Vec3(0.6, 0.05, 0.04)), "flute"));
                    break;
                case "dancers":
                    double[] places = { 22, 36, 50, -50 };
                    for (int i = 0; i < places.Length; i++) people.Add(Dancer(Place(places[i], 4.3 - i % 2 * 0.5, 1.68 + i % 3 * 0.05), Dress(i, i % 2 == 0 ? new Vec3(0.6, 0.06, 0.3) : new Vec3(0.05, 0.35, 0.5))));
                    break;
                case "orchestra":
                    people.Add(Violinist(Place(17, 4.2, 1.7), Dress(0, black)));
                    people.Add(Violinist(Place(28, 4.0, 1.76), Dress(1, black)));
                    people.Add(Violinist(Place(39, 3.9, 1.7), Dress(2, black)));
                    people.Add(Cellist(Place(52, 3.8, 1.8), Dress(3, black)));
                    people.Add(Cellist(Place(65, 3.7, 1.74), Dress(4, black)));
                    people.Add(Horn(Place(9, 5.3, 1.72), Dress(4, black), "flute"));
                    people.Add(Horn(Place(23, 5.2, 1.8), Dress(3, black), "trumpet"));
                    people.Add(Horn(Place(35, 5.1, 1.84), Dress(1, black), "trombone"));
                    people.Add(Horn(Place(47, 5.0, 1.76), Dress(2, black), "saxophone"));
                    break;
                default: return Musicians();
            }
            return people;
        }

        private static List<ModelPart> Player(string name, Body body, Look look, Pose pose, bool arms = false)
        {
            var parts = new List<ModelPart>();
            AddPerson(parts, name, body, look, pose, 16, arms);
            AddFace(parts, name, Lowered(body, pose), look, false);
            return parts;
        }

        /// <summary>Та же фигура с верхом, опущенным на высоту сидящего.</summary>
        private static Body Lowered(Body body, Pose pose) => pose != Pose.Seated ? body
            : new Body { Feet = body.Feet + new Vec3(0, (0.27 - 0.5) * body.Height, 0), Height = body.Height, Turn = body.Turn };

        private static MeshData Disc(double r, double half) =>
            MeshData.Smooth(new[,] { { 0, -half }, { r * 0.92, -half }, { r, -half * 0.6 }, { r, half * 0.6 }, { r * 0.92, half }, { 0, half } }, 28);

        /// <summary>Корпус смычкового: два овала, талия, гриф с головкой, струны и подставка.</summary>
        private static void AddFiddle(List<ModelPart> parts, string name, Vec3 bottom, Vec3 along, Vec3 face, double size)
        {
            var wood = new Vec3(1.25, 0.5, 0.22);
            Vec3 way = along.Normalized(), front = face.Normalized();
            double thick = size * 0.055;
            parts.Add(Part(name, Finish.Wood, bottom + way * (size * 0.16), Disc(size * 0.17, thick), front, wood));
            parts.Add(Part(name, Finish.Wood, bottom + way * (size * 0.3), Disc(size * 0.115, thick), front, wood));
            parts.Add(Part(name, Finish.Wood, bottom + way * (size * 0.43), Disc(size * 0.14, thick), front, wood));
            Vec3 top = front * (thick * 1.25);
            parts.Add(Tube(name + "-board", Finish.Rubber, bottom + way * (size * 0.4) + top, bottom + way * (size * 0.9) + top, size * 0.022, size * 0.017, 8));
            parts.Add(Tube(name + "-head", Finish.Wood, bottom + way * (size * 0.9), bottom + way * size, size * 0.024, size * 0.032, 10, wood));
            parts.Add(Tube(name + "-tail", Finish.Rubber, bottom + way * (size * 0.02) + top, bottom + way * (size * 0.16) + top, size * 0.02, size * 0.03, 8));
            for (int i = -1; i <= 1; i += 2) parts.Add(Tube(name + "-string", Finish.Metal, bottom + way * (size * 0.1) + top * 1.5 + Cross3(way, front) * (i * size * 0.01), bottom + way * (size * 0.92) + top * 1.5 + Cross3(way, front) * (i * size * 0.007), size * 0.0022, size * 0.0022, 5));
        }

        private static Vec3 Cross3(Vec3 a, Vec3 b) => ModelPart.Cross(a, b);

        private static List<ModelPart> Violinist(Body body, Look look)
        {
            List<ModelPart> parts = Player("violinist", body, look, Pose.Rest);
            Vec3 zero = body.At(0, 0, 0), chin = body.At(0.03, 0.835, 0.07), along = body.At(0.62, 0.06, 0.8) - zero, face = body.At(-0.25, 1, 0.1) - zero;
            AddFiddle(parts, "violin", chin, along, face, 0.62);
            AddReach(parts, "arm-neck", body, 1, chin + along.Normalized() * 0.52 + new Vec3(0, -0.03, 0), look);
            Vec3 strings = chin + along.Normalized() * 0.2 + face.Normalized() * 0.06, hand = body.At(-0.13, 0.79, 0.24);
            AddReach(parts, "arm-move", body, -1, hand, look);
            Vec3 bow = (strings - hand).Normalized();
            Play(parts, "arm-move", "bow", bow * -0.11, new Vec3(0, 0.012, 0));
            parts.Add(Tube("arm-move-bow", Finish.Wood, hand - bow * 0.04, hand + bow * 0.6, 0.0065, 0.0045, 8, new Vec3(0.8, 0.4, 0.2)));
            parts.Add(Tube("arm-move-hair", Finish.Skin, hand + new Vec3(0, -0.018, 0), hand + bow * 0.59 + new Vec3(0, -0.012, 0), 0.0035, 0.0035, 6));
            return parts;
        }

        private static List<ModelPart> Cellist(Body body, Look look)
        {
            List<ModelPart> parts = Player("cellist", body, look, Pose.Seated);
            Body upper = Lowered(body, Pose.Seated);
            Vec3 zero = body.At(0, 0, 0), foot = body.At(0, 0.09, 0.3), along = body.At(0.05, 1, -0.24) - zero, face = body.At(0, 0.24, 1) - zero;
            AddFiddle(parts, "cello", foot, along, face, 1.2);
            parts.Add(Tube("cello-pin", Finish.Metal, foot, body.At(0, 0.003, 0.33), 0.006, 0.004, 8));
            parts.Add(Part("chair", Finish.Rubber, body.At(0, 0.235, -0.01), MeshData.Bevel(0.42, 0.04, 0.4, 0.012).Turned(body.Turn)));
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 }) parts.Add(Tube("chair-leg", Finish.Metal, body.At(x * 0.1, 0.225, z * 0.09), body.At(x * 0.11, 0.008, z * 0.1), 0.01, 0.01, 8));
            AddReach(parts, "arm-neck", upper, 1, foot + along.Normalized() * 0.92 + face.Normalized() * 0.07, look);
            Vec3 strings = foot + along.Normalized() * 0.4 + face.Normalized() * 0.11, hand = body.At(-0.2, 0.38, 0.3);
            AddReach(parts, "arm-move", upper, -1, hand, look);
            Vec3 bow = (strings - hand).Normalized();
            Play(parts, "arm-move", "bow", bow * -0.1, new Vec3(0, 0.015, 0));
            parts.Add(Tube("arm-move-bow", Finish.Wood, hand - bow * 0.04, hand + bow * 0.66, 0.008, 0.006, 8, new Vec3(0.8, 0.4, 0.2)));
            return parts;
        }

        /// <summary>Духовые: труба, тромбон, саксофон и флейта.</summary>
        private static List<ModelPart> Horn(Body body, Look look, string kind)
        {
            List<ModelPart> parts = Player(kind, body, look, Pose.Rest);
            Vec3 zero = body.At(0, 0, 0), mouth = body.At(0, 0.9, 0.07);
            Vec3 Way(double x, double y, double z) => (body.At(x, y, z) - zero).Normalized();
            void Pipe(string part, Vec3 a, Vec3 b, double r0, double r1, Finish finish = Finish.Gold) => parts.Add(Tube(part, finish, a, b, r0, r1, 12));
            void Bell(Vec3 at, Vec3 way, double r) => parts.Add(Part(kind + "-bell", Finish.Gold, at, MeshData.Smooth(new[,] { { r * 0.17, 0 }, { r * 0.22, r * 0.8 }, { r * 0.42, r * 1.5 }, { r, r * 2 }, { r * 0.94, r * 1.99 }, { r * 0.36, r * 1.45 }, { 0, r * 1.2 } }, 28), way));
            if (kind == "flute")
            {
                Vec3 way = Way(1, -0.12, 0.12);
                Pipe("flute", mouth - way * 0.08, mouth + way * 0.58, 0.0105, 0.0095, Finish.Metal);
                for (int i = 0; i < 7; i++) Pipe("flute-key", mouth + way * (0.18 + i * 0.05) + new Vec3(0, 0.009, 0), mouth + way * (0.18 + i * 0.05) + new Vec3(0, 0.015, 0), 0.008, 0.008, Finish.Metal);
                AddReach(parts, "arm-hold", body, 1, mouth + way * 0.46, look);
                AddReach(parts, "arm-move", body, -1, mouth + way * 0.2, look);
                return parts;
            }
            if (kind == "saxophone")
            {
                Vec3 neck = body.At(0, 0.88, 0.14), bottom = body.At(-0.04, 0.5, 0.16), bow = body.At(-0.04, 0.475, 0.22);
                Pipe("sax-neck", mouth, neck, 0.007, 0.012);
                Pipe("sax-body", neck, bottom, 0.014, 0.036);
                Pipe("sax-bow", bottom, bow, 0.037, 0.042);
                Pipe("sax-up", bow, body.At(-0.04, 0.6, 0.25), 0.042, 0.052);
                Bell(body.At(-0.04, 0.565, 0.24), Way(0, 1, 0.35), 0.095);
                for (int i = 0; i < 7; i++) { Vec3 at = neck + (bottom - neck) * (0.2 + i * 0.1); Vec3 key = Way(0, 0.1, 1); Pipe("sax-key", at + key * 0.03, at + key * 0.045, 0.012, 0.012); }
                AddReach(parts, "arm-hold", body, 1, neck + (bottom - neck) * 0.3, look);
                AddReach(parts, "arm-move", body, -1, neck + (bottom - neck) * 0.68, look);
                return parts;
            }
            Vec3 forward = Way(0, 0.05, 1), down = Way(0, -1, 0.05);
            if (kind == "trumpet")
            {
                Pipe("trumpet", mouth, mouth + forward * 0.4, 0.007, 0.012);
                Bell(mouth + forward * 0.36, forward, 0.062);
                Pipe("trumpet-loop", mouth + forward * 0.1 + down * 0.07, mouth + forward * 0.36 + down * 0.07, 0.008, 0.008);
                foreach (double end in new[] { 0.1, 0.36 }) Pipe("trumpet-loop", mouth + forward * end, mouth + forward * end + down * 0.07, 0.008, 0.008);
                for (int i = 0; i < 3; i++) Pipe("trumpet-valve", mouth + forward * (0.18 + i * 0.03) + down * 0.09, mouth + forward * (0.18 + i * 0.03) - down * 0.045, 0.011, 0.011, Finish.Metal);
                AddReach(parts, "arm-hold", body, 1, mouth + forward * 0.2 + down * 0.05, look);
                AddReach(parts, "arm-move", body, -1, mouth + forward * 0.21 - down * 0.02, look);
                return parts;
            }
            // Тромбон: раструб у плеча, кулиса уходит вперёд и движется вместе с рукой.
            Vec3 left = Way(1, 0, 0) * 0.075;
            Pipe("trombone", mouth, mouth + forward * 0.42, 0.007, 0.008);
            Pipe("trombone", mouth + left - forward * 0.2, mouth + left + forward * 0.3, 0.008, 0.016);
            Bell(mouth + left + forward * 0.22, forward, 0.095);
            AddReach(parts, "arm-hold", body, 1, mouth + forward * 0.12 + left * 0.5, look);
            Vec3 grip = mouth + forward * 0.36 + down * 0.05;
            AddReach(parts, "arm-move", body, -1, grip, look);
            Play(parts, "arm-move", "slide", forward * 0.13);
            foreach (double y in new[] { 0, 0.09 }) Pipe("arm-move-slide", mouth + forward * 0.3 + down * y, mouth + forward * 0.8 + down * y, 0.009, 0.009, Finish.Metal);
            Pipe("arm-move-slide", mouth + forward * 0.8, mouth + forward * 0.8 + down * 0.09, 0.009, 0.009, Finish.Metal);
            return parts;
        }

        private static List<ModelPart> Balalaika(Body body, Look look)
        {
            List<ModelPart> parts = Player("balalaika", body, look, Pose.Rest);
            Vec3 zero = body.At(0, 0, 0), hip = body.At(-0.02, 0.56, 0.12), neck = (body.At(0.9, 0.42, 0.05) - zero).Normalized(), front = (body.At(0, 0, 1) - zero).Normalized(), across = Cross3(neck, front);
            var wood = new Vec3(1.7, 1.0, 0.5);
            // Треугольный корпус из сужающихся планок.
            for (int i = 0; i < 9; i++)
            {
                double u = i / 8.0;
                parts.Add(Tube("balalaika-body", Finish.Wood, hip + neck * (u * 0.3 - 0.13) + across * (0.2 * (1 - u) + 0.02), hip + neck * (u * 0.3 - 0.13) - across * (0.2 * (1 - u) + 0.02), 0.026, 0.026, 10, wood));
            }
            parts.Add(Tube("balalaika-hole", Finish.Rubber, hip + neck * 0.03 + front * 0.024, hip + neck * 0.03 + front * 0.028, 0.02, 0.02, 14));
            parts.Add(Tube("balalaika-neck", Finish.Wood, hip + neck * 0.15 + front * 0.012, hip + neck * 0.52 + front * 0.012, 0.016, 0.013, 10));
            parts.Add(Tube("balalaika-head", Finish.Wood, hip + neck * 0.52 + front * 0.01, hip + neck * 0.62, 0.02, 0.026, 10, wood));
            for (int i = -1; i <= 1; i++) parts.Add(Tube("balalaika-string", Finish.Metal, hip + neck * -0.1 + across * (i * 0.009) + front * 0.034, hip + neck * 0.54 + across * (i * 0.006) + front * 0.03, 0.0014, 0.0014, 5));
            AddReach(parts, "arm-neck", body, 1, hip + neck * 0.42 + new Vec3(0, -0.02, 0), look);
            AddReach(parts, "arm-move", body, -1, hip + neck * 0.05 + front * 0.06 + new Vec3(0, 0.02, 0), look);
            Play(parts, "arm-move", "strum", new Vec3(0, 0.04, 0));
            return parts;
        }

        private static List<ModelPart> Accordionist(Body body, Look look)
        {
            List<ModelPart> parts = Player("accordionist", body, look, Pose.Rest);
            MeshData Box(double w, double t, double d) => MeshData.Bevel(w, t, d, 0.008).Turned(body.Turn);
            var red = new Vec3(0.55, 0.02, 0.03);
            foreach (int side in new[] { -1, 1 })
            {
                parts.Add(Part("accordion-side", Finish.Shell, body.At(side * 0.1, 0.65, 0.13), Box(0.06, 0.34, 0.19), null, red));
                for (int i = 0; i < 8; i++) parts.Add(Tube("accordion-button", Finish.Metal, body.At(side * 0.1, 0.58 + i * 0.02, 0.183), body.At(side * 0.1, 0.58 + i * 0.02, 0.19), 0.008, 0.007, 8));
                parts.Add(Tube("accordion-strap", Finish.Rubber, body.At(side * 0.06, 0.74, 0.09), body.At(side * 0.075, 0.8, 0.045), 0.012, 0.012, 8));
            }
            for (int i = 0; i < 11; i++) parts.Add(Part("accordion-bellows", i % 2 == 0 ? Finish.Skin : Finish.Rubber, body.At((i - 5) * 0.0145, 0.65, 0.13), Box(0.018, i % 2 == 0 ? 0.32 : 0.29, i % 2 == 0 ? 0.18 : 0.15)));
            AddReach(parts, "arm-hold", body, 1, body.At(0.145, 0.64, 0.13), look);
            AddReach(parts, "arm-move", body, -1, body.At(-0.145, 0.64, 0.13), look);
            return parts;
        }

        /// <summary>Танцор: одна рука поднята, юбка или широкие рукава, яркий пояс.</summary>
        private static List<ModelPart> Dancer(Body body, Look look)
        {
            List<ModelPart> parts = Player("dancer", body, look, Pose.Rest);
            double h = body.Height;
            if (look.LongHair)
                parts.Add(Part("dancer-skirt", Finish.Cloth, body.At(0, 0, 0), MeshData.Smooth(new[,] { { h * 0.075, h * 0.55 }, { h * 0.1, h * 0.5 }, { h * 0.17, h * 0.33 }, { h * 0.165, h * 0.325 }, { h * 0.09, h * 0.49 } }, 28), null, look.Top * 1.2));
            parts.Add(Part("dancer-belt", Finish.Gold, body.At(0, 0.545, 0), MeshData.Smooth(new[,] { { h * 0.074, -0.018 }, { h * 0.092, -0.016 }, { h * 0.092, 0.016 }, { h * 0.074, 0.018 } }, 28).Scaled(1, 1, 0.68).Turned(body.Turn)));
            AddArm(parts, "arm-up", body.At(0.098, 0.785, 0), body.At(0.17, 0.89, 0.02), body.At(0.13, 1.05, 0.04), h, look, 14);
            AddArm(parts, "arm-move", body.At(-0.098, 0.785, 0), body.At(-0.2, 0.74, 0.03), body.At(-0.31, 0.81, 0.06), h, look, 14);
            Play(parts, "arm-move", "wave", new Vec3(0, 0.16, 0), body.At(0.03, 0, 0.06) - body.At(0, 0, 0));
            return parts;
        }
    }

    public sealed partial class DemoSong
    {
        /// <summary>Партия состава поверх обычного аккомпанемента: аккорды, подголоски и удвоение мелодии.</summary>
        private void RenderEnsemble(Band band, TempoMap tempo, string id)
        {
            double end = Map.Duration - Map.BeatsPerBar * 60 / Map.Bpm;
            void Play(Timbre voice, double beat, double length, int note, double gain)
            {
                double at = tempo.BeatToTime(beat), stop = tempo.BeatToTime(beat + length);
                if (stop <= end) band.Play(voice, at, stop - at, note, gain);
            }
            for (int i = 0; i < chords.Count; i++)
            {
                Chord c = chords[i];
                int root = c.Root, third = c.Minor ? 3 : 4;
                int[] triad = { root + 12, root + 12 + third, root + 19 };
                if (id == "duo") // гитарист негромко берёт аккорд на каждую вторую долю
                    for (double b = 0; b + 0.4 <= c.Length; b += 2)
                        for (int k = 0; k < 3; k++) Play(Timbre.Steel, c.Beat + b + k * 0.03, Math.Min(1.8, c.Length - b), triad[k] + 12, 0.032);
                if (id == "strings" || id == "orchestra")
                {
                    foreach (int note in triad) Play(Timbre.Strings, c.Beat, c.Length, note + 12, id == "orchestra" ? 0.042 : 0.055);
                    Play(Timbre.Strings, c.Beat, c.Length, root, 0.08);
                }
                if (id == "orchestra")
                {
                    if (i % 4 == 0) foreach (int note in triad) Play(Timbre.Brass, c.Beat, Math.Min(1.5, c.Length), note, 0.06);
                    for (int k = 0; k < (int)Math.Round(c.Length * 2); k++) Play(Timbre.Harp, c.Beat + k * 0.5, 0.5, triad[k % 3] + 12 + k / 3 % 2 * 12, 0.05);
                }
                if (id == "brass")
                    for (double b = 0; b + 0.4 <= c.Length; b += 1.5) foreach (int note in triad) Play(Timbre.Brass, c.Beat + b, b == 0 ? 0.75 : 0.3, note + 12, 0.055);
                if (id == "folk")
                {
                    for (int b = 0; b < (int)Math.Round(c.Length); b++)
                    {
                        foreach (int note in triad) Play(Timbre.Accordion, c.Beat + b + 0.5, 0.35, note + 12, 0.035);
                        for (int k = 0; k < 4; k++) Play(Timbre.Steel, c.Beat + b + k * 0.25, 0.24, triad[(b + k / 2) % 3] + 12, k == 0 ? 0.06 : 0.035); // балалайка бряцает шестнадцатыми
                    }
                }
            }
            if (id == "orchestra" || id == "strings")
                foreach (MelodyNote m in melody) Play(id == "strings" ? Timbre.Strings : Timbre.Flute, m.Beat, m.Length, m.Note + (m.Note < 74 ? 12 : 0), 0.075);
        }
    }
}
