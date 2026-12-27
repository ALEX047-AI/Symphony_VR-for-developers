using System;
using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Знакомство с установкой и плитка «Следующий шаг» на главном экране.</summary>
    public sealed partial class SymphonyApp
    {
        private HashSet<string> meeting; // по чему новичок уже ударил; null — знакомства нет
        private float meetPrompt, metAt;

        private MenuItem NextItem()
        {
            NextStep step = NextStep.For(Profile, DateTime.Now);
            string title;
            string icon;
            Action run;
            switch (step.Kind)
            {
                case StepKind.Meet: (title, icon, run) = (Text["next.Meet"], "free", ShowWelcome); break;
                case StepKind.Lesson:
                    int lesson = Lesson.All().ToList().FindIndex(l => l.Id == step.Id);
                    (title, icon, run) = (Text.Format("next.Lesson", Text["lesson." + step.Id]), "training", () => OpenLesson(lesson));
                    break;
                case StepKind.Tour:
                    int stop = Tour.Stops.ToList().FindIndex(s => s.Id == step.Id);
                    (title, icon, run) = (Text.Format("next.Tour", Text["tour." + step.Id]), "tour", () => OpenStop(stop));
                    break;
                case StepKind.Song:
                    Track track = library.FirstOrDefault(t => step.Id == t.Map.TrackId || step.Id.StartsWith(t.Map.TrackId + "-") || step.Id.StartsWith(t.Map.TrackId + "~"));
                    (title, icon, run) = (Text.Format("next.Song", TitleOf(step.Id)), "play", track == null ? (Action)ShowSongs : () => OpenSong(track));
                    break;
                default: (title, icon, run) = (Text["next.Daily"], "challenges", PlayDaily); break;
            }
            return new MenuItem(() => "<size=15><color=#A9B4D8>" + Text["next"] + "</color></size>\n" + title, run) { Icon = icon, Hint = Text["hint.next." + step.Kind] };
        }

        private void ShowWelcome()
        {
            ClearStage();
            meeting = null;
            SetInstrument(Melodic.Kit);
            goBack = SkipMeeting;
            var items = new List<MenuItem>
            {
                Item("meet.start", StartMeeting),
                Choice(() => Text["settings.language"], side => { Profile.Language = Profile.Language == "ru" ? "en" : "ru"; LoadLanguage(); Save(); Screen.Footer = Text[Hands.HeadsetActive ? "menu.hint.vr" : "menu.hint"]; ShowWelcome(); }),
                Item("meet.skip", SkipMeeting)
            };
            Screen.ShowMenu(Text["meet.title"], Text[Hands.HeadsetActive ? "meet.text.vr" : "meet.text"], items);
        }

        private void SkipMeeting() { Profile.Met = true; Save(); ShowMain(); }

        private void StartMeeting()
        {
            mode = Mode.FreePlay;
            meeting = new HashSet<string>();
            meetPrompt = Time.unscaledTime + 1;
            metAt = float.PositiveInfinity;
            Screen.HideMenu();
            goBack = ShowWelcome;
        }

        // Установка сама показывает следующий барабан: он вспыхивает, пока по нему не ударят.
        private void UpdateMeeting()
        {
            Stage.ShowBeat(Time.timeAsDouble * 1.6, 4, true);
            float now = Time.unscaledTime;
            string next = InstrumentIds.All.FirstOrDefault(id => !meeting.Contains(id));
            bool keys = !Hands.HeadsetActive && !Application.isMobilePlatform;
            string Line(string id) => (meeting.Contains(id) ? "<color=#7FE8A0>" : id == next ? "<b>" : "<color=#A9B4D8>") + (keys ? Desktop.KeyOf(id) + " — " : "") + Text["instrument." + id] + (id == next ? "</b>" : "</color>");
            Screen.ShowScore(Text[keys ? "meet.strike" : "meet.strike.vr"] + "\n\n" + string.Join("\n", InstrumentIds.All.Select(Line)));
            if (next == null)
            {
                if (float.IsPositiveInfinity(metAt)) { metAt = now + 1.2f; Stage.Celebrate(); }
                else if (now > metAt) ShowMet();
                return;
            }
            if (now > meetPrompt) { Stage.Flash(next, 0.2); meetPrompt = now + 1.1f; }
        }

        private void ShowMet()
        {
            meeting = null;
            ClearStage();
            Profile.Met = true;
            Save();
            goBack = ShowMain;
            Screen.ShowMenu(Text["meet.done"], Text["meet.done.text"], new List<MenuItem>
            {
                Item("meet.lesson", () => OpenLesson(0)), Item("meet.song", () => OpenStop(0)), Item("settings.calibrate", StartCalibration), Item("meet.menu", ShowMain)
            }, 0);
        }
    }
}
