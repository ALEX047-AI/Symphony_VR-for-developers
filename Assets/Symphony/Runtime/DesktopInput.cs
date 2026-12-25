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
        private InputAction up, down, confirm, back;

        /// <summary>Инструмент, системное время события, источник.</summary>
        public event Action<string, double, string> Struck;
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
                action.started += c => Struck?.Invoke(id, c.time, c.control.device is Gamepad ? "gamepad" : "keyboard");
                drumActions.Add(action);
            }
            up = Button("up", "<Keyboard>/upArrow", "<Gamepad>/dpad/up");
            down = Button("down", "<Keyboard>/downArrow", "<Gamepad>/dpad/down");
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
