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
            app.Audio.Prepare(DemoSong.CreateAll().First());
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

        private void AssertInSync()
        {
            double music = app.Audio.MusicSamplePosition, clock = app.Audio.Clock.Position;
            Assert.IsTrue(System.Math.Abs(music - clock) < 0.06, $"музыка {music:F4} с, часы {clock:F4} с, пересинхронизаций {app.Audio.Resyncs}, играет {app.Audio.MusicPlaying}");
        }
    }
}
