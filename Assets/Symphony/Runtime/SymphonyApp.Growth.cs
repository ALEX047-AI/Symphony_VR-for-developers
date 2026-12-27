using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Соперники и дуэт, план занятий, свой концерт, прослушивание, мастерская ритмов.</summary>
    public sealed partial class SymphonyApp
    {
        // Навык подстраивающегося соперника вычисляется перед игрой, здесь только его место в списке.
        private static readonly RivalLevel[] Rivals = RivalLevel.All.Concat(new[] { AdaptiveRival.WithSkill(0.5) }).ToArray();
        private static readonly string[] RivalKits = { "maple", "cherry", "steel", "ivory" };
        private bool duoChosen;
        private DuoSession duo;
        private int planItem;

        // ---------- Дуэль и дуэт ----------

        private void ShowRivals()
        {
            CloseNet();
            goBack = ShowMain;
            List<MenuItem> items = Rivals.Select(level => Item("level." + level.Name, () => { chosenRival = level; duoChosen = false; ShowSongs(); })).ToList();
            items.Add(Item("duo", () => { chosenRival = null; duoChosen = true; ShowSongs(); }));
            items.Add(Item("net", ShowNet));
            items.Add(Item("menu.back", ShowMain));
            string Keys(int player) => string.Join(", ", DuoSession.Parts[player].Select(id => Desktop.KeyName(InstrumentIds.IndexOf(id)) + " " + Text["instrument." + id]));
            Screen.ShowMenu(Text["menu.rival"], Text.Format("rival.hint", Keys(0), Keys(1)), items);
        }

        private string DuoResult()
        {
            SessionReport[] r = duo.Finish();
            string Line(int i) => Text.Format("duo.line", i + 1, r[i].Score, r[i].Accuracy * 100, r[i].MaxCombo);
            string winner = r[0].Accuracy == r[1].Accuracy ? Text["duo.equal"] : Text.Format("duo.better", r[0].Accuracy > r[1].Accuracy ? 1 : 2);
            return Line(0) + "\n" + Line(1) + "\n" + Text.Format("duo.total", duo.Score) + " " + winner;
        }

        // ---------- План занятий ----------

        private void ShowPlan()
        {
            goBack = ShowLessons;
            List<PlanItem> plan = TrainingPlan.Build(Profile);
            var items = new List<MenuItem>();
            var text = new List<string>();
            foreach (PlanItem p in plan)
            {
                string instrument = p.Instrument.Length > 0 ? Text["instrument." + p.Instrument] : "", lesson = p.LessonId.Length > 0 ? Text["lesson." + p.LessonId] : "";
                bool share = p.Kind == PlanKind.Improved || p.Kind == PlanKind.Harder;
                text.Add("• " + Text.Format("plan." + p.Kind, share ? p.After * 100 : Math.Abs(p.After), instrument, lesson, p.Before * 100, p.TrackId.Length > 0 ? TitleOf(p.TrackId) : ""));
                if (p.LessonId.Length == 0) continue;
                int index = Lesson.All().ToList().FindIndex(l => l.Id == p.LessonId);
                items.Add(new MenuItem(() => Text.Format("plan.open", lesson), () => OpenLesson(index)));
            }
            if (plan.Any(p => p.Kind == PlanKind.Calibrate)) items.Add(Item("plan.calibrate", StartCalibration));
            items.Add(Item("menu.back", ShowLessons));
            string intro = Profile.History.Count < 3 ? Text["plan.few"] : Text["plan.hint"];
            Screen.ShowMenu(Text["plan"], intro + "\n\n" + string.Join("\n", text), items, 0);
        }

        // ---------- Свой концерт ----------

        private void ShowConcertPlan() => ShowConcertPlan(0);

        private void ShowConcertPlan(int select)
        {
            goBack = ShowConcert;
            var items = new List<MenuItem>();
            for (int i = 0; i < Profile.Concert.Items.Count; i++)
            {
                ConcertPlan.Item c = Profile.Concert.Items[i];
                int index = i;
                items.Add(new MenuItem(() => Text.Format("concert.item", index + 1, TitleOf(c.TrackId), Text["difficulty." + c.Difficulty], VenueName(c.Venue)) + (Melodic.IsMelodic(c.Profile) ? ", " + Text["profile." + c.Profile] : ""), () => EditConcertItem(index, 0)));
            }
            if (Profile.Concert.Items.Count < ConcertPlan.MaxItems)
                items.Add(Item("concert.add", () =>
                {
                    Profile.Concert.Items.Add(new ConcertPlan.Item { TrackId = library[0].Map.TrackId, Difficulty = library[0].Map.Difficulty });
                    Save();
                    EditConcertItem(Profile.Concert.Items.Count - 1, 0);
                }));
            items.Add(Item("concert.reset", () => { Profile.Concert = ConcertPlan.Default(); Save(); ShowConcertPlan(0); }));
            items.Add(Item("menu.back", ShowConcert));
            Screen.ShowMenu(Text["concert.edit"], Text["concert.edit.hint"], items, select);
        }

        private void EditConcertItem(int index, int select = -1)
        {
            ConcertPlan plan = Profile.Concert;
            ConcertPlan.Item c = plan.Items[index];
            planItem = index;
            goBack = () => ShowConcertPlan(planItem);
            void Changed() { Save(); EditConcertItem(planItem); }
            List<string> ids = library.Select(t => t.Map.TrackId).ToList();
            var items = new List<MenuItem>
            {
                Choice(() => Text.Format("concert.song", TitleOf(c.TrackId)), side => { c.TrackId = ids[(Math.Max(0, ids.IndexOf(c.TrackId)) + side + ids.Count) % ids.Count]; Changed(); }),
                Choice(() => Text.Format("song.difficulty", Text["difficulty." + c.Difficulty]), side => { c.Difficulty = Turn(MapTools.Difficulties, c.Difficulty, side); Changed(); }),
                Choice(() => Text.Format("settings.venue", VenueName(c.Venue)), side => { c.Venue = Turn(Themes.Ids, c.Venue, side); Changed(); }),
                Choice(() => Text.Format("concert.place", index + 1), side => { int to = Mathf.Clamp(index + side, 0, plan.Items.Count - 1); plan.Move(index, side); planItem = to; Changed(); })
            };
            // У своих карт партия одна, поэтому выбирать инструмент можно только для композиций игры.
            if (library.Any(t => t.Map.TrackId == c.TrackId && t.Demo != null))
                items.Insert(1, Choice(() => Text.Format("song.instrument", Text["profile." + c.Profile]), side => { c.Profile = Turn(Melodic.Profiles, c.Profile, side); Changed(); }));
            if (plan.Items.Count > 1) items.Add(Item("concert.remove", () => { plan.Items.RemoveAt(index); Save(); ShowConcertPlan(0); }));
            items.Add(Item("studio.done", goBack));
            Screen.ShowMenu(Text["concert.edit"], "", items, select);
        }

        private void ShowConcert()
        {
            RestoreVenue();
            goBack = ShowMain;
            // Карту игрока могли удалить: такой номер пропускается, а не ломает концерт.
            List<(Track Track, string Venue)> program = Profile.Concert.Items.Select(i => (Track: library.FirstOrDefault(t => t.Map.TrackId == i.TrackId), Item: i))
                .Where(x => x.Track != null).Select(x => (x.Track.Demo == null ? x.Track : Track.From(x.Track.Demo, x.Item.Difficulty, x.Item.Profile), x.Item.Venue)).ToList();
            bool standard = Json.Write(Profile.Concert.Write()) == Json.Write(ConcertPlan.Default().Write());
            string list = string.Join("\n", program.Select((t, i) => i + 1 + ". " + t.Track.Map.Title + (Melodic.IsMelodic(t.Track.Map.InstrumentProfile) ? " — " + Text["profile." + t.Track.Map.InstrumentProfile].ToLowerInvariant() : "") + ", " + VenueName(t.Venue)));
            var items = new List<MenuItem>();
            if (program.Count > 0)
            {
                Audio.Request(program[0].Track);
                items.Add(Item("concert.start", () => PlayConcert(program, 0, new ConcertResult(), standard)));
                items.Add(Item("concert.listen", () => ListenConcert(program, 0)));
            }
            items.Add(Item("concert.edit", ShowConcertPlan));
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.concert"], Text.Format("concert.hint", list) + (standard ? Text.Format("concert.best", Profile.BestConcert) : Text["concert.own"]), items, 0);
        }

        private void PlayConcert(List<(Track Track, string Venue)> program, int index, ConcertResult result, bool standard)
        {
            bool last = index + 1 == program.Count;
            Play(new Performance
            {
                Track = program[index].Track, Venue = program[index].Venue, Ranked = true, Exit = ShowConcert,
                Completed = r =>
                {
                    // Повтор номера заменяет его прежний результат, а не добавляет ещё один.
                    if (result.Songs.Count > index) result.Songs.RemoveRange(index, result.Songs.Count - index);
                    result.Songs.Add(r);
                    if (!last) { Audio.Request(program[index + 1].Track); return Text.Format("concert.part", index + 1, program.Count, result.Score); }
                    bool best = standard && result.Score > Profile.BestConcert;
                    if (best) Profile.BestConcert = result.Score;
                    return Text.Format("concert.total", result.Score, result.Accuracy * 100) + (best ? " " + Text["results.record"] : "");
                },
                Next = () => last ? new List<MenuItem>() : new List<MenuItem> { Item("concert.next", () => PlayConcert(program, index + 1, result, standard)) }
            });
        }

        // ---------- Прослушивание ----------

        /// <summary>Сейчас играет программа, а человек слушает.</summary>
        public bool Listening { get; private set; }

        private void ListenConcert(List<(Track Track, string Venue)> program, int index)
        {
            if (index + 1 < program.Count) Audio.Request(program[index + 1].Track.WithDrums());
            Play(new Performance
            {
                Track = program[index].Track, Venue = program[index].Venue, Listen = true, Exit = ShowConcert,
                Finished = () => { if (index + 1 < program.Count) ListenConcert(program, index + 1); else ShowConcert(); }
            });
        }

        /// <summary>Композиция целиком вместе с ударными.</summary>
        private void ListenTo(Track track, Action exit) => Play(new Performance { Track = track, Listen = true, Exit = exit, Finished = exit });

        private double applauseEnd;

        private void UpdateListening()
        {
            Beatmap map = current.Track.Map;
            double time = Audio.Clock.Position, shown = time - map.TimingOffset, beat = tempo.TimeToBeat(shown);
            // Удары берутся из карты по времени музыки: звук уже сведён, здесь только движение палочек.
            for (; nextCall < map.Notes.Count && map.Notes[nextCall].Time <= shown; nextCall++)
            {
                BeatmapNote n = map.Notes[nextCall];
                session.Submit(new GameAction(n.Time + map.TimingOffset, n.Instrument, "program", n.Velocity));
                Stage.Flash(n.Instrument, n.Velocity);
                if (Hands.HeadsetActive && !current.ShowNotes) Stage.FlashRival(n.Instrument);
            }
            session.Update(time);
            if (!current.ShowNotes) Stage.MoveRival(watchedMotion, time);
            Stage.ShowNotes(current.ShowNotes ? session.Engine : null, shown);
            Stage.Cheer = (float)CrowdMood.Of(session.Engine.Combo);
            Stage.ShowBeat(Math.Max(0, beat), map.BeatsPerBar, time >= 0 && time < map.Duration);
            Screen.ShowProgress((float)Math.Min(1, time / map.Duration));
            Screen.ShowScore(Text.Format(current.ShowNotes ? "listen.lesson" : "listen.now", map.Title, map.Artist));
            if (!current.ShowNotes) FlyAround(beat);
            if (time < map.Duration + 0.2) { applauseEnd = 0; return; }
            if (applauseEnd == 0)
            {
                bool clap = !current.ShowNotes && Stage.BaseVenue != "studio";
                applauseEnd = time + (clap ? 4 : 0.6);
                if (clap) Audio.PlayApplause(1);
            }
            if (time < applauseEnd) return;
            Action finished = current.Finished;
            ClearStage();
            ApplyView();
            finished();
        }

        /// <summary>Камера слушателя медленно ходит вокруг установки; в шлеме смотрит сам человек.</summary>
        private void FlyAround(double beat)
        {
            if (Hands.HeadsetActive || Profile.ReducedEffects) return;
            float turn = Mathf.Sin((float)(beat % 96) / 96 * Mathf.PI * 2) * 48, far = 2.5f + Mathf.Sin((float)(beat % 64) / 64 * Mathf.PI * 2) * 0.6f;
            var target = new Vector3(0, 0.95f, 0.75f);
            Vector3 place = target + Quaternion.Euler(0, turn, 0) * new Vector3(0, 1.05f, -far);
            float smooth = 1 - Mathf.Exp(-2 * Time.deltaTime);
            View.transform.position = Vector3.Lerp(View.transform.position, place, smooth);
            View.transform.rotation = Quaternion.Slerp(View.transform.rotation, Quaternion.LookRotation(target - View.transform.position), smooth);
        }

        private void ShowVenue(string venue, int audience = FullHouse)
        {
            if (Stage.VenueId != venue)
            {
                if (Screen != null) Screen.Curtain();
                Stage.ShowVenue(venue, Profile.LowDetail);
                Audio.SetVenue(Stage.BaseVenue);
                ApplyView();
            }
            Stage.ShowAudience(Profile.LowDetail ? 0 : audience);
        }

        private const int FullHouse = 4;
        private void RestoreVenue() => ShowVenue(Profile.Venue);

        // ---------- Творчество ----------

        private void ShowCreate()
        {
            ClearStage();
            goBack = ShowMain;
            var items = new List<MenuItem> { Item("menu.recorder", ShowRecordings), Item("menu.pattern", ShowPatterns), Item("menu.studio", ShowStudio), Item("concert.edit", ShowConcertPlan), Item("venues", ShowVenues), Item("exchange", ShowExchange), Item("menu.back", ShowMain) };
            Screen.ShowMenu(Text["menu.create"], Text["create.hint"], items);
        }

        private string PatternFolder => Path.Combine(DataFolder, "Patterns");

        private void ShowPatterns()
        {
            ClearStage();
            goBack = ShowCreate;
            var items = new List<MenuItem> { Item("pattern.new", () => OpenPattern(NewPattern(), "")) };
            string problem = "";
            if (Directory.Exists(PatternFolder))
                foreach (string file in Directory.GetFiles(PatternFolder, "*.json").OrderBy(f => f, StringComparer.Ordinal))
                    try
                    {
                        PatternSong song = PatternSong.Parse(File.ReadAllText(file));
                        items.Add(new MenuItem(() => Text.Format("studio.edit", song.Title), () => OpenPattern(song, Path.GetFileNameWithoutExtension(file))));
                    }
                    catch (Exception ex) when (ex is JsonFormatException || ex is IOException) { problem = "\n" + Path.GetFileName(file) + ": " + ex.Message; }
            items.Add(Item("studio.folder", () => { Directory.CreateDirectory(PatternFolder); Application.OpenURL("file:///" + PatternFolder.Replace('\\', '/')); }));
            items.Add(Item("menu.back", ShowCreate));
            Screen.ShowMenu(Text["menu.pattern"], Text["pattern.about"] + problem, items);
        }

        private PatternSong NewPattern()
        {
            var song = new PatternSong { Title = Text.Format("pattern.title", DateTime.Now.ToString("dd.MM HH:mm")) };
            foreach (int step in new[] { 0, 8, 16, 24, 26 }) song.Toggle(InstrumentIds.Kick, step);
            foreach (int step in new[] { 4, 12, 20, 28 }) song.Toggle(InstrumentIds.Snare, step);
            for (int step = 0; step < 32; step += 2) song.Toggle(InstrumentIds.HiHat, step);
            return song;
        }

        private void OpenPattern(PatternSong song, string id)
        {
            ClearStage();
            Screen.HideMenu();
            mode = Mode.Pattern;
            goBack = null;
            Pattern.Show(song, id);
        }

        /// <summary>Сохраняет рисунок и карту с тем же именем, чтобы повторное сохранение обновляло её, а не создавало новую.</summary>
        private string SavePattern(PatternSong song, string id)
        {
            float[] audio = song.Render(false);
            string source;
            if (id.Length == 0 || !Library.Load().Any(t => t.Map.TrackId == id)) { Beatmap created = Library.Create(song.Title, audio, song.Bpm); id = created.TrackId; source = created.AudioSource; }
            else { source = Library.Load().First(t => t.Map.TrackId == id).Map.AudioSource; Library.WriteAudio(source, audio); }
            Library.Save(song.ToMap(id, source));
            Audio.Forget("user:" + source);
            Directory.CreateDirectory(PatternFolder);
            File.WriteAllText(Path.Combine(PatternFolder, id + ".json"), song.Write());
            ReloadLibrary();
            return id;
        }

        private string ExportPattern(PatternSong song)
        {
            Directory.CreateDirectory(PatternFolder);
            string name = new string(song.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray()).Trim(' ', '.');
            string path = Path.Combine(PatternFolder, (name.Length == 0 ? "pattern" : name) + ".wav");
            using (FileStream wav = File.Create(path)) SoundSynth.WriteWav(wav, song.Render(true));
            return path;
        }
    }
}
