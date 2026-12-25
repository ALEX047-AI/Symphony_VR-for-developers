using System;
using System.Collections.Generic;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.XR;

namespace SymphonyVR.Runtime
{
    /// <summary>Две палочки: положение берётся у контроллеров OpenXR или у сценария симулятора.</summary>
    public sealed class Hands : MonoBehaviour
    {
        private static readonly Quaternion Grip = Quaternion.Euler(70, 0, 0); // наклон палочки относительно контроллера

        private sealed class Hand
        {
            public XRNode Node;
            public Transform Stick;
            public StrikeDetector Detector;
            public bool Tracked;
        }

        private readonly Hand[] hands = { new Hand { Node = XRNode.LeftHand }, new Hand { Node = XRNode.RightHand } };
        private Transform cameraTransform;
        private XrScenario scenario;
        private const double ScenarioStep = 1 / 120.0;
        private double scenarioStart, scenarioTime;
        private int scenarioSample;
        private bool menuHeld, confirmHeld, backHeld;

        /// <summary>Инструмент, системное время удара, сила, источник.</summary>
        public event Action<string, double, double, string> Struck;
        /// <summary>Положения кончиков палочек от лаборатории XR; null — руки ведут контроллеры.</summary>
        public Func<int, Vec3?> Manual { get; set; }
        /// <summary>Время текущего положения. Лаборатория записывает его же, поэтому повтор совпадает с записью.</summary>
        public double ManualTime { get; set; }
        public Strike LastStrike { get; private set; }
        public int RejectedTouches => hands[0].Detector.RejectedTouches + hands[1].Detector.RejectedTouches;
        public Vector3? TipOf(int hand) => hands[hand].Tracked ? hands[hand].Stick.TransformPoint(0, (float)StageModel.StickLength, 0) : (Vector3?)null;
        public List<string> ScenarioHits { get; } = new List<string>();
        public bool ScenarioRunning => scenario != null;
        public bool HeadsetActive => XRSettings.isDeviceActive;
        public bool HeadTracked { get; private set; }
        public bool LastHapticSent { get; private set; }
        public int MenuStep { get; private set; }     // -1 вверх, +1 вниз — однократно на отклонение
        public int MenuSide { get; private set; }
        public bool Confirm { get; private set; }
        public bool Back { get; private set; }
        public bool IsTracked(int hand) => hands[hand].Tracked;
        public Vector3 HeadPosition => cameraTransform.localPosition;

        public void Build(Transform cameraRoot, List<StrikePad> pads)
        {
            cameraTransform = cameraRoot;
            foreach (Hand hand in hands)
            {
                hand.Detector = new StrikeDetector(pads);
                if (hand.Stick != null) continue;
                var stick = new GameObject(hand.Node + " stick");
                stick.transform.SetParent(transform, false);
                var part = new ModelPart { Name = "stick", Mesh = StageModel.Stick(), Tint = new Vec3(0.62, 0.42, 0.22) };
                stick.AddComponent<MeshFilter>().sharedMesh = part.ToUnityMesh(Vector3.zero);
                stick.AddComponent<MeshRenderer>().sharedMaterial = Resources.Load<Material>("SymphonySurface");
                hand.Stick = stick.transform;
                stick.SetActive(false);
            }
            var subsystems = new List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (XRInputSubsystem s in subsystems) s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
        }

        private void OnEnable() => Application.onBeforeRender += UpdateHead;
        private void OnDisable() => Application.onBeforeRender -= UpdateHead;

