using System.Collections.Generic;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using SymphonyVR.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;
using MenuItem = UnityEditor.MenuItem;

namespace SymphonyVR.EditorTools
{
    /// <summary>
    /// Воспроизводимая настройка проекта. Каждый шаг создаёт только отсутствующее,
    /// поэтому повторный запуск не дублирует объекты и не затирает правки пользователя.
    /// </summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Symphony/Scenes/Main.unity";
        private const string Generated = "Assets/Symphony/Generated";
        private const string MaterialPath = "Assets/Symphony/Resources/SymphonySurface.mat";
        private const string GlowPath = "Assets/Symphony/Resources/SymphonyGlow.mat";
        private const string PackageId = "com.symphonyvr.game";

        [MenuItem("Symphony/Настроить проект", priority = 0)]
        public static void SetupAll()
        {
            EnsurePipeline();
            EnsureMaterial();
            EnsureIcon();
            EnsureScene();
            ConfigurePlayer();
            ConfigureXr(BuildTargetGroup.Android);
            ConfigureXr(BuildTargetGroup.Standalone);
            AssetDatabase.SaveAssets();
            List<string> problems = Validate();
            if (problems.Count == 0) Debug.Log("Symphony: проект настроен, проверка пройдена.");
            else Debug.LogError("Symphony: найдены проблемы:\n" + string.Join("\n", problems));
        }

