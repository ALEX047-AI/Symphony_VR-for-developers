using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Зрители, дирижёр и музыканты. Лица условные: без сходства с реальными людьми.</summary>
    public static partial class StageModel
    {
        private enum Pose { Rest, Raised, Clap, Seated }

        private sealed class Look
        {
            public Vec3 Skin, Hair, Top, Bottom;
            public bool LongHair;
        }

        private static readonly Vec3[] SkinTones = { new Vec3(0.92, 0.68, 0.54), new Vec3(0.8, 0.55, 0.4), new Vec3(0.58, 0.37, 0.25), new Vec3(0.35, 0.21, 0.14), new Vec3(0.95, 0.76, 0.64) };
        private static readonly Vec3[] HairTones = { new Vec3(0.045, 0.035, 0.03), new Vec3(0.13, 0.07, 0.04), new Vec3(0.3, 0.17, 0.08), new Vec3(0.55, 0.4, 0.2), new Vec3(0.3, 0.3, 0.32) };
        private static readonly Vec3[] ArenaCloth = { new Vec3(0.1, 0.12, 0.2), new Vec3(0.32, 0.08, 0.16), new Vec3(0.08, 0.25, 0.32), new Vec3(0.4, 0.4, 0.46), new Vec3(0.06, 0.06, 0.08), new Vec3(0.3, 0.2, 0.42), new Vec3(0.42, 0.26, 0.08) };
        private static readonly Vec3[] HallCloth = { new Vec3(0.05, 0.05, 0.07), new Vec3(0.12, 0.13, 0.2), new Vec3(0.3, 0.06, 0.1), new Vec3(0.45, 0.42, 0.38), new Vec3(0.09, 0.17, 0.15), new Vec3(0.2, 0.15, 0.1) };

        private static Look RandomLook(SeededRandom random, Vec3[] cloth)
        {
            Vec3 Pick(Vec3[] from) => from[Math.Min(from.Length - 1, (int)(random.Next() * from.Length))];
            return new Look { Skin = Pick(SkinTones), Hair = Pick(HairTones), Top = Pick(cloth) * (0.8 + random.Next() * 0.5), Bottom = new Vec3(0.05, 0.06, 0.1), LongHair = random.Next() < 0.45 };
        }

        /// <summary>Система координат фигуры: right, вверх и лицо. angle — поворот лица от направления на игрока.</summary>
        private sealed class Body
        {
            public Vec3 Feet;
            public double Height, Turn;
            public Vec3 At(double x, double y, double z)
            {
                double c = Math.Cos(Turn), s = Math.Sin(Turn);
                // Лицо фигуры смотрит в -Z, правая для зрителя сторона совпадает с +X.
                return Feet + new Vec3(x * c - z * s, y, -x * s - z * c) * Height;
            }
        }

        private static void AddPerson(List<ModelPart> parts, string name, Body body, Look look, Pose pose, int segments, bool arms = true)
        {
            double h = body.Height;
            int rings = segments > 10 ? 3 : 1;
            int first = parts.Count;
            void Limb(string part, Vec3 from, Vec3 to, double r0, double r1, Finish finish, Vec3 tint) =>
                parts.Add(Part(name + part, finish, from, MeshData.Capsule((to - from).Length, r0 * h, r1 * h, Math.Max(6, segments - 2), rings), to - from, tint));
            void Shape(string part, Vec3 at, MeshData mesh, Finish finish, Vec3 tint) => parts.Add(Part(name + part, finish, at, mesh.Turned(body.Turn), null, tint));

            double hip = pose == Pose.Seated ? 0.27 : 0.5;
            double shift = hip - 0.5; // сидящий ниже ровно на высоту бедра
            Shape("", body.At(0, shift, 0), MeshData.Smooth(new[,] { { 0, h * 0.455 }, { h * 0.07, h * 0.465 }, { h * 0.09, h * 0.52 }, { h * 0.08, h * 0.6 }, { h * 0.098, h * 0.71 }, { h * 0.104, h * 0.775 }, { h * 0.075, h * 0.815 }, { h * 0.033, h * 0.835 }, { 0, h * 0.84 } }, segments).Scaled(1, 1, 0.62), Finish.Cloth, look.Top);
            Limb("-neck", body.At(0, 0.82 + shift, 0), body.At(0, 0.87 + shift, 0.004), 0.029, 0.027, Finish.Cloth, look.Skin);
            Shape("-head", body.At(0, 0.925 + shift, 0.008), MeshData.Sphere(1, segments, segments > 10 ? 10 : 6).Scaled(h * 0.047, h * 0.066, h * 0.055), Finish.Cloth, look.Skin);
            AddHair(parts, name, body, look, shift, segments);
            foreach (int side in new[] { -1, 1 })
            {
                if (pose == Pose.Seated)
                {
                    Limb("-thigh", body.At(side * 0.05, hip, 0), body.At(side * 0.065, hip, 0.24), 0.05, 0.036, Finish.Cloth, look.Bottom);
                    Limb("-shin", body.At(side * 0.065, hip, 0.24), body.At(side * 0.065, 0.04, 0.25), 0.034, 0.024, Finish.Cloth, look.Bottom);
                }
                else
                {
                    Limb("-thigh", body.At(side * 0.046, 0.49, 0), body.At(side * 0.052, 0.27, 0.012), 0.052, 0.036, Finish.Cloth, look.Bottom);
                    Limb("-shin", body.At(side * 0.052, 0.27, 0.012), body.At(side * 0.057, 0.045, 0), 0.035, 0.022, Finish.Cloth, look.Bottom);
                    Limb("-shoe", body.At(side * 0.057, 0.02, -0.01), body.At(side * 0.062, 0.016, 0.075), 0.022, 0.019, Finish.Rubber, new Vec3(1, 1, 1));
                }
                if (!arms) continue;
                Vec3 shoulder = body.At(side * 0.098, 0.785 + shift, 0);
                (Vec3 elbow, Vec3 hand) = pose == Pose.Raised ? (body.At(side * 0.165, 0.9, 0.035), body.At(side * 0.14, 1.06, 0.06))
                    : pose == Pose.Clap ? (body.At(side * 0.145, 0.665, 0.07), body.At(side * 0.016, 0.74, 0.16))
                    : pose == Pose.Seated ? (body.At(side * 0.135, 0.63 + shift, 0.03), body.At(side * 0.07, 0.53 + shift, 0.17))
                    : (body.At(side * 0.14, 0.635, -0.005), body.At(side * 0.135, 0.485, 0.045));
                AddArm(parts, name + "-arm" + (side < 0 ? "-left" : "-right"), shoulder, elbow, hand, h, look, segments);
            }
            Enliven(parts, first, body, shift, pose, segments <= 8);
        }

        /// <summary>Отмечает, что в детали двигается: тело, голова, глаза или рука. Ритм у каждого свой и зависит от места.</summary>
        private static void Enliven(List<ModelPart> parts, int first, Body body, double shift, Pose pose, bool crowd)
        {
            double phase = body.Feet.X * 3.71 + body.Feet.Z * 5.33;
            var life = new Life { Neck = body.At(0, 0.86 + shift, 0), Turn = body.Turn, Phase = phase - Math.Floor(phase), Height = body.Height, Rise = body.Height * (0.86 + shift), Crowd = crowd };
            for (int i = first; i < parts.Count; i++)
            {
                string part = parts[i].Name;
                bool Is(string end) => part.EndsWith(end);
                life.Kind = Is("-eye") ? LifeKind.Eye : Is("-brow") ? LifeKind.Brow : Is("-mouth") ? LifeKind.Mouth
                    : Is("-head") || Is("-hair") || Is("-ear") || Is("-nose") || Is("-glasses") || part == "headphones" ? LifeKind.Head
                    : Is("-arm-left") ? (pose == Pose.Raised ? LifeKind.RaisedLeft : pose == Pose.Clap ? LifeKind.ClapLeft : pose == Pose.Rest ? LifeKind.RestLeft : LifeKind.Body)
                    : Is("-arm-right") ? (pose == Pose.Raised ? LifeKind.RaisedRight : pose == Pose.Clap ? LifeKind.ClapRight : pose == Pose.Rest ? LifeKind.RestRight : LifeKind.Body)
                    : LifeKind.Body;
                parts[i].Life = life;
            }
        }

        private static void AddHair(List<ModelPart> parts, string name, Body body, Look look, double shift, int segments)
        {
            double h = body.Height;
            // Часть сферы от доли from до макушки.
            MeshData Cap(double from, int rings)
            {
                var cap = new double[rings + 1, 2];
                for (int i = 0; i <= rings; i++)
                {
                    double a = Math.PI * (from + (1 - from) * i / rings);
                    cap[i, 0] = i == rings ? 0 : Math.Sin(a); cap[i, 1] = -Math.Cos(a);
                }
                return MeshData.Smooth(cap, segments);
            }
            // Затылок и виски сдвинуты назад, чтобы лицо осталось открытым; чёлка закрывает верх лба.
            parts.Add(Part(name + "-hair", Finish.Cloth, body.At(0, 0.934 + shift, -0.009), Cap(0.46, 6).Scaled(h * 0.052, h * 0.068, h * 0.058).Turned(body.Turn), null, look.Hair));
            parts.Add(Part(name + "-hair", Finish.Cloth, body.At(0, 0.9335 + shift, 0.0055), Cap(0.625, 4).Scaled(h * 0.0525, h * 0.0685, h * 0.0605).Turned(body.Turn), null, look.Hair));
            if (!look.LongHair) return;
            Vec3 top = body.At(0, 0.93 + shift, -0.028), low = body.At(0, 0.815 + shift, -0.045);
            parts.Add(Part(name + "-hair", Finish.Cloth, top, MeshData.Capsule((low - top).Length, h * 0.044, h * 0.03, Math.Max(6, segments - 2), 2), low - top, look.Hair));
        }

        private static void AddArm(List<ModelPart> parts, string name, Vec3 shoulder, Vec3 elbow, Vec3 hand, double h, Look look, int segments)
        {
            int rings = segments > 10 ? 3 : 1, sides = Math.Max(6, segments - 2);
            ModelPart Bone(Vec3 a, Vec3 b, double r0, double r1, Vec3 tint) => Part(name, Finish.Cloth, a, MeshData.Capsule((b - a).Length, r0 * h, r1 * h, sides, rings), b - a, tint);
            Vec3 wrist = elbow + (hand - elbow) * 0.84;
            ModelPart upper = Bone(shoulder, elbow, 0.031, 0.024, look.Top);
            if (Moves(name)) upper.Gesture = new Gesture { Shoulder = shoulder, Elbow = elbow, Hand = hand, Along = new Vec3(0, -0.012, 0) };
            parts.Add(upper);
            parts.Add(Bone(elbow, wrist, 0.0235, 0.0165, look.Top));
            parts.Add(Bone(wrist, hand, 0.0165, 0.02, look.Skin));
        }

        /// <summary>Руки, которые двигаются отдельно от тела. Их предметы называются так же, с приставкой после имени.</summary>
        public static readonly string[] MovingArms = { "arm-move", "arm-also", "arm-left", "arm-right" };
        private static bool Moves(string name) => Array.IndexOf(MovingArms, name) >= 0;

        private static void Play(List<ModelPart> parts, string arm, string kind, Vec3 along, Vec3? across = null)
        {
            Gesture gesture = parts.Find(p => p.Name == arm && p.Gesture != null).Gesture;
            gesture.Kind = kind;
            gesture.Along = along;
            gesture.Across = across ?? new Vec3(0, 0, 0);
        }

        /// <summary>Рука к заданной точке: локоть опускается вниз и наружу, как при игре на инструменте.</summary>
        private static void AddReach(List<ModelPart> parts, string name, Body body, int side, Vec3 hand, Look look)
        {
            Vec3 shoulder = body.At(side * 0.098, 0.785, 0);
            Vec3 elbow = (shoulder + hand) * 0.5 + (body.At(side * 0.05, -0.075, -0.02) - body.At(0, 0, 0));
            AddArm(parts, name, shoulder, elbow, hand, body.Height, look, 16);
        }

        private static Life Of(Life owner, LifeKind kind) { owner.Kind = kind; return owner; }

        /// <summary>Группы людей, которые качаются в такт со сдвигом фазы. В студии зрителей нет.</summary>
        public static List<List<ModelPart>> Crowd(string venue)
        {
            var groups = new List<List<ModelPart>>();
            if (venue == "studio" || venue == RecordRoom) return groups;
            for (int g = 0; g < 4; g++) groups.Add(new List<ModelPart>());
            var random = new SeededRandom(11);
            bool hall = venue == "hall";
            for (int row = 0; row < 5; row++)
            {
                int count = hall ? 11 + row * 2 : 13 + row * 2;
                for (int i = 0; i < count; i++)
                {
                    double jitter = hall ? 0 : random.Next() - 0.5;
                    double r = CrowdRadius + row * (hall ? 0.95 : 0.72) + jitter * 0.25, a = (i - (count - 1) / 2.0) * (hall ? 0.098 : 0.083) + jitter * 0.03;
                    var body = new Body { Feet = new Vec3(Math.Sin(a) * r, HouseFloor + row * (hall ? 0.16 : 0.1), Math.Cos(a) * r), Height = 1.6 + random.Next() * 0.24, Turn = a };
                    List<ModelPart> group = groups[(i + row * 2) % 4];
                    Look look = RandomLook(random, hall ? HallCloth : ArenaCloth);
                    double mood = random.Next();
                    Pose pose = hall ? Pose.Seated : mood < 0.38 ? Pose.Raised : mood < 0.7 ? Pose.Clap : Pose.Rest;
                    int first = group.Count;
                    AddPerson(group, "listener", body, look, pose, 8);
                    Life owner = group[first].Life;
                    if (row < 1) // у ближнего ряда видны глаза
                        foreach (int side in new[] { -1, 1 })
                            group.Add(new ModelPart { Name = "listener-eye", Finish = Finish.Rubber, Position = body.At(side * 0.018, 0.93 + (hall ? 0.27 - 0.5 : 0), 0.059), Mesh = MeshData.Sphere(body.Height * 0.0062, 5, 3), Life = Of(owner, LifeKind.Eye) });
                    if (pose == Pose.Raised && mood < 0.24)
                    {
                        ModelPart stick = Tube("light-stick", Finish.Glow, body.At(0.14, 1.07, 0.06), body.At(0.15, 1.2, 0.07), 0.011, 0.011, 6, mood < 0.12 ? new Vec3(1, 1, 1) : new Vec3(2.2, 0.5, 1.4));
                        stick.Life = Of(owner, LifeKind.RaisedRight);
                        group.Add(stick);
                    }
                }
            }
            return groups;
        }

        /// <summary>Дирижёр: тело и две руки. Правая ведёт сетку такта, левая поддерживает её мягче.</summary>
        public static List<ModelPart> Conductor()
        {
            var body = new Body { Feet = new Vec3(-1.75, 0, 3.6), Height = 1.78, Turn = -0.35 };
            var look = new Look { Skin = SkinTones[0], Hair = HairTones[4], Top = new Vec3(0.045, 0.045, 0.055), Bottom = new Vec3(0.04, 0.04, 0.05) };
            double h = body.Height;
            var parts = new List<ModelPart>
            {
                Part("podium", Finish.Wood, body.Feet, MeshData.Smooth(new[,] { { 0.47, -0.2 }, { 0.47, -0.03 }, { 0.465, -0.012 }, { 0.45, -0.002 }, { 0.43, 0 }, { 0, 0 } }, 48)),
                Part("podium-trim", Finish.Gold, body.Feet, MeshData.Lathe(new[,] { { 0.472, -0.09 }, { 0.478, -0.085 }, { 0.478, -0.07 }, { 0.472, -0.065 } }, 48))
            };
            AddMusicStand(parts, Spot(-1.5, DeckHeight, 2.82, Math.PI - 0.35));
            AddPerson(parts, "conductor", body, look, Pose.Rest, 20, false);
            // Сорочка, галстук-бабочка и фалды фрака.
            parts.Add(Part("conductor-shirt", Finish.Cloth, body.At(0, 0.71, 0.045), MeshData.Sphere(1, 16, 8).Scaled(h * 0.032, h * 0.1, h * 0.024).Turned(body.Turn), null, new Vec3(0.85, 0.85, 0.83)));
            parts.Add(Tube("conductor-tie", Finish.Cloth, body.At(-0.02, 0.812, 0.052), body.At(0.02, 0.812, 0.052), 0.011, 0.011, 8, new Vec3(0.75, 0.75, 0.75)));
            foreach (int side in new[] { -1, 1 })
                parts.Add(Tube("conductor-tail", Finish.Cloth, body.At(side * 0.04, 0.5, -0.05), body.At(side * 0.045, 0.27, -0.075), 0.05, 0.02, 12, look.Top));
            AddFace(parts, "conductor", body, look, false);
            foreach (int side in new[] { -1, 1 })
            {
                string name = side < 0 ? "arm-left" : "arm-right";
                Vec3 shoulder = body.At(side * 0.098, 0.785, 0), elbow = body.At(side * 0.185, 0.7, 0.09), hand = body.At(side * 0.17, 0.81, 0.235);
                AddArm(parts, name, shoulder, elbow, hand, h, look, 18);
                Vec3 aside = body.At(side > 0 ? 0.075 : -0.03, 0, 0) - body.At(0, 0, 0);
                Play(parts, name, "conduct", new Vec3(0, side > 0 ? 0.13 : 0.06, 0), aside);
                if (side > 0)
                    parts.Add(Part("arm-right-baton", Finish.Glow, hand, MeshData.Lathe(new[,] { { 0, -0.03 }, { 0.009, -0.02 }, { 0.004, 0.02 }, { 0.002, 0.36 }, { 0, 0.365 } }, 8), body.At(-0.1, 0.35, 0.8) - body.At(0, 0, 0), new Vec3(1.6, 1.6, 1.6)));
            }
            return parts;
        }

        /// <summary>Условное лицо: глаза, брови и нос, чтобы фигура рядом с игроком не выглядела манекеном.</summary>
        private static void AddFace(List<ModelPart> parts, string name, Body body, Look look, bool glasses)
        {
            double h = body.Height;
            int first = parts.Count;
            foreach (int side in new[] { -1, 1 })
            {
                if (glasses) parts.Add(Part(name + "-lens-glasses", Finish.Rubber, body.At(side * 0.018, 0.93, 0.0585), MeshData.Sphere(h * 0.0125, 12, 6)));
                else
                {
                    // Белок и зрачок: по ним видно, куда человек смотрит, и как он моргает.
                    parts.Add(Part(name + "-eye", Finish.Skin, body.At(side * 0.018, 0.93, 0.0535), MeshData.Sphere(1, 8, 5).Scaled(h * 0.0105, h * 0.0078, h * 0.0055).Turned(body.Turn)));
                    parts.Add(Part(name + "-eye", Finish.Rubber, body.At(side * 0.0175, 0.93, 0.0565), MeshData.Sphere(1, 8, 5).Scaled(h * 0.0052, h * 0.006, h * 0.0036).Turned(body.Turn)));
                }
                parts.Add(Tube(name + "-brow", Finish.Cloth, body.At(side * 0.01, 0.944, 0.0595), body.At(side * 0.027, 0.945, 0.054), 0.0032, 0.0028, 6, look.Hair));
                parts.Add(Part(name + "-ear", Finish.Cloth, body.At(side * 0.0465, 0.922, 0.004), MeshData.Sphere(h * 0.0115, 10, 6), null, look.Skin));
            }
            foreach (int side in new[] { -1, 1 }) // лёгкая улыбка
                parts.Add(Tube(name + "-mouth", Finish.Cloth, body.At(0, 0.8925, 0.0545), body.At(side * 0.0135, 0.8955, 0.052), 0.0028, 0.0018, 6, look.Skin * 0.55));
            if (glasses) parts.Add(Tube(name + "-glasses", Finish.Rubber, body.At(-0.046, 0.932, 0.05), body.At(0.046, 0.932, 0.05), 0.0035, 0.0035, 6));
            parts.Add(Tube(name + "-nose", Finish.Cloth, body.At(0, 0.927, 0.0605), body.At(0, 0.912, 0.0665), 0.0055, 0.0095, 8, look.Skin));
            Enliven(parts, first, body, 0, Pose.Rest, false);
        }

        /// <summary>Басист, клавишник и гитарист: их партии слышны в аккомпанементе. Детали с именем arm-move качаются отдельно.</summary>
        public static List<List<ModelPart>> Musicians()
        {
            var body = new Body { Feet = new Vec3(1.55, -0.2, 3.6), Height = 1.82, Turn = 0.25 };
            var look = new Look { Skin = SkinTones[2], Hair = HairTones[0], Top = new Vec3(0.3, 0.06, 0.09), Bottom = new Vec3(0.06, 0.08, 0.15) };
            List<ModelPart> bass = Guitarist("bass", body, look, true, 4, new Vec3(1.5, 0.45, 0.25));
            body = new Body { Feet = new Vec3(-2.62, -0.2, 2.95), Height = 1.76, Turn = -0.42 };
            look = new Look { Skin = SkinTones[1], Hair = HairTones[1], Top = new Vec3(0.05, 0.16, 0.2), Bottom = new Vec3(0.04, 0.04, 0.06), LongHair = true };
            List<ModelPart> guitar = Guitarist("guitar", body, look, false, 6, new Vec3(0.3, 0.95, 1.6));
            AddMic(guitar, body.At(-0.28, 0, 0.3), body.At(0, 0.885, 0.13));
            AddMonitor(guitar, Spot(-2.05, DeckHeight, 2.2, -0.42 + Math.PI));

            var keys = new List<ModelPart>();
            body = new Body { Feet = new Vec3(2.75, -0.2, 2.75), Height = 1.72, Turn = 0.55 };
            look = new Look { Skin = SkinTones[4], Hair = HairTones[2], Top = new Vec3(0.12, 0.2, 0.4), Bottom = new Vec3(0.05, 0.05, 0.07), LongHair = true };
            AddPerson(keys, "keyboardist", body, look, Pose.Rest, 20, false);
            AddFace(keys, "keyboardist", body, look, false);
            // Наушники.
            foreach (int side in new[] { -1, 1 })
            {
                keys.Add(Tube("headphones", Finish.Rubber, body.At(side * 0.046, 0.922, 0.004), body.At(side * 0.056, 0.922, 0.004), 0.034, 0.03, 16));
                keys.Add(Tube("headphones", Finish.Rubber, body.At(side * 0.056, 0.935, 0.0), body.At(side * 0.03, 1.0, -0.004), 0.007, 0.007, 8));
            }
            keys.Add(Tube("headphones", Finish.Rubber, body.At(-0.03, 1.0, -0.004), body.At(0.03, 1.0, -0.004), 0.007, 0.007, 8));
            Enliven(keys, keys.Count - 5, body, 0, Pose.Rest, false);
            var level = new[] { (Y: 0.56, Z: 0.21, W: 1.18), (Y: 0.66, Z: 0.29, W: 0.92) };
            for (int k = 0; k < level.Length; k++)
            {
                MeshData Box(double w, double t, double d, double b) => MeshData.Bevel(w, t, d, b).Turned(body.Turn);
                (double y, double z, double width) = level[k];
                keys.Add(Part("keyboard", Finish.Rubber, body.At(0, y, z), Box(width, 0.075, 0.3, 0.012)));
                keys.Add(Part("keyboard-panel", Finish.Dark, body.At(0, y + 0.0215, z + 0.035), Box(width - 0.06, 0.012, 0.11, 0.003)));
                for (int i = 0; i < 6; i++)
                    keys.Add(Tube("keyboard-knob", Finish.Metal, body.At((i - 2.5) * 0.045, y + 0.024, z + 0.035), body.At((i - 2.5) * 0.045, y + 0.034, z + 0.035), 0.0085, 0.0075, 10));
                keys.Add(Part("keyboard-light", Finish.Glow, body.At(0, y, z + 0.0885), Box(width - 0.12, 0.012, 0.008, 0.002)));
                keys.Add(Part("keyboard-keys", Finish.Skin, body.At(0, y + 0.0235, z - 0.045), Box(width - 0.08, 0.02, 0.14, 0.003)));
                for (int i = 0; i < (int)(width / 0.05); i++)
                    if (i % 7 != 2 && i % 7 != 6) keys.Add(Part("keyboard-black", Finish.Rubber, body.At((i - (int)(width / 0.05) / 2.0) * 0.05 / body.Height * 0.93, y + 0.034, z - 0.028), Box(0.022, 0.02, 0.085, 0.003)));
            }
            foreach (int side in new[] { -1, 1 })
            {
                keys.Add(Tube("keyboard-stand", Finish.Metal, body.At(side * 0.29, 0.01, 0.13), body.At(side * 0.29, 0.64, 0.3), 0.017, 0.015, 10));
                keys.Add(Tube("keyboard-stand", Finish.Metal, body.At(side * 0.29, 0.01, 0.32), body.At(side * 0.29, 0.53, 0.17), 0.014, 0.014, 10));
            }
            keys.Add(Tube("keyboard-stand", Finish.Metal, body.At(-0.29, 0.25, 0.2), body.At(0.29, 0.25, 0.2), 0.012, 0.012, 10));
            AddReach(keys, "arm-also", body, -1, body.At(-0.13, 0.605, 0.17), look);
            AddReach(keys, "arm-move", body, 1, body.At(0.13, 0.605, 0.17), look);
            Vec3 reach = body.At(0.05, 0, 0) - body.At(0, 0, 0);
            Play(keys, "arm-also", "keys", new Vec3(0, -0.014, 0), reach * -0.6);
            Play(keys, "arm-move", "keys", new Vec3(0, -0.018, 0), reach);
            return new List<List<ModelPart>> { bass, keys, guitar };
        }

        /// <summary>Музыкант с электрогитарой или бас-гитарой: отличаются числом струн, цветом и внешностью.</summary>
        private static List<ModelPart> Guitarist(string name, Body body, Look look, bool glasses, int strings, Vec3 tone)
        {
            var parts = new List<ModelPart>();
            AddPerson(parts, name + "ist", body, look, Pose.Rest, 20, false);
            AddFace(parts, name + "ist", body, look, glasses);
            Vec3 hip = body.At(0.02, 0.545, 0.1), neck = new Vec3(0.86, 0.5, 0.06), front = new Vec3(0, 0, -1);
            MeshData Plate(double r) => MeshData.Smooth(new[,] { { 0, -0.022 }, { r * 0.9, -0.022 }, { r, -0.014 }, { r, 0.014 }, { r * 0.9, 0.022 }, { 0, 0.022 } }, 36);
            parts.Add(Part(name + "-body", Finish.Wood, hip + neck * -0.05, Plate(0.17), front, tone));
            parts.Add(Part(name + "-body", Finish.Wood, hip + neck * 0.15, Plate(0.125), front, tone));
            foreach (double turn in new[] { -1.0, 1.0 }) // рожки корпуса
                parts.Add(Tube(name + "-horn", Finish.Wood, hip + neck * 0.2 + new Vec3(-0.05, 0.085, 0) * turn, hip + neck * 0.31 + new Vec3(-0.052, 0.09, 0) * turn, 0.021, 0.013, 12, tone));
            Vec3 surface = new Vec3(0, 0, -0.03);
            parts.Add(Part(name + "-neck", Finish.Wood, hip + neck * 0.62 + surface, MeshData.Bevel(0.045, 0.78, 0.02, 0.005), neck));
            parts.Add(Part(name + "-board", Finish.Rubber, hip + neck * 0.57 + surface + new Vec3(0, 0, -0.013), MeshData.Bevel(0.043, 0.88, 0.008, 0.002), neck));
            parts.Add(Part(name + "-head", Finish.Wood, hip + neck * 1.08 + surface, MeshData.Bevel(0.085, 0.17, 0.022, 0.006), neck, tone));
            parts.Add(Part(name + "-plate", Finish.Skin, hip + neck * 0.06 + surface, MeshData.Bevel(0.13, 0.17, 0.006, 0.002), neck, new Vec3(0.9, 0.9, 0.85)));
            parts.Add(Part(name + "-pickup", Finish.Rubber, hip + neck * 0.05 + surface * 1.2, MeshData.Bevel(0.09, 0.03, 0.012, 0.003), neck));
            parts.Add(Part(name + "-bridge", Finish.Metal, hip + neck * -0.12 + surface * 1.15, MeshData.Bevel(0.08, 0.045, 0.014, 0.004), neck));
            Vec3 across = ModelPart.Cross(neck.Normalized(), front).Normalized();
            for (int i = 0; i < strings; i++)
            {
                Vec3 side = across * ((i - (strings - 1) / 2.0) * 0.038 / strings);
                parts.Add(Tube(name + "-string", Finish.Metal, hip + neck * -0.12 + side + surface * 1.65, hip + neck * 1.0 + side + surface * 1.65, 0.0013, 0.0013, 6));
                parts.Add(Tube(name + "-key", Finish.Metal, hip + neck * (1.03 + i * 0.14 / strings) + across * 0.045 + surface, hip + neck * (1.03 + i * 0.14 / strings) + across * 0.07 + surface, 0.0055, 0.009, 8));
            }
            parts.Add(Tube(name + "-strap", Finish.Rubber, hip + neck * 0.31 + new Vec3(-0.05, 0.1, 0), body.At(-0.06, 0.82, 0.02), 0.014, 0.014, 8));
            AddReach(parts, "arm-neck", body, 1, hip + neck * 0.78 + new Vec3(0, -0.035, -0.02), look);
            AddReach(parts, "arm-move", body, -1, hip + neck * 0.0 + new Vec3(0, 0.03, -0.065), look);
            Play(parts, "arm-move", strings == 4 ? "tap" : "strum", new Vec3(0.012, strings == 4 ? -0.025 : 0.045, 0));
            return parts;
        }
    }
}
