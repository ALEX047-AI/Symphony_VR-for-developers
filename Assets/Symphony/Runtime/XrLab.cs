using System;
using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Инженерная лаборатория XR без шлема. Мышь двигает палочки по той же цепочке, что и контроллеры:
    /// положение кончика попадает в StrikeDetector, а удар — в общий игровой ввод.
    /// </summary>
    public sealed class XrLab : MonoBehaviour
    {
        private const float SwingSpeed = 4, Depth = 0.05f;
        private const int TrailPoints = 60;
        private static readonly Color[] HandColors = { new Color(0.3f, 0.75f, 1), new Color(1, 0.6f, 0.3f) };

        private SymphonyApp app;
        private Text state, journal, hint;
        private readonly Vector3[] target = new Vector3[2], tip = new Vector3[2];
        private readonly bool[] tracked = { true, true };
        private readonly float[] speed = new float[2];
        private readonly LineRenderer[] trails = new LineRenderer[2];
        private readonly Queue<Vector3>[] history = { new Queue<Vector3>(), new Queue<Vector3>() };
        private readonly List<string> log = new List<string>();
        private readonly List<LineRenderer> zones = new List<LineRenderer>();
        private Transform mark;
        private Material lineMaterial;
        private float height = 0.2f, turn, lean;
        private int hand = 1;
        private double openedAt, takeFrom;
        private TrajectoryTake take;
        private bool recording, replaying;

        public bool IsOpen => gameObject.activeSelf;
        public TrajectoryTake Take => take;
        public event Action Closed;

        public void Build(SymphonyApp owner)
        {
            app = owner;
            Font font = ScreenView.SetupPage(gameObject, false);
            state = Panel(font, new Vector2(0, 1), new Vector2(16, -16), new Vector2(430, 262));
            journal = Panel(font, new Vector2(1, 1), new Vector2(-16, -16), new Vector2(400, 262));
            hint = Panel(font, new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(1248, 64));
            lineMaterial = new Material(Resources.Load<Material>("SymphonySurface")) { name = "Lab lines" };
            for (int i = 0; i < 2; i++) trails[i] = Line("Trail " + i, HandColors[i], 0.006f);
            var contact = new GameObject("Contact");
            contact.transform.SetParent(transform.parent, false);
            var part = new ModelPart { Name = "contact", Mesh = MeshData.Lathe(new[,] { { 0, -0.014 }, { 0.014, 0 }, { 0, 0.014 } }, 12) };
            contact.AddComponent<MeshFilter>().sharedMesh = part.ToUnityMesh(Vector3.zero);
            Renderer contactRenderer = contact.AddComponent<MeshRenderer>();
            contactRenderer.sharedMaterial = lineMaterial;
            Paint(contactRenderer, Color.white);
            mark = contact.transform;
            Show(false);
        }

        private Text Panel(Font font, Vector2 anchor, Vector2 position, Vector2 size)
        {
            Image back = ScreenView.Panel(transform, new Color(0.03f, 0.036f, 0.06f, 0.85f));
            ScreenView.Place(back.rectTransform, anchor, position, size);
            Text text = ScreenView.Label(font, back.transform, 16, TextAnchor.UpperLeft, Vector2.zero, size - new Vector2(28, 20), ScreenView.Ink);
            return text;
        }

        private LineRenderer Line(string label, Color color, float width)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform.parent, false);
            LineRenderer line = child.AddComponent<LineRenderer>();
            line.sharedMaterial = lineMaterial;
            line.widthMultiplier = width;
            line.positionCount = 0;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Paint(line, color);
            return line;
        }

        private static void Paint(Renderer target, Color color)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_EmissionColor", color);
            target.SetPropertyBlock(block);
        }

        private void Show(bool on)
        {
            gameObject.SetActive(on);
            foreach (LineRenderer t in trails) t.gameObject.SetActive(on);
            mark.gameObject.SetActive(false);
            if (on) return;
            foreach (LineRenderer z in zones) Destroy(z.gameObject);
            zones.Clear();
        }

        public void Open(List<StrikePad> pads)
        {
            Show(true);
            openedAt = Time.realtimeSinceStartupAsDouble;
            log.Clear();
            recording = replaying = false;
            turn = lean = 0;
            for (int i = 0; i < 2; i++) { tracked[i] = true; history[i].Clear(); target[i] = tip[i] = new Vector3(i == 0 ? -0.3f : 0.3f, 1.1f, 0.35f); }
            // Настоящие границы зон удара из ядра, а не контур модели.
            foreach (StrikePad pad in pads)
            {
                LineRenderer zone = Line("Zone " + pad.Instrument, Color.white, 0.004f);
                zone.loop = true;
                zone.positionCount = 40;
                Quaternion tilt = Quaternion.FromToRotation(Vector3.up, pad.Normal.ToUnity());
                for (int i = 0; i < 40; i++)
                    zone.SetPosition(i, pad.Center.ToUnity() + tilt * (Quaternion.Euler(0, i * 9, 0) * Vector3.forward * (float)pad.Radius));
                zones.Add(zone);
            }
            app.Hands.Struck += OnStruck;
            app.Hands.Manual = Tip;
            app.Stage.ShowSticks(false);
            hint.text = app.Text["lab.hint"];
        }

        private Vec3? Tip(int i) => tracked[i] ? tip[i].ToCore() : (Vec3?)null;

        public void Exit()
        {
            app.Hands.Struck -= OnStruck;
            app.Hands.Manual = null;
            app.Stage.ShowSticks(!app.Hands.HeadsetActive);
            app.ResetView();
            Show(false);
            Closed?.Invoke();
        }

        private void OnStruck(string instrument, double time, double velocity, string source)
        {
            Strike s = app.Hands.LastStrike;
            mark.position = s.Point.ToUnity();
            mark.gameObject.SetActive(true);
            if (recording) take.Hits.Add(instrument);
            Note(app.Text.Format("lab.strike", time - openedAt, app.Text["instrument." + instrument], s.Speed, velocity * 100));
        }

        private void Note(string line)
        {
            log.Insert(0, line);
            if (log.Count > 11) log.RemoveAt(log.Count - 1);
        }

        /// <summary>Задаёт положение руки из кода: так же работает мышь. Нужно автоматической проверке.</summary>
        public void Place(int index, Vector3 position) { hand = index; target[index] = tip[index] = position; }

        public void ToggleRecording()
        {
            if (replaying) return;
            if (recording) { recording = false; Note(app.Text.Format("lab.recorded", take.Duration, take.Hits.Count)); return; }
            take = new TrajectoryTake();
            takeFrom = Time.realtimeSinceStartupAsDouble;
            app.Hands.Restart();
            recording = true;
        }

        public void Replay()
        {
            if (recording || replaying || take == null || take.Count == 0) return;
            replaying = true;
            app.Hands.Manual = null;
            app.Hands.RunScenario(XrScenario.FromTake(take));
        }

        /// <summary>Вызывается приложением до обработки рук, чтобы удар попал в тот же кадр.</summary>
        public void Tick()
        {
            if (replaying)
            {
                if (!app.Hands.ScenarioRunning)
                {
                    replaying = false;
                    app.Hands.Manual = Tip;
                    bool same = app.Hands.ScenarioHits.SequenceEqual(take.Hits);
                    Note(app.Text.Format(same ? "lab.same" : "lab.different", app.Hands.ScenarioHits.Count, take.Hits.Count));
                }
            }
            else Control();
            app.Hands.ManualTime = Time.realtimeSinceStartupAsDouble;
            double now = app.Hands.ManualTime - takeFrom;
            if (recording) { take.Add(now, Tip(0), Tip(1)); if (now > TrajectoryTake.MaxDuration) ToggleRecording(); }
            for (int i = 0; i < 2; i++)
            {
                Vector3? point = replaying ? app.Hands.TipOf(i) : tracked[i] ? tip[i] : (Vector3?)null;
                if (point.HasValue) history[i].Enqueue(point.Value); else history[i].Clear();
                while (history[i].Count > TrailPoints) history[i].Dequeue();
                trails[i].positionCount = history[i].Count;
                trails[i].SetPositions(history[i].ToArray());
            }
            Describe();
        }

        private void Control()
        {
            Mouse mouse = Mouse.current;
            Keyboard keys = Keyboard.current;
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            if (keys != null)
            {
                if (keys.tabKey.wasPressedThisFrame) hand = 1 - hand;
                if (keys.tKey.wasPressedThisFrame) { tracked[hand] = !tracked[hand]; Note(app.Text.Format(tracked[hand] ? "lab.found" : "lab.lost", app.Text["lab.hand" + hand])); }
                if (keys.rKey.wasPressedThisFrame) ToggleRecording();
                if (keys.pKey.wasPressedThisFrame) { Replay(); return; }
                if (keys.escapeKey.wasPressedThisFrame) { Exit(); return; }
                // Виртуальная голова: стрелки поворачивают взгляд.
                turn += ((keys.rightArrowKey.isPressed ? 1 : 0) - (keys.leftArrowKey.isPressed ? 1 : 0)) * 60 * dt;
                lean += ((keys.downArrowKey.isPressed ? 1 : 0) - (keys.upArrowKey.isPressed ? 1 : 0)) * 40 * dt;
                turn = Mathf.Clamp(turn, -70, 70);
                lean = Mathf.Clamp(lean, -40, 50);
            }
            app.View.transform.rotation = Quaternion.Euler(20 + lean, turn, 0);
            if (mouse != null && SymphonyApp.SmokeFolder == null) // движения настоящей мыши не должны мешать автоматической проверке
            {
                height = Mathf.Clamp(height + Mathf.Clamp(mouse.scroll.ReadValue().y, -1, 1) * 0.02f, 0.05f, 0.5f);
                bool swing = mouse.leftButton.isPressed;
                if (swing || mouse.delta.ReadValue().sqrMagnitude > 0) target[hand] = Aim(app.View.ScreenPointToRay(mouse.position.ReadValue()), swing);
            }
            for (int i = 0; i < 2; i++)
            {
                Vector3 before = tip[i];
                // Вбок палочка следует за мышью сразу, вниз и вверх — со скоростью взмаха.
                float y = Mathf.MoveTowards(before.y, target[i].y, SwingSpeed * dt);
                tip[i] = new Vector3(target[i].x, y, target[i].z);
                speed[i] = (tip[i] - before).magnitude / dt;
            }
        }

        // Палочка висит над точкой, на которую указывает мышь, и опускается сквозь поверхность при нажатии.
        private Vector3 Aim(Ray ray, bool swing)
        {
            float best = float.PositiveInfinity;
            Vector3 point = Vector3.zero;
            foreach (StrikePad pad in app.Stage.Pads)
                if (new Plane(pad.Normal.ToUnity(), pad.Center.ToUnity()).Raycast(ray, out float d) && d < best && Vector3.Distance(ray.GetPoint(d), pad.Center.ToUnity()) < pad.Radius * 1.3f) { best = d; point = ray.GetPoint(d); }
            if (float.IsPositiveInfinity(best) && new Plane(Vector3.up, new Vector3(0, 0.8f, 0)).Raycast(ray, out float far)) point = ray.GetPoint(Mathf.Min(far, 2.5f));
            return point + Vector3.up * (swing ? -Depth : height);
        }

        private void Describe()
        {
            string Row(int i)
            {
                string name = (i == hand ? "► " : "   ") + app.Text["lab.hand" + i];
                Vector3? p = replaying ? app.Hands.TipOf(i) : tip[i];
                return !app.Hands.IsTracked(i) ? name + ": " + app.Text["lab.notrack"] : name + ": " + app.Text.Format("lab.position", p.Value.x, p.Value.y, p.Value.z, replaying ? 0 : speed[i]);
            }
            string task = recording ? app.Text.Format("lab.recording", take.Duration) : replaying ? app.Text["lab.replaying"] : take != null ? app.Text.Format("lab.take", take.Duration, take.Hits.Count) : app.Text["lab.notake"];
            state.text = app.Text["menu.lab"] + "\n\n" + Row(0) + "\n" + Row(1) + "\n\n" + app.Text.Format("lab.core", height * 100, app.Hands.RejectedTouches, app.Audio.DrumEvents, app.Audio.Resyncs, turn, lean) + "\n" + task;
            journal.text = app.Text["lab.journal"] + "\n\n" + string.Join("\n", log);
        }
    }
}
