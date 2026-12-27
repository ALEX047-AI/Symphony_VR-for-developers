using System;
using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SymphonyVR.Runtime
{
    /// <summary>Клавиатура, геймпад и мышь через Input System. Время удара берётся из события устройства, а не из кадра.</summary>
    public sealed class DesktopInput : MonoBehaviour
    {
        private const string BindingsKey = "symphony.bindings";
        private static readonly string[] Keys = { "a", "s", "d", "f", "g", "h", "j" };
        // Те же клавиши, но слева направо по барабанам на экране: хай-хэт, крэш, малый, том, бас, райд, напольный том.
        private static readonly string[] KeysInOrder = { "g", "d", "a", "f", "s", "j", "h" };
        private static readonly string[] Pads = { "buttonSouth", "buttonWest", "leftShoulder", "buttonEast", "rightShoulder", "rightTrigger", "leftTrigger" };
        // Бруски и литавры идут слева направо, как клавиши среднего ряда.
        private static readonly string[] LaneKeys = { "a", "s", "d", "f", "g", "h", "j", "k" };
        private static readonly string[] LanePads = { "leftTrigger", "leftShoulder", "dpad/left", "dpad/right", "buttonWest", "buttonEast", "rightShoulder", "rightTrigger" };
        private readonly List<InputAction> drumActions = new List<InputAction>();
        private InputActionMap map;
        private InputAction up, down, left, right, confirm, accept, back;
        private const float RepeatDelay = 0.4f, RepeatStep = 0.09f;
        private int stepFrame = -1, menuStep, menuSide;
        private float repeatAt;
        private string typed;
        private int typingSince;
        private Action<string> typing;
        private Action typingDone;

        /// <summary>Инструмент, системное время события, источник.</summary>
        public event Action<string, double, string> Struck;
        public int MenuSide { get { ReadArrows(); return menuSide; } }
        public bool Typing => typing != null;
        public Vector2 Pointer => Mouse.current == null ? new Vector2(-1, -1) : Mouse.current.position.ReadValue();
        public bool Clicked => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public float Wheel => Mouse.current == null ? 0 : Mouse.current.scroll.ReadValue().y;
        public bool StatsToggled => Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame;
        public int MenuStep { get { ReadArrows(); return menuStep; } }
        /// <summary>Alt+Enter переключает полный экран и не нажимает строку меню.</summary>
        public bool Confirm => confirm.WasPressedThisFrame() && !Alt;
        /// <summary>В меню строку открывает и пробел; при вводе текста и в редакторах он занят другим.</summary>
        public bool Accept => Confirm || accept.WasPressedThisFrame();
        public bool FullScreenToggled => Keyboard.current != null && Keyboard.current.f11Key.wasPressedThisFrame;
        /// <summary>F6 меняет рисунок света во время концерта.</summary>
        public bool LightToggled => Keyboard.current != null && Keyboard.current.f6Key.wasPressedThisFrame;
        private static bool Alt => Keyboard.current != null && Keyboard.current.altKey.isPressed;
        public bool Back => back.WasPressedThisFrame();
        public bool Rebinding { get; private set; }

        // Удержанная стрелка листает дальше. Значение считается один раз за кадр: его читают несколько экранов.
        private void ReadArrows()
        {
            if (stepFrame == Time.frameCount) return;
            stepFrame = Time.frameCount;
            menuStep = up.WasPressedThisFrame() ? -1 : down.WasPressedThisFrame() ? 1 : 0;
            menuSide = left.WasPressedThisFrame() ? -1 : right.WasPressedThisFrame() ? 1 : 0;
            if (menuStep != 0 || menuSide != 0) { repeatAt = Time.unscaledTime + RepeatDelay; return; }
            if (Time.unscaledTime < repeatAt) return;
            menuStep = up.IsPressed() ? -1 : down.IsPressed() ? 1 : 0;
            menuSide = menuStep != 0 ? 0 : left.IsPressed() ? -1 : right.IsPressed() ? 1 : 0;
            repeatAt = Time.unscaledTime + RepeatStep;
        }

        private void Awake()
        {
            map = new InputActionMap("Symphony");
            for (int i = 0; i < InstrumentIds.All.Count; i++)
            {
                string id = InstrumentIds.All[i];
                InputAction action = map.AddAction(id, InputActionType.Button);
                action.AddBinding("<Keyboard>/" + Keys[i]);
                action.AddBinding("<Gamepad>/" + Pads[i]);
                action.started += c => Strike(Melodic.IsMelodic(Instrument) ? null : id, c);
                drumActions.Add(action);
            }
            for (int i = 0; i < LaneKeys.Length; i++)
            {
                int lane = i;
                InputAction action = map.AddAction("lane" + i, InputActionType.Button);
                action.AddBinding("<Keyboard>/" + LaneKeys[i]);
                action.AddBinding("<Gamepad>/" + LanePads[i]);
                action.started += c => Strike(Melodic.IsMelodic(Instrument) && lane < Melodic.Lanes(Instrument).Count ? Melodic.Lanes(Instrument)[lane] : null, c);
            }
            up = Button("up", "<Keyboard>/upArrow", "<Gamepad>/dpad/up");
            down = Button("down", "<Keyboard>/downArrow", "<Gamepad>/dpad/down");
            left = Button("left", "<Keyboard>/leftArrow", "<Gamepad>/dpad/left");
            right = Button("right", "<Keyboard>/rightArrow", "<Gamepad>/dpad/right");
            confirm = Button("confirm", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Gamepad>/start");
            accept = Button("accept", "<Keyboard>/space");
            back = Button("back", "<Keyboard>/escape", "<Gamepad>/select");
            string saved = SymphonyApp.SmokeFolder == null ? PlayerPrefs.GetString(BindingsKey, "") : "";
            if (saved.Length > 0) map.LoadBindingOverridesFromJson(saved);
            map.Enable();
        }

        /// <summary>На чём играют: одни и те же клавиши означают барабаны или бруски.</summary>
        public string Instrument { get; set; } = Melodic.Kit;

        private void Strike(string id, InputAction.CallbackContext c)
        {
            if (id == null || Typing || (Keyboard.current != null && Keyboard.current.ctrlKey.isPressed)) return;
            Struck?.Invoke(id, c.time, c.control.device is Gamepad ? "gamepad" : "keyboard");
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

        /// <summary>Буква на клавише латиницей: при русской раскладке система назвала бы клавишу A буквой «Ф».</summary>
        public string KeyName(int instrument)
        {
            string key = drumActions[instrument].bindings[0].effectivePath.Split('/').Last();
            return key.Length == 1 ? key.ToUpperInvariant() : drumActions[instrument].GetBindingDisplayString(0);
        }

        /// <summary>Клавиша барабана, бруска или литавры.</summary>
        public string KeyOf(string instrument) => InstrumentIds.IndexOf(instrument) is int i && i >= 0 ? KeyName(i) : LaneKeys[Melodic.LaneOf(instrument)].ToUpperInvariant();

        public bool InOrder => drumActions.Select(a => a.bindings[0].effectivePath).SequenceEqual(KeysInOrder.Select(k => "<Keyboard>/" + k));

        /// <summary>Готовые раскладки: обычная или слева направо, как стоят барабаны.</summary>
        public void UseLayout(bool inOrder)
        {
            for (int i = 0; i < drumActions.Count; i++)
                if (inOrder) drumActions[i].ApplyBindingOverride(0, "<Keyboard>/" + KeysInOrder[i]); else drumActions[i].RemoveBindingOverride(0);
            if (SymphonyApp.SmokeFolder == null) PlayerPrefs.SetString(BindingsKey, map.SaveBindingOverridesAsJson());
        }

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
                if (!pad.Contains(ray.GetPoint(distance).ToCore())) continue;
                nearest = distance;
                best = pad.Instrument;
            }
            return best;
        }

        private void OnDestroy() => map.Dispose();
    }
}
