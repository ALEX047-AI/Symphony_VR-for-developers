using System.Collections.Generic;
using System.Threading.Tasks;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Музыка по расписанию DSP и пул источников для ударных. Все звуки синтезируются ядром.</summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        private const int Voices = 16;
        private const double ResumeDelay = 0.25;
        private readonly SmoothedAudioTime time = new SmoothedAudioTime();
        private readonly Dictionary<string, AudioClip> drums = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, AudioClip> songs = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, Task<float[]>> rendering = new Dictionary<string, Task<float[]>>();
        private AudioSource music;
        private AudioSource[] voices;
        private int nextVoice;

        public MusicClock Clock { get; private set; }
        public int Resyncs => time.Resyncs;
        public int DrumEvents { get; private set; }
        public float DrumVolume { get; set; } = 1;
        public float MusicVolume { get => music.volume; set => music.volume = value; }
        public bool MusicPlaying => music.isPlaying;
        /// <summary>Фактическая позиция звука в секундах — для проверки синхронизации.</summary>
        public double MusicSamplePosition => music.clip == null ? 0 : (double)music.timeSamples / music.clip.frequency;

        private void Awake()
        {
            Clock = new MusicClock(time);
            music = CreateSource("Music", 0);
            voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++) voices[i] = CreateSource("Voice " + i, 0.6f);
            foreach (string id in InstrumentIds.Basic) drums[id] = CreateClip(id, SoundSynth.Drum(id));
            time.Update(AudioSettings.dspTime, Time.realtimeSinceStartupAsDouble);
        }

        /// <summary>Вызывается первым в кадре, до обработки ввода.</summary>
        public void Tick() => time.Update(AudioSettings.dspTime, Time.realtimeSinceStartupAsDouble);

        /// <summary>Позиция композиции для метки системных часов события ввода.</summary>
        public double SongTimeAt(double realTime) => Clock.PositionAt(time.At(realTime));

        /// <summary>Синтезирует композиции в фоне, чтобы их запуск не останавливал кадр.</summary>
        public void RenderInBackground(IEnumerable<DemoSong> list)
        {
            foreach (DemoSong song in list)
                if (!rendering.ContainsKey(song.Map.TrackId)) rendering[song.Map.TrackId] = Task.Run(song.RenderBacking);
        }

        public void Prepare(DemoSong song) => Prepare(song.Map.TrackId, () =>
            rendering.TryGetValue(song.Map.TrackId, out Task<float[]> task) ? task.GetAwaiter().GetResult() : song.RenderBacking());

        public void Prepare(string id, System.Func<float[]> render)
        {
            if (!songs.TryGetValue(id, out AudioClip clip)) songs[id] = clip = CreateClip(id, render());
            music.Stop();
            music.clip = clip;
        }

        public void StartSong(double leadIn)
        {
            Tick(); // подготовка звука могла занять много времени, метка начала кадра уже устарела
            Clock.Start(leadIn);
            music.timeSamples = 0;
            music.PlayScheduled(Clock.Origin);
        }

        public void PauseSong()
        {
            Clock.Pause();
            music.Stop(); // отменяет и ещё не наступивший запланированный старт
        }

        public void ResumeSong()
        {
            double position = Clock.Position;
            Tick();
            Clock.Resume(ResumeDelay);
            music.timeSamples = (int)(System.Math.Max(0, position) * music.clip.frequency);
            music.PlayScheduled(Clock.Origin + System.Math.Max(0, position));
        }

        public void StopSong()
        {
            Clock.Stop();
            music.Stop();
        }

        public void PlayDrum(string instrument, Vector3 position, double velocity)
        {
            if (!drums.TryGetValue(instrument, out AudioClip clip)) return;
            AudioSource voice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % Voices; // при перегрузке вытесняется самый старый звук
            voice.transform.position = position;
            voice.clip = clip;
            voice.volume = DrumVolume * Mathf.Lerp(0.35f, 1f, (float)velocity);
            voice.Play();
            DrumEvents++;
        }

        private AudioSource CreateSource(string label, float spatial)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatial;
            source.dopplerLevel = 0;
            return source;
        }

        private static AudioClip CreateClip(string label, float[] data)
        {
            AudioClip clip = AudioClip.Create(label, data.Length, 1, SoundSynth.SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
