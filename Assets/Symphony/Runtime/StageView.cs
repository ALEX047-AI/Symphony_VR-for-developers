using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Строит установку, площадку и дорожки нот из моделей ядра; показывает удары.</summary>
    public sealed class StageView : MonoBehaviour
    {
        private const float MetersPerSecond = 3f;
        private const float Approach = (float)StageModel.LaneLength / MetersPerSecond; // с от появления ноты до барабана
        private const int PoolSize = 64;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        public static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>
        {
            [InstrumentIds.Kick] = new Color(1f, 0.42f, 0.3f), [InstrumentIds.Snare] = new Color(0.2f, 0.75f, 1f),
            [InstrumentIds.HiHat] = new Color(1f, 0.8f, 0.3f), [InstrumentIds.Tom] = new Color(0.65f, 0.45f, 1f),
            [InstrumentIds.Crash] = new Color(0.4f, 1f, 0.65f)
        };

        private sealed class PadView { public Transform Root; public Renderer Glow, Lane; public float Flash; public Color Color; }

        private readonly Dictionary<string, PadView> padViews = new Dictionary<string, PadView>();
        private readonly Dictionary<string, Mesh> noteMeshes = new Dictionary<string, Mesh>();
        private readonly List<MeshFilter> pool = new List<MeshFilter>();
        private readonly List<Renderer> poolRenderers = new List<Renderer>();
        private MaterialPropertyBlock block;
        private Material baseMaterial;
        private GameObject kitRoot, venueRoot, peopleRoot;
        private readonly List<Transform> crowd = new List<Transform>();
        private readonly List<(Transform Body, Transform Arm)> musicians = new List<(Transform, Transform)>();
        private Transform leftArm, rightArm;
        private string venueId;
        private float energy;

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
            ShowVenue(profile.Venue, profile.LowDetail);
            foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional) light.shadows = profile.LowQuality ? LightShadows.None : LightShadows.Soft;
            if (kitRoot != null) Discard(kitRoot);
            padViews.Clear();
            Pads = StageModel.Pads(profile.LeftHanded, profile.HeightOffset + (profile.Seated ? -0.12 : 0), profile.KitDistance);
            kitRoot = new GameObject("Kit");
            kitRoot.transform.SetParent(transform, false);
            List<ModelPart> parts = StageModel.Kit(Pads);
            foreach (StrikePad pad in Pads)
            {
                var root = new GameObject(pad.Instrument).transform;
                root.SetParent(kitRoot.transform, false);
                root.position = pad.Center.ToUnity();
                BuildGroup(parts.Where(p => p.Instrument == pad.Instrument), root, pad.Center.ToUnity());
                double r = pad.Radius;
                var ring = new ModelPart
                {
                    Name = "ring", Finish = Finish.Glow, Position = pad.Center, Up = pad.Normal,
                    Mesh = MeshData.Lathe(new[,] { { r * 1.03, 0.004 }, { r * 1.06, 0.004 }, { r * 1.06, 0.01 }, { r * 1.03, 0.01 } }, 40)
                };
                padViews[pad.Instrument] = new PadView
                {
                    Root = root, Glow = CreatePart(ring, root, pad.Center.ToUnity()), Color = Colors[pad.Instrument],
                    Lane = BuildGroup(StageModel.Lane(pad), kitRoot.transform, Vector3.zero)[0]
                };
                if (!noteMeshes.ContainsKey(pad.Instrument)) noteMeshes[pad.Instrument] = CreateNoteMesh(pad);
            }
            BuildGroup(parts.Where(p => p.Instrument.Length == 0), kitRoot.transform, Vector3.zero);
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
            var part = new ModelPart { Name = "note-" + pad.Instrument, Up = pad.Normal, Mesh = MeshData.Lathe(new[,] { { 0, -0.02 }, { r * 0.85, -0.02 }, { r, 0 }, { r * 0.85, 0.02 }, { 0, 0.02 } }, sides, sides < 32) };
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
                    view.transform.position = pad.Root.position + new Vector3(0, 0.02f + d * (float)StageModel.LaneRise, d);
                    view.transform.localScale = Vector3.one * (notes[i].Velocity >= 0.9 ? 1.15f : 1f);
                    Tint(poolRenderers[used], pad.Color, left < 0 ? 0.3f : 1.4f);
                    if (!view.gameObject.activeSelf) view.gameObject.SetActive(true);
                    used++;
                }
            }
            lanesVisible = engine != null;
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

        private bool lanesVisible;

        /// <summary>Движение людей и света от положения в такте, а не от кадров: при паузе сцена замирает вместе с музыкой.</summary>
        public void ShowBeat(double beat, int beatsPerBar, bool playing)
        {
            energy = Mathf.MoveTowards(energy, playing ? 1 : 0.25f, Time.deltaTime);
            float amount = ReducedEffects ? 0.3f : 1;
            for (int g = 0; g < crowd.Count; g++)
            {
                float phase = (float)((beat + g * 0.12) % 2) * Mathf.PI;
                crowd[g].localPosition = new Vector3(Mathf.Sin(phase) * 0.03f, Mathf.Abs(Mathf.Sin(phase)) * 0.07f, 0) * (energy * amount);
            }
            for (int m = 0; m < musicians.Count; m++)
            {
                // Тело качается по такту вокруг ступней, рука играет восьмыми.
                float sway = Mathf.Sin((float)(beat % 4) * Mathf.PI / 2 + m) * energy * amount, stroke = Mathf.Abs(Mathf.Cos((float)(beat % 1) * Mathf.PI * 2)) * energy;
                musicians[m].Body.localRotation = Quaternion.Euler(0, 0, sway * 1.2f);
                musicians[m].Arm.localRotation = Quaternion.Euler(-stroke * 7, 0, 0);
            }
            if (rightArm != null)
            {
                // Рисунок дирижёра: сильная доля вниз, остальные — в стороны и вверх.
                double place = beat % beatsPerBar;
                float down = Mathf.Pow(1 - (float)(place % 1), 2), side = place < 1 ? 0 : (int)place % 2 == 1 ? -1 : 1;
                rightArm.localRotation = Quaternion.Euler((-25 + 45 * down * (place < 1 ? 1 : 0.6f)) * energy, side * 22 * energy, 0);
                leftArm.localRotation = Quaternion.Euler((-15 + 25 * down) * energy, 0, 0);
            }
            float pulse = 1.2f + (playing ? Mathf.Pow(1 - (float)(beat - System.Math.Floor(beat)), 3) * 1.4f * amount : 0.4f);
            MaterialFor(Finish.Glow).SetColor(Emission, VenueLight() * pulse);
        }

        private Color VenueLight() => venueId == "arena" ? new Color(0.15f, 0.65f, 1f) : venueId == "hall" ? new Color(1f, 0.66f, 0.3f) : new Color(0.3f, 0.9f, 0.7f);

        public string VenueId => venueId;

        public void ShowVenue(string id, bool withoutCrowd)
        {
            if (venueId != id) BuildVenue(id);
            foreach (Transform group in crowd) group.gameObject.SetActive(!withoutCrowd);
        }

        private void BuildVenue(string id)
        {
            venueId = id;
            if (venueRoot != null) { Discard(venueRoot); Discard(peopleRoot); }
            crowd.Clear();
            musicians.Clear();
            leftArm = rightArm = null;
            venueRoot = Child("Venue", transform);
            BuildGroup(StageModel.Venue(id), venueRoot.transform, Vector3.zero);
            peopleRoot = Child("People", transform);
            foreach (List<ModelPart> group in StageModel.Crowd(id))
            {
                GameObject root = Child("Crowd", peopleRoot.transform);
                BuildGroup(group, root.transform, Vector3.zero);
                crowd.Add(root.transform);
            }
            if (id != "studio") // в студии игрок занимается один
            {
                List<ModelPart> conductor = StageModel.Conductor();
                BuildGroup(conductor.Where(p => !p.Name.StartsWith("arm")), peopleRoot.transform, Vector3.zero);
                leftArm = Arm(conductor, "arm-left", peopleRoot);
                rightArm = Arm(conductor, "arm-right", peopleRoot);
                foreach (List<ModelPart> musician in StageModel.Musicians())
                {
                    GameObject root = Child("Musician", peopleRoot.transform);
                    Vector3 feet = musician[0].Position.ToUnity();
                    root.transform.position = feet;
                    BuildGroup(musician.Where(p => !p.Name.StartsWith("arm-move")), root.transform, feet);
                    musicians.Add((root.transform, Arm(musician, "arm-move", root)));
                }
            }
            foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.name == "Blue rim") light.color = VenueLight();
                else if (light.name == "Violet rim") light.color = id == "arena" ? new Color(0.6f, 0.3f, 1f) : new Color(1f, 0.75f, 0.5f);
            }
            RenderSettings.ambientLight = id == "arena" ? new Color(0.12f, 0.13f, 0.2f) : id == "hall" ? new Color(0.24f, 0.18f, 0.13f) : new Color(0.26f, 0.27f, 0.28f);
        }

        private Transform Arm(List<ModelPart> figure, string label, GameObject parent)
        {
            List<ModelPart> parts = figure.Where(p => p.Name.StartsWith(label)).ToList();
            GameObject root = Child(label, parent.transform);
            root.transform.position = parts[0].Position.ToUnity();
            BuildGroup(parts, root.transform, parts[0].Position.ToUnity());
            return root.transform;
        }

        // Сетки созданы кодом, поэтому вместе с объектом их нужно удалить явно.
        private static void Discard(GameObject root)
        {
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true)) Destroy(filter.sharedMesh);
            Destroy(root);
        }

        private void LateUpdate()
        {
            foreach (PadView pad in padViews.Values)
            {
                pad.Flash = Mathf.Max(0, pad.Flash - Time.deltaTime * 5);
                Tint(pad.Glow, pad.Color, 0.5f + pad.Flash * 2);
                if (pad.Lane.enabled != lanesVisible) pad.Lane.enabled = lanesVisible;
                if (lanesVisible) Tint(pad.Lane, pad.Color * 0.6f, 0.25f + pad.Flash);
                pad.Root.localScale = Vector3.one * (1 + (ReducedEffects ? 0 : pad.Flash * 0.03f));
            }
        }

        private void Tint(Renderer target, Color color, float glow)
        {
            block.SetColor(BaseColor, color);
            block.SetColor(Emission, color * glow);
            target.SetPropertyBlock(block);
        }

        private static GameObject Child(string label, Transform parent)
        {
            var child = new GameObject(label);
            child.transform.SetParent(parent, false);
            return child;
        }

        private List<Renderer> BuildGroup(IEnumerable<ModelPart> parts, Transform parent, Vector3 pivot)
        {
            var result = new List<Renderer>();
            foreach (IGrouping<Finish, ModelPart> group in parts.GroupBy(p => p.Finish))
                result.Add(CreateRenderer(group.Key.ToString(), Conversions.Combine(group, pivot, group.Key.ToString()), group.Key, parent));
            return result;
        }

        private readonly Dictionary<Finish, Material> materials = new Dictionary<Finish, Material>();

        private Renderer CreatePart(ModelPart part, Transform parent, Vector3 pivot) => CreateRenderer(part.Name, part.ToUnityMesh(pivot), part.Finish, parent);

        private Renderer CreateRenderer(string label, Mesh mesh, Finish finish, Transform parent)
        {
            GameObject child = Child(label, parent);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            Renderer renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = MaterialFor(finish);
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
                case Finish.Wood: return (new Color(0.3f, 0.19f, 0.11f), 0, 0.5f, 0);
                case Finish.Glow: return (new Color(0.15f, 0.65f, 1f), 0, 0.5f, 1.8f);
                default: return (new Color(0.06f, 0.065f, 0.09f), 0.2f, 0.6f, 0);
            }
        }
    }
}
