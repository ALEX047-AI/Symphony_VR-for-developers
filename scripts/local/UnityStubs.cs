// Заглушки сигнатур Unity API, которые использует проект. Нужны только для scripts/check-unity-code.ps1:
// без редактора находят опечатки и ошибки типов. НЕ подтверждают, что проект собирается или работает в Unity.
#pragma warning disable 0067, 0649, 0626, 0824
using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object { public string name; public static void Destroy(Object o) { } public static implicit operator bool(Object o) => o != null; }
    public class ScriptableObject : Object { public static T CreateInstance<T>() where T : ScriptableObject => default; }
    public class Component : Object
    {
        public Transform transform; public GameObject gameObject;
        public T GetComponent<T>() => default;
    }
    public class Behaviour : Component { public bool enabled; }
    public class Coroutine { }
    public class MonoBehaviour : Behaviour { public Coroutine StartCoroutine(IEnumerator e) => null; }
    public class WaitForSecondsRealtime { public WaitForSecondsRealtime(float s) { } }
    public class GameObject : Object
    {
        public GameObject(string n) { } public Transform transform; public string tag; public bool activeSelf;
        public T AddComponent<T>() where T : Component => default; public void SetActive(bool v) { }
    }
    public class Transform : Component
    {
        public Vector3 position, localPosition, localScale; public Quaternion rotation, localRotation;
        public void SetParent(Transform p, bool world) { } public Vector3 TransformPoint(float x, float y, float z) => default;
    }
    public class RectTransform : Transform { public Vector2 anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta; }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } public static Vector2 zero => default; public static implicit operator Vector3(Vector2 v) => default; }
    public struct Vector3
    {
        public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero => default; public static Vector3 one => default; public static Vector3 up => default;
        public float magnitude => 0; public Vector3 normalized => default;
        public static Vector3 operator +(Vector3 a, Vector3 b) => default; public static Vector3 operator -(Vector3 a, Vector3 b) => default; public static Vector3 operator *(Vector3 a, float k) => default;
        public static float Distance(Vector3 a, Vector3 b) => 0; public static Vector3 Min(Vector3 a, Vector3 b) => default; public static Vector3 Max(Vector3 a, Vector3 b) => default;
    }
    public struct Quaternion
    {
        public static Quaternion identity => default; public static Quaternion Euler(float x, float y, float z) => default; public static Quaternion Euler(Vector3 v) => default;
        public static Quaternion FromToRotation(Vector3 a, Vector3 b) => default;
        public static Quaternion operator *(Quaternion a, Quaternion b) => default; public static Vector3 operator *(Quaternion a, Vector3 b) => default;
    }
    public struct Color { public Color(float r, float g, float b, float a = 1) { } public static Color black => default; public static Color operator *(Color c, float k) => default; }
    public static class Mathf { public static float Max(float a, float b) => 0; public static float Min(float a, float b) => 0; public static float Abs(float a) => 0; public static float Lerp(float a, float b, float t) => 0; }
    public struct Ray { public Vector3 GetPoint(float d) => default; }
    public struct Plane { public Plane(Vector3 n, Vector3 p) { } public bool Raycast(Ray r, out float d) { d = 0; return false; } }
    public class Mesh : Object { public Vector3[] vertices, normals; public Vector2[] uv; public int[] triangles; public void RecalculateBounds() { } }
    public class MeshFilter : Component { public Mesh sharedMesh; }
    public class Renderer : Component { public Material sharedMaterial; public Rendering.ShadowCastingMode shadowCastingMode; public void SetPropertyBlock(MaterialPropertyBlock b) { } }
    public class MeshRenderer : Renderer { }
    public class MaterialPropertyBlock { public void SetColor(int id, Color c) { } }
    public class Shader : Object { public static int PropertyToID(string s) => 0; public static Shader Find(string s) => null; }
    public enum MaterialGlobalIlluminationFlags { RealtimeEmissive }
    public class Material : Object
    {
        public Material(Material m) { } public Material(Shader s) { } public bool enableInstancing; public MaterialGlobalIlluminationFlags globalIlluminationFlags;
        public void SetColor(int id, Color c) { } public void SetColor(string id, Color c) { } public void SetFloat(string id, float v) { } public void EnableKeyword(string k) { }
    }
    public class TextAsset : Object { public string text; }
    public class Font : Object { }
    public static class Resources { public static T Load<T>(string p) where T : Object => null; public static T GetBuiltinResource<T>(string p) where T : Object => null; }
    public enum CameraClearFlags { SolidColor }
    public class Camera : Behaviour { public static Camera main; public float nearClipPlane, farClipPlane; public CameraClearFlags clearFlags; public Color backgroundColor; public Ray ScreenPointToRay(Vector3 p) => default; }
    public class AudioListener : Behaviour { }
    public class AudioClip : Object { public int frequency; public static AudioClip Create(string n, int l, int c, int f, bool s) => null; public bool SetData(float[] d, int o) => true; }
    public class AudioSource : Behaviour { public AudioClip clip; public float volume, spatialBlend, dopplerLevel; public bool playOnAwake, isPlaying; public int timeSamples; public void Play() { } public void Stop() { } public void PlayScheduled(double t) { } }
    public struct AudioConfiguration { public int sampleRate, dspBufferSize; }
    public static class AudioSettings { public static double dspTime => 0; public static AudioConfiguration GetConfiguration() => default; }
    public static class Time { public static double realtimeSinceStartupAsDouble => 0; public static float deltaTime, unscaledDeltaTime, unscaledTime; }
    public enum LogType { Error, Assert, Warning, Log, Exception }
    public static class Application
    {
        public delegate void LogCallback(string m, string s, LogType t); public static event LogCallback logMessageReceived; public static event Events.UnityAction onBeforeRender;
        public static string persistentDataPath, version, buildGUID, unityVersion; public static bool isMobilePlatform, isBatchMode; public static void Quit() { }
    }
    public static class SystemInfo { public static string operatingSystem, deviceModel, graphicsDeviceName; }
    public static class Debug { public static void Log(object o) { } public static void LogWarning(object o) { } public static void LogError(object o) { } public static void LogException(Exception e) { } }
    public static class PlayerPrefs { public static string GetString(string k, string d) => d; public static void SetString(string k, string v) { } }
    public class MissingReferenceException : SystemException { public MissingReferenceException(string m) { } }
    public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int o) { } }
    public static class SubsystemManager { public static void GetSubsystems<T>(List<T> l) { } }
    public enum RenderMode { ScreenSpaceOverlay, WorldSpace }
    public class Canvas : Behaviour { public RenderMode renderMode; public Camera worldCamera; }
    public enum TextAnchor { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter }
    public enum HorizontalWrapMode { Wrap } public enum VerticalWrapMode { Overflow }
    public enum LightType { Directional, Point } public enum LightShadows { None, Soft }
    public class Light : Behaviour { public LightType type; public Color color; public float intensity, range; public LightShadows shadows; }
    public static class RenderSettings { public static Rendering.AmbientMode ambientMode; public static Color ambientLight; }
    public static class QualitySettings { public static Rendering.RenderPipelineAsset renderPipeline; }
    public enum ColorSpace { Linear }
}
namespace UnityEngine.Events { public delegate void UnityAction(); }
namespace UnityEngine.Rendering
{
    public enum ShadowCastingMode { Off } public enum AmbientMode { Flat } public enum GraphicsDeviceType { Vulkan }
    public class RenderPipelineAsset : ScriptableObject { }
    public static class GraphicsSettings { public static RenderPipelineAsset defaultRenderPipeline; }
}
namespace UnityEngine.Rendering.Universal
{
    public class ScriptableRendererData : ScriptableObject { } public class UniversalRendererData : ScriptableRendererData { }
    public class UniversalRenderPipelineAsset : RenderPipelineAsset { public static UniversalRenderPipelineAsset Create(ScriptableRendererData d = null) => null; public int msaaSampleCount; public bool supportsHDR; public float shadowDistance; }
}
namespace UnityEngine.UI
{
    public class Graphic : Behaviour { public Color color; public bool raycastTarget; public RectTransform rectTransform; }
    public class Image : Graphic { }
    public class Text : Graphic { public string text; public Font font; public int fontSize; public TextAnchor alignment; public HorizontalWrapMode horizontalOverflow; public VerticalWrapMode verticalOverflow; }
    public class CanvasScaler : Behaviour { public enum ScaleMode { ScaleWithScreenSize } public ScaleMode uiScaleMode; public Vector2 referenceResolution; public float matchWidthOrHeight, dynamicPixelsPerUnit; }
}
namespace UnityEngine.XR
{
    public enum XRNode { CenterEye, LeftHand, RightHand }
    public struct InputFeatureUsage<T> { }
    public static class CommonUsages
    {
        public static InputFeatureUsage<bool> isTracked, primaryButton, secondaryButton; public static InputFeatureUsage<Vector2> primary2DAxis;
        public static InputFeatureUsage<Vector3> devicePosition; public static InputFeatureUsage<Quaternion> deviceRotation;
    }
    public struct InputDevice
    {
        public bool isValid => false; public bool SendHapticImpulse(uint c, float a, float d = 1) => false;
        public bool TryGetFeatureValue(InputFeatureUsage<bool> u, out bool v) { v = default; return false; } public bool TryGetFeatureValue(InputFeatureUsage<Vector2> u, out Vector2 v) { v = default; return false; }
        public bool TryGetFeatureValue(InputFeatureUsage<Vector3> u, out Vector3 v) { v = default; return false; } public bool TryGetFeatureValue(InputFeatureUsage<Quaternion> u, out Quaternion v) { v = default; return false; }
    }
    public static class InputDevices { public static InputDevice GetDeviceAtXRNode(XRNode n) => default; }
    [Flags] public enum TrackingOriginModeFlags { Floor = 2 }
    public class XRInputSubsystem { public bool TrySetTrackingOriginMode(TrackingOriginModeFlags f) => false; }
    public static class XRSettings { public static bool isDeviceActive => false; public static string loadedDeviceName => ""; }
    public class XRDisplaySubsystem { public bool running => false; public bool TryGetDisplayRefreshRate(out float r) { r = 0; return false; } }
}
namespace UnityEngine.XR.Management { public class XRManagerSettings : ScriptableObject { } public class XRGeneralSettings : ScriptableObject { public static string k_SettingsKey; } }
namespace UnityEngine.XR.OpenXR
{
    public class OpenXRLoader : ScriptableObject { }
    public class OpenXRSettings : ScriptableObject { public static OpenXRSettings GetSettingsForBuildTargetGroup(UnityEditor.BuildTargetGroup g) => null; public T GetFeature<T>() where T : Features.OpenXRFeature => null; }
}
namespace UnityEngine.XR.OpenXR.Features { public class OpenXRFeature : ScriptableObject { public bool enabled { get; set; } } }
namespace UnityEngine.XR.OpenXR.Features.Interactions { public class OculusTouchControllerProfile : OpenXRFeature { } }
namespace UnityEngine.XR.OpenXR.Features.MetaQuestSupport { public class MetaQuestFeature : OpenXRFeature { } }
namespace UnityEngine.InputSystem
{
    public class InputDevice { } public class InputControl { public InputDevice device; }
    public class ButtonControl : InputControl { public bool wasPressedThisFrame; } public class Vector2Control : InputControl { public Vector2 ReadValue() => default; }
    public class Gamepad : InputDevice { } public class Mouse : InputDevice { public static Mouse current; public ButtonControl leftButton; public Vector2Control position; }
    public enum InputActionType { Value, Button }
    public class InputAction { public struct CallbackContext { public double time => 0; public InputControl control => null; } public event Action<CallbackContext> started; public bool WasPressedThisFrame() => false; }
    public class InputActionMap : IDisposable { public InputActionMap(string n) { } public void Enable() { } public void Disable() { } public void Dispose() { } }
    public static class InputActionSetupExtensions { public struct BindingSyntax { } public static InputAction AddAction(this InputActionMap m, string n, InputActionType type = default) => null; public static BindingSyntax AddBinding(this InputAction a, string path) => default; }
    public static class InputActionRebindingExtensions
    {
        public sealed class RebindingOperation : IDisposable
        {
            public RebindingOperation WithControlsHavingToMatchPath(string p) => this; public RebindingOperation WithCancelingThrough(string p) => this;
            public RebindingOperation OnComplete(Action<RebindingOperation> a) => this; public RebindingOperation OnCancel(Action<RebindingOperation> a) => this; public RebindingOperation Start() => this; public void Dispose() { }
        }
        public static RebindingOperation PerformInteractiveRebinding(this InputAction a, int i = -1) => null; public static string GetBindingDisplayString(this InputAction a, int i) => "";
        public static void LoadBindingOverridesFromJson(this InputActionMap m, string j) { } public static string SaveBindingOverridesAsJson(this InputActionMap m) => "";
    }
}
namespace UnityEngine.TestTools { public class UnityTestAttribute : Attribute { } }
namespace NUnit.Framework { public class SetUpAttribute : Attribute { } public class TearDownAttribute : Attribute { } public static class Assert { public static void AreEqual(object a, object b) { } public static void IsTrue(bool v, string message = null) { } } }
namespace UnityEditor
{
    using UnityEngine; using UnityEngine.Rendering;
    public class MenuItem : Attribute { public int priority; public MenuItem(string p) { } }
    public static class AssetDatabase { public static void SaveAssets() { } public static bool IsValidFolder(string p) => false; public static string CreateFolder(string p, string n) => ""; public static void CreateAsset(UnityEngine.Object o, string p) { } public static T LoadAssetAtPath<T>(string p) where T : UnityEngine.Object => null; }
    public static class EditorApplication { public static void Exit(int c) { } }
    public class EditorBuildSettingsScene { public string path; public bool enabled; public EditorBuildSettingsScene(string p, bool e) { } }
    public static class EditorBuildSettings { public static EditorBuildSettingsScene[] scenes; public static bool TryGetConfigObject<T>(string k, out T v) where T : UnityEngine.Object { v = null; return false; } public static void AddConfigObject(string k, UnityEngine.Object o, bool w) { } }
    public static class EditorUtility { public static void SetDirty(UnityEngine.Object o) { } public static string SaveFolderPanel(string a, string b, string c) => ""; }
    public enum BuildTarget { StandaloneWindows64, Android } public enum BuildTargetGroup { Standalone, Android } public enum ScriptingImplementation { IL2CPP } public enum AndroidArchitecture { ARM64 } public enum AndroidSdkVersions { } [Flags] public enum BuildOptions { None }
    public static class PlayerSettings
    {
        public static string companyName, productName, bundleVersion; public static ColorSpace colorSpace; public static bool runInBackground;
        public static void SetApplicationIdentifier(Build.NamedBuildTarget t, string s) { } public static void SetScriptingBackend(Build.NamedBuildTarget t, ScriptingImplementation s) { }
        public static void SetUseDefaultGraphicsAPIs(BuildTarget t, bool v) { } public static void SetGraphicsAPIs(BuildTarget t, GraphicsDeviceType[] a) { }
        public static class Android { public static AndroidArchitecture targetArchitectures; public static AndroidSdkVersions minSdkVersion; }
    }
    public struct BuildPlayerOptions { public string[] scenes; public string locationPathName; public BuildTarget target; public BuildTargetGroup targetGroup; public BuildOptions options; }
    public static class BuildPipeline { public static bool IsBuildTargetSupported(BuildTargetGroup g, BuildTarget t) => false; public static Build.Reporting.BuildReport BuildPlayer(BuildPlayerOptions o) => null; }
}
namespace UnityEditor.Build { public struct NamedBuildTarget { public static NamedBuildTarget Android; } }
namespace UnityEditor.Build.Reporting { public enum BuildResult { Succeeded } public struct BuildSummary { public BuildResult result => default; public int totalErrors => 0; public ulong totalSize => 0; public TimeSpan totalTime => default; } public class BuildReport { public BuildSummary summary; } }
namespace UnityEditor.SceneManagement { public enum NewSceneSetup { EmptyScene } public enum NewSceneMode { Single } public struct Scene { } public static class EditorSceneManager { public static Scene NewScene(NewSceneSetup s, NewSceneMode m) => default; public static bool SaveScene(Scene s, string p) => false; } }
namespace UnityEditor.XR.Management { using UnityEngine.XR.Management; public class XRGeneralSettingsPerBuildTarget : UnityEngine.ScriptableObject { public bool HasManagerSettingsForBuildTarget(BuildTargetGroup g) => false; public void CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup g) { } public XRManagerSettings ManagerSettingsForBuildTarget(BuildTargetGroup g) => null; } }
namespace UnityEditor.XR.Management.Metadata { public static class XRPackageMetadataStore { public static bool AssignLoader(UnityEngine.XR.Management.XRManagerSettings m, string l, BuildTargetGroup g) => false; } }