        /// <summary>Точка входа для batch mode: завершает редактор с кодом 1 при проблемах.</summary>
        public static void SetupBatch()
        {
            SetupAll();
            EditorApplication.Exit(Validate().Count == 0 ? 0 : 1);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void EnsurePipeline()
        {
            if (GraphicsSettings.defaultRenderPipeline == null)
            {
                EnsureFolder(Generated);
                UniversalRendererData created = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(created, Generated + "/SymphonyRenderer.asset");
                UniversalRenderPipelineAsset asset = UniversalRenderPipelineAsset.Create(created);
                AssetDatabase.CreateAsset(asset, Generated + "/SymphonyPipeline.asset");
                GraphicsSettings.defaultRenderPipeline = asset;
                QualitySettings.renderPipeline = asset;
            }
            // Свечению нужны ресурсы обработки кадра и HDR. На шлеме камера выключает и то и другое.
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Generated + "/SymphonyRenderer.asset");
            if (renderer != null && renderer.postProcessData == null)
            {
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                EditorUtility.SetDirty(renderer);
            }
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Generated + "/SymphonyPipeline.asset");
            if (pipeline == null || pipeline.supportsHDR) return;
            pipeline.msaaSampleCount = 4;
            pipeline.supportsHDR = true;
            pipeline.shadowDistance = 13;
            var soft = new SerializedObject(pipeline);
            soft.FindProperty("m_SoftShadowsSupported").boolValue = true;
            soft.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
        }

        private static void EnsureMaterial()
        {
            Ensure(MaterialPath, "Symphony/Surface");
            Ensure(GlowPath, "Symphony/Glow");

            void Ensure(string path, string shaderName)
            {
                Shader shader = Shader.Find(shaderName);
                if (shader == null) throw new FileNotFoundException("Не найден шейдер " + shaderName + ".");
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null) AssetDatabase.CreateAsset(new Material(shader), path);
                else if (material.shader != shader)
                {
                    material.shader = shader;
                    material.shaderKeywords = new string[0];
                    material.SetColor("_EmissionColor", Color.black);
                    EditorUtility.SetDirty(material);
                }
            }
        }

        private static void EnsureIcon()
        {
            const string path = "Assets/Symphony/Generated/Icon.png";
            if (!File.Exists(path))
            {
                EnsureFolder(Generated);
                var texture = new Texture2D(512, 512, TextureFormat.RGBA32, false);
                texture.LoadRawTextureData(CoverArt.Logo(512));
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
            }
            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        }

        private static void EnsureScene()
        {
            if (!File.Exists(ScenePath))
            {
                EnsureFolder("Assets/Symphony/Scenes");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camera = new GameObject("Main Camera") { tag = "MainCamera" };
                camera.AddComponent<Camera>();
                camera.AddComponent<AudioListener>();
                AddLight("Key light", LightType.Directional, new Vector3(0, 4, -2), new Vector3(48, 20, 0), new Color(1f, 0.86f, 0.62f), 1.1f, 10);
                AddLight("Blue rim", LightType.Point, new Vector3(-2.4f, 2.2f, 1.8f), Vector3.zero, new Color(0.2f, 0.55f, 1f), 6, 6);
                AddLight("Violet rim", LightType.Point, new Vector3(2.4f, 2.2f, 1.8f), Vector3.zero, new Color(0.6f, 0.3f, 1f), 6, 6);
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.12f, 0.13f, 0.2f);
                new GameObject("Symphony").AddComponent<SymphonyApp>();
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            if (EditorBuildSettings.scenes.All(s => s.path != ScenePath))
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }.Concat(EditorBuildSettings.scenes).ToArray();
        }

        private static void AddLight(string label, LightType type, Vector3 position, Vector3 angles, Color color, float intensity, float range)
        {
            Light light = new GameObject(label).AddComponent<Light>();
            light.type = type;
            light.transform.position = position;
            light.transform.rotation = Quaternion.Euler(angles);
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = type == LightType.Directional ? LightShadows.Soft : LightShadows.None;
        }

        private static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Symphony VR"; // имя каталога данных, а не организация
            PlayerSettings.productName = "Symphony VR";
            PlayerSettings.bundleVersion = File.ReadAllText("VERSION.txt").Trim();
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = false;
            PlayerSettings.resizableWindow = true;
            SetInput();
            PlayerSettings.SplashScreen.show = false; // первым игрок видит знак проекта
            var android = UnityEditor.Build.NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(android, PackageId);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)32; // Quest 3 использует Android 12L и новее
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        }

        private const int NewInput = 1; // 0 — старый Input Manager, 1 — Input System, 2 — оба

        // При старом вводе сборка запускается, но не получает ни клавиш, ни мыши: игра читает только Input System.
        private static SerializedProperty InputHandler(out SerializedObject settings)
        {
            settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            return settings.FindProperty("activeInputHandler");
        }

        private static void SetInput()
        {
            SerializedProperty handler = InputHandler(out SerializedObject settings);
            if (handler.intValue == NewInput) return;
            handler.intValue = NewInput;
            settings.ApplyModifiedPropertiesWithoutUndo();
            Debug.LogWarning("Symphony: включён Input System. Перезапустите редактор, чтобы изменение подействовало.");
        }

        private static void ConfigureXr(BuildTargetGroup group)
        {
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget all) || all == null)
            {
                EnsureFolder("Assets/XR");
                all = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(all, "Assets/XR/XRGeneralSettings.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, all, true);
            }
            if (!all.HasManagerSettingsForBuildTarget(group)) all.CreateDefaultManagerSettingsForBuildTarget(group);
            XRManagerSettings manager = all.ManagerSettingsForBuildTarget(group);
            if (!XRPackageMetadataStore.AssignLoader(manager, typeof(OpenXRLoader).FullName, group))
            {
                Debug.LogError("Не удалось включить OpenXR для " + group);
                return;
            }
            OpenXRSettings settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (settings == null) return; // Validate сообщит о проблеме
            Enable(settings.GetFeature<OculusTouchControllerProfile>());
            if (group == BuildTargetGroup.Standalone)
            {
                // На Windows XR включает сама игра по ключу -vr.
                all.SettingsForBuildTarget(group).InitManagerOnStart = false;
                EditorUtility.SetDirty(all.SettingsForBuildTarget(group));
                Enable(settings.GetFeature<ValveIndexControllerProfile>());
                EditorUtility.SetDirty(settings);
                return;
            }
            Enable(settings.GetFeature<MetaQuestFeature>());
            EditorUtility.SetDirty(settings);
        }

        private static void Enable(OpenXRFeature feature)
        {
            if (feature == null) return;
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
        }

        [MenuItem("Symphony/Проверить проект", priority = 1)]
        public static void ValidateMenu()
        {
            List<string> problems = Validate();
            if (problems.Count == 0) Debug.Log("Symphony: проблем не найдено.");
            else Debug.LogError(string.Join("\n", problems));
        }

        public static List<string> Validate()
        {
            var problems = new List<string>();
            if (GraphicsSettings.defaultRenderPipeline == null) problems.Add("Не назначен URP.");
            if (AssetDatabase.LoadAssetAtPath<Material>(MaterialPath) == null) problems.Add("Нет материала SymphonySurface.");
            if (AssetDatabase.LoadAssetAtPath<Material>(GlowPath) == null) problems.Add("Нет материала SymphonyGlow.");
            if (InputHandler(out _).intValue != NewInput) problems.Add("Выключен Input System: сборка не получит клавиатуру и мышь.");
            if (!File.Exists(ScenePath)) problems.Add("Нет сцены " + ScenePath);
            if (EditorBuildSettings.scenes.All(s => s.path != ScenePath || !s.enabled)) problems.Add("Сцена не включена в сборку.");
            foreach (string language in new[] { "ru", "en" })
                if (Resources.Load<TextAsset>("Localization/" + language) == null) problems.Add("Нет локализации " + language);
            OpenXRSettings xr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (xr == null) problems.Add("Нет настроек OpenXR для Android.");
            else
            {
                MetaQuestFeature quest = xr.GetFeature<MetaQuestFeature>();
                OculusTouchControllerProfile touch = xr.GetFeature<OculusTouchControllerProfile>();
                if (quest == null || !quest.enabled) problems.Add("Выключена поддержка Meta Quest в OpenXR.");
                if (touch == null || !touch.enabled) problems.Add("Выключен профиль контроллеров Oculus Touch.");
            }
            return problems;
        }

        [MenuItem("Symphony/Экспортировать карты и звуки", priority = 20)]
        public static void ExportContent()
        {
            string folder = EditorUtility.SaveFolderPanel("Каталог для карт и звуков", "", "SymphonyContent");
            if (folder.Length == 0) return;
            foreach (DemoSong song in DemoSong.CreateAll())
            {
                File.WriteAllText(Path.Combine(folder, song.Map.TrackId + ".json"), BeatmapSerializer.Write(song.Map));
                using (FileStream wav = File.Create(Path.Combine(folder, song.Map.TrackId + ".wav"))) SoundSynth.WriteWav(wav, song.RenderBacking());
            }
        }
    }
}
