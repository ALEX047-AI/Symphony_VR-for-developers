using System;
using System.Collections.Generic;
using System.IO;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Мастерская ритмов: сетка шагов для семи инструментов и строка баса. Рисунок звучит по кругу,
    /// правки слышны сразу, удары по барабанам во время звучания добавляются новым слоем.
    /// </summary>
    public sealed class PatternView : MonoBehaviour
    {
        private const float Left = -470, Right = 610, Top = 236, RowHeight = 50;
        private const int Drums = 7, Rows = Drums + 1, BarsPerPage = 2;
        private static readonly string[] Notes = { "A", "A#", "B", "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#" };

        private SymphonyApp app;
        private PatternSong song;
        private string id;
        private Timeline grid;
        private Text title, status, hint;
        private ButtonRow buttons;
        private readonly List<Text> labels = new List<Text>(), bass = new List<Text>();
        private int row, step, lastStep = -1, version;
        private bool playing, dirty, confirmExit;
        private string note = "";
        private Func<PatternSong, string, string> save;
        private Func<PatternSong, string> export;

        public bool Open => gameObject.activeSelf;
        public PatternSong Song => song;
        public string SavedId => id;
        public bool IsPlaying => playing;
        public event Action Closed;

        public void Build(SymphonyApp owner, Func<PatternSong, string, string> saveSong, Func<PatternSong, string> exportSong)
        {
            app = owner;
            save = saveSong;
            export = exportSong;
            Font font = ScreenView.SetupPage(gameObject);
            title = ScreenView.Label(font, transform, 28, TextAnchor.UpperLeft, new Vector2(-10, 320), new Vector2(1180, 40), ScreenView.Ink);
            title.fontStyle = FontStyle.Bold;
            status = ScreenView.Label(font, transform, 18, TextAnchor.UpperLeft, new Vector2(-10, 282), new Vector2(1180, 28), ScreenView.Muted);
            grid = Timeline.Create(transform, Draw);
            for (int i = 0; i < Rows; i++)
                labels.Add(ScreenView.Label(font, transform, 18, TextAnchor.MiddleRight, new Vector2(Left - 75, Top - RowHeight * (i + 0.5f)), new Vector2(130, 30), i < Drums ? StageView.Colors[InstrumentIds.All[i]] : ScreenView.Ink));
            for (int i = 0; i < BarsPerPage; i++) bass.Add(ScreenView.Label(font, transform, 20, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(300, 30), ScreenView.Ink));
            buttons = new ButtonRow(font, transform, -190, new (Func<string>, Action)[]
            {
                (() => app.Text["studio.play"], TogglePlay), (() => app.Text.Format("pattern.slower", song.Bpm), () => Tempo(-2)), (() => app.Text["pattern.faster"], () => Tempo(2)),
                (() => app.Text.Format("pattern.bars", song.Bars), NextBars), (() => app.Text.Format("pattern.repeats", song.Repeats), () => Edit(() => song.Repeats = song.Repeats % 16 + 1)),
                (() => app.Text["pattern.clear"], () => Edit(() => song.Hits.Clear())), (() => app.Text["pattern.rename"], Rename), (() => app.Text["pattern.export"], Export),
                (() => app.Text["studio.save"], Save), (() => app.Text["studio.exit"], Exit)
            });
            hint = ScreenView.Label(font, transform, 15, TextAnchor.UpperLeft, new Vector2(0, -300), new Vector2(1216, 60), ScreenView.Muted);
            gameObject.SetActive(false);
        }

        public void Show(PatternSong value, string savedId)
        {
            song = value;
            id = savedId;
            row = step = 0;
            dirty = id.Length == 0;
            confirmExit = false;
            note = "";
            gameObject.SetActive(true);
            for (int i = 0; i < Rows; i++) labels[i].text = app.Text[i < Drums ? "instrument." + InstrumentIds.All[i] : "pattern.bass"];
            hint.text = app.Text["pattern.hint"];
        }

        private int Page => step / (song.StepsPerBar * BarsPerPage);
        private int FirstStep => Page * song.StepsPerBar * BarsPerPage;
        private int StepsShown => Math.Min(song.StepsPerBar * BarsPerPage, song.Steps - FirstStep);
        private float StepWidth => (Right - Left) / (song.StepsPerBar * BarsPerPage);
        private double LoopLength => song.Steps * song.StepSeconds;

        private void Edit(Action change) { change(); dirty = true; confirmExit = false; note = ""; }

        private void Tempo(int by) { Edit(() => song.Bpm = Math.Max(40, Math.Min(240, song.Bpm + by))); Restart(); }

        private void NextBars()
        {
            Edit(() => song.SetBars(song.Bars == 1 ? 2 : song.Bars == 2 ? 4 : song.Bars == 4 ? 8 : 1));
            step = Math.Min(step, song.Steps - 1);
            Restart();
        }

        private void Restart() { if (!playing) return; Stop(); TogglePlay(); }

        // Фон — бас и аккорды одного круга; барабаны звучат отдельно, поэтому правка слышна со следующего шага.
        public void TogglePlay()
        {
            if (playing) { Stop(); return; }
            int repeats = song.Repeats;
            app.Audio.Prepare("pattern-" + version++, () =>
            {
                song.Repeats = 1;
                float[] all = song.Render(false);
                song.Repeats = repeats;
                var loop = new float[(int)(LoopLength * SoundSynth.SampleRate)];
                Array.Copy(all, (int)(song.StepsPerBar * song.StepSeconds * SoundSynth.SampleRate), loop, 0, loop.Length);
                return loop;
            });
            app.Audio.StartLoop(0.2, true, app.Audio.MusicVolume);
            lastStep = -1;
            playing = true;
        }

        private void Stop()
        {
            if (!playing) return;
            playing = false;
            app.Audio.StopSong();
        }

        /// <summary>Удар по барабану: во время звучания записывается в слой, иначе переключает шаг под курсором.</summary>
        public void Strike(string instrument, double songTime)
        {
            if (!playing) { Edit(() => song.Toggle(instrument, step)); return; }
            double time = songTime - app.Profile.LatencyMs / 1000;
            if (time < 0) return;
            Edit(() => song.Overlay(new[] { new GameAction(time, instrument, "pattern") }));
        }

        private void Rename() => app.Desktop.Type(song.Title, s => Edit(() => song.Title = s), () => { if (song.Title.Trim().Length == 0) song.Title = app.Text["menu.pattern"]; });

        public void Save()
        {
            if (song.Hits.Count == 0) { note = app.Text["pattern.empty"]; return; }
            Stop();
            try { id = save(song, id); dirty = false; note = app.Text["pattern.saved"]; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { note = app.Text.Format("studio.invalid", ex.Message); }
        }

        public void Export()
        {
            Stop();
            try { note = app.Text.Format("pattern.exported", export(song)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { note = app.Text.Format("studio.invalid", ex.Message); }
        }

        public void Exit()
        {
            if (dirty && !confirmExit) { confirmExit = true; note = app.Text["studio.unsaved"]; return; }
            Stop();
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        private void Update()
        {
            title.text = song.Title + (dirty ? " *" : "");
            if (app.Desktop.Typing) return;
            if (playing) Play();
            Keys();
            if (!Open) return;
            Pointer();
            if (!Open) return;
            status.text = note.Length > 0 ? note : app.Text.Format("pattern.status", song.Bpm, step / song.StepsPerBar + 1, song.Bars, song.Hits.Count, song.ToMap("x", "").Duration);
            status.color = confirmExit ? new Color(1, 0.7f, 0.4f) : ScreenView.Muted;
            for (int i = 0; i < bass.Count; i++)
            {
                int bar = Page * BarsPerPage + i;
                bass[i].text = bar >= song.Bars ? "" : song.Bass[bar] == int.MinValue ? "—" : Notes[((song.Bass[bar] % 12) + 12) % 12] + (song.Bass[bar] < 0 ? "₋" : song.Bass[bar] >= 12 ? "⁺" : "");
                bass[i].rectTransform.anchoredPosition = new Vector2(Left + StepWidth * song.StepsPerBar * (i + 0.5f), Top - RowHeight * (Drums + 0.5f));
            }
            grid.SetVerticesDirty();
        }

        private void Play()
        {
            double time = app.Audio.Clock.Position;
            if (time < 0) return;
            int now = (int)(time / song.StepSeconds);
            for (; lastStep < now; lastStep++)
                foreach (string instrument in InstrumentIds.All)
                    if (song.Hits.Contains((instrument, (lastStep + 1) % song.Steps))) app.Audio.PlayDrum(instrument, app.View.transform.position, (lastStep + 1) % PatternSong.StepsPerBeat == 0 ? 0.9 : 0.7);
            step = now % song.Steps;
        }

        private void Keys()
        {
            Keyboard k = Keyboard.current;
            if (k == null) return;
            if (k.ctrlKey.isPressed) { if (k.sKey.wasPressedThisFrame) Save(); return; }
            if (k.spaceKey.wasPressedThisFrame) TogglePlay();
            if (k.escapeKey.wasPressedThisFrame) { Exit(); return; }
            int side = app.Desktop.MenuSide;
            if (app.Desktop.MenuStep != 0) row = (row + app.Desktop.MenuStep + Rows) % Rows;
            if (row == Drums && app.Desktop.Confirm) CycleBass(step / song.StepsPerBar, 1);
            else if (app.Desktop.Confirm) Edit(() => song.Toggle(InstrumentIds.All[row], step));
            if (!playing && side != 0) step = (step + side * (row == Drums ? song.StepsPerBar : 1) + song.Steps) % song.Steps;
        }

        // Ноты баса от E до E и пауза: удобный для игры диапазон.
        private void CycleBass(int bar, int side)
        {
            Edit(() =>
            {
                int now = song.Bass[bar] == int.MinValue ? 13 : song.Bass[bar];
                now = (now + 5 + side + 19) % 19 - 5;
                song.Bass[bar] = now == 13 ? int.MinValue : now;
            });
            Restart();
        }

        private void Pointer()
        {
            Mouse mouse = Mouse.current;
            buttons.Refresh();
            if (mouse == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, mouse.position.ReadValue(), null, out Vector2 p);
            bool click = mouse.leftButton.wasPressedThisFrame, right = mouse.rightButton.wasPressedThisFrame;
            if (buttons.Tick(p, click) || !(click || right)) return;
            int r = Mathf.FloorToInt((Top - p.y) / RowHeight), column = Mathf.FloorToInt((p.x - Left) / StepWidth);
            if (r < 0 || r >= Rows || column < 0 || column >= StepsShown) return;
            int at = FirstStep + column;
            row = r;
            if (!playing) step = at;
            if (r == Drums) CycleBass(at / song.StepsPerBar, right ? -1 : 1);
            else if (click)
            {
                Edit(() => song.Toggle(InstrumentIds.All[r], at));
                if (!playing && song.Hits.Contains((InstrumentIds.All[r], at))) app.Audio.PlayDrum(InstrumentIds.All[r], app.View.transform.position, 0.8);
            }
        }

        private void Draw(VertexHelper vh)
        {
            if (song == null) return;
            float w = StepWidth;
            for (int i = 0; i < StepsShown; i++)
            {
                float x = Left + i * w;
                bool beat = i % PatternSong.StepsPerBeat == 0, here = FirstStep + i == step;
                for (int r = 0; r < Drums; r++)
                {
                    float y = Top - r * RowHeight;
                    bool on = song.Hits.Contains((InstrumentIds.All[r], FirstStep + i));
                    Color color = on ? StageView.Colors[InstrumentIds.All[r]] : new Color(1, 1, 1, here ? 0.2f : beat ? 0.1f : 0.05f);
                    if (here && r == row && !playing) Timeline.Quad(vh, x, y - RowHeight + 2, x + w, y, Color.white);
                    Timeline.Quad(vh, x + 2, y - RowHeight + 4, x + w - 2, y - 2, color);
                }
                if (i % song.StepsPerBar == 0)
                {
                    bool picked = row == Drums && step / song.StepsPerBar == (FirstStep + i) / song.StepsPerBar;
                    Timeline.Quad(vh, x + 2, Top - Rows * RowHeight + 4, x + w * song.StepsPerBar - 2, Top - Drums * RowHeight - 4, new Color(0.25f, 0.8f, 0.95f, picked ? 0.35f : 0.15f));
                }
            }
        }
    }
}
