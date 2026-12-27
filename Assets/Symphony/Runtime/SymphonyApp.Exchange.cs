using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Свои площадки, обмен файлами .symphony, свет и эффекты.</summary>
    public sealed partial class SymphonyApp
    {
        public VenueThemes Themes { get; private set; }
        private string ExchangeFolder => Path.Combine(DataFolder, "Exchange");

        private string VenueName(string id) => Themes.Find(id) is VenueTheme t ? t.Name : Text["venue." + Themes.BaseOf(id)];

        private void Guarded(Action work, Action back)
        {
            try { work(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is JsonFormatException) { ShowInfo("error", ex.Message, back); }
        }

        // ---------- Свои площадки ----------

        private void ShowVenues()
        {
            Themes.Load();
            Stage.ForgetVenue();
            RestoreVenue();
            goBack = ShowCreate;
            List<MenuItem> items = Themes.Own.Select(id => new MenuItem(() => VenueName(id), () => EditVenue(id, 0)) { Note = Text["venue." + Themes.BaseOf(id)] }).ToList();
            if (items.Count < VenueThemes.MaxThemes)
                items.Add(Item("venues.new", () => Guarded(() => EditVenue(Themes.Add(new VenueTheme { Name = Text.Format("venues.name.new", Themes.Own.Count + 1), Base = Themes.BaseOf(Profile.Venue) }), 0), ShowVenues)));
            items.Add(Item("studio.folder", () => OpenFolder(Themes.Folder)));
            items.Add(Item("studio.refresh", ShowVenues));
            items.Add(Item("menu.back", ShowCreate));
            Screen.ShowMenu(Text["venues"], Text["venues.hint"] + (Themes.Problems.Count > 0 ? "\n" + Themes.Problems[0] : ""), items);
        }

        private static string Shown(string path) => path.Replace('/', Path.DirectorySeparatorChar);

        private void OpenFolder(string folder)
        {
            Directory.CreateDirectory(folder);
            Application.OpenURL("file:///" + folder.Replace('\\', '/'));
        }

        // Каждая правка сразу сохраняется и видна на сцене за меню.
        private void EditVenue(string id, int select = -1)
        {
            VenueTheme t = Themes.Find(id);
            if (t == null) { ShowVenues(); return; }
            goBack = ShowVenues;
            ShowVenue(id, t.Crowd);
            void Change(Action edit) => Guarded(() => { edit(); Themes.Save(id, t); Stage.ForgetVenue(); EditVenue(id); }, ShowVenues);
            string Tone(Vec3? c) => c.HasValue ? Text["hue." + VenueTheme.HueOf(c)] : Text["venues.asbase"];
            Vec3? Next(Vec3? c, int side)
            {
                int at = VenueTheme.HueOf(c) + side; // -1 — как у основы
                return at == -1 || at == VenueTheme.Hues ? (Vec3?)null : VenueTheme.Hue(at < -1 ? VenueTheme.Hues - 1 : at);
            }
            var items = new List<MenuItem>
            {
                new MenuItem(() => Text.Format("venues.name", t.Name), () => { string s = t.Name; Desktop.Type(s, x => s = x, () => { if (VenueTheme.CleanName(s).Length > 0) t.Name = VenueTheme.CleanName(s); Change(() => { }); }); }),
                Choice(() => Text.Format("venues.base", Text["venue." + t.Base]), side => Change(() => t.Base = Turn(StageModel.Venues, t.Base, side))),
                Choice(() => Text.Format("venues.accent", Tone(t.Accent)), side => Change(() => t.Accent = Next(t.Accent, side))),
                Choice(() => Text.Format("venues.accent2", Tone(t.Accent2)), side => Change(() => t.Accent2 = Next(t.Accent2, side))),
                Choice(() => Text.Format("venues.air", Text["air." + t.Air]), side => Change(() => t.SetAir(Turn(VenueTheme.Airs, t.Air, side)))),
                Choice(() => Text.Format("venues.decor", Text["decor." + t.DecorId]), side => Change(() => t.Props = VenueTheme.Decor(Turn(VenueTheme.Decors, t.DecorId, side)))),
                Choice(() => Text.Format("venues.light", t.Light * 100), side => Change(() => t.Light = Math.Round(Math.Max(0.2, Math.Min(2, t.Light + side * 0.1)), 2))),
                Choice(() => Text.Format("venues.haze", t.HazeAmount * 100), side => Change(() => t.HazeAmount = Math.Round(Math.Max(0, Math.Min(3, t.HazeAmount + side * 0.25)), 2))),
                Choice(() => Text.Format("venues.crowd", t.Crowd * 25), side => Change(() => t.Crowd = Mathf.Clamp(t.Crowd + side, 0, 4))),
                Item("venues.use", () => { Profile.Venue = id; Save(); ShowInfo("venues", Text.Format("venues.used", t.Name), ShowVenues); }),
                Item("venues.share", () => Export(new ExchangePack { Title = t.Name, Author = PlayerName, Venues = { (id, t) } }, () => EditVenue(id))),
                Item("venues.delete", () => Ask("venues.delete", Text.Format("venues.delete.ask", t.Name), () => Guarded(() => { Themes.Delete(id); if (Profile.Venue == id) { Profile.Venue = t.Base; Save(); } ShowVenues(); }, ShowVenues), () => EditVenue(id))),
                Item("menu.back", ShowVenues)
            };
            Screen.ShowMenu(t.Name, Text["venues.edit.hint"], items, select);
        }

        // ---------- Обмен ----------

        private string PlayerName => Profile.NetName.Length > 0 ? Profile.NetName : Players.Current.Name;

        private void ShowExchange()
        {
            ClearStage();
            ReloadLibrary();
            goBack = ShowCreate;
            var files = new List<string>();
            try { Directory.CreateDirectory(ExchangeFolder); files = Directory.GetFiles(ExchangeFolder, "*" + ExchangePack.Extension).OrderBy(f => f, StringComparer.Ordinal).Take(100).ToList(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { ShowInfo("error", ex.Message, ShowCreate); return; }
            List<MenuItem> items = files.Select(f => new MenuItem(() => Text.Format("exchange.open", Path.GetFileNameWithoutExtension(f)), () => StartCoroutine(OpenPack(f)))).ToList();
            items.Add(Item("exchange.concert", () => Export(() => ExchangePack.ForConcert(Text["concert.edit"], PlayerName, Profile.Concert, Library, Themes), ShowExchange)));
            foreach (Track own in library.Where(t => t.Demo == null))
                items.Add(new MenuItem(() => Text.Format("exchange.song", own.Map.Title), () => Export(() => new ExchangePack { Title = own.Map.Title, Author = PlayerName, Songs = { (own.Map, Library.AudioBytes(own.Map)) } }, ShowExchange)));
            items.Add(Item("studio.folder", () => OpenFolder(ExchangeFolder)));
            items.Add(Item("studio.refresh", ShowExchange));
            items.Add(Item("menu.back", ShowCreate));
            Screen.ShowMenu(Text["exchange"], Text.Format("exchange.hint", Shown(ExchangeFolder)), items);
        }

        private void Export(ExchangePack pack, Action back) => Export(() => pack, back);
        private void Export(Func<ExchangePack> make, Action back) => StartCoroutine(WritePack(make, back));

        private IEnumerator WritePack(Func<ExchangePack> make, Action back)
        {
            mode = Mode.Loading;
            goBack = null;
            Screen.ShowMenu(Text["exchange"], Text["exchange.writing"], new List<MenuItem>());
            string folder = ExchangeFolder;
            Task<string> work = Task.Run(() =>
            {
                ExchangePack pack = make();
                Directory.CreateDirectory(folder);
                string stem = new string(pack.Title.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : ' ').ToArray()).Trim(), path;
                if (stem.Length == 0) stem = "symphony";
                int n = 1;
                do path = Path.Combine(folder, stem + (n == 1 ? "" : " " + n) + ExchangePack.Extension); while (File.Exists(path) && n++ < 1000);
                using (FileStream s = new FileStream(path, FileMode.CreateNew)) pack.Write(s);
                return Path.GetFileName(path);
            });
            while (!work.IsCompleted) yield return null;
            mode = Mode.Menu;
            if (work.IsFaulted) ShowInfo("error", work.Exception.GetBaseException().Message, back);
            else ShowInfo("exchange", Text.Format("exchange.written", work.Result, Shown(ExchangeFolder)), back);
        }

        private IEnumerator OpenPack(string file)
        {
            mode = Mode.Loading;
            goBack = null;
            Screen.ShowMenu(Path.GetFileNameWithoutExtension(file), Text["exchange.reading"], new List<MenuItem>());
            Task<ExchangePack> work = Task.Run(() => { using (FileStream s = File.OpenRead(file)) return ExchangePack.Read(s); });
            while (!work.IsCompleted) yield return null;
            mode = Mode.Menu;
            if (work.IsFaulted) { ShowInfo("error", Text.Format("exchange.bad", work.Exception.GetBaseException().Message), ShowExchange); yield break; }
            ExchangePack pack = work.Result;
            var lines = new List<string>();
            if (pack.Author.Length > 0) lines.Add(Text.Format("exchange.author", pack.Author));
            lines.AddRange(pack.Songs.Take(6).Select(s => "♪ " + s.Map.Title));
            if (pack.Songs.Count > 6) lines.Add("…");
            lines.AddRange(pack.Venues.Take(4).Select(v => Text.Format("exchange.venue", v.Theme.Name)));
            if (pack.Concert != null) lines.Add(Text.Format("exchange.program", pack.Concert.Items.Count));
            void Add(bool concert) => Guarded(() =>
            {
                ConcertPlan plan = pack.AddTo(Library, Themes, out int songs, out int venues);
                if (concert && plan != null) { Profile.Concert = plan; Save(); }
                ReloadLibrary();
                ShowInfo("exchange", Text.Format("exchange.added", songs, venues) + (concert ? "\n" + Text["exchange.concert.set"] : ""), ShowExchange);
            }, ShowExchange);
            goBack = ShowExchange;
            var items = new List<MenuItem>();
            if (pack.Concert != null) items.Add(Item("exchange.add.concert", () => Add(true)));
            if (pack.Songs.Count + pack.Venues.Count > 0) items.Add(Item("exchange.add", () => Add(false)));
            items.Add(Item("menu.back", ShowExchange));
            Screen.ShowMenu(pack.Title.Length > 0 ? pack.Title : Text["exchange"], string.Join("\n", lines), items, 0);
        }

        // ---------- Свет и эффекты ----------

        private void ShowLightSettings()
        {
            Action p = ShowLightSettings;
            if (settingsInPause) Stage.Relight(); // на паузе кадры света не идут, а перемена должна быть видна
            Page("settings.light", ShowSettings,
                Choice(() => Text.Format("settings.light.style", Text["light." + Profile.LightStyle]), side => { Profile.LightStyle = Turn(LightShow.Styles, Profile.LightStyle, side); Commit(p); }),
                Range("settings.light.power", 100, () => Profile.LightPower, v => Profile.LightPower = v, 0.3, 1.6, 0.1, p),
                Range("settings.light.motion", 100, () => Profile.LightMotion, v => Profile.LightMotion = v, 0, 1.5, 0.25, p),
                Range("settings.light.haze", 100, () => Profile.HazePower, v => Profile.HazePower = v, 0, 2, 0.25, p),
                Range("settings.light.crowd", 100, () => Profile.CrowdMotion, v => Profile.CrowdMotion = v, 0, 1.5, 0.25, p),
                Switch(() => Text.Format("settings.effects", YesNo(Profile.ReducedEffects)), () => Profile.ReducedEffects = !Profile.ReducedEffects, p));
        }

        /// <summary>Клавиша F6 во время концерта: следующий рисунок света без паузы.</summary>
        private void NextLightStyle()
        {
            Profile.LightStyle = Turn(LightShow.Styles, Profile.LightStyle, 1);
            Stage.UseLight(Profile);
            Screen.ShowJudgement(Text["light." + Profile.LightStyle], Stage.AccentColor);
        }
    }
}
