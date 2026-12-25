using System;
using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SymphonyVR.Runtime
{
    /// <summary>Beatmap Studio: шкала времени с волной и пятью строками инструментов. Правки выполняет BeatmapStudio из ядра.</summary>
    public sealed class StudioView : MonoBehaviour
    {
        private sealed class Timeline : MaskableGraphic
        {
            public Action<VertexHelper> Draw;
            protected override void OnPopulateMesh(VertexHelper vh) { vh.Clear(); Draw?.Invoke(vh); }
        }

        private sealed class Button { public Image Back; public Text Text; public Func<string> Label; public Action Run; }

        private const float Left = -480, Right = 600, WaveTop = 250, WaveBottom = 150, RowsTop = 140, RowHeight = 62;
        private const float RowsBottom = RowsTop - RowHeight * 5;
        private static readonly int[] Grids = { 1, 2, 3, 4, 6, 8 };

        private SymphonyApp app;
        private BeatmapStudio studio;
        private TempoMap tempo;
        private float[] audioData, wave;
        private Timeline timeline;
        private RectTransform area;
        private Text title, status;
        private readonly List<Button> buttons = new List<Button>();
        private readonly List<Text> bars = new List<Text>();
        private double viewStart, cursor, playFrom;
        private float pixelsPerBeat = 60;
        private bool playing, dirty, confirmExit;
        private int nextSound;
        private Vector2 pressedAt, pointerNow;
        private bool pressed, dragging;
        private BeatmapNote grabbed;
        private string note = "";

        public bool Open => gameObject.activeSelf;
        public BeatmapStudio Model => studio;
        public double Cursor => cursor;
        public bool IsPlaying => playing;
        /// <summary>Выход из редактора и пробная игра обрабатывает приложение.</summary>
        public event Action Closed, TestRequested, PropertiesRequested;

        public void Build(SymphonyApp owner)
        {
            app = owner;
            ScreenView.SetupOverlay(gameObject.AddComponent<Canvas>(), gameObject.AddComponent<CanvasScaler>());
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Image back = ScreenView.Box(transform, new Color(0.03f, 0.036f, 0.06f, 0.985f));
            ScreenView.Place(back.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2600, 720));
            area = back.rectTransform;
            title = ScreenView.Label(font, transform, 28, TextAnchor.UpperLeft, new Vector2(-10, 320), new Vector2(1180, 40), ScreenView.Ink);
            title.fontStyle = FontStyle.Bold;
            status = ScreenView.Label(font, transform, 18, TextAnchor.UpperLeft, new Vector2(-10, 285), new Vector2(1180, 28), ScreenView.Muted);
            var graphic = new GameObject("Timeline");
            graphic.transform.SetParent(transform, false);
            graphic.AddComponent<CanvasRenderer>();
            timeline = graphic.AddComponent<Timeline>();
            timeline.raycastTarget = false;
            timeline.Draw = DrawTimeline;
            ScreenView.Place(timeline.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1280, 720));
            for (int i = 0; i < 5; i++)
            {
                Text label = ScreenView.Label(font, transform, 18, TextAnchor.MiddleRight, new Vector2(Left - 70, RowsTop - RowHeight * (i + 0.5f)), new Vector2(120, 30), StageView.Colors[InstrumentIds.Basic[i]]);
                label.name = InstrumentIds.Basic[i];
                rowLabels.Add(label);
            }
            for (int i = 0; i < 40; i++) bars.Add(ScreenView.Label(font, transform, 14, TextAnchor.LowerLeft, Vector2.zero, new Vector2(40, 18), ScreenView.Muted));
            var actions = new (string Key, Action Run)[]
            {
                ("studio.play", TogglePlay), ("studio.auto", AutoNotes), ("studio.grid", NextGrid), ("studio.undo", () => { studio.Undo(); Changed(); }), ("studio.redo", () => { studio.Redo(); Changed(); }),
                ("studio.properties", () => PropertiesRequested?.Invoke()), ("studio.test", () => { Stop(); TestRequested?.Invoke(); }), ("studio.save", Save), ("studio.exit", Exit)
            };
            for (int i = 0; i < actions.Length; i++)
            {
                (string key, Action run) = actions[i];
                Image box = ScreenView.Box(transform, new Color(1, 1, 1, 0.07f));
                ScreenView.Place(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-520 + (i % 5) * 245, -215 - (i / 5) * 46), new Vector2(236, 38));
                Text text = ScreenView.Label(font, box.transform, 17, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(230, 34), ScreenView.Ink);
                buttons.Add(new Button { Back = box, Text = text, Run = run, Label = () => key == "studio.grid" ? app.Text.Format(key, studio.GridDivisions) : app.Text[key] });
            }
            hint = ScreenView.Label(font, transform, 15, TextAnchor.UpperLeft, new Vector2(-10, -318), new Vector2(1250, 44), ScreenView.Muted);
            gameObject.SetActive(false);
        }

        private readonly List<Text> rowLabels = new List<Text>();
        private Text hint;

        public void Show(Beatmap map, float[] audio)
        {
            if (studio == null || studio.Map != map)
            {
                studio = new BeatmapStudio(map);
                cursor = viewStart = 0;
                dirty = map.Notes.Count == 0;
                note = "";
            }
            audioData = audio;
            Refresh();
            gameObject.SetActive(true);
            foreach (Text label in rowLabels) label.text = app.Text["instrument." + label.name];
            hint.text = app.Text["studio.hint"];
        }

        public void Hide() { Stop(); gameObject.SetActive(false); }

        /// <summary>Перечитывает темп и волну после изменения свойств карты.</summary>
        public void Refresh()
        {
            tempo = studio.Map.CreateTempoMap();
            wave = new float[(int)Math.Ceiling(audioData.Length / 441.0)]; // пик на каждые 10 мс
            for (int i = 0; i < audioData.Length; i++) wave[i / 441] = Mathf.Max(wave[i / 441], Mathf.Abs(audioData[i]));
        }

        public void MarkDirty() => dirty = true;
        private void Changed() { dirty = true; confirmExit = false; note = ""; }

        private double Beat(double time) => tempo.TimeToBeat(time);
        private float X(double time) => Left + (float)(Beat(time) - viewStart) * pixelsPerBeat;
        private double TimeAt(float x) => Math.Max(0, Math.Min(studio.Map.Duration, tempo.BeatToTime(Math.Max(0, viewStart + (x - Left) / pixelsPerBeat))));
        private static int RowAt(float y) => y > RowsTop || y < RowsBottom ? -1 : Mathf.Clamp((int)((RowsTop - y) / RowHeight), 0, 4);
        private double Position => app.Audio.Clock.Position - studio.Map.TimingOffset;

        // ---------- Действия ----------

        public void TogglePlay()
        {
            if (playing) { Stop(); return; }
            if (cursor >= studio.Map.Duration - 0.1) cursor = 0;
            playFrom = cursor;
            app.Audio.StartAt(cursor + studio.Map.TimingOffset);
            nextSound = studio.Map.Notes.FindIndex(n => n.Time >= cursor - 1e-4);
            playing = true;
        }

        private void Stop()
        {
            if (!playing) return;
            playing = false;
            app.Audio.StopSong();
        }

        /// <summary>Удар по барабану: во время воспроизведения записывает ноту, на паузе переключает её у курсора.</summary>
        public void Strike(string instrument, double songTime)
        {
            double time = playing ? songTime - app.Profile.LatencyMs / 1000 - studio.Map.TimingOffset : cursor;
            if (time < 0 || time > studio.Map.Duration) return;
            int before = studio.Map.Notes.Count;
            BeatmapNote added = studio.Add(instrument, time);
            if (added == null && !playing) Remove(instrument, cursor);
            else if (playing && studio.Map.Notes.Count > before) nextSound = studio.Map.Notes.FindIndex(n => n.Time > Position);
            Changed();
        }

        private void Remove(string instrument, double time)
        {
            double at = tempo.Snap(time, studio.GridDivisions);
            studio.Select(n => n.Instrument == instrument && Math.Abs(n.Time - at) < 1e-3);
            studio.DeleteSelected();
        }

        public void AutoNotes()
        {
            int before = studio.Map.Notes.Count;
            studio.AddRange(OnsetDetector.Detect(audioData, SoundSynth.SampleRate)
                .Select(t => (OnsetDetector.Classify(audioData, SoundSynth.SampleRate, t), t - studio.Map.TimingOffset)).Where(x => x.Item2 >= 0));
            Changed();
            note = app.Text.Format("studio.auto.done", studio.Map.Notes.Count - before);
        }

        private void NextGrid() => studio.GridDivisions = Grids[(Array.IndexOf(Grids, studio.GridDivisions) + 1) % Grids.Length];

        public void Save()
        {
            List<string> problems = BeatmapSerializer.Validate(studio.Map);
            if (problems.Count == 0)
                try { app.Library.Save(studio.Map); dirty = false; note = app.Text["studio.saved"]; return; }
                catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException) { problems.Add(ex.Message); }
            note = app.Text.Format("studio.invalid", problems[0]);
        }

        public void Exit()
        {
            if (dirty && !confirmExit) { confirmExit = true; note = app.Text["studio.unsaved"]; return; }
            Hide();
            studio = null;
            Closed?.Invoke();
        }

        // ---------- Кадр ----------

        private void Update()
        {
            if (app.Desktop.Typing || app.Screen.MenuVisible) return;
            if (playing)
            {
                cursor = Math.Max(0, Math.Min(studio.Map.Duration, Position));
                for (; nextSound >= 0 && nextSound < studio.Map.Notes.Count && studio.Map.Notes[nextSound].Time <= Position; nextSound++)
                    app.Audio.PlayDrum(studio.Map.Notes[nextSound].Instrument, app.View.transform.position, studio.Map.Notes[nextSound].Velocity);
                if (cursor >= studio.Map.Duration - 0.02 || (!app.Audio.MusicPlaying && Position > playFrom + 0.5)) Stop();
                float x = X(cursor);
                if (x > Right - 120 || x < Left) viewStart = Math.Max(0, Beat(cursor) - 1);
            }
            Keys();
            if (!Open || studio == null) return;
            Pointer();
            if (!Open || studio == null) return;
            title.text = studio.Map.Title + (dirty ? " *" : "");
            status.text = note.Length > 0 ? note : app.Text.Format("studio.status", studio.Map.Bpm, studio.Map.Notes.Count, studio.Selection.Count, cursor, studio.Map.Duration);
            status.color = confirmExit ? new Color(1, 0.7f, 0.4f) : ScreenView.Muted;
            foreach (Button b in buttons) b.Text.text = b.Label();
            BarNumbers();
            timeline.SetVerticesDirty();
        }

        private void Keys()
        {
            Keyboard k = Keyboard.current;
            if (k == null) return;
            if (k.ctrlKey.isPressed)
            {
                if (k.sKey.wasPressedThisFrame) Save();
                else if (k.zKey.wasPressedThisFrame) { studio.Undo(); Changed(); }
                else if (k.yKey.wasPressedThisFrame) { studio.Redo(); Changed(); }
                else if (k.cKey.wasPressedThisFrame) studio.Copy();
                else if (k.vKey.wasPressedThisFrame) { studio.Paste(cursor); Changed(); }
                else if (k.aKey.wasPressedThisFrame) studio.Select(n => true);
                return;
            }
            if (k.spaceKey.wasPressedThisFrame) TogglePlay();
            if (k.escapeKey.wasPressedThisFrame) { Exit(); return; }
            if (k.f5Key.wasPressedThisFrame) { Stop(); TestRequested?.Invoke(); return; }
            if (k.deleteKey.wasPressedThisFrame && studio.DeleteSelected() > 0) Changed();
            if (playing) return;
            int step = (k.rightArrowKey.wasPressedThisFrame ? 1 : 0) - (k.leftArrowKey.wasPressedThisFrame ? 1 : 0);
            if (step != 0) MoveCursor(step);
            if (k.homeKey.wasPressedThisFrame) cursor = viewStart = 0;
        }

        private void MoveCursor(int step)
        {
            double beat = Math.Round(Beat(cursor) * studio.GridDivisions) + step;
            cursor = Math.Max(0, Math.Min(studio.Map.Duration, tempo.BeatToTime(Math.Max(0, beat / studio.GridDivisions))));
            float x = X(cursor);
            if (x > Right || x < Left) viewStart = Math.Max(0, Beat(cursor) - 2);
        }

        private void Pointer()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, mouse.position.ReadValue(), null, out pointerNow);
            bool click = mouse.leftButton.wasPressedThisFrame;
            foreach (Button b in buttons)
            {
                Rect r = b.Back.rectTransform.rect;
                bool over = r.Contains(pointerNow - b.Back.rectTransform.anchoredPosition);
                b.Back.color = new Color(1, 1, 1, over ? 0.18f : 0.07f);
                if (over && click) { b.Run(); return; }
            }
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0)
            {
                if (Keyboard.current != null && Keyboard.current.ctrlKey.isPressed) pixelsPerBeat = Mathf.Clamp(pixelsPerBeat * (wheel > 0 ? 1.25f : 0.8f), 15, 300);
                else viewStart = Math.Max(0, Math.Min(Beat(studio.Map.Duration), viewStart - Mathf.Sign(wheel) * 120 / pixelsPerBeat));
            }
            bool inside = pointerNow.x >= Left && pointerNow.x <= Right;
            int row = RowAt(pointerNow.y);
            if (inside && mouse.rightButton.wasPressedThisFrame && NoteAt(pointerNow) is BeatmapNote removed)
            {
                studio.Select(n => n == removed);
                studio.DeleteSelected();
                Changed();
            }
            if (inside && click && pointerNow.y <= WaveTop && pointerNow.y > RowsTop) { Stop(); cursor = tempo.Snap(TimeAt(pointerNow.x), studio.GridDivisions); }
            if (inside && click && row >= 0)
            {
                pressed = true;
                dragging = false;
                pressedAt = pointerNow;
                grabbed = NoteAt(pointerNow);
                if (grabbed != null && !studio.Selection.Contains(grabbed.Id)) studio.Select(n => n == grabbed);
            }
            if (!pressed) return;
            if ((pointerNow - pressedAt).magnitude > 6) dragging = true;
            if (!mouse.leftButton.wasReleasedThisFrame) return;
            pressed = false;
            if (dragging && grabbed != null) { studio.MoveSelected(TimeAt(pointerNow.x) - TimeAt(pressedAt.x)); Changed(); }
            else if (dragging)
            {
                double from = TimeAt(Mathf.Min(pressedAt.x, pointerNow.x)), to = TimeAt(Mathf.Max(pressedAt.x, pointerNow.x));
                int top = Mathf.Max(0, RowAt(Mathf.Clamp(Mathf.Max(pressedAt.y, pointerNow.y), RowsBottom + 1, RowsTop - 1))), bottom = RowAt(Mathf.Clamp(Mathf.Min(pressedAt.y, pointerNow.y), RowsBottom + 1, RowsTop - 1));
                studio.Select(n => n.Time >= from && n.Time <= to && Row(n) >= top && Row(n) <= bottom);
            }
            else if (grabbed == null)
            {
                BeatmapNote added = studio.Add(InstrumentIds.Basic[RowAt(pressedAt.y)], TimeAt(pressedAt.x));
                if (added != null) { app.Audio.PlayDrum(added.Instrument, app.View.transform.position, 0.8); Changed(); }
            }
        }

        private static int Row(BeatmapNote n) { for (int i = 0; i < 5; i++) if (InstrumentIds.Basic[i] == n.Instrument) return i; return 0; }

        private BeatmapNote NoteAt(Vector2 p)
        {
            int row = RowAt(p.y);
            return row < 0 ? null : studio.Map.Notes.Where(n => Row(n) == row && Mathf.Abs(X(n.Time) - p.x) < 9).OrderBy(n => Mathf.Abs(X(n.Time) - p.x)).FirstOrDefault();
        }

        // ---------- Рисование ----------

        private void BarNumbers()
        {
            int per = studio.Map.BeatsPerBar, bar = (int)Math.Ceiling(viewStart / per), every = pixelsPerBeat * per < 45 ? 4 : 1;
            bar = (bar + every - 1) / every * every;
            foreach (Text t in bars)
            {
                float x = Left + (float)(bar * per - viewStart) * pixelsPerBeat;
                bool shown = x < Right - 10;
                t.gameObject.SetActive(shown);
                if (shown) { t.rectTransform.anchoredPosition = new Vector2(x + 23, WaveTop + 10); t.text = (bar + 1).ToString(); }
                bar += every;
            }
        }

        private void DrawTimeline(VertexHelper vh)
        {
            if (studio == null) return;
            Quad(vh, Left, WaveBottom, Right, WaveTop, new Color(1, 1, 1, 0.03f));
            for (int i = 0; i < 5; i++) Quad(vh, Left, RowsTop - RowHeight * (i + 1) + 2, Right, RowsTop - RowHeight * i, new Color(1, 1, 1, i % 2 == 0 ? 0.05f : 0.03f));
            int per = studio.Map.BeatsPerBar, grid = pixelsPerBeat / studio.GridDivisions < 7 ? 1 : studio.GridDivisions;
            double end = Beat(studio.Map.Duration);
            for (int g = (int)Math.Ceiling(viewStart * grid - 1e-6); g <= end * grid; g++)
            {
                float x = Left + (float)((double)g / grid - viewStart) * pixelsPerBeat;
                if (x > Right) break;
                bool beat = g % grid == 0, bar = g % (grid * per) == 0;
                Quad(vh, x - (bar ? 1 : 0.5f), RowsBottom, x + (bar ? 1 : 0.5f), bar ? WaveTop : RowsTop, new Color(1, 1, 1, bar ? 0.35f : beat ? 0.16f : 0.06f));
            }
            float middle = (WaveTop + WaveBottom) / 2, half = (WaveTop - WaveBottom) / 2 - 4;
            var waveColor = new Color(0.25f, 0.8f, 0.95f, 0.7f);
            double limit = studio.Map.Duration;
            for (float x = Left; x < Right; x += 2)
            {
                double at = tempo.BeatToTime(viewStart + (x - Left) / pixelsPerBeat), next = tempo.BeatToTime(viewStart + (x + 2 - Left) / pixelsPerBeat);
                if (at > limit) break;
                int from = (int)((at + studio.Map.TimingOffset) * 100), to = Math.Max(from + 1, (int)((next + studio.Map.TimingOffset) * 100));
                float peak = 0;
                for (int i = Math.Max(0, from); i < to && i < wave.Length; i++) peak = Mathf.Max(peak, wave[i]);
                Quad(vh, x, middle - peak * half - 0.5f, x + 1.5f, middle + peak * half + 0.5f, waveColor);
            }
            foreach (BeatmapNote n in studio.Map.Notes)
            {
                float x = X(n.Time);
                if (x < Left - 8) continue;
                if (x > Right) break;
                bool picked = studio.Selection.Contains(n.Id);
                if (picked && pressed && dragging && grabbed != null) x += pointerNow.x - pressedAt.x;
                float y = RowsTop - RowHeight * (Row(n) + 0.5f), h = 10 + 14 * (float)n.Velocity;
                if (picked) Quad(vh, x - 9, y - h - 3, x + 9, y + h + 3, Color.white);
                Quad(vh, x - 6, y - h, x + 6, y + h, StageView.Colors[n.Instrument]);
            }
            float c = X(cursor);
            if (c >= Left && c <= Right) Quad(vh, c - 1, RowsBottom, c + 1, WaveTop + 8, new Color(1, 0.55f, 0.35f));
            if (pressed && dragging && grabbed == null)
                Quad(vh, Mathf.Min(pressedAt.x, pointerNow.x), Mathf.Min(pressedAt.y, pointerNow.y), Mathf.Max(pressedAt.x, pointerNow.x), Mathf.Max(pressedAt.y, pointerNow.y), new Color(0.25f, 0.8f, 0.95f, 0.2f));
        }

        private static void Quad(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 color)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0), color, Vector2.zero);
            vh.AddVert(new Vector3(x0, y1), color, Vector2.zero);
            vh.AddVert(new Vector3(x1, y1), color, Vector2.zero);
            vh.AddVert(new Vector3(x1, y0), color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
