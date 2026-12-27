using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
        private const int CachedClips = 5;   // минута звука в памяти занимает около 20 МБ
        private readonly SmoothedAudioTime time = new SmoothedAudioTime();
        private const double SoftHit = 0.62; // слабее этого звучит мягкий удар
        private readonly Dictionary<string, (AudioClip Hard, AudioClip Soft)> drums = new Dictionary<string, (AudioClip, AudioClip)>();
        private readonly Dictionary<string, AudioClip> songs = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, Task<float[]>> rendering = new Dictionary<string, Task<float[]>>();
        private AudioSource music;
        private AudioSource[] voices;
        private int nextVoice;
        private AudioSource ui, hall, menu;
        private AudioClip moveSound, pressSound, applause;
        private Task<float[]> applauseTask;
        private AudioReverbZone room;

        public MusicClock Clock { get; private set; }
        public int Resyncs => time.Resyncs;
        public int DrumEvents { get; private set; }
        public float DrumVolume { get; set; } = 1;
        public float MusicVolume { get; set; } = 1;
        public float ClickVolume { get; set; } = 1;
        public float MenuVolume { get; set; } = 0.35f;
        public float CrowdVolume { get; set; } = 0.8f;
        /// <summary>Играет ли сейчас музыка меню; для проверки.</summary>
        public bool MenuMusicPlaying => menu.isPlaying && menu.volume > 0.001f;
        public static float MasterVolume { get => AudioListener.volume; set => AudioListener.volume = value; }
        public bool MusicPlaying => music.isPlaying;
        /// <summary>Фактическая позиция звука в секундах — для проверки синхронизации.</summary>
        public double MusicSamplePosition => music.clip == null ? 0 : (double)music.timeSamples / music.clip.frequency;

        private void Awake()
        {
            Clock = new MusicClock(time);
            music = CreateSource("Music", 0);
            voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++) voices[i] = CreateSource("Voice " + i, 0.6f);
            SetGear(Shop.Of("drums").First(), Shop.Of("cymbals").First());
            // Отзвук площадки слышен только на ударных и зрителях: музыка уже сведена.
            room = gameObject.AddComponent<AudioReverbZone>();
            room.minDistance = 40;
            room.maxDistance = 80;
            music.reverbZoneMix = 0;
            ui = CreateSource("Interface", 0);
            ui.reverbZoneMix = 0;
            hall = CreateSource("Audience", 0);
            menu = CreateSource("Menu music", 0);
            menu.reverbZoneMix = 0;
            menuNumber = Random.Range(0, 600);
            moveSound = CreateClip("move", SoundSynth.Ui(false));
            pressSound = CreateClip("press", SoundSynth.Ui(true));
            applauseTask = Task.Run(() => SoundSynth.Applause(4.5));
            SetVenue("arena");
            time.Update(AudioSettings.dspTime, Time.realtimeSinceStartupAsDouble);
        }

        private readonly Dictionary<string, (AudioClip Hard, AudioClip Soft)> gearClips = new Dictionary<string, (AudioClip, AudioClip)>();

        /// <summary>Звук выбранной установки. Уже созданные звуки хранятся: примерка в магазине не ждёт синтеза.</summary>
        public void SetGear(Gear shells, Gear cymbals)
        {
            Gear Of(string id) => InstrumentIds.IsCymbal(id) ? cymbals : shells;
            string Key(string id) => Of(id).Kind + "/" + Of(id).Id + "/" + id;
            string[] missing = InstrumentIds.All.Where(id => !gearClips.ContainsKey(Key(id))).ToArray();
            var sounds = new float[missing.Length * 2][];
            Parallel.For(0, sounds.Length, i => sounds[i] = SoundSynth.Drum(missing[i / 2], Of(missing[i / 2]), i % 2 == 0 ? 1 : 0.25));
            for (int i = 0; i < missing.Length; i++) gearClips[Key(missing[i])] = (CreateClip(missing[i], sounds[i * 2]), CreateClip(missing[i] + " soft", sounds[i * 2 + 1]));
            foreach (string id in InstrumentIds.All) drums[id] = gearClips[Key(id)];
        }

        /// <summary>Акустика площадки: арена гулкая, зал тёплый, студия почти сухая.</summary>
        public void SetVenue(string venue)
        {
            room.reverbPreset = venue == "hall" ? AudioReverbPreset.Concerthall : venue == "studio" || venue == StageModel.RecordRoom ? AudioReverbPreset.Livingroom : venue == "park" ? AudioReverbPreset.Plain : AudioReverbPreset.Arena;
            float mix = venue == "hall" ? 0.5f : venue == "studio" ? 0.35f : venue == StageModel.RecordRoom ? 0.2f : venue == "park" ? 0.22f : 0.42f;
            foreach (AudioSource voice in voices) voice.reverbZoneMix = mix;
        }

        public void PlayUi(bool press) => ui.PlayOneShot(press ? pressSound : moveSound, press ? 0.3f : 0.16f);

        /// <param name="strength">От 0 до 1: громкость зависит от точности исполнения.</param>
        public void PlayApplause(float strength)
        {
            if (applause == null) applause = CreateClip("applause", applauseTask.GetAwaiter().GetResult());
            hall.PlayOneShot(applause, 0.7f * strength * CrowdVolume);
        }

        private const float MenuPause = 7;
        private int menuNumber;
        private float menuSilentUntil = 1.5f;
        private Task<float[]> menuTask;

        /// <summary>
        /// Музыка меню: каждая пьеса другая, между ними тишина. Вступает и уходит плавно,
        /// а после игры начинается новая, чтобы одна и та же не надоедала.
        /// </summary>
        public void MenuTick(bool allowed)
        {
            allowed &= MenuVolume > 0 && !music.isPlaying;
            if (menu.isPlaying)
            {
                menu.volume = Mathf.MoveTowards(menu.volume, allowed ? MenuVolume : 0, Time.unscaledDeltaTime * (allowed ? 0.25f : 1.2f));
                if (!allowed && menu.volume <= 0) menu.Stop();
                menuSilentUntil = Time.unscaledTime + (allowed ? MenuPause : 2.5f);
                return;
            }
            if (!allowed) return;
            if (menuTask == null) { int number = ++menuNumber; menuTask = Task.Run(() => MenuMusic.Render(number)); }
            if (Time.unscaledTime < menuSilentUntil || !menuTask.IsCompleted) return;
            if (menu.clip != null) Destroy(menu.clip);
            menu.clip = CreateClip("menu-" + menuNumber, menuTask.GetAwaiter().GetResult());
            menuTask = null;
            menu.volume = 0;
            menu.Play();
        }

        /// <summary>Вызывается первым в кадре, до обработки ввода.</summary>
        public void Tick()
        {
            if (Film) time.Update(FilmTime, FilmTime);
            else time.Update(AudioSettings.dspTime, Time.realtimeSinceStartupAsDouble);
        }

        /// <summary>Съёмка ролика: время идёт по кадрам, а не по звуковой карте.</summary>
        public bool Film { get; set; }
        public double FilmTime => Time.timeAsDouble;

        /// <summary>Позиция композиции для метки системных часов события ввода.</summary>
        public double SongTimeAt(double realTime) => Clock.PositionAt(time.At(realTime));

        /// <summary>Начинает подготовку звука в фоне: синтез и чтение файла не останавливают кадр.</summary>
        public void Request(Track track)
        {
            if (!songs.ContainsKey(track.AudioId) && !rendering.ContainsKey(track.AudioId)) rendering[track.AudioId] = Task.Run(() => Stereo(track.Render()));
        }

        /// <summary>Ждёт готовности звука. В done приходит null или текст ошибки.</summary>
        public IEnumerator Load(Track track, System.Action<string> done)
        {
            Request(track);
            while (rendering.TryGetValue(track.AudioId, out Task<float[]> task) && !task.IsCompleted) yield return null;
            string problem = null;
            try { Prepare(track.AudioId, track.Render); }
            catch (System.Exception ex) when (ex is System.IO.IOException || ex is System.UnauthorizedAccessException) { problem = ex.Message; }
            done(problem);
        }

        public void Prepare(string id, System.Func<float[]> render)
        {
            if (!songs.TryGetValue(id, out AudioClip clip))
            {
                if (rendering.TryGetValue(id, out Task<float[]> task)) { rendering.Remove(id); clip = CreateClip(id, task.GetAwaiter().GetResult(), Sides); }
                else clip = CreateClip(id, Stereo(render()), Sides);
                foreach (string old in songs.Keys.Where(k => songs[k] != music.clip).Take(System.Math.Max(0, songs.Count + 1 - CachedClips)).ToList())
                {
                    Destroy(songs[old]);
                    songs.Remove(old);
                }
                songs[id] = clip;
            }
            music.Stop();
            music.clip = clip;
        }

        /// <summary>Забывает звук, который изменился: другая запись или другая карта.</summary>
        public void Forget(string id)
        {
            if (!songs.TryGetValue(id, out AudioClip clip)) return;
            if (music.clip == clip) { StopSong(); music.clip = null; }
            songs.Remove(id);
            Destroy(clip);
        }

        /// <summary>Бесконечный метроном для свободной игры: повтор такта без разрыва.</summary>
        public void StartLoop(double leadIn, bool audible, float volume)
        {
            StartSong(leadIn);
            music.volume = volume;
            music.loop = true;
            music.mute = !audible;
        }

        public bool MusicMuted { get => music.mute; set => music.mute = value; }

        /// <summary>Запуск с произвольного места, например из редактора карт или для предпрослушивания.</summary>
        public void StartAt(double position)
        {
            StartSong(0.12);
            position = System.Math.Max(0, System.Math.Min(position, music.clip.length - 0.05));
            music.Stop();
            Clock.Seek(position - 0.12);
            music.timeSamples = (int)(position * music.clip.frequency);
            music.PlayScheduled(Clock.Origin + position);
        }

        /// <summary>Отсчёты подготовленной музыки: волна в редакторе карт.</summary>
        public float[] ReadMusic()
        {
            int sides = music.clip.channels;
            var data = new float[music.clip.samples * sides];
            music.clip.GetData(data, 0);
            if (sides == 1) return data;
            var mono = new float[music.clip.samples];
            for (int i = 0; i < mono.Length; i++) mono[i] = (data[i * 2] + data[i * 2 + 1]) * 0.5f;
            return mono;
        }

        public void StartSong(double leadIn)
        {
            music.loop = music.mute = false;
            music.volume = MusicVolume;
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

        public void PlayDrum(string instrument, Vector3 position, double velocity, float gain = 1)
        {
            if (!drums.TryGetValue(instrument, out (AudioClip Hard, AudioClip Soft) clip)) return;
            // Высота соседних ударов чуть различается: дробь не звучит как одна повторённая запись.
            Play(velocity < SoftHit ? clip.Soft : clip.Hard, position, DrumVolume * gain * Mathf.Lerp(0.35f, 1f, (float)velocity), 1 + (DrumEvents * 5 % 7 - 3) * 0.004f);
        }

        /// <summary>Удар по настроенному бруску или литавре.</summary>
        public void PlayTuned(string profile, int midi, Vector3 position, double velocity, float gain = 1) =>
            Play(Tuned(profile, midi), position, DrumVolume * gain * Mathf.Lerp(0.3f, 0.95f, (float)velocity));

        private AudioClip Tuned(string profile, int midi)
        {
            string key = profile + "/" + midi;
            if (!tones.TryGetValue(key, out AudioClip clip)) tones[key] = clip = CreateClip(key, Melodic.Tone(profile, midi));
            return clip;
        }

        /// <summary>Готовит ноты до начала игры: синтез идёт в фоне, поэтому первый удар не задерживает кадр.</summary>
        public IEnumerator PrepareTuned(string profile, IEnumerable<int> pitches)
        {
            List<int> missing = pitches.Distinct().Where(p => !tones.ContainsKey(profile + "/" + p)).ToList();
            Task<List<float[]>> task = Task.Run(() => missing.Select(p => Melodic.Tone(profile, p)).ToList());
            while (!task.IsCompleted) yield return null;
            for (int i = 0; i < missing.Count; i++) tones[profile + "/" + missing[i]] = CreateClip("tuned", task.Result[i]);
        }

        private void Play(AudioClip clip, Vector3 position, float volume, float pitch = 1)
        {
            AudioSource voice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % Voices; // при перегрузке вытесняется самый старый звук
            voice.transform.position = position;
            voice.clip = clip;
            voice.volume = volume;
            voice.pitch = pitch;
            voice.Play();
            DrumEvents++;
        }

        private readonly Dictionary<string, AudioClip> tones = new Dictionary<string, AudioClip>();

        /// <summary>Короткая нота выбранного голоса: слышна сразу, пока записывается мелодическая дорожка.</summary>
        public void PlayTone(string timbre, int midi, Vector3 position, double velocity)
        {
            string key = timbre + midi;
            if (!tones.TryGetValue(key, out AudioClip clip))
            {
                var band = new Band((int)(1.1 * SoundSynth.SampleRate));
                band.Play((Timbre)System.Enum.Parse(typeof(Timbre), timbre), 0, 0.6, midi, 0.45);
                tones[key] = clip = CreateClip(key, band.Mix(0.15));
            }
            Play(clip, position, MusicVolume * Mathf.Lerp(0.35f, 1f, (float)velocity));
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

        // На шлеме музыка остаётся одноканальной: памяти там меньше.
        private static readonly int Sides = Application.isMobilePlatform ? 1 : 2;
        private static float[] Stereo(float[] mono) => Sides == 1 ? mono : SoundSynth.Widen(mono);

        private static AudioClip CreateClip(string label, float[] data, int channels = 1)
        {
            AudioClip clip = AudioClip.Create(label, data.Length / channels, channels, SoundSynth.SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
