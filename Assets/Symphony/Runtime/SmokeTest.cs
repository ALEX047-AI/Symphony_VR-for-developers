#if UNITY_STANDALONE
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Проверка готовой сборки: SymphonyVR.exe -smoke каталог -part song|modes|create|shop|record|nethost|netjoin|cohost|cojoin|melody|bars|players|craft|meet|look|input. Части независимы: композиция целиком,
    /// игровые режимы и инструменты творчества. Проходит меню и игру
    /// событиями клавиатуры, сохраняет снимки экрана и smoke.txt, код выхода 0 означает успех.
    /// Часть input шлёт настоящие нажатия Windows: только она замечает, что сборка не слышит клавиатуру и мышь.
    /// Это робот, а не игрок: его точность не говорит об удобстве игры.
    /// </summary>
    public sealed class SmokeTest : MonoBehaviour
    {
        private const double KeyHold = 0.04;
        private static readonly Key[] DrumKeys = { Key.A, Key.S, Key.D, Key.F, Key.G, Key.H, Key.J, Key.K };
        private readonly Dictionary<Key, double> held = new Dictionary<Key, double>();
        private readonly List<string> errors = new List<string>();
        private readonly List<float> frames = new List<float>();
        private SymphonyApp app;
        private Keyboard keyboard;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            if (SymphonyApp.SmokeFolder != null) new GameObject("Smoke test").AddComponent<SmokeTest>();
        }

        private void Awake()
        {
            Directory.CreateDirectory(SymphonyApp.SmokeFolder);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            real = Environment.GetCommandLineArgs().Contains("input");
            if (!real)
            {
                // Чужая мышь над окном не должна менять выбор робота.
                foreach (InputDevice device in InputSystem.devices.ToList()) InputSystem.DisableDevice(device);
                keyboard = InputSystem.AddDevice<Keyboard>("Smoke keyboard");
            }
            Application.logMessageReceived += OnLog;
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Log && type != LogType.Warning) errors.Add(message);
        }

        private IEnumerator Start()
        {
            app = FindFirstObjectByType<SymphonyApp>();
            yield return new WaitForSecondsRealtime(1);
            string[] args = Environment.GetCommandLineArgs();
            app.Stage.KeepSharp = args.Contains("-photo");
            int at = Array.IndexOf(args, "-part");
            part = at >= 0 && at + 1 < args.Length ? args[at + 1] : "song";
            if (part == "film")
            {
                if (args.Contains("-english")) app.Settle(p => p.Language = "en");
                yield return app.Film(args[Array.IndexOf(args, "-film") + 1], SymphonyApp.SmokeFolder);
                Finish();
                yield break;
            }
            if (part == "modes") { yield return Modes(); Finish(); yield break; }
            if (part == "shop") { yield return Store(); Finish(); yield break; }
            if (part == "record") { yield return Record(); Finish(); yield break; }
            if (part.StartsWith("co")) { yield return JointConcert(part == "cohost"); Finish(); yield break; }
            if (part.StartsWith("net")) { yield return Net(part == "nethost"); Finish(); yield break; }
            if (part == "create") { yield return Create(); Finish(); yield break; }
            if (part == "input") { yield return RealInput(); Finish(); yield break; }
            if (part == "headset") { yield return InHeadset(); Finish(); yield break; }
            if (part == "melody") { yield return Melody(); Finish(); yield break; }
            if (part == "bars") { yield return Bars(); Finish(); yield break; }
            if (part == "meet") { yield return Meet(); Finish(); yield break; }
            if (part == "craft") { yield return Craft(); Finish(); yield break; }
            if (part == "players") { yield return Players(); Finish(); yield break; }
            if (part == "look") { yield return Look(); Finish(); yield break; }
            yield return Shot("01-menu");
            yield return Choose("menu.play");
            yield return Shot("02-songs");
            yield return Tap(Key.Enter);
            yield return Shot("03-song");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return Play(true);
            yield return WaitFor(() => app.LastReport != null, 10);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("06-results");
            Finish();
        }

        private string part;

        /// <summary>Дуэт и подстраивающийся прослушивание, эхо, все экраны меню.</summary>
        private IEnumerator Modes()
        {
            foreach (string opponent in new[] { "duo", "level.virtuoso", "level.adaptive" })
            {
                app.ShowMain();
                yield return Choose("menu.rival");
                if (opponent == "duo") yield return Shot("16-rivals");
                yield return Choose(opponent);
                yield return Tap(Key.Enter);
                yield return Tap(Key.Enter);
                yield return WaitFor(() => app.IsPlaying, 20);
                yield return new WaitForSecondsRealtime(6);
                Check(app.IsPlaying, "Игра с соперником остановилась: " + opponent);
                Check(app.Stage.RivalVisible == (opponent != "duo"), "Соперник на сцене показан неверно: " + opponent);
                yield return Shot("17-" + opponent.Replace("level.", ""));
                yield return Tap(Key.Escape);
                yield return Choose("pause.exit");
            }

            yield return OnTour();
            app.ShowMain();
            yield return Choose("menu.composer");
            yield return Shot("25-composer");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return new WaitForSecondsRealtime(9);
            Check(app.IsPlaying && app.Audio.MusicPlaying && app.CurrentMap.TrackId.StartsWith("composer-"), "Сочинённая композиция не играет.");
            yield return Shot("26-composed");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            yield return Choose("composer.keep");
            yield return WaitFor(() => app.Library.Load().Any(t => t.Map.Tags.Contains("user")), 20);
            Check(app.Library.Load().Count == 1 && app.Library.Problems.Count == 0, "Композиция не сохранилась в библиотеке.");

            app.ShowMain();
            yield return Choose("menu.training");
            yield return Choose("echo");
            yield return Shot("27-echo");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            Beatmap echo = app.CurrentMap;
            Check(!app.Listening, "Эхо не ждёт игрока.");
            yield return new WaitForSecondsRealtime((float)(2.5 + 60 / echo.Bpm * 5.5));
            yield return Shot("28-echo-listen");
            yield return WaitFor(() => app.Audio.Clock.Position > echo.Notes[0].Time, 10);
            yield return Shot("29-echo-repeat");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");

            app.ShowMain();
            yield return Choose("menu.challenges");
            yield return Choose("daily");
            yield return Shot("30-daily");

            app.ShowMain();
            yield return WaitFor(() => app.Audio.MenuMusicPlaying, 20);
            int struck = app.Audio.DrumEvents;
            yield return Choose("menu.concert");
            yield return Choose("concert.listen");
            yield return WaitFor(() => app.IsPlaying, 30);
            yield return new WaitForSecondsRealtime(12);
            Check(app.Listening && app.Audio.MusicPlaying && !app.Audio.MenuMusicPlaying && app.Audio.DrumEvents == struck, "Концерт не звучит сам или музыка меню не замолчала.");
            yield return Shot("33-listen");
            app.Audio.StartAt(app.CurrentMap.Duration - 0.5);
            string first = app.CurrentMap.TrackId;
            yield return WaitFor(() => app.IsPlaying && app.CurrentMap.TrackId != first, 30);
            Check(app.Listening, "Второй номер концерта не начался.");
            yield return Tap(Key.Escape);
            yield return Choose("menu.settings");
            yield return Shot("34-pause-settings");
            yield return Choose("settings.kit");
            yield return Shot("35-kit");
            yield return Tap(Key.Escape);
            yield return Tap(Key.Escape);
            Check(app.IsPaused && RowOf("pause.exit") >= 0, "Настройки не вернули к паузе.");
            yield return Choose("pause.exit");

            foreach (string key in new[] { "menu.challenges", "menu.concert", "menu.progress", "menu.settings", "menu.about" })
            {
                app.ShowMain();
                yield return Choose(key);
                yield return Shot("15-" + key.Substring(5));
            }
            foreach (string key in new[] { "settings.sound", "settings.game", "settings.picture", "settings.kit", "settings.keys" })
            {
                app.ShowMain();
                yield return Choose("menu.settings");
                yield return Choose(key);
                yield return Shot("19-" + key.Substring(9));
            }
            foreach (string view in PlayerProfile.CameraViews)
            {
                app.Profile.CameraView = view;
                app.ResetView();
                app.ShowMain();
                yield return Choose("menu.free");
                yield return new WaitForSecondsRealtime(1);
                yield return Shot("20-camera-" + view);
            }
            app.ShowMain();
            yield return Choose("menu.concert");
            yield return Choose("concert.edit");
            yield return Shot("21-concert-plan");
            yield return Tap(Key.Enter);
            yield return Shot("22-concert-item");
        }

        /// <summary>Магазин: пробный премиум, примерка каждого вида, покупка и купленная установка на сцене.</summary>
        private IEnumerator Store()
        {
            app.ShowMain();
            yield return Choose("menu.shop");
            yield return Shot("36-shop");
            yield return Choose("premium");
            yield return Choose("premium.try");
            yield return Shot("37-checkout");
            yield return Choose("premium.confirm");
            Check(app.Profile.Wardrobe.Premium, "Пробный премиум не включился.");
            yield return Tap(Key.Enter);
            foreach (string kind in Shop.Kinds)
            {
                yield return Choose("shop." + kind);
                yield return Tap(Key.DownArrow);
                yield return Shot("38-" + kind + "-1");
                yield return Tap(Key.DownArrow);
                yield return Tap(Key.DownArrow);
                yield return Shot("38-" + kind + "-3");
                yield return Tap(Key.Escape);
            }
            int before = app.Profile.Wardrobe.Coins;
            yield return Choose("shop.sticks");
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            yield return Choose("yes");
            Check(app.Profile.Wardrobe.Equipped("sticks").Id == "black" && app.Profile.Wardrobe.Coins == before - Shop.Find("sticks", "black").Price, "Покупка палочек не прошла.");
            foreach (string id in new[] { "electro", "gold" }) yield return Wear("drums", id);
            foreach (string id in StageModel.Bands.Skip(1)) yield return Wear("band", id);
        }

        /// <summary>Покупает предмет через меню и снимает сцену с ним.</summary>
        private IEnumerator Wear(string kind, string id)
        {
            app.Profile.Wardrobe.Add(700);
            app.ShowMain();
            yield return Choose("menu.shop");
            yield return Choose("shop." + kind);
            List<Gear> shelf = Shop.Of(kind).ToList();
            int from = shelf.IndexOf(app.Profile.Wardrobe.Equipped(kind)), to = shelf.FindIndex(g => g.Id == id);
            for (int i = 0; i < Math.Abs(to - from); i++) yield return Tap(from < to ? Key.DownArrow : Key.UpArrow);
            yield return Tap(Key.Enter);
            if (!shelf[to].Premium) yield return Choose("yes");
            Check(app.Profile.Wardrobe.Equipped(kind).Id == id, "Предмет не поставлен: " + id);
            app.ShowMain();
            yield return Choose("menu.free");
            if (id == "orchestra") app.Stage.ShowVenue("hall", false); // оркестр во фраках виден лучше на светлой сцене
            yield return new WaitForSecondsRealtime(1);
            yield return Shot("39-stage-" + id);
        }

        /// <summary>Дуэль двух копий игры на этом компьютере: одна создаёт игру, вторая подключается. Обе играет робот.</summary>
        private IEnumerator Net(bool host)
        {
            app.ShowMain();
            yield return Choose("menu.rival");
            yield return Choose("net");
            if (host) { yield return Shot("50-net"); yield return Choose("net.host"); yield return Shot("51-wait"); }
            else { yield return new WaitForSecondsRealtime(3); app.JoinNet(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, UdpLink.Port)); }
            yield return WaitFor(() => app.Net != null && app.Net.Connected(Time.realtimeSinceStartupAsDouble), 40);
            yield return new WaitForSecondsRealtime(0.5f);
            if (host) { yield return Shot("52-lobby"); yield return Choose("net.start"); }
            yield return WaitFor(() => app.IsPlaying, 40);
            Check(app.Stage.RivalVisible, "Соперника по сети не видно.");
            StartCoroutine(Later(14, "53-net-game"));
            yield return Play(false);
            yield return WaitFor(() => app.LastReport != null, 15);
            Check(app.Net != null && app.Net.PeerHits.Count > 60 && app.Net.PeerScore > 0, "Удары соперника не пришли: " + (app.Net == null ? -1 : app.Net.PeerHits.Count));
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("54-net-result");
            yield return new WaitForSecondsRealtime(host ? 3 : 1);
        }

        /// <summary>Новичок: приветствие, все барабаны, первый урок, плитка следующего шага и движение по плиткам.</summary>
        private IEnumerator Meet()
        {
            app.ShowMain();
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("95-main");
            Check(app.Screen.Selected == 0 && app.Screen.Items[0].Label().Contains(app.Text["next.Meet"]), "Новичку не предложено знакомство.");
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.DownArrow);
            Check(app.Screen.Selected == 4, "Стрелка вниз не переходит на ряд: " + app.Screen.Selected);
            yield return Tap(Key.RightArrow);
            yield return Shot("96-main-tile");
            yield return Tap(Key.UpArrow);
            yield return Tap(Key.UpArrow);
            Check(app.Screen.Selected == 0, "Стрелка вверх не вернула к первой плитке.");
            yield return Tap(Key.Enter);
            yield return Shot("97-welcome");
            yield return Choose("meet.start");
            yield return new WaitForSecondsRealtime(1.5f);
            foreach (Key key in DrumKeys.Take(3)) yield return Tap(key, 0.05f);
            yield return Shot("98-meeting");
            foreach (Key key in DrumKeys.Skip(3).Take(4)) yield return Tap(key, 0.05f);
            yield return new WaitForSecondsRealtime(0.9f);
            yield return Shot("99-celebrate");
            yield return WaitFor(() => app.Screen.Title == app.Text["meet.done"], 5);
            yield return Shot("99-met");
            Check(app.Profile.Met, "Знакомство не отмечено в профиле.");
            app.ShowMain();
            Check(app.Screen.Items[0].Label().Contains(app.Text["lesson." + Lesson.All()[0].Id]), "После знакомства не предложен первый урок.");
            foreach (Lesson lesson in Lesson.All().Take(NextStep.FirstLessons)) app.Profile.Lessons.Add(lesson.Id);
            app.ShowMain();
            Check(app.Screen.Items[0].Label().Contains(app.Text["tour." + Tour.Stops[0].Id]), "После первых уроков не предложено турне.");
            yield return Choose("menu.free");
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!app.Screen.MenuVisible, "Свободная игра не открылась с плитки.");
            app.ShowMain();
        }

        /// <summary>Своя площадка, концерт на ней, обмен файлом, смена темпа в редакторе и свет во время игры.</summary>
        private IEnumerator Craft()
        {
            app.ShowMain();
            yield return Choose("menu.create");
            yield return Choose("venues");
            yield return Shot("85-venues");
            yield return Choose("venues.new");
            string id = app.Themes.Own.LastOrDefault();
            Check(id != null && app.Stage.VenueId == id, "Своя площадка не открылась.");
            foreach ((string row, int times) in new[] { ("venues.accent", 1), ("venues.accent2", 8), ("venues.air", 2), ("venues.decor", 1) })
                for (int i = 0; i < times; i++) { if (i == 0) yield return Focus(row); yield return Tap(Key.RightArrow, 0.03f); }
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("86-venue-columns");
            foreach (string decor in new[] { "orbs", "gates", "pyramids" }) { yield return Focus("venues.decor"); yield return Tap(Key.RightArrow); yield return new WaitForSecondsRealtime(0.6f); yield return Shot("87-" + decor); }
            Check(new VenueThemes(app.Themes.Folder).Find(id)?.DecorId == "pyramids", "Правка площадки не сохранилась.");
            yield return Choose("venues.use");
            Check(app.Profile.Venue == id, "Площадка не выбрана.");

            DemoSong song = DemoSong.CreateAll()[1];
            var recorder = new FreeRecorder();
            foreach (BeatmapNote n in song.Map.Notes.Where(n => n.Time < 12)) recorder.Add(n.Time, n.Instrument, n.Velocity);
            Beatmap map = app.Library.Create("craft", recorder.Render(song.Map.Bpm, false), song.Map.Bpm);
            recorder.FillMap(map, 4);
            app.Library.Save(map);
            app.Profile.Concert.Items[0].TrackId = map.TrackId;
            app.Profile.Concert.Items[0].Venue = id;
            app.ShowMain();
            yield return Choose("menu.create");
            yield return Choose("exchange");
            yield return Choose("exchange.concert");
            yield return WaitFor(() => app.Screen.Items.Count == 1, 20);
            yield return Shot("88-written");
            app.Profile.Concert = ConcertPlan.Default();
            app.Themes.Delete(id);
            app.Library.Delete(map);
            yield return Tap(Key.Enter);
            yield return Shot("89-exchange");
            yield return Choose("exchange.open");
            yield return WaitFor(() => app.Screen.Items.Any(i => i.Label() == app.Text["exchange.add.concert"]), 20);
            yield return Shot("90-pack");
            yield return Choose("exchange.add.concert");
            ConcertPlan.Item first = app.Profile.Concert.Items[0];
            Check(app.Library.Load().Any(t => t.Map.TrackId == first.TrackId) && app.Themes.Find(first.Venue) != null, "Концерт из файла не собрался.");

            app.ShowMain();
            yield return Choose("menu.concert");
            yield return Choose("concert.start");
            yield return WaitFor(() => app.IsPlaying && app.Audio.Clock.Position > 1, 30);
            Check(app.Stage.VenueId == first.Venue, "Номер играется не на своей площадке.");
            foreach (string style in new[] { "sweep", "pulse", "calm", "auto", "wave" })
            {
                yield return Tap(Key.F6);
                Check(app.Profile.LightStyle == style, "Свет не переключился: " + app.Profile.LightStyle);
                yield return new WaitForSecondsRealtime(0.8f);
                if (style != "auto") yield return Shot("91-light-" + style);
            }
            yield return Tap(Key.Escape);
            yield return Choose("menu.settings");
            yield return Choose("settings.light");
            yield return Focus("settings.light.power");
            for (int i = 0; i < 4; i++) yield return Tap(Key.LeftArrow, 0.03f);
            yield return Shot("92-light-settings");
            Check(Math.Abs(app.Profile.LightPower - 0.6) < 0.01, "Яркость света не изменилась.");
            app.Profile.LightPower = 1;
            yield return Tap(Key.Escape);
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");

            app.ShowMain();
            yield return Choose("menu.create");
            yield return Choose("menu.studio");
            yield return Choose("studio.edit");
            yield return WaitFor(() => app.Studio.Open, 20);
            BeatmapStudio model = app.Studio.Model;
            double bpm = model.Map.Bpm;
            for (int i = 0; i < 16; i++) yield return Tap(Key.RightArrow, 0.02f);
            app.Studio.AskTempo();
            yield return null;
            yield return Choose("tempo.add");
            yield return Focus("tempo.value");
            for (int i = 0; i < 6; i++) yield return Tap(Key.RightArrow, 0.03f);
            yield return Shot("93-tempo");
            Check(model.Map.TempoChanges.Count == 1 && model.Map.Bpm == bpm && model.Map.TempoChanges[0].Bpm > bpm + 2, "Темп внутри карты не изменился.");
            yield return Tap(Key.Escape);
            yield return Shot("94-tempo-grid");
            app.Studio.Save();
            Check(app.Library.Load().Any(t => t.Map.TempoChanges.Count == 1), "Смена темпа не сохранилась.");
            app.Studio.Exit();
        }

        private IEnumerator Focus(string key)
        {
            string label = app.Text[key].Split('{')[0];
            int target = app.Screen.Items.ToList().FindIndex(i => i.Label().StartsWith(label));
            if (target < 0) { errors.Add("Нет строки меню " + key + "."); yield break; }
            for (int guard = 0; app.Screen.Selected != target && guard < 60; guard++) yield return Tap(app.Screen.Selected < target ? Key.DownArrow : Key.UpArrow, 0.02f);
        }

        /// <summary>Концерт вдвоём из двух номеров: барабаны и маримба, общий счёт одинаков у обеих сторон.</summary>
        private IEnumerator JointConcert(bool host)
        {
            app.ShowMain();
            yield return Choose("menu.rival");
            yield return Choose("net");
            if (host) yield return Choose("net.host");
            else { yield return new WaitForSecondsRealtime(3); app.JoinNet(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, UdpLink.Port)); }
            yield return WaitFor(() => app.Net != null && app.Net.Connected(Time.realtimeSinceStartupAsDouble), 40);
            yield return new WaitForSecondsRealtime(0.5f);
            if (host)
            {
                yield return Tap(Key.DownArrow);
                yield return Tap(Key.RightArrow);
                yield return Shot("80-lobby");
                yield return Choose("net.start");
            }
            var totals = new List<string>();
            for (int number = 1; number <= 2; number++)
            {
                yield return WaitFor(() => app.IsPlaying && app.Net.Song.Number == number, 40);
                Check(app.Stage.Instrument == (host ? Melodic.Kit : Melodic.Marimba) && app.Stage.RivalVisible, "Партии розданы неверно: " + app.Stage.Instrument);
                StartCoroutine(Later(15, "81-number-" + number));
                yield return Play(false);
                yield return WaitFor(() => app.LastReport != null, 15);
                Check(app.LastJoint != null && app.LastJoint.TogetherOf > 5 && app.LastJoint.Second.Score > 0 && app.LastJoint.First.Score > 0, "Общий счёт не сложился.");
                totals.Add(app.LastJoint?.Total + "/" + app.LastJoint?.Together + "/" + app.LastJoint?.TogetherOf);
                yield return new WaitForSecondsRealtime(2);
                yield return Shot("82-result-" + number);
                if (host && number == 1) yield return Choose("net.nextnumber");
            }
            File.WriteAllLines(Path.Combine(SymphonyApp.DataFolder, "joint.txt"), totals);
            yield return new WaitForSecondsRealtime(host ? 3 : 1);
        }

        private IEnumerator Later(float seconds, string shot) { yield return new WaitForSecondsRealtime(seconds); yield return Shot(shot); }

        /// <summary>Студия звукозаписи: заготовка, новая дорожка, дубль клавишами, прослушивание, сохранение, WAV и карта.</summary>
        private IEnumerator Record()
        {
            app.ShowMain();
            yield return Choose("menu.create");
            yield return Shot("40-create");
            yield return Choose("menu.recorder");
            yield return Shot("41-recordings");
            yield return Choose("rec.new");
            yield return Choose("rec.template.rock");
            RecorderView r = app.Recorder;
            Check(r.Open, "Студия звукозаписи не открылась.");
            r.AddTrack();
            r.Song.SetBars(2);
            yield return Tap(Key.Enter);
            yield return WaitFor(() => r.IsRecording && r.Position > 0, 15);
            foreach (Key key in new[] { Key.A, Key.D, Key.G, Key.D, Key.F })
            {
                yield return Tap(key);
                yield return new WaitForSecondsRealtime(0.35f);
                if (key == Key.G) yield return Shot("42-recording");
            }
            yield return WaitFor(() => !r.IsRecording, 10);
            List<StudioHit> hits = r.Song.Tracks[r.Track].Hits;
            Check(hits.Count == 5 && hits.All(h => h.Time > 0 && h.Time < r.Song.Length), "Дубль записан неверно, ударов: " + hits.Count);
            yield return Shot("43-take");
            yield return Tap(Key.Space);
            yield return WaitFor(() => r.IsPlaying && r.Position > 1, 15);
            yield return Shot("44-playback");
            yield return Tap(Key.Space);
            r.Save();
            r.Export();
            // Управление стиком: вниз до кнопок, вправо, обратно к дорожкам и запись.
            r.Steer(-9, 0, false, false);
            for (int i = 0; i < r.Song.Tracks.Count; i++) r.Steer(1, 0, false, false);
            r.Steer(0, 1, false, false);
            yield return Shot("44-steer");
            r.Steer(0, 0, true, false);
            yield return WaitFor(() => r.IsPlaying, 15);
            r.Steer(0, 0, false, true);
            Check(!r.IsPlaying && r.Open, "Стик не остановил прослушивание.");
            r.Map();
            string first = r.Song.MapId;
            r.Perform();
            Check(!r.Open && r.Song.MapId == first, "Повторная карта легла рядом с прежней.");
            yield return WaitFor(() => app.IsPlaying, 20);
            Check(app.CurrentMap.TrackId == first && app.CurrentMap.Notes.Count > 10, "Своя запись не играется.");
            yield return Play(false, 4);
            yield return Shot("44-own-song");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            yield return WaitFor(() => r.Open, 5);
            Check(r.Open, "После игры студия не открылась.");
            string folder = Path.Combine(SymphonyApp.DataFolder, "Recordings");
            Check(Directory.GetFiles(folder, "*.json").Length == 1 && Directory.GetFiles(folder, "*.wav").Length == 1, "Запись не сохранена.");
            Check(app.Library.Load().Any(t => t.Map.Title == r.Song.Title && t.Map.Notes.Count > 10), "Запись не стала картой.");
            yield return Tap(Key.Escape);
            yield return Shot("45-recordings");
            Check(!r.Open, "Студия звукозаписи не закрылась.");
        }

        /// <summary>Урок, свободная игра с записью, площадки, редактор от файла до сохранённой карты, мастерская ритмов.</summary>
        /// <summary>
        /// Запуск с ключом -vr. Настоящий шлем не нужен: тестовая сборка включает имитацию OpenXR от Unity.
        /// Проверяет запуск, меню в пространстве и студию, но не удобство, вибрацию и плавность.
        /// </summary>
        private IEnumerator InHeadset()
        {
            Check(app.Hands.HeadsetActive, "Режим шлема не включился.");
            yield return WaitFor(() => app.Hands.HeadTracked, 10);
            Check(app.Hands.HeadTracked, "Нет положения головы.");
            yield return Shot("50-menu");
            yield return Choose("menu.play");
            yield return Tap(Key.Enter);
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return Play(false, 6);
            yield return Shot("51-game");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            app.ShowMain();
            yield return Choose("menu.create");
            yield return Shot("52-recordings");
            yield return Choose("rec.new");
            yield return Choose("rec.template.rock");
            RecorderView r = app.Recorder;
            yield return WaitFor(() => r.Open, 10);
            Check(r.Open, "Студия в шлеме не открылась.");
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("53-studio");
            r.Steer(0, 0, true, false);
            yield return WaitFor(() => r.IsRecording, 15);
            Check(r.IsRecording, "Запись в шлеме не началась.");
            yield return Shot("54-recording");
            yield return new WaitForSecondsRealtime(2);
            r.Steer(0, 0, false, true);
            Check(!r.IsRecording && r.Open, "Кнопка B не остановила запись.");
            r.Steer(0, 0, false, true);
            Check(!r.Open, "Кнопка B не закрыла студию.");
            app.ShowMain();
            yield return Choose("menu.diagnostics");
            yield return new WaitForSecondsRealtime(2);
            yield return Shot("55-check");
        }

        /// <summary>Маримба, колокольчики и литавры: партия песни; в части bars — соперник, урок и свободная игра с записью.</summary>
        private IEnumerator Melody()
        {
            foreach (string profile in Melodic.Profiles.Skip(1))
            {
                app.ShowMain();
                yield return Choose("menu.play");
                for (int i = 0; i < 10; i++) yield return Tap(Key.DownArrow, 0.02f); // «Ода к радости»
                yield return Tap(Key.Enter);
                yield return Tap(Key.DownArrow);
                yield return Tap(Key.RightArrow);
                Check(app.Stage.Instrument == profile && app.Stage.Pads.Count == Melodic.Lanes(profile).Count, "На сцене другой инструмент: " + app.Stage.Instrument);
                yield return Shot("60-" + profile + "-song");
                yield return Tap(Key.UpArrow);
                yield return Tap(Key.Enter);
                yield return WaitFor(() => app.IsPlaying, 20);
                int before = app.Audio.DrumEvents;
                yield return Play(false, 13);
                yield return Shot("61-" + profile + "-game");
                Check(app.CurrentMap.InstrumentProfile == profile && app.Audio.DrumEvents - before >= 8, "Партия не звучит: " + profile);
                if (profile == Melodic.Bells)
                {
                    yield return Play(false);
                    yield return WaitFor(() => app.LastReport != null, 10);
                    Check(app.LastReport != null && app.LastReport.Miss <= app.CurrentMap.Notes.Count * 0.03, "Партия сыграна с пропусками.");
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return Shot("62-result");
                    continue;
                }
                yield return Tap(Key.Escape);
                yield return Choose("pause.exit");
            }
            app.ShowMain();
            Check(app.Stage.Instrument == Melodic.Kit, "В меню не вернулись барабаны.");
        }

        /// <summary>Запись исполнения, просмотр со всех камер, дуэль с собой, второй игрок и график.</summary>
        private IEnumerator Players()
        {
            app.ShowMain();
            yield return Shot("70-menu");
            yield return Choose("menu.composer");
            yield return Tap(Key.Escape);
            // Короткая композиция из библиотеки: с неё начинается список.
            yield return Choose("menu.play");
            yield return Tap(Key.Enter);
            yield return Choose("song.play");
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return Play(false);
            yield return WaitFor(() => app.LastReport != null, 10);
            int score = app.LastReport.Score;
            string id = app.LastReport.TrackId;
            Check(app.Replays.Find(id)?.Score == score, "Лучшее исполнение не сохранилось.");
            yield return Choose("replay.watch");
            yield return WaitFor(() => app.IsPlaying, 20);
            int before = app.Audio.DrumEvents;
            yield return WaitFor(() => app.Audio.Clock.Position > 9, 20);
            Check(app.Stage.RivalVisible && app.Audio.DrumEvents - before >= 8 && app.WatchCut.Length > 0, "Повтор не звучит или исполнителя не видно.");
            foreach (string view in ReplayCamera.Views.Skip(1))
            {
                yield return Tap(Key.RightArrow);
                yield return new WaitForSecondsRealtime(0.8f);
                Check(app.WatchCut == view, "Камера не переключилась: " + app.WatchCut);
                yield return Shot("71-watch-" + view);
            }
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            Check(!app.Stage.RivalVisible, "Исполнитель остался на сцене.");
            yield return Shot("72-song");
            while (!app.Screen.Items.Any(i => i.Label().Contains(app.Text["level.self"])))
            {
                int row = app.Screen.Items.ToList().FindIndex(i => i.Label().StartsWith(app.Text["song.rival"].Split('{')[0]));
                for (int guard = 0; app.Screen.Selected != row && guard < 20; guard++) yield return Tap(app.Screen.Selected < row ? Key.DownArrow : Key.UpArrow, 0.02f);
                yield return Tap(Key.LeftArrow);
            }
            yield return Choose("song.play");
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return Play(false, 9);
            yield return Shot("73-self");
            Check(app.Stage.RivalVisible, "Лучшая запись не вышла соперником.");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            app.ShowMain();
            yield return Choose("menu.progress");
            yield return Shot("74-progress");
            yield return Choose("progress.achievements");
            yield return Shot("77-achievements");
            yield return Tap(Key.Escape);
            yield return Choose("replays");
            yield return Shot("75-replays");
            app.ShowMain();
            yield return Choose("menu.players");
            yield return Choose("players.new");
            Check(app.Players.Players.Count == 2 && app.Profile.Best.Count == 0 && app.Replays.All().Count == 0, "Новый игрок начал с чужими рекордами.");
            yield return Shot("76-players");
            app.Profile.Wardrobe.Add(5);
            yield return Tap(Key.Home, 0.02f);
            for (int guard = 0; app.Screen.Selected != 0 && guard < 9; guard++) yield return Tap(Key.UpArrow, 0.02f);
            yield return Tap(Key.Enter);
            Check(app.Profile.Best.ContainsKey(id) && app.Players.Current.Id.Length == 0, "Первый игрок не вернулся со своим рекордом.");
            yield return Choose("menu.players");
            for (int guard = 0; app.Screen.Selected != 1 && guard < 9; guard++) yield return Tap(app.Screen.Selected < 1 ? Key.DownArrow : Key.UpArrow, 0.02f);
            yield return Tap(Key.Enter);
            yield return Choose("menu.players");
            yield return Choose("players.delete");
            yield return Choose("yes");
            Check(app.Players.Players.Count == 1 && app.Profile.Best.ContainsKey(id), "Игрок не удалён или удалено лишнее.");
        }

        private IEnumerator Bars()
        {
            app.Profile.Instrument = Melodic.Timpani;
            app.ShowMain();
            yield return Choose("menu.rival");
            yield return Choose("level.virtuoso");
            yield return Tap(Key.Enter);
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return Play(false, 9);
            yield return Shot("63-rival");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            app.ShowMain();
            Check(app.Stage.Instrument == Melodic.Kit, "В меню не вернулись барабаны.");
            yield return Choose("menu.training");
            yield return Choose("chapter.melody");
            yield return Shot("64-lessons");
            yield return Choose("lesson.twinkle");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 10);
            yield return Play(false);
            yield return WaitFor(() => app.LastReport != null, 10);
            Check(app.Profile.Lessons.Contains("twinkle"), "Урок на маримбе не зачтён.");
            Check(app.LastReport == null || app.LastReport.ExtraHits == 0, "Лишние удары на маримбе.");
            app.ShowMain();
            yield return Choose("menu.free");
            yield return Tap(Key.Escape);
            yield return Tap(Key.DownArrow);
            while (app.Stage.Instrument != Melodic.Marimba) yield return Tap(Key.RightArrow);
            yield return Choose("free.record");
            yield return new WaitForSecondsRealtime(5.2f);
            foreach (Key key in DrumKeys) yield return Tap(key);
            yield return Shot("65-free");
            yield return Tap(Key.Escape);
            yield return Choose("free.save");
            Check(app.Library.Load().Any(t => t.Map.InstrumentProfile == Melodic.Marimba && t.Map.Notes.Count == 8), "Запись на маримбе не стала картой.");
        }

        private IEnumerator Create()
        {
            yield return Choose("menu.training");
            yield return Shot("07-lessons");
            yield return Tap(Key.Enter);
            yield return Shot("07-chapter");
            yield return Tap(Key.Enter);
            yield return Choose("lesson.show");
            yield return WaitFor(() => app.IsPlaying, 10);
            yield return new WaitForSecondsRealtime(5);
            Check(app.Listening, "Показ урока не идёт.");
            yield return Shot("07-show");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 10);
            yield return Play(false);
            yield return WaitFor(() => app.LastReport != null, 10);
            Check(app.Profile.Lessons.Contains("snare"), "Урок не зачтён.");
            yield return Shot("08-lesson-result");
            app.ShowMain();
            yield return Choose("menu.training");
            yield return Choose("plan");
            yield return Shot("23-plan");

            foreach (string venue in new[] { "hall", "studio", "park" })
            {
                app.Profile.Venue = venue;
                app.Stage.Build(app.Profile);
                app.ShowMain();
                yield return Choose("menu.free");
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot("09-free-" + venue);
            }
            yield return Tap(Key.Escape);
            yield return Choose("free.record");
            yield return new WaitForSecondsRealtime(5.2f);
            foreach (Key key in DrumKeys.Take(7)) yield return Tap(key);
            yield return Tap(Key.Escape);
            yield return Shot("10-free-menu");
            yield return Choose("free.save");
            yield return Shot("11-free-saved");
            app.Profile.Venue = "arena";
            app.Stage.Build(app.Profile);

            app.ShowMain();
            Directory.CreateDirectory(app.Library.ImportFolder);
            DemoSong song = DemoSong.CreateAll()[1];
            var recorder = new FreeRecorder();
            foreach (BeatmapNote n in song.Map.Notes.Where(n => n.Time < 24)) recorder.Add(n.Time, n.Instrument, n.Velocity);
            using (FileStream wav = File.Create(Path.Combine(app.Library.ImportFolder, "Smoke groove.wav"))) SoundSynth.WriteWav(wav, recorder.Render(song.Map.Bpm, false));
            yield return Choose("menu.create");
            yield return Choose("menu.studio");
            yield return Shot("12-studio-list");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.Studio.Open, 20);
            app.Studio.AutoNotes();
            yield return null;
            Check(app.Studio.Model.Map.Notes.Count > 20, "Черновая разметка нашла мало нот: " + app.Studio.Model.Map.Notes.Count);
            Check(Math.Abs(app.Studio.Model.Map.Bpm - song.Map.Bpm) < 1, "Темп определён неверно: " + app.Studio.Model.Map.Bpm);
            yield return Tap(Key.Space);
            yield return new WaitForSecondsRealtime(3);
            Check(app.Studio.IsPlaying && app.Studio.Cursor > 2, "Редактор не воспроизводит музыку.");
            yield return Tap(Key.Space);
            yield return Shot("13-studio");
            app.Studio.Save();
            string id = app.Studio.Model.Map.TrackId;
            yield return Tap(Key.F5);
            yield return WaitFor(() => app.IsPlaying, 10);
            yield return new WaitForSecondsRealtime(4);
            yield return Shot("14-studio-test");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            yield return WaitFor(() => app.Studio.Open, 5);
            yield return Tap(Key.Escape);
            Check(app.Library.Load().Any(t => t.Map.TrackId == id && t.Map.Notes.Count > 20), "Сохранённой карты нет в библиотеке.");

            app.ShowMain();
            yield return Choose("menu.create");
            yield return Choose("menu.pattern");
            yield return Choose("pattern.new");
            Check(app.Pattern.Open, "Мастерская не открылась.");
            yield return Tap(Key.Space);
            yield return new WaitForSecondsRealtime(3);
            Check(app.Pattern.IsPlaying && app.Audio.DrumEvents > 5, "Рисунок не звучит.");
            yield return Shot("24-pattern");
            yield return Tap(Key.Space);
            app.Pattern.Export();
            app.Pattern.Save();
            app.Pattern.Save(); // повторное сохранение обновляет ту же карту
            string pattern = app.Pattern.SavedId;
            Check(app.Library.Load().Count(t => t.Map.AudioSource.StartsWith(pattern) && t.Map.Notes.Count > 20) == 1, "Рисунок не стал картой.");
            Check(Directory.GetFiles(Path.Combine(SymphonyApp.DataFolder, "Patterns"), "*.wav").Length == 1, "WAV не сохранён.");
            app.Pattern.Exit();
        }

        private void Check(bool ok, string problem) { if (!ok) errors.Add(problem); }

        /// <summary>Турне: закрытый концерт не запускается, первый играется до конца и открывает следующий.</summary>
        private IEnumerator OnTour()
        {
            app.ShowMain();
            yield return Choose("menu.tour");
            yield return Shot("33-tour");
            yield return Choose("tour.final");
            Check(app.Screen.Items.Count == 1, "Закрытый концерт турне можно начать.");
            yield return Shot("34-tour-closed");
            yield return Tap(Key.Escape);
            yield return Choose("tour.school");
            yield return Shot("35-tour-stop");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return Play(false);
            yield return WaitFor(() => app.LastReport != null, 10);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("36-tour-result");
            Check(app.Profile.Tour.TryGetValue("school", out int stars) && stars == 3, "Чистое исполнение не дало трёх звёзд.");
            yield return Choose("tour.next");
            Check(app.Stage.VenueId == "park", "Следующий концерт не открылся в парке.");
            yield return Shot("37-tour-park");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return new WaitForSecondsRealtime(7);
            yield return Shot("38-tour-play");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
            // Последняя глава: концерт на маримбе.
            foreach (TourStop stop in Tour.Stops.Where(s => s.Chapter < 3)) app.Profile.Tour[stop.Id] = 2;
            app.ShowMain();
            yield return Choose("menu.tour");
            yield return Choose("tour.garden");
            yield return Tap(Key.Enter);
            yield return WaitFor(() => app.IsPlaying, 20);
            int before = app.Audio.DrumEvents;
            yield return Play(false, 12);
            Check(app.CurrentMap.InstrumentProfile == Melodic.Marimba && app.Audio.DrumEvents - before >= 6, "Концерт на маримбе не звучит.");
            yield return Shot("39-tour-marimba");
            yield return Tap(Key.Escape);
            yield return Choose("pause.exit");
        }

        /// <summary>Находит строку меню по тексту, доходит до неё стрелкой и нажимает Enter — как это делает человек.</summary>
        private IEnumerator Choose(string key)
        {
            string label = app.Text[key].Split('{')[0];
            int target = app.Screen.Items.ToList().FindIndex(i => i.Label().StartsWith(label));
            if (target < 0) target = app.Screen.Items.ToList().FindIndex(i => i.Label().EndsWith(". " + label));
            if (target < 0) { errors.Add("Нет строки меню " + key + " на экране " + app.Screen.Title); yield break; }
            for (int guard = 0; app.Screen.Selected != target && guard < 60; guard++) yield return Tap(app.Screen.Tiles ? (app.Screen.Selected < target ? Key.RightArrow : Key.LeftArrow) : app.Screen.Selected < target ? Key.DownArrow : Key.UpArrow, 0.02f);
            yield return Tap(Key.Enter);
        }

        /// <summary>Снимки площадок для документов и сайта: меню, игра и пауза без меню на каждой.</summary>
        private IEnumerator Look()
        {
            IReadOnlyList<DemoSong> songs = DemoSong.CreateAll();
            for (int i = 0; i < StageModel.Venues.Length; i++)
            {
                string venue = StageModel.Venues[i];
                app.Profile.Venue = venue;
                app.ShowMain();
                yield return new WaitForSecondsRealtime(1.2f);
                yield return Shot("look-" + venue + "-menu");
                yield return Choose("menu.play");
                for (int k = 0; k < i * 2; k++) yield return Tap(Key.DownArrow, 0.02f);
                yield return Tap(Key.Enter);
                yield return Tap(Key.Enter);
                yield return WaitFor(() => app.IsPlaying, 20);
                int from = frames.Count;
                yield return Play(false, 16, "look-" + venue);
                List<double> own = frames.Skip(from).OrderBy(f => f).Select(f => (double)f).ToList();
                if (own.Count > 0) venueFrames += string.Format(CultureInfo.InvariantCulture, "{0}: median {1:F2} ms, p95 {2:F2} ms, scale {3:F1}; ", venue, own[own.Count / 2] * 1000, own[own.Count * 95 / 100] * 1000, app.Stage.PictureScale);
                yield return Tap(Key.Escape);
                yield return Choose("pause.exit");
            }
        }

        private IEnumerator Play(bool full, double until = double.MaxValue, string series = null)
        {
            double nextShot = 6;
            if (!app.IsPlaying) yield break;
            IReadOnlyList<BeatmapNote> notes = app.CurrentMap.Notes;
            int next = notes.Count(n => n.Time < app.Audio.Clock.Position); // продолжение не повторяет сыгранное
            bool shot = false, paused = false;
            double worstSync = 0;
            while (app.IsPlaying && app.Audio.Clock.Position < until)
            {
                double now = app.Audio.Clock.Position;
                if (series != null && now > nextShot) { yield return Shot(series + "-" + nextShot); nextShot += 3.4; }
                bool changed = false;
                foreach (Key key in held.Where(k => k.Value <= now).Select(k => k.Key).ToList()) { held.Remove(key); changed = true; }
                for (; next < notes.Count && notes[next].Time <= now; next++)
                {
                    held[DrumKeys[Melodic.LaneOf(notes[next].Instrument)]] = now + KeyHold;
                    changed = true;
                }
                if (changed) Send();
                frames.Add(Time.unscaledDeltaTime);
                if (now > 1 && now < app.CurrentMap.Duration - 1 && app.Audio.MusicPlaying)
                    worstSync = Math.Max(worstSync, Math.Abs(app.Audio.MusicSamplePosition - now));
                if (full && !shot && now > app.CurrentMap.Duration * 0.4) { shot = true; yield return Shot("04-game"); }
                if (full && !paused && held.Count == 0 && now > app.CurrentMap.Duration * 0.6)
                {
                    paused = true;
                    yield return Tap(Key.Escape);
                    if (!app.IsPaused) errors.Add("Пауза не сработала.");
                    yield return Shot("05-pause");
                    yield return Tap(Key.Enter);
                }
                yield return null;
            }
            held.Clear();
            Send();
            sync = Math.Max(sync, worstSync);
        }

        private double sync;
        private string venueFrames = "";

        private void Send()
        {
            if (real)
            {
                foreach (Key key in down.Except(held.Keys).ToList()) { Press(key, false); down.Remove(key); }
                foreach (Key key in held.Keys.Except(down).ToList()) { Press(key, true); down.Add(key); }
            }
            else InputSystem.QueueStateEvent(keyboard, new KeyboardState(held.Keys.ToArray()));
        }

        private IEnumerator Tap(Key key, float hold = 0.1f)
        {
            if (real) Press(key, true); else InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return new WaitForSecondsRealtime(hold);
            if (real) Press(key, false); else InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return new WaitForSecondsRealtime(hold * 3);
        }

        // ---------- Настоящие клавиатура и мышь ----------

        private bool real;
        private readonly HashSet<Key> down = new HashSet<Key>();
        private static readonly Dictionary<Key, byte> Codes = new Dictionary<Key, byte>
        {
            [Key.A] = 0x41, [Key.S] = 0x53, [Key.D] = 0x44, [Key.F] = 0x46, [Key.G] = 0x47, [Key.H] = 0x48, [Key.J] = 0x4A, [Key.K] = 0x4B, [Key.Enter] = 0x0D, [Key.Escape] = 0x1B, [Key.Space] = 0x20, [Key.Backspace] = 0x08,
            [Key.UpArrow] = 0x26, [Key.DownArrow] = 0x28, [Key.LeftArrow] = 0x25, [Key.RightArrow] = 0x27, [Key.Digit4] = 0x34, [Key.Digit2] = 0x32, [Key.F11] = 0x7A
        };

