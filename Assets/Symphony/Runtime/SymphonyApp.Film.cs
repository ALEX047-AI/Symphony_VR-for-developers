using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Съёмка ролика. Время игры идёт ровно по кадрам, поэтому ролик не дрожит на любом компьютере;
    /// рядом с кадрами сохраняется звук того же отрывка. Включается только с ключом -film.
    /// </summary>
    public sealed partial class SymphonyApp
    {
        private const int FilmRate = 60;

        /// <summary>Меняет настройки до съёмки.</summary>
        public void Settle(Action<PlayerProfile> change)
        {
            change(Profile);
            LoadLanguage();
        }

        /// <param name="scene">kind/song/difficulty/instrument/venue/band/from/length, например play/neon-avenue/normal/kit7/arena/none/20/8.</param>
        public IEnumerator Film(string scene, string folder)
        {
            string[] s = scene.Split('/');
            double from = double.Parse(s[6], CultureInfo.InvariantCulture), length = double.Parse(s[7], CultureInfo.InvariantCulture);
            Track track = Track.From(songs.First(x => x.Map.TrackId == s[1]), s[2], s[3]);
            string band = Shop.Find("band", s[5]).Id;
            Profile.Wardrobe.Add(5000);
            Profile.Wardrobe.Premium = true;
            Profile.Wardrobe.Buy(Shop.Find("band", band));
            Profile.Wardrobe.Equip(Shop.Find("band", band));
            ApplySettings();
            QualitySettings.vSyncCount = 0;
            Stage.KeepSharp = true;
            Time.captureFramerate = FilmRate;
            Audio.Film = true;
            List<GameAction> played = VirtualPlayer.Perform(track.Map, RivalLevel.Virtuoso, 5);
            if (s[0] == "menu") ShowMain();
            else if (s[0] == "watch") Play(new Performance { Track = track, Venue = s[4], Watch = new Replay { TrackId = track.Map.TrackId, Actions = played }, Exit = ShowMain, Finished = ShowMain });
            else if (s[0] == "listen") Play(new Performance { Track = track, Venue = s[4], Listen = true, Exit = ShowMain, Finished = ShowMain });
            else Play(new Performance { Track = track, Venue = s[4], Rival = s[0] == "duel" ? RivalLevel.Musician : null, Exit = ShowMain });
            while (s[0] != "menu" && mode != Mode.Playing) yield return null;
            var input = new RecordedInputProvider(played);
            var now = new List<GameAction>();
            var picture = new Texture2D(UnityEngine.Screen.width, UnityEngine.Screen.height, TextureFormat.RGB24, false);
            Task writing = Task.CompletedTask;
            double time = 0, start = Time.timeAsDouble;
            for (int frame = 0; frame < length * FilmRate;)
            {
                yield return new WaitForEndOfFrame();
                time = s[0] == "menu" ? Time.timeAsDouble - start : Audio.Clock.Position;
                if (time >= from)
                {
                    picture.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0);
                    byte[] data = picture.EncodeToJPG(95);
                    string file = Path.Combine(folder, (frame++).ToString("D5") + ".jpg");
                    Task before = writing;
                    writing = Task.Run(async () => { await before; File.WriteAllBytes(file, data); });
                }
                if (s[0] != "play" && s[0] != "duel") continue;
                now.Clear();
                input.Collect(time, now);
                foreach (GameAction a in now) OnStruck(a.Instrument, Audio.FilmTime, a.Velocity, "program");
            }
            float[] sound = s[0] == "menu" ? MenuMusic.Render(3) : track.WithEnsemble(band).WithDrums().Render();
            int first = (int)(from * SoundSynth.SampleRate), count = (int)(length * SoundSynth.SampleRate);
            using (FileStream wav = File.Create(Path.Combine(folder, "sound.wav"))) SoundSynth.WriteWav(wav, sound.Skip(first).Take(count).ToArray());
            writing.Wait();
            Time.captureFramerate = 0;
            Audio.Film = false;
        }
    }
}