        // Положение головы обновляется и перед отрисовкой, чтобы уменьшить видимую задержку.
        private void UpdateHead()
        {
            if (cameraTransform == null || !HeadsetActive) { HeadTracked = false; return; }
            InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            HeadTracked = head.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 p) & head.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion r);
            if (!HeadTracked) return;
            cameraTransform.localPosition = p;
            cameraTransform.localRotation = r;
        }

        public void RunScenario(XrScenario value)
        {
            scenario = value;
            scenarioStart = scenarioTime = Time.realtimeSinceStartupAsDouble;
            scenarioSample = 0;
            ScenarioHits.Clear();
            Restart();
        }

        public void Tick()
        {
            UpdateHead();
            double now = Time.realtimeSinceStartupAsDouble;
            if (scenario != null) TickScenario(now);
            else if (Manual != null) for (int i = 0; i < hands.Length; i++) Drive(i, ManualTime, Manual(i), "lab");
            else foreach (Hand hand in hands) TickController(hand, now);
            ReadButtons();
        }

        private void TickController(Hand hand, double now)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(hand.Node);
            hand.Tracked = device.isValid && device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked;
            Vector3 position = Vector3.zero;
            Quaternion rotation = Quaternion.identity;
            if (hand.Tracked) hand.Tracked = device.TryGetFeatureValue(CommonUsages.devicePosition, out position) && device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
            if (hand.Stick.gameObject.activeSelf != hand.Tracked) hand.Stick.gameObject.SetActive(hand.Tracked);
            if (!hand.Tracked) { hand.Detector.ResetTracking(); return; }

            rotation *= Grip;
            hand.Stick.localPosition = position - rotation * Vector3.up * 0.08f; // рукоять чуть ниже ладони
            hand.Stick.localRotation = rotation;
            Strike? strike = hand.Detector.Sample(now, hand.Stick.TransformPoint(0, (float)StageModel.StickLength, 0).ToCore());
            if (!strike.HasValue) return;
            LastHapticSent = device.SendHapticImpulse(0, Mathf.Lerp(0.25f, 0.9f, (float)strike.Value.Velocity), 0.04f);
            LastStrike = strike.Value;
            Struck?.Invoke(strike.Value.Instrument, strike.Value.Time, strike.Value.Velocity, "openxr");
        }

        // Путь палочки известен заранее, поэтому долгий кадр делится на короткие шаги: удары не зависят от частоты кадров.
        private void TickScenario(double now)
        {
            if (scenario.Moments != null)
            {
                // Записанные движения повторяются образец за образцом, с теми же промежутками времени.
                for (; scenarioSample < scenario.Moments.Count && scenario.Moments[scenarioSample] <= now - scenarioStart; scenarioSample++) StepScenario(scenario.Moments[scenarioSample]);
            }
            else
            {
                int steps = System.Math.Max(1, (int)System.Math.Ceiling((now - scenarioTime) / ScenarioStep));
                double from = scenarioTime - scenarioStart, to = now - scenarioStart;
                for (int step = 1; step <= steps; step++) StepScenario(from + (to - from) * step / steps);
            }
            scenarioTime = now;
            if (now - scenarioStart > scenario.Duration) scenario = null;
        }

        private void StepScenario(double time)
        {
            for (int i = 0; i < hands.Length; i++)
            {
                string hit = Drive(i, scenarioStart + time, i == 0 ? scenario.Left(time) : scenario.Right(time), "simulator");
                if (hit != null) ScenarioHits.Add(hit);
            }
        }

        /// <summary>Начинает определение ударов заново, как после потери трекинга.</summary>
        public void Restart() { foreach (Hand hand in hands) hand.Detector.ResetTracking(); }

        /// <summary>Ставит палочку кончиком в заданную точку и передаёт её тому же детектору, что и контроллер.</summary>
        private string Drive(int index, double now, Vec3? tip, string source)
        {
            Hand hand = hands[index];
            hand.Tracked = tip.HasValue;
            hand.Stick.gameObject.SetActive(hand.Tracked);
            if (!tip.HasValue) { hand.Detector.ResetTracking(); return null; }
            Vector3 end = tip.Value.ToUnity(), handle = end + new Vector3(index == 0 ? -0.12f : 0.12f, 0.12f, -0.34f).normalized * (float)StageModel.StickLength;
            hand.Stick.position = handle;
            hand.Stick.rotation = Quaternion.FromToRotation(Vector3.up, end - handle);
            Strike? strike = hand.Detector.Sample(now, tip.Value);
            if (!strike.HasValue) return null;
            LastStrike = strike.Value;
            Struck?.Invoke(strike.Value.Instrument, strike.Value.Time, strike.Value.Velocity, source);
            return strike.Value.Instrument;
        }

        private void ReadButtons()
        {
            float stick = 0, side = 0;
            bool confirm = false, back = false;
            foreach (Hand hand in hands)
            {
                InputDevice device = InputDevices.GetDeviceAtXRNode(hand.Node);
                if (!device.isValid) continue;
                if (device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 axis) && Mathf.Abs(axis.y) > Mathf.Abs(stick)) stick = axis.y;
                if (Mathf.Abs(axis.x) > Mathf.Abs(side)) side = axis.x;
                if (device.TryGetFeatureValue(CommonUsages.primaryButton, out bool a)) confirm |= a;
                if (device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool b)) back |= b;
            }
            bool sideways = Mathf.Abs(side) > Mathf.Abs(stick), moved = Mathf.Max(Mathf.Abs(stick), Mathf.Abs(side)) > 0.6f;
            MenuSide = moved && !menuHeld && sideways ? (side > 0 ? 1 : -1) : 0;
            MenuStep = moved && !menuHeld && !sideways ? (stick > 0 ? -1 : 1) : 0;
            Confirm = confirm && !confirmHeld;
            Back = back && !backHeld;
            menuHeld = moved;
            confirmHeld = confirm;
            backHeld = back;
        }
    }
}
