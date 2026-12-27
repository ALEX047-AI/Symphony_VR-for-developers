using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Строит установку, площадку и дорожки нот из моделей ядра; показывает удары.</summary>
    public sealed partial class StageView : MonoBehaviour
    {
        private const float MetersPerSecond = 3f;
        private const float Approach = (float)StageModel.LaneLength / MetersPerSecond; // с от появления ноты до барабана
        private const int PoolSize = 64;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor");
        private static readonly int CrowdMotion = Shader.PropertyToID("_StageCrowd");
        private static readonly int GlowColor = Shader.PropertyToID("_Color"), Value = Shader.PropertyToID("_Value"), Scroll = Shader.PropertyToID("_Scroll");

        private static readonly Dictionary<string, Color> Classic = new Dictionary<string, Color>
        {
            [InstrumentIds.Kick] = new Color(1f, 0.36f, 0.25f), [InstrumentIds.Snare] = new Color(0.16f, 0.7f, 1f),
            [InstrumentIds.HiHat] = new Color(1f, 0.76f, 0.2f), [InstrumentIds.Tom] = new Color(0.62f, 0.38f, 1f),
            [InstrumentIds.Crash] = new Color(0.3f, 1f, 0.6f), [InstrumentIds.Floor] = new Color(1f, 0.36f, 0.74f), [InstrumentIds.Ride] = new Color(0.78f, 0.9f, 1f)
        };

        /// <summary>Цвета инструментов: обычные или купленный набор.</summary>
        public static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>(Classic);

        // Бруски окрашены по порядку, от красного слева до фиолетового справа: место ноты видно и по цвету.
        static StageView()
        {
            foreach (string profile in new[] { Melodic.Marimba, Melodic.Timpani })
                for (int i = 0; i < Melodic.Lanes(profile).Count; i++) Colors[Melodic.Lanes(profile)[i]] = Color.HSVToRGB(0.02f + 0.8f * i / Melodic.Lanes(profile).Count, 0.72f, 1);
        }

        /// <summary>Надевает на палочку головку для маримбы, колокольчиков или литавр либо снимает её.</summary>
        public void SetMallet(Transform stick, string profile)
        {
            Transform old = stick.Find("Mallet");
            if (old != null) { Destroy(old.GetComponent<MeshFilter>().sharedMesh); Destroy(old.gameObject); old.name = "Old"; }
            ModelPart head = StageModel.Mallet(profile);
            if (head != null) CreatePart(head, stick, Vector3.zero);
        }

        private sealed class PadView
        {
            public StrikePad Pad;
            public Transform Root;
            public Renderer Glow, Lane, Ribbon, Burst;
            public float Flash, Age = 1, Swing;
            public Color Color;
            public int Hits;
        }

        private sealed class NoteView { public GameObject Root; public MeshFilter Shape; public Renderer Body, Halo; public Transform HaloRoot; }

        /// <summary>Палочка на компьютере: бьёт по барабану в момент удара и возвращается в исходное положение.</summary>
        private sealed class StickView { public Transform Root; public Vector3 Rest, Tip, From; public PadView Target; public float Since = 9; }

        /// <summary>Рука музыканта из двух костей: кисть идёт по жесту, локоть вычисляется, смычок остаётся в руке.</summary>
        private sealed class LiveArm { public Transform Upper, Fore, Tool; public Gesture Gesture; public Vector3 Pivot; }

        private readonly Dictionary<string, PadView> padViews = new Dictionary<string, PadView>();
        private readonly Dictionary<string, Mesh> noteMeshes = new Dictionary<string, Mesh>();
        private readonly List<NoteView> pool = new List<NoteView>();
        private readonly StickView[] sticks = new StickView[2];
        private readonly List<Transform> crowd = new List<Transform>();
        private readonly List<(Transform Body, Vector3 Place, bool Dances)> musicians = new List<(Transform, Vector3, bool)>();
        private readonly List<LiveArm> arms = new List<LiveArm>();
        private GameObject conductorRoot;
        private readonly List<GameObject> leftSide = new List<GameObject>(); // уступают место сопернику
        private readonly List<(Transform Root, Quaternion Base, Material Light, bool Moving)> beams = new List<(Transform, Quaternion, Material, bool)>();
        private StageLook look;
        private Material noteMaterial, haloMaterial, ribbonMaterial, burstMaterial, mirrorGlow, mirrorScreen;
        private Mesh quad;
        private MaterialPropertyBlock block;
        private GameObject kitRoot, venueRoot, peopleRoot;
        private Transform viewer;
        private string venueId, baseVenue = "arena", band = "duo";
        private VenueTheme theme;
        private string lightStyle = "wave";
        private float lightPower = 1, lightMotion = 1, hazePower = 1, crowdMotion = 1;
        private Beatmap tempoOf;
        private TempoMap tempo;
        private (double Beat, int Bars) shownBeat = (0, 4);
        private float energy, bpm = 120;
        private bool lanesVisible, handSticks;

        private readonly PictureScaler scaler = new PictureScaler();
        private bool sharpen;
        private bool fitPicture;
        private float laneLight = 1;

        public List<StrikePad> Pads { get; private set; }
        /// <summary>На чём играют сейчас; новая установка появляется при следующем Build.</summary>
        public string Instrument { get; set; } = Melodic.Kit;
        private string notesOf = Melodic.Kit;
        public int ActiveNotes { get; private set; }
        public float NoteSpeed { get; set; } = 1;
        public bool ReducedEffects { get; set; }
        /// <summary>Не уменьшать картинку: нужно для снимков.</summary>
        public bool KeepSharp { get; set; }
        /// <summary>Восторг зала 0..1: растёт с серией попаданий.</summary>
        public float Cheer { get; set; }
        private float cheer;
        public double PictureScale => scaler.Scale;
        public string VenueId => venueId;
        /// <summary>Готовая площадка, на которой построена своя.</summary>
        public string BaseVenue => baseVenue;
        public Color AccentColor => look.Accent;
        /// <summary>Свои площадки; без них известны только готовые.</summary>
        public VenueThemes Themes { get; set; }

        public void UseLight(PlayerProfile profile)
        {
            lightStyle = profile.LightStyle;
            lightMotion = (float)profile.LightMotion;
            crowdMotion = (float)profile.CrowdMotion;
            bool repaint = lightPower != (float)profile.LightPower || hazePower != (float)profile.HazePower;
            lightPower = (float)profile.LightPower;
            hazePower = (float)profile.HazePower;
            if (repaint && venueId != null) look.Apply(baseVenue, theme, hazePower, lightPower);
        }

        /// <summary>Показывает новый свет, пока музыка стоит на паузе.</summary>
        public void Relight() => ShowBeat(shownBeat.Beat, shownBeat.Bars, true);

        /// <summary>Файл площадки изменился: при следующем показе она строится заново.</summary>
        public void ForgetVenue() => venueId = null;

        /// <param name="headset">В шлеме палочки держит игрок, а обработка кадра выключена.</param>
        /// <param name="tried">Предмет, который примеряют в магазине.</param>
        public void Build(PlayerProfile profile, bool headset = false, Gear tried = null)
        {
            Gear Worn(string kind) => tried != null && tried.Kind == kind ? tried : profile.Wardrobe.Equipped(kind);
            Gear shells = Worn("drums"), colors = Worn("notes");
            foreach (string id in InstrumentIds.All) Colors[id] = colors.Palette.Length == 0 ? Classic[id] : colors.Palette[InstrumentIds.IndexOf(id)].ToColor();
            block = block ?? new MaterialPropertyBlock();
            if (look == null) Prepare();
            ReducedEffects = profile.ReducedEffects;
            NoteSpeed = (float)profile.NoteSpeed;
            laneLight = (float)profile.LaneLight;
            handSticks = headset;
            Camera view = Camera.main;
            viewer = view == null ? null : view.transform;
            if (view != null) look.SetQuality(view, !profile.LowQuality && !headset && !Application.isMobilePlatform);
            scaler.Reset();
            fitPicture = !headset;
            StageLook.SetScale((float)scaler.Scale);
            sharpen = !profile.LowQuality;
            if (look.Dress(shells, Worn("cymbals"), Worn("light")) && venueId != null) look.Apply(baseVenue, theme, hazePower, lightPower);
            UseLight(profile);
            string worn = Worn("band").Id;
            if (worn != band) { band = worn; if (venueId != null && peopleRoot != null) BuildPeople(baseVenue); }
            ShowVenue(profile.Venue, profile.LowDetail);
            foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional)
                {
                    light.shadows = profile.LowQuality ? LightShadows.None : LightShadows.Soft;
                    light.shadowStrength = 0.84f; // в тени остаётся видно форму
                }
            if (kitRoot != null) Discard(kitRoot);
            padViews.Clear();
            Pads = StageModel.Pads(Instrument, profile.LeftHanded, profile.HeightOffset + (profile.Seated ? -0.12 : 0), profile.KitDistance, profile.KitScale, shells.Size);
            kitRoot = Child("Kit", transform);
            List<ModelPart> parts = StageModel.Kit(Instrument, Pads, shells.Depth);
            if (notesOf != Instrument)
            {
                foreach (Mesh old in noteMeshes.Values) Destroy(old);
                noteMeshes.Clear();
                notesOf = Instrument;
            }
            foreach (StrikePad pad in Pads) BuildPad(pad, parts);
            BuildGroup(parts.Where(p => p.Instrument.Length == 0), kitRoot.transform, Vector3.zero);
            while (pool.Count < PoolSize) pool.Add(CreateNote());
            StageLook.Paint(StickMaterial, Worn("sticks"));
            for (int i = 0; i < 2; i++)
            {
                if (sticks[i] == null)
                {
                    var stick = new ModelPart { Name = "Stick", Mesh = StageModel.Stick(), Finish = Finish.Wood };
                    Renderer wood = CreatePart(stick, transform, Vector3.zero);
                    wood.sharedMaterial = StickMaterial;
                    sticks[i] = new StickView { Root = wood.transform };
                }
                SetMallet(sticks[i].Root, Instrument);
                float side = i == 0 ? -1 : 1;
                sticks[i].Rest = new Vector3(side * 0.13f, (float)Pads[1].Center.Y + 0.2f, (float)Pads[1].Center.Z - 0.02f);
                sticks[i].Tip = sticks[i].From = sticks[i].Rest;
                sticks[i].Target = null;
                sticks[i].Root.gameObject.SetActive(!headset && !performing);
            }
        }

        /// <summary>Дерево, лак или металл палочек; общий материал для стола и шлема.</summary>
        public Material StickMaterial { get; private set; }

        private void Prepare()
        {
            look = new StageLook();
            StickMaterial = new Material(look.Surface(Finish.Wood)) { name = "Stick" };
            quad = new Mesh { name = "Quad", vertices = new[] { new Vector3(-1, -1), new Vector3(1, -1), new Vector3(1, 1), new Vector3(-1, 1) }, uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up }, colors = Enumerable.Repeat(Color.white, 4).ToArray(), normals = Enumerable.Repeat(Vector3.back, 4).ToArray(), triangles = new[] { 0, 2, 1, 0, 3, 2 } };
            noteMaterial = new Material(look.Surface(Finish.Shell)) { name = "Note" };
            noteMaterial.SetFloat("_Kind", 0);
            haloMaterial = look.Glow(6, Color.white);
            ribbonMaterial = look.Glow(4, Color.white);
            burstMaterial = look.Glow(5, Color.white);
            mirrorGlow = look.Glow(0, Color.white, true);
            mirrorScreen = look.Glow(3, Color.white, true);
        }

        private void BuildPad(StrikePad pad, List<ModelPart> parts)
        {
            Transform root = Child(pad.Instrument, kitRoot.transform).transform;
            Vector3 center = pad.Center.ToUnity(), normal = pad.Normal.ToUnity();
            root.position = center;
            BuildGroup(parts.Where(p => p.Instrument == pad.Instrument), root, center);
            double r = pad.Radius;
            ModelPart ring = StageModel.Edge(pad);
            Color color = Colors[pad.Instrument];
            // Полупрозрачная дорожка между рельсами: по ней видны линии долей.
            Vector3 along = new Vector3(0, (float)StageModel.LaneRise, 1) * (float)StageModel.LaneLength, half = Vector3.right * (float)(r * 0.86);
            Vector3 start = center + new Vector3(0, 0.016f, 0);
            var strip = new Mesh
            {
                name = "Ribbon", vertices = new[] { start - half, start + half, start + half + along, start - half + along }, uv = quad.uv, colors = quad.colors,
                normals = Enumerable.Repeat(Vector3.up, 4).ToArray(), triangles = quad.triangles
            };
            strip.RecalculateBounds();
            Renderer ribbon = CreateRenderer("Ribbon", strip, ribbonMaterial, kitRoot.transform), burst = CreateRenderer("Burst", quad, burstMaterial, kitRoot.transform);
            burst.transform.position = center + normal * 0.012f;
            burst.transform.rotation = Quaternion.LookRotation(-normal);
            burst.transform.localScale = Vector3.one * (float)(r * 2.7);
            ribbon.enabled = burst.enabled = false;
            Renderer lane = BuildGroup(StageModel.Lane(pad), kitRoot.transform, Vector3.zero)[0];
            padViews[pad.Instrument] = new PadView { Pad = pad, Root = root, Glow = CreatePart(ring, root, center), Color = color, Lane = lane, Ribbon = ribbon, Burst = burst };
            if (!noteMeshes.ContainsKey(pad.Instrument)) noteMeshes[pad.Instrument] = CreateNoteMesh(pad);
        }

        private NoteView CreateNote()
        {
            GameObject root = Child("Note", transform);
            Renderer body = CreateRenderer("Body", null, noteMaterial, root.transform), halo = CreateRenderer("Halo", quad, haloMaterial, root.transform);
            halo.transform.localScale = Vector3.one * 0.24f;
            root.SetActive(false);
            return new NoteView { Root = root, Body = body, Halo = halo, HaloRoot = halo.transform, Shape = body.GetComponent<MeshFilter>() };
        }

        // Форма ноты различается у каждого инструмента: дорожки читаются не только по цвету.
        private static Mesh CreateNoteMesh(StrikePad pad)
        {
            int lane = Melodic.LaneOf(pad.Instrument), sides = InstrumentIds.IndexOf(pad.Instrument) < 0 ? (lane % 2 == 0 ? 32 : 4) : pad.Instrument == InstrumentIds.Kick ? 4 : pad.Instrument == InstrumentIds.Snare ? 32
                : pad.Instrument == InstrumentIds.HiHat ? 3 : pad.Instrument == InstrumentIds.Tom ? 6 : pad.Instrument == InstrumentIds.Floor ? 8 : pad.Instrument == InstrumentIds.Ride ? 10 : 5;
            double r = pad.Radius * 0.72;
            var part = new ModelPart
            {
                Name = "note-" + pad.Instrument, Up = pad.Normal,
                Mesh = MeshData.Lathe(new[,] { { 0, -0.026 }, { r * 0.7, -0.024 }, { r, -0.006 }, { r, 0.006 }, { r * 0.74, 0.024 }, { r * 0.6, 0.017 }, { 0, 0.017 } }, sides, sides < 32)
            };
            return part.ToUnityMesh(Vector3.zero);
        }

        /// <summary>Положение ноты вычисляется от целевого времени, а не накапливается по кадрам.</summary>
        public void ShowNotes(RhythmEngine engine, double songTime)
        {
            int used = 0;
            float approach = Approach / NoteSpeed, speed = MetersPerSecond * NoteSpeed;
            Quaternion facing = viewer == null ? Quaternion.identity : viewer.rotation;
            if (engine != null)
            {
                if (tempoOf != engine.Map) { tempoOf = engine.Map; tempo = engine.Map.CreateTempoMap(); }
                bpm = (float)tempo.BpmAt(System.Math.Max(0, songTime));
                List<BeatmapNote> notes = engine.Map.Notes;
                for (int i = FirstVisible(notes, songTime - 0.15); i < notes.Count && used < PoolSize; i++)
                {
                    float left = (float)(notes[i].Time - songTime);
                    if (left > approach) break;
                    if (engine.GetState(i) != NoteState.Pending) continue;
                    PadView pad = padViews[notes[i].Instrument];
                    NoteView view = pool[used];
                    view.Shape.sharedMesh = noteMeshes[notes[i].Instrument];
                    float d = Mathf.Max(0, left) * speed, near = 1 - Mathf.Clamp01(left / approach);
                    view.Root.transform.position = pad.Root.position + new Vector3(0, 0.03f + d * (float)StageModel.LaneRise, d);
                    // Нота вырастает из дымки, а сильная доля крупнее.
                    view.Root.transform.localScale = Vector3.one * ((notes[i].Velocity >= 0.9 ? 1.16f : 1f) * Mathf.SmoothStep(0, 1, near * 7));
                    view.HaloRoot.rotation = facing;
                    Tint(view.Body, pad.Color * 0.5f, left < 0 ? 0.25f : 1.15f + near * 0.9f);
                    TintGlow(view.Halo, pad.Color * (left < 0 ? 0.08f : 0.16f + near * near * 0.36f));
                    if (!view.Root.activeSelf) view.Root.SetActive(true);
                    used++;
                }
            }
            lanesVisible = engine != null;
            for (int i = used; i < ActiveNotes; i++) pool[i].Root.SetActive(false);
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
            if (!padViews.TryGetValue(instrument, out PadView pad)) return;
            pad.Flash = ReducedEffects ? 0.4f : 0.6f + (float)velocity;
            pad.Age = 0;
            pad.Swing = 0;
            pad.Hits++;
            if (handSticks) return;
            // Бьёт ближняя палочка; если она только что ударила, её подменяет вторая.
            float x = pad.Root.position.x;
            int hand = x < -0.02f ? 0 : 1;
            if (sticks[hand].Since < 0.09f || (sticks[hand].Target == pad && sticks[hand].Since < 0.22f && sticks[1 - hand].Since > 0.12f)) hand = 1 - hand;
            sticks[hand].Target = pad;
            sticks[hand].Since = 0;
        }

        /// <summary>Движение людей и света от положения в такте, а не от кадров: при паузе сцена замирает вместе с музыкой.</summary>
        public void ShowBeat(double beat, int beatsPerBar, bool playing)
        {
            energy = Mathf.MoveTowards(energy, playing ? 1 : 0.25f, Time.deltaTime);
            shownBeat = (beat, beatsPerBar);
            float amount = ReducedEffects ? 0.3f : 1, jump = (baseVenue == "hall" ? 0.12f : 1) * crowdMotion;
            // После концерта зал аплодирует, пока летит конфетти.
            cheer = Mathf.MoveTowards(cheer, Time.time - celebrateAt < Confetti.Duration ? 1 : playing ? Cheer : 0, Time.deltaTime * 0.8f);
            Shader.SetGlobalVector(CrowdMotion, new Vector4(crowdMotion * amount, jump * amount, cheer, amount));
            for (int m = 0; m < musicians.Count; m++)
            {
                // Тело качается по такту вокруг ступней.
                float sway = Mathf.Sin((float)(beat % 4) * Mathf.PI / 2 + m) * energy * amount;
                musicians[m].Body.localRotation = Quaternion.Euler(0, sway * 2, sway * 1.2f);
                if (musicians[m].Dances)
                {
                    // Танцор подпрыгивает на каждую долю и поворачивается за четыре такта.
                    float hop = Mathf.Abs(Mathf.Sin((float)(beat % 2) * Mathf.PI)), turn = Mathf.Sin((float)(beat % 16) / 16 * Mathf.PI * 2 + m);
                    musicians[m].Body.localPosition = musicians[m].Place + new Vector3(sway * 0.12f, hop * 0.07f * energy * amount, 0);
                    musicians[m].Body.localRotation = Quaternion.Euler(0, turn * 40 * energy * amount, sway * 5);
                }
            }
            foreach (LiveArm arm in arms) MoveArm(arm, beat, beatsPerBar);
            float hit = playing ? (float)LightShow.FlashAt(beat, bpm) * amount * Mathf.Min(1, lightPower) * (lightStyle == "calm" ? 0.3f : 1) : 0;
            for (int i = 0; i < beams.Count; i++)
            {
                (Transform root, Quaternion rest, Material light, bool moving) = beams[i];
                LightShow.State show = LightShow.At(lightStyle, beat, i, beams.Count, bpm);
                float swing = amount * lightMotion, flash = playing ? (float)show.Flash * amount : 0;
                if (moving) root.rotation = Quaternion.Euler((float)show.Pitch * swing, (float)show.Yaw * swing, 0) * rest;
                Color color = moving && show.Second ? look.Accent2 : look.Accent;
                float still = ReducedEffects ? 1 : (float)show.Power;
                light.SetColor(GlowColor, color * (((moving ? 0.34f * still : 0.16f) * (0.45f + 0.55f * energy) + flash * (moving ? 0.22f : 0.03f)) * lightPower));
            }
            look.Pulse((float)(beat % 4096), energy, 1.5f + (playing ? hit * 2.2f : 0.4f));
            mirrorGlow.SetColor(GlowColor, look.Accent * look.Mirror * (1 + hit));
            mirrorScreen.SetColor(GlowColor, Color.white * look.Mirror);
            ribbonMaterial.SetFloat(Value, Approach / NoteSpeed * bpm / 60);
            ribbonMaterial.SetFloat(Scroll, (float)(beat - System.Math.Floor(beat)));
        }

        public void ShowVenue(string id, bool withoutCrowd)
        {
            if (venueId != id) BuildVenue(id);
            ShowAudience(withoutCrowd ? 0 : crowd.Count);
        }

        /// <summary>Сколько групп зрителей пришло. Группы перемешаны, поэтому при меньшем числе ряды просто реже.</summary>
        public void ShowAudience(int groups)
        {
            if (theme != null) groups = Mathf.Min(groups, theme.Crowd);
            for (int g = 0; g < crowd.Count; g++) crowd[g].gameObject.SetActive(g < groups);
        }

        private void BuildVenue(string id)
        {
            venueId = id;
            theme = Themes?.Find(id);
            id = baseVenue = Themes == null ? id : Themes.BaseOf(id);
            if (venueRoot != null) Discard(venueRoot);
            foreach (var beam in beams) Destroy(beam.Light);
            beams.Clear();
            look.Apply(id, theme, hazePower, lightPower);
            venueRoot = Child("Venue", transform);
            List<ModelPart> parts = StageModel.Venue(id);
            if (theme != null) parts.AddRange(theme.Parts());
            BuildRecordLamp(parts.Where(p => p.Name == "rec-lamp").ToList());
            parts.RemoveAll(p => p.Name == "rec-lamp");
            BuildGroup(parts, venueRoot.transform, Vector3.zero);
            BuildMirror(parts);
            BuildLights(id);
            BuildPeople(id);
        }

        private void BuildPeople(string id)
        {
            if (peopleRoot != null) Discard(peopleRoot);
            crowd.Clear();
            musicians.Clear();
            arms.Clear();
            peopleRoot = Child("People", transform);
            foreach (List<ModelPart> group in StageModel.Crowd(id))
            {
                GameObject root = Child("Crowd", peopleRoot.transform);
                BuildGroup(group, root.transform, Vector3.zero);
                crowd.Add(root.transform);
            }
            leftSide.Clear();
            if (id == "studio") return; // в студии игрок занимается один
            if (id == StageModel.RecordRoom) { foreach (List<ModelPart> person in StageModel.StudioCrew()) AddMusician(person); return; }
            List<ModelPart> conductor = StageModel.Conductor();
            conductorRoot = Child("Conductor", peopleRoot.transform);
            BuildFigure(conductor, conductorRoot.transform, Vector3.zero);
            leftSide.Add(conductorRoot);
            foreach (List<ModelPart> musician in StageModel.Ensemble(band)) AddMusician(musician);
            foreach (GameObject person in leftSide) person.SetActive(rivalRoot == null);
        }

        private void AddMusician(List<ModelPart> musician)
        {
            GameObject root = Child("Musician", peopleRoot.transform);
            Vector3 feet = musician[0].Position.ToUnity();
            root.transform.position = feet;
            BuildFigure(musician, root.transform, feet);
            musicians.Add((root.transform, feet, musician[0].Name == "dancer"));
            if (feet.x < -1.5f) leftSide.Add(root);
        }

        // Отражение в глянцевом полу: те же огни, перевёрнутые относительно настила. Второй рендер сцены не нужен.
        private void BuildMirror(List<ModelPart> parts)
        {
            Transform root = Child("Mirror", venueRoot.transform).transform;
            root.localScale = new Vector3(1, -1, 1);
            root.localPosition = new Vector3(0, 2 * (float)StageModel.DeckHeight, 0);
            foreach (Finish finish in new[] { Finish.Glow, Finish.Screen })
            {
                List<ModelPart> lights = parts.Where(p => p.Finish == finish && !p.Name.StartsWith("riser")).ToList();
                if (lights.Count > 0) CreateRenderer("Mirror " + finish, Conversions.Combine(lights, Vector3.zero, "Mirror"), finish == Finish.Screen ? mirrorScreen : mirrorGlow, root);
            }
        }

        private void BuildLights(string id)
        {
            foreach (Beam beam in StageModel.Beams(id))
            {
                Transform root = Child("Beam", venueRoot.transform).transform;
                root.position = beam.Position.ToUnity();
                Quaternion rest = Quaternion.FromToRotation(Vector3.up, beam.Direction.ToUnity());
                root.rotation = rest;
                var cone = new ModelPart { Name = "Cone", Mesh = MeshData.Lathe(new[,] { { 0.09, 0 }, { beam.Radius, beam.Length } }, 40) };
                Material light = look.Glow(1, look.Accent);
                CreateRenderer("Cone", cone.ToUnityMesh(Vector3.zero), light, root);
                if (beam.Moving)
                {
                    var head = new ModelPart { Name = "Head", Mesh = MeshData.Smooth(new[,] { { 0, -0.26 }, { 0.1, -0.24 }, { 0.15, -0.12 }, { 0.16, 0.05 }, { 0.12, 0.06 }, { 0.1, 0.02 }, { 0, 0.02 } }, 24) };
                    CreateRenderer("Head", head.ToUnityMesh(Vector3.zero), look.Surface(Finish.Rubber), root);
                }
                beams.Add((root, rest, light, beam.Moving));
            }
            List<LightPoint> points = StageModel.Lights(id);
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var extra = new List<Vector4>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            foreach (LightPoint p in points)
            {
                int first = vertices.Count;
                for (int k = 0; k < 4; k++)
                {
                    vertices.Add(p.Position.ToUnity());
                    uv.Add(quad.uv[k]);
                    extra.Add(new Vector4((float)p.Size, (float)p.Phase, (float)p.Sway, 0));
                    colors.Add(new Color((float)p.Color.X, (float)p.Color.Y, (float)p.Color.Z));
                }
                triangles.AddRange(quad.triangles.Select(t => first + t));
            }
            var mesh = new Mesh { name = "Lights", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, extra);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            CreateRenderer("Lights", mesh, look.Glow(2, Color.white * 0.9f), venueRoot.transform);
        }

        /// <summary>Тело фигуры одной сеткой на материал и отдельно руки, у которых есть жест.</summary>
        private void BuildFigure(List<ModelPart> figure, Transform root, Vector3 pivot)
        {
            var rest = new List<ModelPart>(figure);
            foreach (ModelPart upper in figure.Where(p => p.Gesture != null))
            {
                // Первые три детали руки — плечо, предплечье и кисть, остальное она держит.
                List<ModelPart> parts = figure.Where(p => p.Name == upper.Name || p.Name.StartsWith(upper.Name + "-")).ToList();
                rest.RemoveAll(parts.Contains);
                Gesture g = upper.Gesture;
                var arm = new LiveArm { Gesture = g, Pivot = pivot, Upper = Child(upper.Name, root).transform, Fore = Child(upper.Name + " fore", root).transform };
                BuildGroup(parts.Take(1), arm.Upper, g.Shoulder.ToUnity());
                BuildGroup(parts.Skip(1).Take(2), arm.Fore, g.Elbow.ToUnity());
                if (parts.Count > 3)
                {
                    arm.Tool = Child(upper.Name + " tool", root).transform;
                    BuildGroup(parts.Skip(3), arm.Tool, g.Hand.ToUnity());
                }
                arms.Add(arm);
                MoveArm(arm, 0, 4);
            }
            BuildGroup(rest, root, pivot);
        }

        private void MoveArm(LiveArm arm, double beat, int beatsPerBar)
        {
            Gesture g = arm.Gesture;
            (Vec3 elbow, Vec3 hand) = g.At(beat, beatsPerBar, energy * (ReducedEffects ? 0.6 : 1));
            arm.Upper.localPosition = g.Shoulder.ToUnity() - arm.Pivot;
            arm.Upper.localRotation = Quaternion.FromToRotation((g.Elbow - g.Shoulder).ToUnity(), (elbow - g.Shoulder).ToUnity());
            arm.Fore.localPosition = elbow.ToUnity() - arm.Pivot;
            arm.Fore.localRotation = Quaternion.FromToRotation((g.Hand - g.Elbow).ToUnity(), (hand - elbow).ToUnity());
            if (arm.Tool != null) arm.Tool.localPosition = hand.ToUnity() - arm.Pivot;
        }

        // Сетки созданы кодом, поэтому вместе с объектом их нужно удалить явно. Общий квадрат остаётся.
        private void Discard(GameObject root)
        {
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true)) if (filter.sharedMesh != quad) Destroy(filter.sharedMesh);
            Destroy(root);
        }

        private void OnDestroy() => StageLook.SetScale(1); // в редакторе настройка конвейера общая

        // ---------- Конфетти ----------

        private Renderer confetti;
        private Mesh confettiMesh;
        private readonly Vector3[] flakes = new Vector3[Confetti.Count * 4];
        private float celebrateAt = float.NegativeInfinity;

        /// <summary>Хлопушки по краям сцены после удачного концерта.</summary>
        public void Celebrate()
        {
            if (ReducedEffects) return;
            if (confetti == null)
            {
                var colors = new Color[flakes.Length];
                var triangles = new int[Confetti.Count * 6];
                for (int i = 0; i < Confetti.Count; i++)
                {
                    Color tint = Colors[InstrumentIds.All[Confetti.At(i, 0).Tint]] * 0.75f;
                    for (int k = 0; k < 4; k++) colors[i * 4 + k] = tint;
                    int v = i * 4, t = i * 6;
                    triangles[t] = triangles[t + 3] = v; triangles[t + 1] = v + 1; triangles[t + 2] = triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
                }
                confettiMesh = new Mesh { name = "Confetti" };
                confettiMesh.MarkDynamic();
                confettiMesh.vertices = flakes;
                confettiMesh.normals = new Vector3[flakes.Length];
                confettiMesh.uv = new Vector2[flakes.Length];
                confettiMesh.colors = colors;
                confettiMesh.triangles = triangles;
                confettiMesh.bounds = new Bounds(new Vector3(0, 3, 3), new Vector3(12, 9, 9));
                confetti = CreateRenderer("Confetti", confettiMesh, look.Glow(0, Color.white), transform);
            }
            celebrateAt = Time.time;
        }

        private void DrawConfetti()
        {
            if (confetti == null) return;
            double time = Time.time - celebrateAt;
            bool shown = time < Confetti.Duration;
            if (confetti.enabled != shown) confetti.enabled = shown;
            if (!shown) return;
            for (int i = 0; i < Confetti.Count; i++)
            {
                var c = Confetti.At(i, time);
                Quaternion turn = Quaternion.Euler(90 + (float)c.Flip * 57, (float)c.Turn * 57, 0);
                Vector3 place = c.Place.ToUnity(), right = turn * new Vector3((float)c.Size, 0, 0), up = turn * new Vector3(0, (float)c.Size * 0.6f, 0);
                flakes[i * 4] = place - right - up; flakes[i * 4 + 1] = place - right + up; flakes[i * 4 + 2] = place + right + up; flakes[i * 4 + 3] = place + right - up;
            }
            confettiMesh.vertices = flakes;
        }

        private void LateUpdate()
        {
            if (fitPicture && !KeepSharp && scaler.Add(Time.unscaledDeltaTime, sharpen && !lanesVisible)) StageLook.SetScale((float)scaler.Scale);
            foreach (PadView pad in padViews.Values)
            {
                float step = Time.deltaTime;
                pad.Flash = Mathf.Max(0, pad.Flash - step * 5);
                pad.Age = Mathf.Min(1, pad.Age + step * 2.6f);
                pad.Swing += step;
                Tint(pad.Glow, pad.Color * 0.2f, 0.9f + pad.Flash * 3);
                if (pad.Lane.enabled != lanesVisible) pad.Lane.enabled = pad.Ribbon.enabled = lanesVisible;
                if (lanesVisible)
                {
                    Tint(pad.Lane, pad.Color * 0.2f, (0.5f + pad.Flash) * laneLight);
                    TintGlow(pad.Ribbon, pad.Color * ((0.55f + pad.Flash * 0.9f) * laneLight));
                }
                bool burst = pad.Age < 1 && !ReducedEffects;
                if (pad.Burst.enabled != burst) pad.Burst.enabled = burst;
                if (burst)
                {
                    block.Clear();
                    block.SetColor(GlowColor, pad.Color * 1.7f);
                    block.SetFloat(Value, pad.Age);
                    block.SetFloat(Scroll, pad.Hits % 97);
                    pad.Burst.SetPropertyBlock(block);
                }
                float force = ReducedEffects ? 0 : 1;
                bool cymbal = InstrumentIds.IsCymbal(pad.Pad.Instrument);
                // Тарелка качается на стойке и успокаивается, барабан коротко проседает.
                if (cymbal) pad.Root.localRotation = Quaternion.Euler(Mathf.Exp(-3.2f * pad.Swing) * Mathf.Sin(pad.Swing * 21) * (pad.Pad.Instrument == InstrumentIds.Crash ? 9 : pad.Pad.Instrument == InstrumentIds.Ride ? 5 : 3) * force, 0, 0);
                pad.Root.localScale = Vector3.one * (1 + pad.Flash * (cymbal ? 0 : 0.022f) * force);
            }
            FadeRival();
            DrawConfetti();
            if (!handSticks) foreach (StickView stick in sticks) if (stick != null) MoveStick(stick);
        }

        private static void MoveStick(StickView stick)
        {
            stick.Since += Time.deltaTime;
            float t = stick.Since;
            Vector3 goal = stick.Rest;
            if (stick.Target != null)
            {
                Vector3 contact = stick.Target.Root.position + stick.Target.Pad.Normal.ToUnity() * 0.008f + new Vector3(0, 0, -(float)stick.Target.Pad.Radius * 0.25f);
                if (t < 0.045f) goal = contact;
                else if (t < 0.55f) goal = Vector3.Lerp(contact + Vector3.up * 0.15f, stick.Rest, Mathf.SmoothStep(0, 1, (t - 0.25f) / 0.3f));
                else stick.Target = null;
            }
            // К барабану палочка приходит сразу: звук уже прозвучал. Назад движется плавно.
            float speed = stick.Target != null && t < 0.045f ? 90 : 14;
            stick.Tip = Vector3.Lerp(stick.Tip, goal, 1 - Mathf.Exp(-speed * Time.deltaTime));
            float side = Mathf.Sign(stick.Rest.x);
            Vector3 handle = stick.Tip + new Vector3(side * 0.12f, 0.1f + Mathf.Clamp(stick.Tip.y - goal.y, -0.1f, 0.1f), -0.35f).normalized * (float)StageModel.StickLength;
            stick.Root.position = handle;
            stick.Root.rotation = Quaternion.FromToRotation(Vector3.up, stick.Tip - handle);
        }

        private void Tint(Renderer target, Color color, float glow)
        {
            block.Clear();
            block.SetColor(BaseColor, color);
            block.SetColor(Emission, color * glow * 3.4f);
            target.SetPropertyBlock(block);
        }

        private void TintGlow(Renderer target, Color color)
        {
            block.Clear();
            block.SetColor(GlowColor, color);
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
                result.Add(CreateRenderer(group.Key.ToString(), Conversions.Combine(group, pivot, group.Key.ToString()), look.Surface(group.Key), parent));
            return result;
        }

        private Renderer CreatePart(ModelPart part, Transform parent, Vector3 pivot) => CreateRenderer(part.Name, part.ToUnityMesh(pivot), look.Surface(part.Finish), parent);

        private static Renderer CreateRenderer(string label, Mesh mesh, Material material, Transform parent)
        {
            GameObject child = Child(label, parent);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            Renderer renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            bool light = material.shader.name == "Symphony/Glow" || label == "Glow" || label == "Body";
            renderer.shadowCastingMode = light ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = !light;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return renderer;
        }
    }
}
