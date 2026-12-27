using System;
using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Маримба, колокольчики и литавры: зоны удара и модели.</summary>
    public static partial class StageModel
    {
        /// <summary>Зоны удара выбранного инструмента. Низкие ноты всегда слева, поэтому для левши порядок не меняется.</summary>
        public static List<StrikePad> Pads(string profile, bool leftHanded, double heightOffset, double distance, double scale, double drumSize)
        {
            if (!Melodic.IsMelodic(profile)) return Pads(leftHanded, heightOffset, distance, scale, drumSize);
            var pads = new List<StrikePad>();
            IReadOnlyList<string> lanes = Melodic.Lanes(profile);
            for (int i = 0; i < lanes.Count; i++)
            {
                double side = i - (lanes.Count - 1) / 2.0;
                if (profile == Melodic.Timpani)
                {
                    double near = 0.62 - 0.07 * side * side; // литавры стоят дугой вокруг исполнителя
                    pads.Add(new StrikePad(lanes[i], new Vec3(side * 0.56 * scale, 0.76 + heightOffset, near * scale + distance), new Vec3(-side * 0.05, 1, -0.14), (0.262 - i * 0.012) * scale));
                }
                else
                {
                    bool marimba = profile == Melodic.Marimba;
                    double step = marimba ? 0.165 : 0.138, radius = marimba ? 0.074 : 0.06, half = marimba ? 0.15 - i * 0.009 : 0.075 - i * 0.005;
                    pads.Add(new StrikePad(lanes[i], new Vec3(side * step * scale, (marimba ? 0.84 : 0.88) + heightOffset, 0.5 * scale + distance), new Vec3(0, 1, -0.1), radius * scale, half * scale));
                }
            }
            return pads;
        }

        /// <summary>Модель инструмента по его зонам удара.</summary>
        public static List<ModelPart> Kit(string profile, IReadOnlyList<StrikePad> pads, double depth = 1)
        {
            if (!Melodic.IsMelodic(profile)) return Kit(pads, depth);
            var parts = new List<ModelPart>();
            if (profile == Melodic.Timpani) foreach (StrikePad p in pads) AddKettle(parts, p);
            else AddBars(parts, pads, profile == Melodic.Marimba);
            return parts;
        }

        /// <summary>Светящийся край зоны удара: кольцо у барабана, рамка под бруском.</summary>
        public static ModelPart Edge(StrikePad pad, int segments = 72)
        {
            double r = pad.Radius;
            if (pad.HalfLength > 0) return new ModelPart { Name = "ring", Finish = Finish.Glow, Position = pad.Center - pad.Normal * 0.0245, Up = pad.Normal, Mesh = MeshData.Bevel(r * 2 + 0.008, 0.007, (r + pad.HalfLength) * 2 + 0.014, 0.002) };
            return new ModelPart { Name = "ring", Finish = Finish.Glow, Position = pad.Center, Up = pad.Normal, Mesh = MeshData.Lathe(new[,] { { r * 1.055, 0.003 }, { r * 1.075, 0.003 }, { r * 1.075, 0.009 }, { r * 1.055, 0.009 } }, segments) };
        }

        private static void AddBars(List<ModelPart> parts, IReadOnlyList<StrikePad> pads, bool marimba)
        {
            for (int i = 0; i < pads.Count; i++)
            {
                StrikePad p = pads[i];
                double length = (p.Radius + p.HalfLength) * 2, thick = marimba ? 0.02 : 0.011;
                ModelPart bar = Part(p.Instrument + "-bar", marimba ? Finish.Wood : Finish.Metal, p.Center - p.Normal * (thick / 2), MeshData.Bevel(p.Radius * 1.9, thick, length, 0.004), p.Normal, marimba ? new Vec3(0.95, 0.5, 0.38) : new Vec3(1.25, 1.25, 1.3));
                bar.Instrument = p.Instrument;
                parts.Add(bar);
                var frame = new ModelPart { Up = p.Normal, Position = p.Center };
                foreach (int end in new[] { -1, 1 })
                {
                    // Шнур или винт держит брусок в узле колебания, на 22 % длины от края.
                    ModelPart peg = Tube(p.Instrument + "-peg", Finish.Metal, frame.ToWorld(new Vec3(0, -0.002, end * length * 0.28)), frame.ToWorld(new Vec3(0, 0.005, end * length * 0.28)), 0.006, 0.0045, 10);
                    peg.Instrument = p.Instrument;
                    parts.Add(peg);
                }
                if (!marimba) continue;
                // Резонатор: чем ниже нота, тем длиннее труба.
                double tube = 0.46 - i * 0.035, r = p.Radius * 0.62;
                parts.Add(Part("resonator", Finish.Gold, p.Center + new Vec3(0, -0.06, 0), MeshData.Lathe(new[,] { { r * 0.9, -0.01 }, { r, 0 }, { r, -tube }, { r * 0.7, -tube - 0.012 }, { 0, -tube - 0.014 } }, 28)));
            }
            StrikePad left = pads[0], right = pads[pads.Count - 1];
            double x0 = left.Center.X - left.Radius - 0.035, x1 = right.Center.X + right.Radius + 0.035, y = left.Center.Y - 0.042, z = left.Center.Z;
            double far0 = (left.Radius + left.HalfLength) * 0.56, far1 = (right.Radius + right.HalfLength) * 0.56;
            Finish body = marimba ? Finish.Wood : Finish.Shell;
            foreach (int end in new[] { -1, 1 })
            {
                Vec3 a = new Vec3(x0, y + end * far0 * 0.1, z + end * far0), b = new Vec3(x1, y + end * far1 * 0.1, z + end * far1);
                parts.Add(Tube("rail", body, a, b, 0.013, 0.013, 12, marimba ? new Vec3(0.45, 0.3, 0.22) : (Vec3?)null));
            }
            foreach (bool first in new[] { true, false })
            {
                double x = first ? x0 : x1, far = (first ? far0 : far1) + 0.03;
                parts.Add(Part("cheek", body, new Vec3(x, y - 0.01, z), MeshData.Bevel(0.024, 0.075, far * 2 + 0.05, 0.006), null, marimba ? new Vec3(0.45, 0.3, 0.22) : new Vec3(1, 1, 1)));
                foreach (int end in new[] { -1, 1 })
                {
                    var top = new Vec3(x, y - 0.03, z + end * far * 0.7);
                    var foot = new Vec3(x, 0.05, z + end * 0.24);
                    parts.Add(Tube("leg", Finish.Metal, foot, top, 0.0125, 0.0125, 12));
                    parts.Add(Tube("wheel", Finish.Rubber, new Vec3(x - 0.012, 0.028, foot.Z), new Vec3(x + 0.012, 0.028, foot.Z), 0.027, 0.027, 16));
                }
                parts.Add(Tube("leg-bar", Finish.Metal, new Vec3(x, 0.16, z - 0.215), new Vec3(x, 0.16, z + 0.215), 0.009, 0.009, 10));
            }
            parts.Add(Tube("brace", Finish.Metal, new Vec3(x0, 0.16, z), new Vec3(x1, 0.16, z), 0.0095, 0.0095, 10));
        }

        private static void AddKettle(List<ModelPart> parts, StrikePad p)
        {
            double r = p.Radius, deep = r * 1.35;
            void Add(string name, MeshData mesh, Finish finish, Vec3? tint = null)
            {
                ModelPart part = Part(p.Instrument + "-" + name, finish, p.Center, mesh, p.Normal, tint);
                part.Instrument = p.Instrument;
                parts.Add(part);
            }
            Add("bowl", MeshData.Smooth(new[,] { { 0, -deep }, { r * 0.3, -deep * 0.97 }, { r * 0.62, -deep * 0.82 }, { r * 0.86, -deep * 0.52 }, { r * 0.955, -deep * 0.2 }, { r * 0.965, -0.02 } }, 56), Finish.Gold, new Vec3(1, 0.62, 0.45));
            Add("skin", MeshData.Lathe(new[,] { { r * 0.985, -0.014 }, { r * 0.965, -0.003 }, { r * 0.94, 0 }, { 0, 0 } }, 56), Finish.Skin);
            Add("hoop", MeshData.Smooth(new[,] { { r * 0.985, -0.03 }, { r * 1.04, -0.03 }, { r * 1.045, -0.004 }, { r * 1.02, 0.005 }, { r * 0.985, 0.003 }, { r * 0.985, -0.03 } }, 56), Finish.Metal);
            var frame = new ModelPart { Up = p.Normal, Position = p.Center };
            for (int i = 0; i < 8; i++)
            {
                double a = Math.PI * 2 * (i + 0.5) / 8, c = Math.Cos(a), s = Math.Sin(a);
                ModelPart bolt = Tube(p.Instrument + "-bolt", Finish.Metal, frame.ToWorld(new Vec3(c * r * 1.055, -0.06, s * r * 1.055)), frame.ToWorld(new Vec3(c * r * 1.055, 0.012, s * r * 1.055)), 0.0055, 0.0045, 8);
                bolt.Instrument = p.Instrument;
                parts.Add(bolt);
            }
            // Опора: четыре дуги от обруча к кольцу у пола и педаль настройки.
            double floor = 0.075;
            for (int i = 0; i < 4; i++)
            {
                double a = Math.PI / 4 + Math.PI / 2 * i, c = Math.Cos(a), s = Math.Sin(a);
                Vec3 top = frame.ToWorld(new Vec3(c * r * 1.05, -0.05, s * r * 1.05)), middle = p.Center + new Vec3(c * r * 1.02, -deep * 0.85, s * r * 1.02);
                var foot = new Vec3(p.Center.X + c * r * 0.72, floor, p.Center.Z + s * r * 0.72);
                parts.Add(Tube("strut", Finish.Metal, middle, top, 0.0105, 0.0105, 10));
                parts.Add(Tube("strut", Finish.Metal, foot, middle, 0.0105, 0.0105, 10));
                parts.Add(Tube("wheel", Finish.Rubber, foot + new Vec3(-0.012, -0.045, 0), foot + new Vec3(0.012, -0.045, 0), 0.028, 0.028, 14));
            }
            parts.Add(Part("base", Finish.Metal, new Vec3(p.Center.X, floor, p.Center.Z), MeshData.Smooth(new[,] { { r * 0.66, -0.012 }, { r * 0.78, -0.012 }, { r * 0.79, 0 }, { r * 0.78, 0.012 }, { r * 0.66, 0.012 }, { r * 0.66, -0.012 } }, 40)));
            parts.Add(Part("pedal", Finish.Dark, new Vec3(p.Center.X, 0.075, p.Center.Z - r * 0.72), MeshData.Bevel(0.09, 0.2, 0.014, 0.004), new Vec3(0, 0.3, 1)));
        }

        /// <summary>Головка палочки в точке кончика: мягкая для маримбы и литавр, твёрдая для колокольчиков; у барабанных палочек её нет.</summary>
        public static ModelPart Mallet(string profile)
        {
            if (!Melodic.IsMelodic(profile)) return null;
            double r = profile == Melodic.Timpani ? 0.024 : profile == Melodic.Marimba ? 0.018 : 0.011;
            Vec3 tint = profile == Melodic.Timpani ? new Vec3(0.92, 0.88, 0.78) : profile == Melodic.Marimba ? new Vec3(0.75, 0.12, 0.2) : new Vec3(0.95, 0.85, 0.3);
            return new ModelPart { Name = "Mallet", Finish = Finish.Cloth, Position = new Vec3(0, StickLength - r * 0.6, 0), Mesh = MeshData.Sphere(r, 20, 12), Tint = tint };
        }
    }
}
