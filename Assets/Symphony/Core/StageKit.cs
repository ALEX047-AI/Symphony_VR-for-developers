using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Ударная установка: корпуса, пластики, обручи, тарелки и стойки.</summary>
    public static partial class StageModel
    {
        private static ModelPart Part(string name, Finish finish, Vec3 position, MeshData mesh, Vec3? up = null, Vec3? tint = null) =>
            new ModelPart { Name = name, Finish = finish, Position = position, Mesh = mesh, Up = up ?? new Vec3(0, 1, 0), Tint = tint ?? new Vec3(1, 1, 1) };

        /// <summary>Труба между двумя точками с полусферами на концах.</summary>
        private static ModelPart Tube(string name, Finish finish, Vec3 from, Vec3 to, double r0, double r1, int segments = 10, Vec3? tint = null)
        {
            Vec3 way = to - from;
            return Part(name, finish, from, MeshData.Capsule(way.Length, r0, r1, segments), way, tint);
        }

        /// <summary>Тонкая труба: концы почти плоские, треугольников вдвое меньше. Для проводов, струн, кромок и ручек.</summary>
        private static ModelPart Thin(string name, Finish finish, Vec3 from, Vec3 to, double r0, double r1, int segments = 6, Vec3? tint = null)
        {
            Vec3 way = to - from;
            return Part(name, finish, from, MeshData.Capsule(way.Length, r0, r1, segments, 1), way, tint);
        }

        /// <param name="depth">Множитель глубины корпусов: у электронных пэдов они плоские.</param>
        public static List<ModelPart> Kit(IEnumerable<StrikePad> pads, double depth = 1)
        {
            var parts = new List<ModelPart>();
            foreach (StrikePad p in pads)
            {
                bool cymbal = InstrumentIds.IsCymbal(p.Instrument);
                if (cymbal) AddCymbal(parts, p); else AddDrum(parts, p, depth);
                AddStand(parts, p, cymbal, depth);
            }
            AddBassDrum(parts);
            return parts;
        }

        /// <summary>Глубина корпуса, м: у напольного тома она больше радиуса.</summary>
        private static double Depth(string instrument) => instrument == InstrumentIds.Floor ? 0.3 : instrument == InstrumentIds.Tom ? 0.2 : instrument == InstrumentIds.Snare ? 0.14 : 0.08;

        private static void AddDrum(List<ModelPart> parts, StrikePad p, double deep)
        {
            double r = p.Radius, depth = Depth(p.Instrument) * deep;
            var frame = new ModelPart { Up = p.Normal, Position = p.Center };
            void Add(string name, MeshData mesh, Finish finish) => parts.Add(new ModelPart
                { Name = p.Instrument + "-" + name, Instrument = p.Instrument, Mesh = mesh, Finish = finish, Up = p.Normal, Position = p.Center });
            Finish body = p.Instrument == InstrumentIds.Kick ? Finish.Rubber : Finish.Shell;
            Add("shell", MeshData.Lathe(new[,] { { 0, -depth }, { r * 0.955, -depth }, { r * 0.97, -depth + 0.012 }, { r * 0.97, -0.012 } }, 56), body);
            Add("skin", MeshData.Lathe(new[,] { { r * 0.985, -0.014 }, { r * 0.965, -0.003 }, { r * 0.94, 0 }, { 0, 0 } }, 56), Finish.Skin);
            foreach (bool top in new[] { true, false })
            {
                double y = top ? -0.008 : -depth + 0.006;
                // Обруч с двойным отгибом, как у стального литого.
                Add("hoop", MeshData.Smooth(new[,] { { r * 0.985, y - 0.012 }, { r * 1.035, y - 0.012 }, { r * 1.045, y - 0.007 }, { r * 1.012, y - 0.003 }, { r * 1.012, y + 0.01 }, { r * 1.03, y + 0.015 }, { r * 1.022, y + 0.019 }, { r * 0.99, y + 0.015 }, { r * 0.985, y - 0.012 } }, 56), Finish.Metal);
            }
            for (int i = 0; i < 8; i++)
            {
                double a = Math.PI * 2 * i / 8;
                Vec3 At(double radius, double y) => frame.ToWorld(new Vec3(Math.Cos(a) * radius, y, Math.Sin(a) * radius));
                void Bolt(string name, double y0, double y1, double r0, double r1, double radius)
                {
                    ModelPart tube = Tube(p.Instrument + "-" + name, Finish.Metal, At(radius, y0), At(radius, y1), r0, r1, 8);
                    tube.Instrument = p.Instrument;
                    parts.Add(tube);
                }
                Bolt("rod", -depth + 0.012, 0.004, 0.0028, 0.0028, r * 1.035);
                if (depth > 0.1) Bolt("lug", -depth * 0.62, -depth * 0.38, 0.0085, 0.0085, r * 0.985);
                Bolt("bolt", 0.002, 0.008, 0.0055, 0.0045, r * 1.035);
            }
        }

        private static void AddCymbal(List<ModelPart> parts, StrikePad p)
        {
            double r = p.Radius;
            void Add(string name, MeshData mesh, Finish finish) => parts.Add(new ModelPart
                { Name = p.Instrument + "-" + name, Instrument = p.Instrument, Mesh = mesh, Finish = finish, Up = p.Normal, Position = p.Center });
            // Лёгкий изгиб от купола к кромке: по нему скользит блик.
            Add("cymbal", MeshData.Lathe(new[,] { { 0, -0.014 }, { r, -0.0175 }, { r, -0.0155 }, { r * 0.8, -0.0095 }, { r * 0.55, -0.0045 }, { r * 0.3, 0 }, { r * 0.245, 0.006 }, { r * 0.2, 0.0165 }, { r * 0.12, 0.0235 }, { 0, 0.026 } }, 72), Finish.Cymbal);
            if (p.Instrument == InstrumentIds.HiHat)
                Add("cymbal-lower", MeshData.Lathe(new[,] { { 0, -0.05 }, { r * 0.2, -0.045 }, { r * 0.28, -0.033 }, { r, -0.0225 }, { r, -0.0205 }, { 0, -0.021 } }, 72), Finish.Cymbal);
            Add("felt", MeshData.Smooth(new[,] { { 0, 0.026 }, { 0.016, 0.026 }, { 0.017, 0.034 }, { 0, 0.038 } }, 20), Finish.Rubber);
            Add("nut", MeshData.Smooth(new[,] { { 0, 0.036 }, { 0.0095, 0.037 }, { 0.008, 0.05 }, { 0.0045, 0.052 }, { 0.004, p.Instrument == InstrumentIds.HiHat ? 0.13 : 0.064 }, { 0, p.Instrument == InstrumentIds.HiHat ? 0.132 : 0.066 } }, 16), Finish.Metal);
        }

        /// <summary>Стойка до пола: две трубы, зажим, тренога из сдвоенных планок и резиновые ножки.</summary>
        private static void AddStand(List<ModelPart> parts, StrikePad p, bool cymbal, double deep)
        {
            double top = p.Center.Y - (cymbal ? 0.03 : Depth(p.Instrument) * deep + 0.01), joint = top * 0.56;
            var foot = new Vec3(p.Center.X, 0, p.Center.Z);
            string id = p.Instrument;
            parts.Add(Tube(id + "-stand", Finish.Metal, foot + new Vec3(0, 0.05, 0), foot + new Vec3(0, joint, 0), 0.0135, 0.0135, 16));
            parts.Add(Tube(id + "-stand", Finish.Metal, foot + new Vec3(0, joint, 0), foot + new Vec3(0, top, 0), 0.0085, 0.0085, 12));
            parts.Add(Part(id + "-clamp", Finish.Metal, foot + new Vec3(0, joint, 0), MeshData.Smooth(new[,] { { 0.012, -0.022 }, { 0.021, -0.018 }, { 0.021, 0.018 }, { 0.012, 0.022 } }, 18)));
            parts.Add(Tube(id + "-wing", Finish.Metal, foot + new Vec3(0.015, joint, 0), foot + new Vec3(0.045, joint, 0), 0.005, 0.007, 8));
            for (int i = 0; i < 3; i++)
            {
                double a = Math.PI * 2 * i / 3 + 0.5, c = Math.Cos(a), s = Math.Sin(a);
                var end = foot + new Vec3(c * 0.2, 0.014, s * 0.2);
                foreach (int side in new[] { -1, 1 })
                {
                    var shift = new Vec3(-s * 0.008 * side, 0, c * 0.008 * side);
                    parts.Add(Tube(id + "-leg", Finish.Metal, foot + new Vec3(c * 0.013, 0.2, s * 0.013) + shift, end + shift, 0.0045, 0.0045, 6));
                    parts.Add(Tube(id + "-brace", Finish.Metal, foot + new Vec3(c * 0.013, 0.055, s * 0.013) + shift, foot + new Vec3(c * 0.105, 0.108, s * 0.105) + shift, 0.0035, 0.0035, 6));
                }
                parts.Add(Tube(id + "-foot", Finish.Rubber, end, end + new Vec3(c * 0.018, 0, s * 0.018), 0.0135, 0.0135, 10));
            }
            if (cymbal) return;
            // Корзина, которая держит барабан снизу.
            for (int i = 0; i < 3; i++)
            {
                double a = Math.PI * 2 * i / 3 + 0.2;
                var frame = new ModelPart { Up = p.Normal, Position = p.Center };
                double depth = Depth(id) * deep;
                parts.Add(Tube(id + "-basket", Finish.Metal, foot + new Vec3(0, top - 0.03, 0), frame.ToWorld(new Vec3(Math.Cos(a) * p.Radius * 0.99, -depth - 0.006, Math.Sin(a) * p.Radius * 0.99)), 0.006, 0.006, 8));
            }
        }

        // Декоративный бас-барабан: зона удара Kick вынесена на пэд, доступный палочке.
        private static void AddBassDrum(List<ModelPart> parts)
        {
            var forward = new Vec3(0, 0, 1);
            const double R = 0.27, Near = 0.9, Depth = 0.38, Y = 0.3;
            var at = new Vec3(0, Y, Near);
            parts.Add(Part("bass-drum", Finish.Shell, at, MeshData.Lathe(new[,] { { R, 0 }, { R, Depth } }, 72), forward));
            parts.Add(Part("bass-skin", Finish.Skin, at, MeshData.Lathe(new[,] { { 0, 0.004 }, { R * 0.97, 0.004 } }, 72), forward));
            parts.Add(Part("bass-front", Finish.Dark, at, MeshData.Lathe(new[,] { { R * 0.97, Depth - 0.004 }, { 0, Depth - 0.004 } }, 72), forward));
            foreach (double z in new[] { -0.012, Depth - 0.022 })
                parts.Add(Part("bass-hoop", Finish.Wood, at, MeshData.Smooth(new[,] { { R * 0.965, z }, { R * 1.075, z }, { R * 1.085, z + 0.006 }, { R * 1.085, z + 0.028 }, { R * 1.075, z + 0.034 }, { R * 0.965, z + 0.034 }, { R * 0.965, z } }, 72), forward));
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI * 2 * (i + 0.5) / 10;
                var rim = new Vec3(Math.Cos(a), Math.Sin(a), 0);
                parts.Add(Tube("bass-rod", Finish.Metal, at + rim * (R * 1.05) + forward * 0.01, at + rim * (R * 1.05) + forward * (Depth - 0.01), 0.003, 0.003, 6));
                foreach (double z in new[] { 0.09, Depth - 0.09 }) parts.Add(Tube("bass-lug", Finish.Metal, at + rim * (R * 1.012) + forward * (z - 0.022), at + rim * (R * 1.012) + forward * (z + 0.022), 0.0105, 0.0105, 8));
            }
            foreach (int side in new[] { -1, 1 })
            {
                parts.Add(Tube("bass-spur", Finish.Metal, at + new Vec3(side * 0.24, -0.1, 0.27), new Vec3(side * 0.4, 0.012, Near + 0.4), 0.007, 0.006, 10));
                parts.Add(Tube("bass-spur-foot", Finish.Rubber, new Vec3(side * 0.4, 0.014, Near + 0.4), new Vec3(side * 0.41, 0.014, Near + 0.41), 0.013, 0.013, 10));
            }
            // Педаль с колотушкой.
            parts.Add(Part("pedal-base", Finish.Metal, new Vec3(0, 0.012, Near - 0.17), MeshData.Bevel(0.11, 0.016, 0.3, 0.004)));
            parts.Add(Part("pedal-board", Finish.Dark, new Vec3(0, 0.05, Near - 0.18), MeshData.Bevel(0.09, 0.26, 0.012, 0.004), new Vec3(0, 0.22, 1)));
            foreach (int side in new[] { -1, 1 }) parts.Add(Tube("pedal-post", Finish.Metal, new Vec3(side * 0.055, 0.02, Near - 0.05), new Vec3(side * 0.055, 0.2, Near - 0.05), 0.0075, 0.0075, 10));
            parts.Add(Tube("pedal-axle", Finish.Metal, new Vec3(-0.06, 0.2, Near - 0.05), new Vec3(0.06, 0.2, Near - 0.05), 0.006, 0.006, 10));
            parts.Add(Tube("pedal-beater", Finish.Metal, new Vec3(0, 0.2, Near - 0.05), new Vec3(0, 0.33, Near - 0.09), 0.004, 0.004, 8));
            parts.Add(Tube("pedal-head", Finish.Rubber, new Vec3(0, 0.34, Near - 0.1), new Vec3(0, 0.348, Near - 0.075), 0.024, 0.024, 16));
        }
    }
}
