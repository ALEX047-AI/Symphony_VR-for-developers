using System;
using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>
    /// Движения барабанщика по его ударам: у каждой руки своя последовательность, палочка приходит к барабану
    /// ровно в момент удара, а между ударами поднимается. Положение вычисляется от времени музыки, а не от кадров.
    /// </summary>
    public sealed class DrummerMotion
    {
        /// <summary>Дольше этого рука не ждёт у барабана, а отходит в покой, с.</summary>
        public const double Reach = 1.1, Rise = 0.45, Fall = 0.5;
        /// <summary>Длина плеча и предплечья, м.</summary>
        public const double UpperArm = 0.31, ForeArm = 0.3, Grip = 0.33;

        private readonly Dictionary<string, Vec3> points;
        private readonly List<(double Time, string Instrument)>[] hands = { new List<(double, string)>(), new List<(double, string)>() };

        public DrummerMotion(IReadOnlyList<StrikePad> pads, IEnumerable<GameAction> actions = null)
        {
            // Бьют не в центр, а ближе к себе: так и палочка видна, и рука не вытянута.
            points = pads.ToDictionary(p => p.Instrument, p => p.Center + p.Normal * 0.008 + new Vec3(0, 0, -p.Radius * 0.35));
            if (actions != null) foreach (GameAction a in actions.OrderBy(a => a.Time)) Add(a.Time, a.Instrument);
        }

        public static Vec3 Shoulder(int hand) => new Vec3(hand == 0 ? -0.175 : 0.175, 0.985, 0.03);
        public static Vec3 Rest(int hand) => new Vec3(hand == 0 ? -0.2 : 0.16, 0.86, 0.4);

        /// <summary>Удары одной руки; бас-барабан играет нога, поэтому его здесь нет.</summary>
        public IReadOnlyList<(double Time, string Instrument)> Hits(int hand) => hands[hand];

        /// <summary>Добавляет удар. Рука выбирается по стороне, близости и тому, успела ли она освободиться.</summary>
        public void Add(double time, string instrument)
        {
            if (instrument == InstrumentIds.Kick || !points.TryGetValue(instrument, out Vec3 point)) return;
            double Cost(int hand)
            {
                double cost = (point - Shoulder(hand)).Length + (hand == 0 ? 1 : -1) * point.X * 0.8;
                if (hands[hand].Count == 0) return cost;
                (double last, string where) = hands[hand][hands[hand].Count - 1];
                double gap = time - last;
                return cost + (points[where] - point).Length * 0.4 + (gap < 0.05 ? 10 : gap < 0.16 ? 0.6 : 0);
            }
            int best = Cost(0) <= Cost(1) ? 0 : 1;
            List<(double Time, string Instrument)> list = hands[best];
            int at = list.Count;
            while (at > 0 && list[at - 1].Time > time) at--; // из сети удары могут прийти не по порядку
            list.Insert(at, (time, instrument));
        }

        /// <summary>Кончик палочки в заданный момент.</summary>
        public Vec3 Tip(int hand, double time)
        {
            List<(double Time, string Instrument)> list = hands[hand];
            int next = 0, high = list.Count;
            while (next < high) { int middle = (next + high) / 2; if (list[middle].Time <= time) next = middle + 1; else high = middle; }
            bool before = next > 0, after = next < list.Count;
            Vec3 rest = Rest(hand);
            if (before && after && list[next].Time - list[next - 1].Time <= Reach)
            {
                double gap = list[next].Time - list[next - 1].Time;
                return Arc(points[list[next - 1].Instrument], points[list[next].Instrument], gap <= 0 ? 1 : (time - list[next - 1].Time) / gap, Math.Min(0.26, 0.05 + 0.34 * gap));
            }
            if (before && time - list[next - 1].Time < Fall) return Arc(points[list[next - 1].Instrument], rest, (time - list[next - 1].Time) / Fall, 0.1);
            if (after && list[next].Time - time < Rise) return Arc(rest, points[list[next].Instrument], 1 - (list[next].Time - time) / Rise, 0.22);
            return rest;
        }

        private static Vec3 Arc(Vec3 a, Vec3 b, double u, double lift) => a + (b - a) * (u * u * (3 - 2 * u)) + new Vec3(0, Math.Sin(Math.PI * u) * lift, 0);

        /// <summary>Кисть, которая держит палочку: она на линии от кончика к плечу, чуть ниже него.</summary>
        public static Vec3 Hand(int hand, Vec3 tip)
        {
            Vec3 toward = Shoulder(hand) + new Vec3(hand == 0 ? -0.06 : 0.06, -0.06, 0) - tip;
            return tip + toward.Normalized() * Grip;
        }

        /// <summary>Локоть руки из двух костей. Недостижимая кисть вытягивает руку по прямой.</summary>
        public static Vec3 Elbow(Vec3 shoulder, Vec3 hand, Vec3 pole, double upper = UpperArm, double fore = ForeArm)
        {
            Vec3 way = hand - shoulder;
            double d = Math.Max(Math.Abs(upper - fore) + 1e-4, Math.Min(upper + fore, way.Length));
            Vec3 along = way.Normalized();
            double c = Math.Max(-1, Math.Min(1, (upper * upper + d * d - fore * fore) / (2 * upper * d)));
            Vec3 side = pole - along * pole.Dot(along);
            if (side.Length < 1e-6) side = ModelPart.Cross(along, Math.Abs(along.X) < 0.9 ? new Vec3(1, 0, 0) : new Vec3(0, 1, 0));
            return shoulder + along * (upper * c) + side.Normalized() * (upper * Math.Sqrt(1 - c * c));
        }
    }

    public static partial class StageModel
    {
        /// <summary>Место соперника: слева от игрока, где обычно стоит дирижёр.</summary>
        public static readonly Vec3 RivalPlace = new Vec3(-2.15, 0, 3.05);

        /// <summary>
        /// Барабанщик за своей установкой в её координатах: лицом к +Z, как и игрок. Руки строятся отдельно,
        /// их двигает DrummerMotion. Вид зависит от соперника.
        /// </summary>
        public static List<ModelPart> Drummer(int outfit)
        {
            Look look = DrummerLook(outfit);
            const double Shift = 0.27 - 0.5;
            var body = new Body { Feet = new Vec3(0, 0, 0.03), Height = 1.78, Turn = Math.PI };
            var parts = new List<ModelPart>();
            AddPerson(parts, "drummer", body, look, Pose.Seated, 20, false);
            AddFace(parts, "drummer", new Body { Feet = body.Feet + new Vec3(0, Shift * body.Height, 0), Height = body.Height, Turn = body.Turn }, look, outfit == 2);
            var seat = new Vec3(0, 0, 0.03);
            parts.Add(Part("stool", Finish.Rubber, seat, MeshData.Smooth(new[,] { { 0, 0.37 }, { 0.16, 0.37 }, { 0.175, 0.39 }, { 0.17, 0.43 }, { 0, 0.44 } }, 28)));
            parts.Add(Tube("stool-post", Finish.Metal, seat + new Vec3(0, 0.05, 0), seat + new Vec3(0, 0.37, 0), 0.016, 0.016, 12));
            for (int i = 0; i < 3; i++)
            {
                double a = Math.PI * 2 * i / 3 + 0.3;
                parts.Add(Tube("stool-leg", Finish.Metal, seat + new Vec3(0, 0.18, 0), seat + new Vec3(Math.Cos(a) * 0.2, 0.015, Math.Sin(a) * 0.2), 0.008, 0.008, 8));
            }
            // Помост вровень с настилом игрока.
            parts.Add(Part("rival-stage", Finish.Dark, new Vec3(0, 0, 0.45), MeshData.Smooth(new[,] { { 1.32, DeckHeight }, { 1.32, -0.02 }, { 1.3, -0.004 }, { 0, -0.004 } }, 64)));
            parts.Add(Part("rival-edge", Finish.Glow, new Vec3(0, 0, 0.45), MeshData.Lathe(new[,] { { 1.322, -0.05 }, { 1.33, -0.045 }, { 1.33, -0.03 }, { 1.322, -0.025 } }, 64)));
            return parts;
        }

        private static Look DrummerLook(int outfit)
        {
            Vec3[] tops = { new Vec3(0.12, 0.3, 0.5), new Vec3(0.45, 0.1, 0.08), new Vec3(0.03, 0.03, 0.04), new Vec3(0.28, 0.1, 0.45), new Vec3(0.08, 0.36, 0.22) };
            int i = Math.Max(0, Math.Min(tops.Length - 1, outfit));
            return new Look { Skin = SkinTones[(i * 2 + 1) % SkinTones.Length], Hair = HairTones[(i + 1) % HairTones.Length], Top = tops[i], Bottom = new Vec3(0.05, 0.06, 0.1), LongHair = i == 1 || i == 3 };
        }

        /// <summary>Кости руки вдоль +Y от нуля: плечо и предплечье с кистью.</summary>
        public static (List<ModelPart> Upper, List<ModelPart> Fore) DrummerArm(int outfit)
        {
            Look look = DrummerLook(outfit);
            Vec3 zero = new Vec3(0, 0, 0), up = new Vec3(0, 1, 0);
            var upper = new List<ModelPart> { Part("upper", Finish.Cloth, zero, MeshData.Capsule(DrummerMotion.UpperArm, 0.054, 0.041, 16, 3), up, look.Top) };
            var fore = new List<ModelPart>
            {
                Part("fore", Finish.Cloth, zero, MeshData.Capsule(DrummerMotion.ForeArm * 0.86, 0.038, 0.027, 16, 3), up, look.Skin),
                Part("fist", Finish.Cloth, up * DrummerMotion.ForeArm, MeshData.Sphere(0.04, 14, 8), null, look.Skin)
            };
            return (upper, fore);
        }
    }
}
