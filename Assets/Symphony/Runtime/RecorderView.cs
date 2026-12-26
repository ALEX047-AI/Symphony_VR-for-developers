using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Студия звукозаписи: до шести дорожек, запись дублей под метроном и остальные дорожки, громкость, соло,
    /// выравнивание, отзвук, сведение в WAV и игра под собственную запись. Комната видна всегда: пульт занимает низ
    /// экрана, а во время записи и прослушивания сворачивается в полоску. В шлеме он висит перед игроком и управляется стиком.
    /// </summary>
    public sealed class RecorderView : MonoBehaviour
    {
        private const float Left = -390, Right = 610, FullTop = 72, FullRow = 34, StripTop = -290, StripRow = 10;
        private float top = FullTop, rowHeight = FullRow;
        private static readonly string[] Keys12 = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        private static readonly Color[] TrackColors = { new Color(1, 0.42f, 0.34f), new Color(0.24f, 0.72f, 1), new Color(1, 0.78f, 0.28f), new Color(0.68f, 0.46f, 1), new Color(0.35f, 0.95f, 0.62f), new Color(1, 0.45f, 0.78f) };

        private enum State { Stopped, Loading, Playing, Recording }

        private SymphonyApp app;
        private Recording song;
        private string id = "", note = "";
        private Timeline grid;
        private Text title, status, hint;
        private Image board;
        private bool strip, headset;
        private int playedTo;
        private ButtonRow buttons;
        private readonly List<Text> names = new List<Text>(), details = new List<Text>(), marks = new List<Text>();
        private readonly List<Recording> undo = new List<Recording>();
        private readonly List<StudioHit> take = new List<StudioHit>();
        private State state;
        private int track, renders;
        private bool dirty, confirmExit;
        private Func<Recording, string, string> save;
        private Func<Recording, string> export, toMap;
        private Action<Recording, string> perform;

        public bool Open => gameObject.activeSelf;
        public Recording Song => song;
        public int Track => track;
        public bool IsRecording => state == State.Recording;
        public bool IsPlaying => state == State.Playing;
        public bool Busy => state == State.Loading;
        /// <summary>Идёт запись или прослушивание: игрок смотрит на установку, а не на пульт.</summary>
        public bool Performing => Open && (state == State.Playing || state == State.Recording);
        /// <summary>Место в записи, с; во время счёта отрицательное.</summary>
        public double Position => state == State.Recording ? app.Audio.Clock.Position - song.BarSeconds : app.Audio.Clock.Position;
        public event Action Closed;

        private string T(string key) => app.Text[key];

        public void Build(SymphonyApp owner, Func<Recording, string, string> saveSong, Func<Recording, string> exportSong, Func<Recording, string> mapSong, Action<Recording, string> performSong)
        {
            app = owner;
            save = saveSong;
            export = exportSong;
            toMap = mapSong;
            perform = performSong;
            headset = app.Hands.HeadsetActive;
            Font font = ScreenView.UiFont;
            if (headset) ScreenView.SetupWorld(gameObject.AddComponent<Canvas>(), gameObject.AddComponent<CanvasScaler>(), app.View, 1.5f); // ниже микрофонов над установкой
            else ScreenView.SetupPage(gameObject, false);
            board = ScreenView.Box(transform, new Color(0.02f, 0.025f, 0.06f, 0.9f));
            title = ScreenView.Label(font, transform, 24, TextAnchor.MiddleLeft, new Vector2(-330, 100), new Vector2(560, 36), ScreenView.Ink);
            title.fontStyle = FontStyle.Bold;
            status = ScreenView.Label(font, transform, 18, TextAnchor.MiddleRight, new Vector2(290, 100), new Vector2(640, 30), ScreenView.Muted);
            grid = Timeline.Create(transform, Draw);
            for (int i = 0; i < Recording.MaxTracks; i++)
            {
                float y = FullTop - FullRow * (i + 0.5f);
                names.Add(ScreenView.Label(font, transform, 15, TextAnchor.MiddleLeft, new Vector2(-508, y + 6), new Vector2(196, 24), ScreenView.Ink));
                details.Add(ScreenView.Label(font, transform, 12, TextAnchor.MiddleLeft, new Vector2(-508, y - 9), new Vector2(196, 20), ScreenView.Muted));
                marks.Add(ScreenView.Label(font, transform, 15, TextAnchor.MiddleCenter, new Vector2(-418, y), new Vector2(52, 24), ScreenView.Muted));
            }
            buttons = new ButtonRow(font, transform, -158, new (Func<string>, Action)[]
            {
                (() => K(state == State.Recording ? "rec.stop" : "rec.record"), Record), (() => K(state == State.Playing ? "rec.stop" : "studio.play"), Listen),
                (() => T("rec.add"), AddTrack), (() => app.Text.Format("rec.voice", VoiceName(Now.Voice)), () => Voice(1)), (() => T("rec.remove"), RemoveTrack),
                (() => T("rec.quieter"), () => Volume(-0.1)), (() => T("rec.louder"), () => Volume(0.1)), (() => app.Text.Format("rec.octave", Now.Octave), Octave),
                (() => T("rec.quantize"), () => Edit(() => song.Quantize(track, 4))), (() => K("rec.undo"), Undo),
                (() => app.Text.Format("pattern.slower", song.Bpm), () => Edit(() => song.SetBpm(song.Bpm - 4))), (() => T("pattern.faster"), () => Edit(() => song.SetBpm(song.Bpm + 4))),
                (() => app.Text.Format("pattern.bars", song.Bars), () => Edit(() => song.SetBars(song.Bars >= Recording.MaxBars ? 4 : song.Bars * 2))), (() => app.Text.Format("rec.key", Keys12[song.Key], T(song.Minor ? "rec.minor" : "rec.major")), NextKey),
                (() => app.Text.Format("rec.room", song.Room * 100), () => Edit(() => song.Room = song.Room > 0.76 ? 0 : song.Room + 0.25)),
                (() => K("studio.save"), Save), (() => T("pattern.export"), Export), (() => K("rec.perform"), Perform), (() => T("pattern.rename"), Rename), (() => K("studio.exit"), Exit)
            }, 38);
            hint = ScreenView.Label(font, transform, 13, TextAnchor.UpperLeft, new Vector2(0, -326), new Vector2(1216, 44), ScreenView.Muted);
            gameObject.SetActive(false);
        }

        private StudioTrack Now => song.Tracks[track];
        private string VoiceName(string voice) => T("voice." + voice);

        public void Show(Recording value, string savedId)
        {
            song = value;
            id = savedId;
            track = 0;
            undo.Clear();
            dirty = id.Length == 0;
            confirmExit = false;
            note = "";
            state = State.Stopped;
            gameObject.SetActive(true);
            hint.text = T(headset ? "rec.hint.vr" : "rec.hint");
            strip = true;
            Arrange(false);
        }

        /// <summary>В шлеме клавиатуры нет, поэтому «Enter: запись» превращается в «Запись».</summary>
        private string K(string key)
        {
            string text = T(key);
            int at = headset ? text.IndexOf(": ", StringComparison.Ordinal) : -1;
            return at < 0 ? text : char.ToUpper(text[at + 2]) + text.Substring(at + 3);
        }

        // Полный пульт или полоска с дорожками внизу.
        private void Arrange(bool small)
        {
            if (strip == small) return;
            strip = small;
            top = small ? StripTop : FullTop;
            rowHeight = small ? StripRow : FullRow;
            ScreenView.Place(board.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, small ? -322 : -116), new Vector2(headset ? 1280 : 2600, small ? 76 : 488));
            ScreenView.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-330, small ? 326 : 100), new Vector2(560, 36));
            ScreenView.Place(status.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(290, small ? 326 : 100), new Vector2(640, 36));
            status.fontSize = small ? 26 : 18;
            hint.enabled = !small;
            foreach (Text text in names.Concat(details).Concat(marks)) text.enabled = !small;
            buttons.Show(!small);
        }

        private void Edit(Action change)
        {
            Stop();
            undo.Add(song.Copy());
            if (undo.Count > 40) undo.RemoveAt(0);
            change();
            dirty = true;
            confirmExit = false;
            note = "";
        }

        public void Undo()
        {
            if (undo.Count == 0) return;
            Stop();
            song = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            track = Math.Min(track, song.Tracks.Count - 1);
            dirty = true;
        }

        public void AddTrack()
        {
            if (song.Tracks.Count >= Recording.MaxTracks) { note = app.Text.Format("rec.full", Recording.MaxTracks); return; }
            Edit(() => song.Tracks.Add(new StudioTrack { Voice = song.Tracks.Any(t => t.Voice == "Bass") ? "Piano" : "Bass", Volume = 0.7 }));
            track = song.Tracks.Count - 1;
        }

        private void RemoveTrack()
        {
            if (song.Tracks.Count == 1) { Edit(() => Now.Hits.Clear()); return; }
            Edit(() => song.Tracks.RemoveAt(track));
            track = Math.Min(track, song.Tracks.Count - 1);
        }

        private void Voice(int side) => Edit(() =>
        {
            int at = Array.IndexOf(Recording.Voices, Now.Voice);
            Now.Voice = Recording.Voices[(at + side + Recording.Voices.Length) % Recording.Voices.Length];
        });

        private void Volume(double by) => Edit(() => Now.Volume = Math.Max(0, Math.Min(1, Math.Round(Now.Volume + by, 2))));
        private void Octave() => Edit(() => Now.Octave = Now.Octave >= 2 ? -2 : Now.Octave + 1);

        private void NextKey() => Edit(() =>
        {
            song.Key = (song.Key + 1) % 12;
            if (song.Key == 0) song.Minor = !song.Minor;
        });

        // ---------- Запись и воспроизведение ----------

        public void Record()
        {
            if (state == State.Recording) { FinishTake(); return; }
            if (state == State.Loading) return;
            Stop();
            take.Clear();
            StartCoroutine(Begin(State.Recording));
        }

        public void Listen()
        {
            if (state == State.Playing || state == State.Recording) { if (state == State.Recording) FinishTake(); else Stop(); return; }
            if (state != State.Loading) StartCoroutine(Begin(State.Playing));
        }

        private IEnumerator Begin(State next)
        {
            state = State.Loading;
            note = T("rec.mixing");
            Recording copy = song.Copy();
            bool record = next == State.Recording;
            string problem = null;
            var sound = new Track(new Beatmap(), "recording-" + renders++, () => copy.Render(record));
            yield return app.Audio.Load(sound, p => problem = p);
            note = problem ?? "";
            if (!Open || problem != null) { state = State.Stopped; yield break; }
            app.Audio.StartSong(0.15);
            playedTo = 0;
            state = next;
        }

        private void Stop()
        {
            if (state == State.Playing || state == State.Recording) app.Audio.StopSong();
            if (state != State.Loading) state = State.Stopped;
        }

        private void FinishTake()
        {
            Stop();
            if (take.Count == 0) { note = T("rec.empty"); return; }
            Edit(() => song.Add(track, take));
            note = app.Text.Format("rec.taken", take.Count);
            take.Clear();
        }

        /// <summary>Удар по установке: звучит голосом выбранной дорожки, а во время записи попадает в дубль.</summary>
        public void Strike(string instrument, double songTime, double velocity)
        {
            int step = InstrumentIds.IndexOf(instrument);
            Vector3 place = app.Stage.Pads[step].Center.ToUnity();
            app.Stage.Flash(instrument, velocity);
            if (Now.IsDrums) app.Audio.PlayDrum(instrument, place, velocity);
            else app.Audio.PlayTone(Now.Voice, song.Midi(Now, step), place, velocity);
            if (state == State.Recording) take.Add(new StudioHit(songTime - song.BarSeconds - app.Profile.LatencyMs / 1000, step, velocity));
        }

        // ---------- Сохранение ----------

        private void Rename()
        {
            if (headset) { note = T("rec.nokeys"); return; }
            app.Desktop.Type(song.Title, s => song.Title = s, () => { dirty = true; if (song.Title.Trim().Length == 0) song.Title = T("menu.recorder"); });
        }

        public void Save() => Try(() => { id = save(song, id); dirty = false; return T("pattern.saved"); });
        public void Export() => Try(() => app.Text.Format("pattern.exported", export(song)));

        public void Map()
        {
            if (song.ToMap("x", "").Notes.Count == 0) { note = T("rec.nodrums"); return; }
            Try(() => { song.MapId = toMap(song); return T("rec.mapped"); });
        }

        /// <summary>Сохраняет запись и сразу даёт сыграть её на сцене; после выступления студия откроется снова.</summary>
        public void Perform()
        {
            Map();
            if (song.MapId.Length == 0 || note != T("rec.mapped")) return;
            Save();
            if (dirty) return;
            gameObject.SetActive(false);
            perform(song, id);
        }

        private void Try(Func<string> action)
        {
            Stop();
            try { note = action(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { note = app.Text.Format("studio.invalid", ex.Message); }
        }

        public void Exit()
        {
            if (state == State.Loading) return;
            if (state == State.Recording) { FinishTake(); return; }
            if (dirty && undo.Count > 0 && !confirmExit) { confirmExit = true; note = T("studio.unsaved"); return; }
            Stop();
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        // ---------- Кадр ----------

        private void Update()
        {
            title.text = song.Title + (dirty ? " *" : "") + (Performing ? "   <size=16>" + T(headset ? "rec.how.vr" : "rec.how") + "</size>" : "");
            if (app.Desktop.Typing) return;
            if (state == State.Recording && Position > song.Length + 0.05) FinishTake();
            if (state == State.Playing && Position > song.Length + 1) Stop();
            if (state == State.Playing) PlayAlong();
            HandleKeys();
            if (!Open) return;
            if (headset) Steer(app.Hands.MenuStep, app.Hands.MenuSide, app.Hands.Confirm, app.Hands.Back);
            if (!Open) return;
            Arrange(Performing);
            app.Stage.ShowRecording(state == State.Recording, T(state == State.Recording ? "rec.lamp" : "rec.lamp.off"));
            Pointer();
            if (!Open) return;
            string now = state == State.Recording && Position < 0 ? app.Text.Format("rec.count", Math.Max(1, Math.Ceiling(-Position / song.BeatSeconds)))
                : state == State.Recording ? app.Text.Format("rec.recording", take.Count) : note.Length > 0 ? note
                : app.Text.Format("rec.status", song.Bpm, song.Bars, song.Length, song.Tracks.Sum(t => t.Hits.Count));
            status.text = now;
            status.color = state == State.Recording ? new Color(1, 0.42f, 0.4f) : confirmExit ? new Color(1, 0.7f, 0.4f) : ScreenView.Muted;
            for (int i = 0; i < names.Count; i++)
            {
                bool there = i < song.Tracks.Count;
                StudioTrack t = there ? song.Tracks[i] : null;
                names[i].text = there ? VoiceName(t.Voice) : "";
                names[i].color = there && !song.Audible(t) ? ScreenView.Muted * 0.7f : i == track ? ScreenView.Ink : ScreenView.Muted;
                details[i].text = there ? app.Text.Format("rec.track", t.Hits.Count, t.Volume * 100) : "";
                marks[i].text = !there ? "" : t.Solo ? T("rec.solo") : t.Muted ? T("rec.muted") : "";
                marks[i].color = there && t.Solo ? new Color(1, 0.8f, 0.3f) : new Color(1, 0.45f, 0.4f);
            }
            grid.SetVerticesDirty();
        }

        // Во время прослушивания палочки на сцене повторяют записанные удары.
        private void PlayAlong()
        {
            List<StudioHit> hits = song.Tracks.Where(t => t.IsDrums && song.Audible(t)).SelectMany(t => t.Hits).OrderBy(h => h.Time).ToList();
            for (; playedTo < hits.Count && hits[playedTo].Time <= Position; playedTo++) app.Stage.Flash(InstrumentIds.All[hits[playedTo].Step], hits[playedTo].Velocity);
        }

        /// <summary>Управление стиком: сверху дорожки, ниже кнопки. A на дорожке начинает запись, B останавливает или выходит.</summary>
        public void Steer(int step, int side, bool confirm, bool back)
        {
            if (state == State.Loading) return;
            if (Performing) { if (back) { if (state == State.Recording) FinishTake(); else Stop(); } return; } // A при игре легко задеть
            if (back) { Exit(); return; }
            int at = buttons.Focus;
            if (at < 0)
            {
                if (step > 0 && track == song.Tracks.Count - 1) buttons.Focus = 0;
                else track = Mathf.Clamp(track + step, 0, song.Tracks.Count - 1);
                if (side != 0) Voice(side);
                if (confirm) Record();
                return;
            }
            if (step != 0) at += step * ButtonRow.PerRow;
            else if (side != 0) at = at / ButtonRow.PerRow * ButtonRow.PerRow + (at + side + ButtonRow.PerRow) % ButtonRow.PerRow;
            buttons.Focus = at < 0 ? -1 : Math.Min(at, buttons.Count - 1);
            if (confirm) buttons.Press();
        }

        private void HandleKeys()
        {
            Keyboard k = Keyboard.current;
            if (k == null) return;
            if (k.ctrlKey.isPressed)
            {
                if (k.sKey.wasPressedThisFrame) Save();
                if (k.zKey.wasPressedThisFrame) Undo();
                return;
            }
            if (k.spaceKey.wasPressedThisFrame) Listen();
            if (k.enterKey.wasPressedThisFrame) Record();
            if (k.pKey.wasPressedThisFrame && !Performing) { Perform(); return; }
            if (k.escapeKey.wasPressedThisFrame) { Exit(); return; }
            if (state == State.Recording || state == State.Loading) return;
            if (app.Desktop.MenuStep != 0) track = (track + app.Desktop.MenuStep + song.Tracks.Count) % song.Tracks.Count;
            if (app.Desktop.MenuSide != 0) Voice(app.Desktop.MenuSide);
        }

        private void Pointer()
        {
            Mouse mouse = Mouse.current;
            buttons.Refresh();
            if (mouse == null || headset || Performing) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, mouse.position.ReadValue(), null, out Vector2 p);
            bool click = mouse.leftButton.wasPressedThisFrame, right = mouse.rightButton.wasPressedThisFrame;
            if (state == State.Loading) click = right = false;
            if (buttons.Tick(p, click) || !(click || right)) return;
            int row = Mathf.FloorToInt((top - p.y) / rowHeight);
            if (row < 0 || row >= song.Tracks.Count || p.x < -620 || p.x > Right || state == State.Recording) return;
            // Щелчок по выбранной дорожке слева отключает её, правая кнопка оставляет только её.
            if (p.x < Left && (right || row == track)) Edit(() => { StudioTrack t = song.Tracks[row]; if (right) t.Solo = !t.Solo; else t.Muted = !t.Muted; });
            track = row;
        }

        private void Draw(VertexHelper vh)
        {
            if (song == null) return;
            float bottom = top - rowHeight * Recording.MaxTracks, gap = strip ? 1 : 3, perSecond = (Right - Left) / (float)song.Length;
            int skip = song.Bars > 16 ? 2 : 1;
            for (int i = 0; i < Recording.MaxTracks; i++)
            {
                float y = top - i * rowHeight;
                bool there = i < song.Tracks.Count;
                Timeline.Quad(vh, -620, y - rowHeight + gap, Right, y, new Color(1, 1, 1, !there ? 0.015f : i == track ? 0.12f : 0.05f));
                if (there) Timeline.Quad(vh, -620, y - rowHeight + gap, -614, y, TrackColors[i]);
            }
            for (int b = 0; b <= song.Bars * song.BeatsPerBar; b++)
            {
                bool bar = b % song.BeatsPerBar == 0;
                if (!bar && song.Bars > 8) continue;
                float x = Left + b * (float)song.BeatSeconds * perSecond;
                Timeline.Quad(vh, x, bottom + gap, x + (bar ? 2 : 1), top, new Color(1, 1, 1, bar && b / song.BeatsPerBar % skip == 0 ? 0.2f : 0.06f));
            }
            for (int i = 0; i < song.Tracks.Count; i++)
            {
                StudioTrack t = song.Tracks[i];
                Color color = TrackColors[i];
                color.a = song.Audible(t) ? 0.95f : 0.25f;
                foreach (StudioHit h in t.Hits) Mark(i, h, color);
            }
            foreach (StudioHit h in take) if (h.Time >= 0) Mark(track, h, Color.white);
            if (state == State.Playing || state == State.Recording)
            {
                float x = Left + Mathf.Clamp((float)Position, 0, (float)song.Length) * perSecond;
                Timeline.Quad(vh, x - 1, bottom, x + 2, top + 4, state == State.Recording ? new Color(1, 0.3f, 0.3f) : new Color(0.3f, 0.85f, 1));
            }

            void Mark(int row, StudioHit h, Color color)
            {
                float x = Left + (float)h.Time * perSecond, one = (rowHeight - gap - 2) / 7, y = top - (row + 1) * rowHeight + gap + 1 + h.Step * one;
                Timeline.Quad(vh, x, y, x + 5 + (float)h.Velocity * 3, y + one * 0.85f, color);
            }
        }
    }
}
