using System;
using System.Collections.Generic;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SymphonyVR.Runtime
{
    /// <summary>Клавиатура, геймпад и мышь через Input System. Время удара берётся из события устройства, а не из кадра.</summary>
    public sealed class DesktopInput : MonoBehaviour
    {
        private const string BindingsKey = "symphony.bindings";
        private static readonly string[] Keys = { "a", "s", "d", "f", "g" };
        private static readonly string[] Pads = { "buttonSouth", "buttonWest", "leftShoulder", "buttonEast", "rightShoulder" };
        private readonly List<InputAction> drumActions = new List<InputAction>();
        private InputActionMap map;
        private InputAction up, down, left, right, confirm, back;
        private string typed;
        private int typingSince;
        private Action<string> typing;
        private Action typingDone;

        /// <summary>Инструмент, системное время события, источник.</summary>
        public event Action<string, double, string> Struck;
        public int MenuSide => left.WasPressedThisFrame() ? -1 : right.WasPressedThisFrame() ? 1 : 0;
        public bool Typing => typing != null;
        public Vector2 Pointer => Mouse.current == null ? new Vector2(-1, -1) : Mouse.current.position.ReadValue();
        public bool Clicked => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public float Wheel => Mouse.current == null ? 0 : Mouse.current.scroll.ReadValue().y;
        public bool StatsToggled => Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame;
        public int MenuStep => up.WasPressedThisFrame() ? -1 : down.WasPressedThisFrame() ? 1 : 0;
        public bool Confirm => confirm.WasPressedThisFrame();
        public bool Back => back.WasPressedThisFrame();
        public bool Rebinding { get; private set; }

        private void Awake()
        {
            map = new InputActionMap("Symphony");
            for (int i = 0; i < InstrumentIds.Basic.Count; i++)
            {
                string id = InstrumentIds.Basic[i];
                InputAction action = map.AddAction(id, InputActionType.Button);
                action.AddBinding("<Keyboard>/" + Keys[i]);
                action.AddBinding("<Gamepad>/" + Pads[i]);
                action.started += c =>
                {
                    if (Typing || (Keyboard.current != null && Keyboard.current.ctrlKey.isPressed)) return;
                    Struck?.Invoke(id, c.time, c.control.device is Gamepad ? "gamepad" : "keyboard");
                };
                drumActions.Add(action);
            }
            up = Button("up", "<Keyboard>/upArrow", "<Gamepad>/dpad/up");
            down = Button("down", "<Keyboard>/downArrow", "<Gamepad>/dpad/down");
            left = Button("left", "<Keyboard>/leftArrow", "<Gamepad>/dpad/left");
            right = Button("right", "<Keyboard>/rightArrow", "<Gamepad>/dpad/right");
            confirm = Button("confirm", "<Keyboard>/enter", "<Gamepad>/start");
            back = Button("back", "<Keyboard>/escape", "<Gamepad>/select");
            string saved = SymphonyApp.SmokeFolder == null ? PlayerPrefs.GetString(BindingsKey, "") : "";
            if (saved.Length > 0) map.LoadBindingOverridesFromJson(saved);
            map.Enable();
        }

        private InputAction Button(string label, params string[] bindings)
        {
            InputAction action = map.AddAction(label, InputActionType.Button);
            foreach (string b in bindings) action.AddBinding(b);
            return action;
        }

        /// <summary>Ввод строки с клавиатуры: Enter или Esc завершает, буквы не считаются ударами.</summary>
        public void Type(string initial, Action<string> changed, Action done)
        {
            if (Keyboard.current == null || Typing) return;
            typed = initial;
            typing = changed;
            typingDone = done;
            typingSince = Time.frameCount;
            Keyboard.current.onTextInput += OnText;
        }

        private void OnText(char c)
        {
            if (c == '\b') { if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1); }
            else if (!char.IsControl(c) && typed.Length < 60) typed += c;
            else return;
            typing(typed);
        }

        private void Update()
        {
            if (!Typing || Time.frameCount == typingSince || !(Confirm || Back)) return;
            Keyboard.current.onTextInput -= OnText;
            Action done = typingDone;
            typing = null;
            done();
        }

        public string KeyName(int instrument) => drumActions[instrument].GetBindingDisplayString(0);

        public void Rebind(int instrument, Action done)
        {
            if (Rebinding) return;
            Rebinding = true;
            map.Disable();
            void Finish(InputActionRebindingExtensions.RebindingOperation operation)
            {
                operation.Dispose();
                Rebinding = false;
                map.Enable();
                PlayerPrefs.SetString(BindingsKey, map.SaveBindingOverridesAsJson());
                done();
            }
            drumActions[instrument].PerformInteractiveRebinding(0).WithControlsHavingToMatchPath("<Keyboard>")
                .WithCancelingThrough("<Keyboard>/escape").OnComplete(Finish).OnCancel(Finish).Start();
        }

        /// <summary>Щелчок мышью по барабану: пересечение луча с плоскостью зоны удара.</summary>
        public string PadUnderPointer(Camera view, List<StrikePad> pads)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return null;
            Ray ray = view.ScreenPointToRay(mouse.position.ReadValue());
            string best = null;
            float nearest = float.PositiveInfinity;
            foreach (StrikePad pad in pads)
            {
                var plane = new Plane(pad.Normal.ToUnity(), pad.Center.ToUnity());
                if (!plane.Raycast(ray, out float distance) || distance >= nearest) continue;
                if (Vector3.Distance(ray.GetPoint(distance), pad.Center.ToUnity()) > pad.Radius) continue;
                nearest = distance;
                best = pad.Instrument;
            }
            return best;
        }

        private void OnDestroy() => map.Dispose();
    }
}
