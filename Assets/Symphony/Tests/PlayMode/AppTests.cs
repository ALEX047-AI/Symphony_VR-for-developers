using System.Collections;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;
using SymphonyVR.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

namespace SymphonyVR.PlayTests
{
    /// <summary>Требуют Unity и материала из меню Symphony > Настроить проект.</summary>
    public class AppTests
    {
        private SymphonyApp app;

        [SetUp] public void Create() => app = new GameObject("App").AddComponent<SymphonyApp>();
        [TearDown] public void Remove() => Object.Destroy(app.gameObject);

        [UnityTest]
        public IEnumerator Scenarios_StrikeSceneInstruments()
        {
            yield return null;
            foreach (XrScenario s in XrScenario.All(app.Stage.Pads))
            {
                app.Hands.RunScenario(s);
                while (app.Hands.ScenarioRunning) yield return null;
                Assert.AreEqual(s.Id + string.Join(",", s.Expected), s.Id + string.Join(",", app.Hands.ScenarioHits));
            }
        }

        [UnityTest]
        public IEnumerator Music_FollowsClockAndSurvivesPause()
        {
            DemoSong song = DemoSong.CreateAll().First();
            app.Audio.Prepare(song.Map.TrackId, song.RenderBacking);
            app.Audio.StartSong(0.3);
            yield return new WaitForSecondsRealtime(1.5f);
            AssertInSync();
            app.Audio.PauseSong();
            double position = app.Audio.Clock.Position;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsTrue(System.Math.Abs(position - app.Audio.Clock.Position) < 0.001);
            app.Audio.ResumeSong();
            yield return new WaitForSecondsRealtime(1f);
            AssertInSync();
        }

        [UnityTest]
        public IEnumerator Music_StaysInSyncAfterSlowPreparation()
        {
            yield return null;
            app.Audio.Prepare("slow", () => { System.Threading.Thread.Sleep(600); return new float[SoundSynth.SampleRate * 4]; });
            app.Audio.StartSong(0.3);
            yield return new WaitForSecondsRealtime(1.5f);
            AssertInSync();
        }

        [UnityTest]
        public IEnumerator Audio_StartsFromTheMiddle()
        {
            yield return null;
            app.Audio.Prepare("middle", () => new float[SoundSynth.SampleRate * 10]);
            app.Audio.StartAt(5);
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsTrue(app.Audio.Clock.Position > 5.5 && app.Audio.Clock.Position < 6.5);
            AssertInSync();
        }

        [UnityTest]
        public IEnumerator Lab_ReplaysRecordedStrikes()
        {
            yield return null;
            app.Lab.Open(app.Stage.Pads);
            StrikePad pad = app.Stage.Pads.First(p => p.Instrument == InstrumentIds.Tom);
            app.Lab.ToggleRecording();
            double start = Time.realtimeSinceStartupAsDouble, t;
            while ((t = Time.realtimeSinceStartupAsDouble - start) < 1.2)
            {
                app.Lab.Place(1, StickTrajectory.Swing(pad, t % 0.6, 0.3, 0.25, 3).ToUnity());
                app.Lab.Tick();
                yield return null;
            }
            app.Lab.ToggleRecording();
            Assert.IsTrue(app.Lab.Take.Hits.Count > 0 && app.Lab.Take.Hits.All(h => h == InstrumentIds.Tom));
            app.Lab.Replay();
            while (app.Hands.ScenarioRunning) yield return null;
            Assert.AreEqual(string.Join(",", app.Lab.Take.Hits), string.Join(",", app.Hands.ScenarioHits));
            app.Lab.Exit();
        }

        [UnityTest]
        public IEnumerator Venues_AreBuiltAndReplaced()
        {
            foreach (string venue in StageModel.Venues)
            {
                app.Stage.Build(new PlayerProfile { Venue = venue });
                app.Stage.ShowBeat(1.5, 4, true);
                yield return null;
                int objects = app.Stage.GetComponentsInChildren<MeshRenderer>().Length;
                // Вместе с нотами, вспышками ударов и подвижными руками людей. На арене 97.
                Assert.IsTrue(objects < 110, venue + ": слишком много отдельных объектов, " + objects);
            }
        }

        private void AssertInSync()
        {
            double music = app.Audio.MusicSamplePosition, clock = app.Audio.Clock.Position;
            Assert.IsTrue(System.Math.Abs(music - clock) < 0.06, $"музыка {music:F4} с, часы {clock:F4} с, пересинхронизаций {app.Audio.Resyncs}, играет {app.Audio.MusicPlaying}");
        }
    }
}
