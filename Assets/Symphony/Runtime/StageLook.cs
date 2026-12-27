using System.Collections.Generic;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SymphonyVR.Runtime
{
    /// <summary>Вид площадки: цвета света и дымки, материалы, отражения и обработка кадра.</summary>
    public sealed class StageLook
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor");

        /// <summary>Настройки одной площадки. Haze.a — плотность дымки на метр.</summary>
        private sealed class Mood
        {
            public Mood With(Color a, Color b) { var copy = (Mood)MemberwiseClone(); copy.Accent = a; copy.Accent2 = b; return copy; }
            public Color Accent, Accent2, Sky, Ground, Haze, Key;
            public float KeyPower, SidePower, Bloom, Exposure, Mirror;
        }

        private static readonly Dictionary<string, Mood> Moods = new Dictionary<string, Mood>
        {
            ["arena"] = new Mood { Accent = new Color(0.1f, 0.55f, 1f), Accent2 = new Color(0.75f, 0.18f, 1f), Sky = new Color(0.1f, 0.13f, 0.24f), Ground = new Color(0.045f, 0.03f, 0.08f), Haze = new Color(0.014f, 0.018f, 0.05f, 0.05f), Key = new Color(1f, 0.9f, 0.78f), KeyPower = 1.15f, SidePower = 7, Bloom = 0.75f, Exposure = 0.25f, Mirror = 0.3f },
            ["hall"] = new Mood { Accent = new Color(1f, 0.62f, 0.25f), Accent2 = new Color(1f, 0.36f, 0.2f), Sky = new Color(0.3f, 0.22f, 0.15f), Ground = new Color(0.13f, 0.07f, 0.045f), Haze = new Color(0.075f, 0.042f, 0.022f, 0.022f), Key = new Color(1f, 0.86f, 0.66f), KeyPower = 1.25f, SidePower = 5, Bloom = 0.55f, Exposure = 0.25f, Mirror = 0.12f },
            ["studio"] = new Mood { Accent = new Color(0.2f, 0.85f, 0.8f), Accent2 = new Color(1f, 0.55f, 0.3f), Sky = new Color(0.27f, 0.28f, 0.33f), Ground = new Color(0.13f, 0.1f, 0.08f), Haze = new Color(0.05f, 0.055f, 0.075f, 0.004f), Key = new Color(1f, 0.93f, 0.84f), KeyPower = 1.2f, SidePower = 4, Bloom = 0.5f, Exposure = 0.2f, Mirror = 0.1f },
            [StageModel.RecordRoom] = new Mood { Accent = new Color(1f, 0.6f, 0.3f), Accent2 = new Color(0.3f, 0.65f, 0.9f), Sky = new Color(0.3f, 0.26f, 0.23f), Ground = new Color(0.12f, 0.085f, 0.06f), Haze = new Color(0.05f, 0.038f, 0.03f, 0.004f), Key = new Color(1f, 0.9f, 0.76f), KeyPower = 1.15f, SidePower = 4.5f, Bloom = 0.5f, Exposure = 0.22f, Mirror = 0.1f },
            ["park"] = new Mood { Accent = new Color(1f, 0.5f, 0.3f), Accent2 = new Color(0.42f, 0.42f, 1f), Sky = new Color(0.2f, 0.19f, 0.34f), Ground = new Color(0.07f, 0.07f, 0.055f), Haze = new Color(0.075f, 0.045f, 0.1f, 0.01f), Key = new Color(1f, 0.88f, 0.76f), KeyPower = 1.1f, SidePower = 6, Bloom = 0.65f, Exposure = 0.25f, Mirror = 0.12f }
        };

        private readonly Material surface, glow;
        private readonly Dictionary<Finish, Material> materials = new Dictionary<Finish, Material>();
        private Mood mood = Moods["arena"];
        private Gear light;
        private Cubemap cube;
        private Volume volume;
        private Bloom bloom;
        private ColorAdjustments grading;

        public Color Accent => mood.Accent;
        public Color Accent2 => mood.Accent2;
        public float Mirror => mood.Mirror;

        public StageLook()
        {
            surface = Resources.Load<Material>("SymphonySurface");
            glow = Resources.Load<Material>("SymphonyGlow");
            Shader.SetGlobalTexture("_StageNoise", CreateNoise());
            if (surface == null || glow == null) throw new MissingReferenceException("Нет материалов сцены. Выполните меню Symphony > Настроить проект.");
        }

        public Material Surface(Finish finish)
        {
            if (materials.TryGetValue(finish, out Material material)) return material;
            if (finish == Finish.Screen) return materials[finish] = Glow(3, Color.white * 1.35f);
            material = new Material(surface) { name = finish.ToString() };
            (Color color, float metallic, float smoothness, int kind, float rim, float reflection) = Describe(finish);
            material.SetColor(BaseColor, color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Kind", kind);
            material.SetFloat("_Rim", rim);
            material.SetFloat("_Reflection", reflection);
            material.SetFloat("_Stencil", finish == Finish.Floor || finish == Finish.Parquet ? 1 : 0);
            material.SetTexture("_StageCube", cube);
            return materials[finish] = material;
        }

        /// <param name="mirrored">Отражение в полу: рисуется только там, где виден сам настил.</param>
        public Material Glow(int mode, Color color, bool mirrored = false)
        {
            var material = new Material(glow) { name = "Glow " + mode };
            material.SetFloat("_Mode", mode);
            material.SetColor("_Color", color);
            if (!mirrored) return material;
            material.SetFloat("_Stencil", 1);
            material.SetFloat("_StencilTest", (float)CompareFunction.Equal);
            material.SetFloat("_DepthTest", (float)CompareFunction.Always);
            return material;
        }

        public void Pulse(float beat, float energy, float light)
        {
            Shader.SetGlobalFloat("_StageBeat", beat);
            Shader.SetGlobalFloat("_StageEnergy", energy);
            Surface(Finish.Glow).SetColor(Emission, mood.Accent * light);
        }

        /// <summary>Красит установку выбранными предметами. Возвращает true, если сменился свет и площадку надо осветить заново.</summary>
        public bool Dress(Gear drums, Gear cymbals, Gear lamps)
        {
            Paint(Surface(Finish.Shell), drums);
            Paint(Surface(Finish.Cymbal), cymbals);
            if (light == lamps) return false;
            light = lamps;
            return true;
        }

        public static void Paint(Material material, Gear gear)
        {
            material.SetColor(BaseColor, gear.Color.ToColor());
            material.SetFloat("_Metallic", (float)gear.Metallic);
            material.SetFloat("_Smoothness", (float)gear.Smoothness);
            material.SetFloat("_Kind", gear.Pattern);
        }

        /// <param name="haze">Множитель густоты дымки из настроек игрока.</param>
        public void Apply(string venue, VenueTheme theme, float haze, float power)
        {
            mood = Moods[venue];
            mood = light != null && light.Palette.Length == 2 ? mood.With(light.Palette[0].ToColor(), light.Palette[1].ToColor()) : mood.With(mood.Accent, mood.Accent2);
            if (theme != null)
            {
                Color Own(Vec3? c, Color other) => c.HasValue ? c.Value.ToColor() : other;
                mood.Accent = Own(theme.Accent, mood.Accent);
                mood.Accent2 = Own(theme.Accent2, mood.Accent2);
                mood.Sky = Own(theme.Sky, mood.Sky);
                mood.Ground = Own(theme.Ground, mood.Ground);
                mood.Key = Own(theme.Key, mood.Key);
                float density = mood.Haze.a;
                mood.Haze = Own(theme.Haze, mood.Haze);
                mood.Haze.a = density * (float)theme.HazeAmount;
                power *= (float)theme.Light;
            }
            mood.Haze.a *= haze;
            mood.KeyPower *= Mathf.Sqrt(power); // установка остаётся видна и при слабом свете
            mood.SidePower *= power;
            Shader.SetGlobalColor("_StageSky", mood.Sky);
            Shader.SetGlobalColor("_StageGround", mood.Ground);
            Shader.SetGlobalColor("_StageHaze", mood.Haze);
            Shader.SetGlobalColor("_StageAccent", mood.Accent);
            Shader.SetGlobalColor("_StageAccent2", mood.Accent2);
            if (cube == null) cube = new Cubemap(64, TextureFormat.RGBAHalf, true) { name = "Окружение", filterMode = FilterMode.Trilinear };
            PaintSurroundings(venue);
            foreach (Material material in materials.Values) if (material.HasProperty("_StageCube")) material.SetTexture("_StageCube", cube);
            if (Camera.main != null) Camera.main.backgroundColor = new Color(mood.Haze.r, mood.Haze.g, mood.Haze.b, 1);
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type == LightType.Directional) { light.color = mood.Key; light.intensity = mood.KeyPower; light.transform.rotation = Quaternion.Euler(52, 24, 0); }
                else if (light.name == "Blue rim") { light.color = mood.Accent; light.intensity = mood.SidePower; light.range = 9; light.transform.position = new Vector3(-3.2f, 2.6f, 2.4f); }
                else if (light.name == "Violet rim") { light.color = mood.Accent2; light.intensity = mood.SidePower; light.range = 9; light.transform.position = new Vector3(3.2f, 2.6f, 2.4f); }
            }
            if (bloom != null) { bloom.intensity.value = mood.Bloom; grading.postExposure.value = mood.Exposure; }
        }

        /// <summary>Свечение, тональная кривая и виньетка. На шлеме и в режиме низкой графики выключены: там важнее частота кадров.</summary>
        public void SetQuality(Camera camera, bool rich)
        {
            camera.allowHDR = rich;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = rich;
            if (!rich) { if (volume != null) volume.enabled = false; return; }
            if (volume == null)
            {
                volume = new GameObject("Picture") { hideFlags = HideFlags.DontSave }.AddComponent<Volume>();
                volume.isGlobal = true;
                VolumeProfile profile = volume.profile;
                bloom = profile.Add<Bloom>(true);
                bloom.threshold.value = 1.05f;
                bloom.scatter.value = 0.62f;
                bloom.highQualityFiltering.value = false;
                profile.Add<Tonemapping>(true).mode.value = TonemappingMode.Neutral;
                Vignette vignette = profile.Add<Vignette>(true);
                vignette.intensity.value = 0.27f;
                vignette.smoothness.value = 0.5f;
                grading = profile.Add<ColorAdjustments>(true);
                grading.contrast.value = 9;
                grading.saturation.value = 8;
            }
            volume.enabled = true;
            bloom.intensity.value = mood.Bloom;
            grading.postExposure.value = mood.Exposure;
        }

        /// <summary>Размер, в котором рисуется сцена. Интерфейс лежит поверх и остаётся чётким.</summary>
        public static void SetScale(float scale)
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline && Mathf.Abs(pipeline.renderScale - scale) > 0.001f) pipeline.renderScale = scale;
        }

        // Бесшовная текстура шума 512x512: 64 клетки по стороне, во втором канале ещё два мелких слоя.
        private static Texture2D CreateNoise()
        {
            const int Size = 512, Cells = 64;
            var random = new SeededRandom(5);
            float[] Layer(int cells)
            {
                var grid = new float[cells * cells];
                for (int i = 0; i < grid.Length; i++) grid[i] = (float)random.Next();
                var layer = new float[Size * Size];
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        float u = (x + 0.5f) * cells / Size, v = (y + 0.5f) * cells / Size;
                        int i = (int)u, j = (int)v, i1 = (i + 1) % cells, j1 = (j + 1) % cells;
                        float fx = u - i, fy = v - j;
                        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                        layer[y * Size + x] = Mathf.Lerp(Mathf.Lerp(grid[j * cells + i], grid[j * cells + i1], fx), Mathf.Lerp(grid[j1 * cells + i], grid[j1 * cells + i1], fx), fy);
                    }
                return layer;
            }
            float[] a = Layer(Cells), b = Layer(Cells * 2), c = Layer(Cells * 4);
            var pixels = new Color32[Size * Size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32((byte)(a[i] * 255), (byte)((a[i] * 0.55f + b[i] * 0.3f + c[i] * 0.15f) * 255), 0, 255);
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "Шум", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        // Отражения: софтбокс над сценой, цветные полосы по бокам и тёмный пол. По ним читаются металл и лак.
        private void PaintSurroundings(string venue)
        {
            const int Size = 64;
            var pixels = new Color[Size * Size];
            for (int face = 0; face < 6; face++)
            {
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        float u = (x + 0.5f) / Size * 2 - 1, v = (y + 0.5f) / Size * 2 - 1;
                        Vector3 d = (face == 0 ? new Vector3(1, -v, -u) : face == 1 ? new Vector3(-1, -v, u) : face == 2 ? new Vector3(u, 1, v) : face == 3 ? new Vector3(u, -1, -v) : face == 4 ? new Vector3(u, -v, 1) : new Vector3(-u, -v, -1)).normalized;
                        float angle = Mathf.Atan2(d.x, d.z);
                        Color c = Color.Lerp(mood.Ground * 0.5f, mood.Sky * 0.9f, d.y * 0.5f + 0.5f);
                        c += mood.Key * 2.6f * Mathf.SmoothStep(0, 1, (d.y - 0.62f) * 5) * Mathf.SmoothStep(1, 0, Mathf.Abs(d.x + 0.12f) * 1.6f);
                        float side = Mathf.SmoothStep(1, 0, Mathf.Abs(d.y - 0.18f) * 2.6f);
                        c += mood.Accent * 2.2f * side * Mathf.SmoothStep(1, 0, Mathf.Abs(angle + 1.35f) * 3.4f);
                        c += mood.Accent2 * 2.2f * side * Mathf.SmoothStep(1, 0, Mathf.Abs(angle - 1.35f) * 3.4f);
                        float lamps = Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * (venue == "studio" || venue == StageModel.RecordRoom ? 2 : 6))), 24) * Mathf.SmoothStep(1, 0, Mathf.Abs(d.y - 0.3f) * 5);
                        c += (mood.Accent + Color.white * 0.4f) * lamps * 1.5f;
                        pixels[y * Size + x] = c;
                    }
                cube.SetPixels(pixels, (CubemapFace)face);
            }
            cube.Apply(true);
        }

        private static (Color, float, float, int, float, float) Describe(Finish finish)
        {
            switch (finish)
            {
                case Finish.Shell: return (new Color(0.1f, 0.035f, 0.3f), 0.55f, 0.88f, 4, 0, 1.15f);
                case Finish.Metal: return (new Color(0.74f, 0.76f, 0.8f), 1, 0.84f, 0, 0, 1.1f);
                case Finish.Skin: return (new Color(0.82f, 0.81f, 0.78f), 0, 0.42f, 5, 0, 0.6f);
                case Finish.Cymbal: return (new Color(0.95f, 0.64f, 0.22f), 1, 0.74f, 1, 0, 1.25f);
                case Finish.Gold: return (new Color(1f, 0.68f, 0.26f), 1, 0.72f, 0, 0, 1.2f);
                case Finish.Rubber: return (new Color(0.022f, 0.022f, 0.027f), 0, 0.5f, 0, 0.25f, 0.8f);
                case Finish.Wood: return (new Color(0.24f, 0.125f, 0.06f), 0, 0.66f, 2, 0, 0.8f);
                case Finish.Parquet: return (new Color(0.33f, 0.19f, 0.1f), 0, 0.72f, 7, 0, 0.8f);
                case Finish.Floor: return (new Color(0.028f, 0.03f, 0.042f), 0.1f, 0.86f, 3, 0, 0.9f);
                case Finish.Cloth: return (Color.white, 0, 0.2f, 6, 0.55f, 0.15f);
                case Finish.Glow: return (new Color(0.02f, 0.02f, 0.02f), 0, 0.4f, 0, 0, 0);
                default: return (new Color(0.045f, 0.048f, 0.07f), 0.15f, 0.6f, 0, 0, 0.7f);
            }
        }
    }
}
