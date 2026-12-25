using System.Collections.Generic;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Строит установку, площадку и дорожки нот из моделей ядра; показывает удары.</summary>
    public sealed class StageView : MonoBehaviour
    {
        private const float Approach = 2f;        // с от появления ноты до барабана
        private const float MetersPerSecond = 3f;
        private const int PoolSize = 64;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        public static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>
        {
            [InstrumentIds.Kick] = new Color(1f, 0.42f, 0.3f), [InstrumentIds.Snare] = new Color(0.2f, 0.75f, 1f),
            [InstrumentIds.HiHat] = new Color(1f, 0.8f, 0.3f), [InstrumentIds.Tom] = new Color(0.65f, 0.45f, 1f),
            [InstrumentIds.Crash] = new Color(0.4f, 1f, 0.65f)
        };

        private sealed class PadView { public Transform Root; public Renderer Glow; public float Flash; public Color Color; }

        private readonly Dictionary<string, PadView> padViews = new Dictionary<string, PadView>();
        private readonly Dictionary<string, Mesh> noteMeshes = new Dictionary<string, Mesh>();
        private readonly List<MeshFilter> pool = new List<MeshFilter>();
        private readonly List<Renderer> poolRenderers = new List<Renderer>();
        private MaterialPropertyBlock block;
        private Material baseMaterial;
        private GameObject kitRoot, venueRoot;

        public List<StrikePad> Pads { get; private set; }
        public int ActiveNotes { get; private set; }
        public float NoteSpeed { get; set; } = 1;
        public bool ReducedEffects { get; set; }

        public void Build(PlayerProfile profile)
        {
            block = block ?? new MaterialPropertyBlock();
            if (baseMaterial == null)
            {
                baseMaterial = Resources.Load<Material>("SymphonySurface");
                if (baseMaterial == null) throw new MissingReferenceException("Нет материала SymphonySurface. Выполните меню Symphony > Настроить проект.");
            }
            ReducedEffects = profile.ReducedEffects;
            NoteSpeed = (float)profile.NoteSpeed;
            if (venueRoot == null) venueRoot = BuildParts("Venue", StageModel.Venue());
            if (kitRoot != null) Destroy(kitRoot);
            padViews.Clear();
            Pads = StageModel.Pads(profile.LeftHanded, profile.HeightOffset + (profile.Seated ? -0.12 : 0));
            kitRoot = new GameObject("Kit");
            kitRoot.transform.SetParent(transform, false);
            List<ModelPart> parts = StageModel.Kit(Pads);
            foreach (StrikePad pad in Pads)
            {
                var root = new GameObject(pad.Instrument).transform;
                root.SetParent(kitRoot.transform, false);
                root.position = pad.Center.ToUnity();
                foreach (ModelPart part in parts)
                    if (part.Instrument == pad.Instrument) CreatePart(part, root, pad.Center.ToUnity());
                double r = pad.Radius;
                var ring = new ModelPart
                {
                    Name = "ring", Finish = Finish.Glow, Position = pad.Center, Up = pad.Normal,
                    Mesh = MeshData.Lathe(new[,] { { r * 1.03, 0.004 }, { r * 1.06, 0.004 }, { r * 1.06, 0.01 }, { r * 1.03, 0.01 } }, 40)
                };
                padViews[pad.Instrument] = new PadView { Root = root, Glow = CreatePart(ring, root, pad.Center.ToUnity()), Color = Colors[pad.Instrument] };
                if (!noteMeshes.ContainsKey(pad.Instrument)) noteMeshes[pad.Instrument] = CreateNoteMesh(pad);
            }
            foreach (ModelPart part in parts)
                if (part.Instrument.Length == 0) CreatePart(part, kitRoot.transform, Vector3.zero);
            while (pool.Count < PoolSize)
            {
                var note = new GameObject("Note");
                note.transform.SetParent(transform, false);
                pool.Add(note.AddComponent<MeshFilter>());
                Renderer renderer = note.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = baseMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                poolRenderers.Add(renderer);
                note.SetActive(false);
            }
        }

        // Форма ноты различается у каждого инструмента: дорожки читаются не только по цвету.
        private static Mesh CreateNoteMesh(StrikePad pad)
        {
            int sides = pad.Instrument == InstrumentIds.Kick ? 4 : pad.Instrument == InstrumentIds.Snare ? 32
                : pad.Instrument == InstrumentIds.HiHat ? 3 : pad.Instrument == InstrumentIds.Tom ? 6 : 5;
            double r = pad.Radius * 0.75;
            var part = new ModelPart { Name = "note-" + pad.Instrument, Up = pad.Normal, Mesh = MeshData.Lathe(new[,] { { 0, -0.02 }, { r * 0.85, -0.02 }, { r, 0 }, { r * 0.85, 0.02 }, { 0, 0.02 } }, sides) };
            return part.ToUnityMesh(Vector3.zero);
        }

        /// <summary>Положение ноты вычисляется от целевого времени, а не накапливается по кадрам.</summary>
        public void ShowNotes(RhythmEngine engine, double songTime)
        {
            int used = 0;
            float approach = Approach / NoteSpeed, speed = MetersPerSecond * NoteSpeed;
            if (engine != null)
            {
                List<BeatmapNote> notes = engine.Map.Notes;
                for (int i = FirstVisible(notes, songTime - 0.15); i < notes.Count && used < PoolSize; i++)
                {
                    float left = (float)(notes[i].Time - songTime);
                    if (left > approach) break;
                    if (engine.GetState(i) != NoteState.Pending) continue;
                    PadView pad = padViews[notes[i].Instrument];
                    MeshFilter view = pool[used];
                    view.sharedMesh = noteMeshes[notes[i].Instrument];
                    float d = Mathf.Max(0, left) * speed;
                    view.transform.position = pad.Root.position + new Vector3(0, 0.02f + d * 0.22f, d);
                    view.transform.localScale = Vector3.one * (notes[i].Velocity >= 0.9 ? 1.15f : 1f);
                    Tint(poolRenderers[used], pad.Color, left < 0 ? 0.3f : 1.4f);
                    if (!view.gameObject.activeSelf) view.gameObject.SetActive(true);
                    used++;
                }
            }
            for (int i = used; i < ActiveNotes; i++) pool[i].gameObject.SetActive(false);
            ActiveNotes = used;
        }

        private static int FirstVisible(List<BeatmapNote> notes, double time)
        {
            int low = 0, high = notes.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (notes[middle].Time < time) low = middle + 1; else high = middle;
            }
            return low;
        }

        public void Flash(string instrument, double velocity)
        {
            if (padViews.TryGetValue(instrument, out PadView pad)) pad.Flash = ReducedEffects ? 0.4f : 0.6f + (float)velocity;
        }

        private void LateUpdate()
        {
            foreach (PadView pad in padViews.Values)
            {
                pad.Flash = Mathf.Max(0, pad.Flash - Time.deltaTime * 5);
                Tint(pad.Glow, pad.Color, 0.5f + pad.Flash * 2);
                pad.Root.localScale = Vector3.one * (1 + (ReducedEffects ? 0 : pad.Flash * 0.03f));
            }
        }

        private void Tint(Renderer target, Color color, float glow)
        {
            block.SetColor(BaseColor, color);
            block.SetColor(Emission, color * glow);
            target.SetPropertyBlock(block);
        }

        private GameObject BuildParts(string label, List<ModelPart> parts)
        {
            var root = new GameObject(label);
            root.transform.SetParent(transform, false);
            foreach (ModelPart part in parts) CreatePart(part, root.transform, Vector3.zero);
            return root;
        }

        private readonly Dictionary<Finish, Material> materials = new Dictionary<Finish, Material>();

        private Renderer CreatePart(ModelPart part, Transform parent, Vector3 pivot)
        {
            var child = new GameObject(part.Name);
            child.transform.SetParent(parent, false);
            child.AddComponent<MeshFilter>().sharedMesh = part.ToUnityMesh(pivot);
            Renderer renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = MaterialFor(part.Finish);
            return renderer;
        }

        private Material MaterialFor(Finish finish)
        {
            if (materials.TryGetValue(finish, out Material material)) return material;
            material = new Material(baseMaterial) { name = finish.ToString() };
            (Color color, float metallic, float smoothness, float glow) = Surface(finish);
            material.SetColor(BaseColor, color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            material.SetColor(Emission, color * glow);
            return materials[finish] = material;
        }

        private static (Color, float, float, float) Surface(Finish finish)
        {
            switch (finish)
            {
                case Finish.Shell: return (new Color(0.16f, 0.1f, 0.42f), 0.35f, 0.85f, 0);
                case Finish.Metal: return (new Color(0.72f, 0.75f, 0.8f), 0.9f, 0.75f, 0);
                case Finish.Skin: return (new Color(0.9f, 0.9f, 0.88f), 0, 0.35f, 0);
                case Finish.Cymbal: return (new Color(0.95f, 0.72f, 0.3f), 0.9f, 0.7f, 0);
                case Finish.Rubber: return (new Color(0.05f, 0.05f, 0.06f), 0, 0.25f, 0);
                case Finish.Wood: return (new Color(0.4f, 0.22f, 0.1f), 0, 0.5f, 0);
                case Finish.Glow: return (new Color(0.15f, 0.65f, 1f), 0, 0.5f, 1.8f);
                default: return (new Color(0.06f, 0.065f, 0.09f), 0.2f, 0.6f, 0);
            }
        }
    }
}