#if UNITY_STANDALONE_WIN
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void keybd_event(byte code, byte scan, uint flags, UIntPtr extra);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extra);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();

        // Unity считает окно активным и тогда, когда Windows оставила впереди другую программу. Клавиши ушли бы ей.
        private static bool InFront()
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint process);
            return process == GetCurrentProcessId();
        }

        private static void ToFront() => SetForegroundWindow(GetActiveWindow());
#else
        private static bool InFront() => Application.isFocused;
        private static void ToFront() { }
        private static void keybd_event(byte code, byte scan, uint flags, UIntPtr extra) { }
        private static void mouse_event(uint flags, int x, int y, uint data, UIntPtr extra) { }
        private static uint MapVirtualKey(uint code, uint type) => 0;
#endif

        // Нажатие уходит тому окну, которое впереди, поэтому без фокуса робот ничего не шлёт. Отпускание шлётся всегда, чтобы клавиша не залипла.
        private void Press(Key key, bool pressed)
        {
            if (pressed && !Focused()) return;
            uint arrow = key == Key.UpArrow || key == Key.DownArrow || key == Key.LeftArrow || key == Key.RightArrow ? 1u : 0u;
            keybd_event(Codes[key], (byte)MapVirtualKey(Codes[key], 0), arrow | (pressed ? 0u : 2u), UIntPtr.Zero);
        }

        private bool Focused()
        {
            bool front = Application.isFocused && InFront();
            if (!front && !errors.Contains(NoFocus)) errors.Add(NoFocus);
            return front;
        }

        private const string NoFocus = "Окно игры не впереди: Windows оставила активной другую программу. Не трогайте компьютер во время этой проверки.";

        private IEnumerator Point(Vector2 target, bool click)
        {
            if (!Focused()) yield break;
            Mouse.current.WarpCursorPosition(target);
            yield return new WaitForSecondsRealtime(0.1f);
            mouse_event(1, 1, 0, 0, UIntPtr.Zero); // настоящее движение на один пиксель
            yield return new WaitForSecondsRealtime(0.2f);
            if (!click || !Focused()) yield break;
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            yield return new WaitForSecondsRealtime(0.08f);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            yield return new WaitForSecondsRealtime(0.3f);
        }

        private static IEnumerator Watch(float seconds, Action<float> frame)
        {
            for (float left = seconds; left > 0; left -= Time.unscaledDeltaTime) { frame(Time.unscaledDeltaTime); yield return null; }
        }

        private int RowOf(string key) => app.Screen.Items.ToList().FindIndex(i => i.Label().StartsWith(app.Text[key].Split('{')[0]));

        private IEnumerator RealInput()
        {
            if (!InFront()) { Debug.Log("Окно игры открылось не впереди, фокус Unity: " + Application.isFocused); ToFront(); }
            yield return WaitFor(() => Application.isFocused && InFront(), 5);
            yield return new WaitForSecondsRealtime(0.3f);
            if (!Focused()) yield break;
            var strikes = new List<string>();
            app.Struck += (id, time, velocity, source) => strikes.Add(source + ":" + id);

            int events = 0;
            float slowest = 0;
            Action<UnityEngine.InputSystem.LowLevel.InputEventPtr, InputDevice> count = (e, device) => { if (device is Keyboard) events++; };
            InputSystem.onEvent += count;
            StartCoroutine(Watch(2, t => slowest = Mathf.Max(slowest, t)));
            int before = app.Screen.Selected;
            yield return Tap(Key.RightArrow);
            InputSystem.onEvent -= count;
            Check(app.Screen.Selected == before + 1, "Стрелка вправо не сдвинула выбор: строка " + before + " -> " + app.Screen.Selected + ", событий клавиатуры " + events + ", самый долгий кадр " + (slowest * 1000).ToString("F0") + " мс, после запуска " + Time.realtimeSinceStartup.ToString("F1") + " с.");
            if (errors.Count > 0) yield break; // дальше проверять нечего: ввод не доходит
            yield return Tap(Key.RightArrow, 0.8f);
            Check(app.Screen.Selected >= 4, "Удержанная стрелка не листает меню.");

            int free = RowOf("menu.free");
            yield return Point(app.Screen.RowPoint(free), false);
            Check(app.Screen.Selected == free, "Мышь не выбирает строку меню.");
            yield return Point(app.Screen.RowPoint(free), true);
            Check(!app.Screen.MenuVisible, "Щелчок не открыл свободную игру.");
            strikes.Clear();
            foreach (Key key in DrumKeys.Take(7)) yield return Tap(key, 0.05f);
            Check(strikes.SequenceEqual(InstrumentIds.All.Select(id => "keyboard:" + id)), "Клавиши барабанов: " + string.Join(", ", strikes));
            strikes.Clear();
            foreach (StrikePad pad in app.Stage.Pads) yield return Point(app.View.WorldToScreenPoint(pad.Center.ToUnity()), true);
            Check(strikes.SequenceEqual(app.Stage.Pads.Select(p => "mouse:" + p.Instrument)), "Щелчки по барабанам: " + string.Join(", ", strikes));
            yield return Shot("30-free-keys");
            yield return Tap(Key.Escape);
            Check(app.Screen.MenuVisible, "Esc не открыл меню.");

            app.ShowMain();
            yield return Choose("menu.composer");
            yield return Choose("composer.type");
            for (int i = 0; i < 6; i++) yield return Tap(Key.Backspace, 0.03f);
            yield return Tap(Key.Digit4, 0.03f);
            yield return Tap(Key.Digit2, 0.03f);
            yield return Tap(Key.Enter);
            Check(app.Screen.Items.Any(i => i.Label() == app.Text.Format("composer.number", 42)), "Номер не введён с клавиатуры.");
            yield return Shot("31-typed");

            bool full = UnityEngine.Screen.fullScreen;
            for (int i = 0; i < 2; i++)
            {
                yield return Tap(Key.F11);
                yield return new WaitForSecondsRealtime(1.2f);
                full = !full;
                Check(UnityEngine.Screen.fullScreen == full, "F11 не переключил полный экран.");
                yield return Shot("32-screen-" + i);
            }

            app.ShowMain();
            yield return Choose("menu.play");
            yield return Tap(Key.Space);
            yield return Tap(Key.Space);
            yield return WaitFor(() => app.IsPlaying, 20);
            yield return Play(true);
            yield return WaitFor(() => app.LastReport != null, 10);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("33-results");
        }

        private IEnumerator WaitFor(Func<bool> done, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
            if (!done()) errors.Add("Истекло ожидание шага.");
        }

        private static IEnumerator Shot(string label)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(SymphonyApp.SmokeFolder, label + ".png"));
            yield return null;
            yield return null;
        }

        private void Finish()
        {
            SessionReport r = app.LastReport;
            int count = app.CurrentMap == null ? 0 : app.CurrentMap.Notes.Count;
            // Порог намеренно ниже ста процентов: рывок кадра на загруженной машине не является дефектом игры.
            bool ok = errors.Count == 0 && ((part != "song" && part != "input") || (r != null && r.Miss <= count * 0.02 && sync < 0.08));
            frames.Sort();
            double At(double p) => frames.Count == 0 ? 0 : frames[(int)((frames.Count - 1) * p)] * 1000;
            var lines = new List<string>
            {
                "ok: " + ok, "part: " + part, "version: " + Application.version, "unity: " + Application.unityVersion,
                "gpu: " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsDeviceType, "screen: " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height,
                "notes: " + count,
                r == null ? "result: none" : string.Format(CultureInfo.InvariantCulture, "result: perfect {0}, good {1}, miss {2}, extra {3}, score {4}, mean error {5:F1} ms", r.Perfect, r.Good, r.Miss, r.ExtraHits, r.Score, r.MeanErrorMs),
                string.Format(CultureInfo.InvariantCulture, "sync: worst {0:F1} ms, resyncs {1}", sync * 1000, app.Audio.Resyncs),
                string.Format(CultureInfo.InvariantCulture, "frames: {0}, median {1:F2} ms, p95 {2:F2} ms, p99 {3:F2} ms, max {4:F2} ms", frames.Count, At(0.5), At(0.95), At(0.99), At(1)),
                string.Format(CultureInfo.InvariantCulture, "picture: scale {0:F2}", app.Stage.PictureScale),
                "venues: " + venueFrames,
                "errors: " + errors.Count
            };
            lines.AddRange(errors);
            File.WriteAllLines(Path.Combine(SymphonyApp.SmokeFolder, "smoke.txt"), lines);
            Application.Quit(ok ? 0 : 1);
        }

        private void OnDestroy() => Application.logMessageReceived -= OnLog;
    }
}
#endif
