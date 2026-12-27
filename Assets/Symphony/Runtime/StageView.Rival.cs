using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Соперник на сцене: свой помост и установка, руки движутся по тем же ударам, которые оценивает игра.</summary>
    public sealed partial class StageView
    {
        private sealed class RivalPad { public Transform Root; public Renderer Glow; public Color Color; public float Flash; public bool Cymbal; }

        private GameObject rivalRoot;
        private Material rivalShell;
        private readonly Dictionary<string, RivalPad> rivalPads = new Dictionary<string, RivalPad>();
        private readonly Transform[] upperArms = new Transform[2], foreArms = new Transform[2], rivalSticks = new Transform[2];
        private Transform rivalBody;
        private bool performing;

        public bool RivalVisible => rivalRoot != null;
        /// <summary>Установка соперника в её собственных координатах.</summary>
        public List<StrikePad> RivalPads { get; private set; }
        /// <summary>Кончик палочки соперника на сцене; для проверки.</summary>
        public Vector3 RivalTip(int hand) => rivalSticks[hand].TransformPoint(0, (float)StageModel.StickLength, 0);

        /// <param name="outfit">Внешность 0..4.</param>
        public void ShowRival(int outfit, Gear shells, string instrument = Melodic.Kit) => ShowPlayer(outfit, shells, instrument, false);

        /// <summary>Исполнитель за установкой игрока: для просмотра записи со стороны.</summary>
        public void ShowPerformer(int outfit, Gear shells) => ShowPlayer(outfit, shells, Instrument, true);

        private void ShowPlayer(int outfit, Gear shells, string instrument, bool here)
        {
            HideRival();
            performing = here;
            if (here) foreach (StickView own in sticks) own?.Root.gameObject.SetActive(false);
            if (!here) foreach (GameObject neighbour in leftSide) neighbour.SetActive(false);
            rivalRoot = Child("Rival", transform);
            Vector3 place = here ? Vector3.zero : StageModel.RivalPlace.ToUnity();
            rivalRoot.transform.position = place;
            if (!here) rivalRoot.transform.rotation = Quaternion.LookRotation(new Vector3(-place.x * 0.8f, 0, -place.z));
            rivalShell = new Material(look.Surface(Finish.Shell)) { name = "Rival shell" };
            StageLook.Paint(rivalShell, shells);

            RivalPads = here ? Pads : StageModel.Pads(instrument, false, -0.03, 0, 1, shells.Size);
            List<ModelPart> parts = here ? new List<ModelPart>() : StageModel.Kit(instrument, RivalPads.Where(p => p.Instrument != InstrumentIds.Kick).ToList(), shells.Depth);
            foreach (StrikePad pad in RivalPads.Where(p => !here && p.Instrument != InstrumentIds.Kick))
            {
                Transform root = Child(pad.Instrument, rivalRoot.transform).transform;
                root.localPosition = pad.Center.ToUnity();
                Dress(BuildGroup(parts.Where(p => p.Instrument == pad.Instrument), root, pad.Center.ToUnity()));
                ModelPart ring = StageModel.Edge(pad, 48);
                rivalPads[pad.Instrument] = new RivalPad { Root = root, Glow = CreatePart(ring, root, pad.Center.ToUnity()), Color = Colors[pad.Instrument], Cymbal = InstrumentIds.IsCymbal(pad.Instrument) };
            }
            Dress(BuildGroup(parts.Where(p => p.Instrument.Length == 0), rivalRoot.transform, Vector3.zero));
            List<ModelPart> person = StageModel.Drummer(outfit);
            bool Still(ModelPart p) => p.Name.StartsWith("stool") || p.Name.StartsWith("rival");
            BuildGroup(person.Where(p => Still(p) && !(here && p.Name.StartsWith("rival"))), rivalRoot.transform, Vector3.zero);
            rivalBody = Child("Body", rivalRoot.transform).transform;
            BuildGroup(person.Where(p => !Still(p)), rivalBody, Vector3.zero);
            (List<ModelPart> upper, List<ModelPart> fore) = StageModel.DrummerArm(outfit);
            for (int i = 0; i < 2; i++)
            {
                upperArms[i] = Child("Upper arm", rivalRoot.transform).transform;
                BuildGroup(upper, upperArms[i], Vector3.zero);
                foreArms[i] = Child("Forearm", rivalRoot.transform).transform;
                BuildGroup(fore, foreArms[i], Vector3.zero);
                Renderer stick = CreatePart(new ModelPart { Name = "Stick", Mesh = StageModel.Stick(), Finish = Finish.Wood }, rivalRoot.transform, Vector3.zero);
                rivalSticks[i] = stick.transform;
                SetMallet(stick.transform, instrument);
            }
            MoveRival(null, 0);

            void Dress(List<Renderer> renderers) { foreach (Renderer r in renderers) if (r.sharedMaterial == look.Surface(Finish.Shell)) r.sharedMaterial = rivalShell; }
        }

        public void HideRival()
        {
            if (rivalRoot == null) return;
            Discard(rivalRoot);
            Destroy(rivalShell);
            rivalRoot = null;
            rivalPads.Clear();
            if (performing) foreach (StickView own in sticks) own?.Root.gameObject.SetActive(!handSticks);
            performing = false;
            foreach (GameObject neighbour in leftSide) neighbour.SetActive(true);
        }

        /// <summary>Поза по времени музыки: при паузе соперник замирает вместе с ней.</summary>
        public void MoveRival(DrummerMotion motion, double time)
        {
            if (rivalRoot == null) return;
            for (int i = 0; i < 2; i++)
            {
                Vec3 tip = motion == null ? DrummerMotion.Rest(i) : motion.Tip(i, time), hand = DrummerMotion.Hand(i, tip), shoulder = DrummerMotion.Shoulder(i);
                Vec3 reach = hand - shoulder;
                const double Longest = DrummerMotion.UpperArm + DrummerMotion.ForeArm;
                // До дальней тарелки рука тянется вместе с плечом.
                if (reach.Length > Longest) shoulder = hand - reach.Normalized() * Longest;
                Vec3 elbow = DrummerMotion.Elbow(shoulder, hand, new Vec3(i == 0 ? -0.7 : 0.7, -1, -0.25));
                Bone(upperArms[i], shoulder, elbow);
                Bone(foreArms[i], elbow, hand);
                Vec3 handle = tip + (hand - tip).Normalized() * StageModel.StickLength;
                Bone(rivalSticks[i], handle, tip);
            }
            float nod = motion == null ? 0 : Mathf.Sin((float)(time * bpm / 60 % 2) * Mathf.PI);
            rivalBody.localRotation = Quaternion.Euler(nod * 1.6f, 0, 0);
        }

        private static void Bone(Transform bone, Vec3 from, Vec3 to)
        {
            bone.localPosition = from.ToUnity();
            bone.localRotation = Quaternion.FromToRotation(Vector3.up, (to - from).ToUnity());
        }

        /// <summary>Отмечает удар соперника и возвращает его место на сцене для звука.</summary>
        public Vector3 FlashRival(string instrument)
        {
            if (rivalRoot == null) return Vector3.zero;
            if (!rivalPads.TryGetValue(instrument, out RivalPad pad)) return rivalRoot.transform.TransformPoint(0, 0.3f, 0.9f);
            pad.Flash = ReducedEffects ? 0.4f : 1;
            return pad.Root.position;
        }

        private void FadeRival()
        {
            if (rivalRoot == null) return;
            foreach (RivalPad pad in rivalPads.Values)
            {
                pad.Flash = Mathf.Max(0, pad.Flash - Time.deltaTime * 4.5f);
                Tint(pad.Glow, pad.Color * 0.2f, 0.9f + pad.Flash * 3.5f);
                if (pad.Cymbal) pad.Root.localRotation = Quaternion.Euler(Mathf.Sin(pad.Flash * 12) * pad.Flash * 6, 0, 0);
            }
        }
    }
}
