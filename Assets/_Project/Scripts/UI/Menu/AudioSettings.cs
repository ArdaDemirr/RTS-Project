using System;
using Emberfront.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberfront.UI.Menu
{
    /// <summary>Key/value storage behind the settings (PlayerPrefs in the game, a dictionary in tests).</summary>
    public interface ISettingsStore
    {
        bool HasKey(string key);
        float GetFloat(string key, float fallback);
        void SetFloat(string key, float value);
        string GetString(string key, string fallback);
        void SetString(string key, string value);
        void Save();
    }

    public sealed class PlayerPrefsStore : ISettingsStore
    {
        public static readonly PlayerPrefsStore Instance = new PlayerPrefsStore();
        public bool HasKey(string key) => PlayerPrefs.HasKey(key);
        public float GetFloat(string key, float fallback) => PlayerPrefs.GetFloat(key, fallback);
        public void SetFloat(string key, float value) => PlayerPrefs.SetFloat(key, value);
        public string GetString(string key, string fallback) => PlayerPrefs.GetString(key, fallback);
        public void SetString(string key, string value) => PlayerPrefs.SetString(key, value);
        public void Save() => PlayerPrefs.Save();
    }

    /// <summary>Player volume choices, each 0..1.</summary>
    public struct AudioVolumes : IEquatable<AudioVolumes>
    {
        public float Master;
        public float Music;
        public float Sfx;

        public AudioVolumes(float master, float music, float sfx)
        {
            Master = master;
            Music = music;
            Sfx = sfx;
        }

        public static AudioVolumes Default => new AudioVolumes(1f, 1f, 1f);

        public AudioVolumes Clamped() =>
            new AudioVolumes(AudioSettingsStore.Sanitize(Master, 1f), AudioSettingsStore.Sanitize(Music, 1f), AudioSettingsStore.Sanitize(Sfx, 1f));

        /// <summary>AudioListener volume: everything except music (SFX, voices, ambience) follows master x sfx.</summary>
        public float ListenerVolume => Master * Sfx;

        /// <summary>Music ignores the listener volume and is scaled by master x music instead.</summary>
        public float MusicScale => Master * Music;

        public bool Equals(AudioVolumes o) =>
            Mathf.Approximately(Master, o.Master) && Mathf.Approximately(Music, o.Music) && Mathf.Approximately(Sfx, o.Sfx);
        public override bool Equals(object obj) => obj is AudioVolumes o && Equals(o);
        public override int GetHashCode() => (Master, Music, Sfx).GetHashCode();
    }

    /// <summary>Load/save of the volume settings and the last room name (pure, tested with an in-memory store).</summary>
    public static class AudioSettingsStore
    {
        public const string KeyMaster = "Emberfront.Audio.Master";
        public const string KeyMusic = "Emberfront.Audio.Music";
        public const string KeySfx = "Emberfront.Audio.Sfx";
        public const string KeyLastRoom = "Emberfront.Menu.LastRoom";

        public static float Sanitize(float v, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return Mathf.Clamp01(v);
        }

        public static AudioVolumes Load(ISettingsStore store)
        {
            if (store == null) return AudioVolumes.Default;
            return new AudioVolumes(
                store.GetFloat(KeyMaster, 1f),
                store.GetFloat(KeyMusic, 1f),
                store.GetFloat(KeySfx, 1f)).Clamped();
        }

        public static void Save(ISettingsStore store, AudioVolumes v)
        {
            if (store == null) return;
            v = v.Clamped();
            store.SetFloat(KeyMaster, v.Master);
            store.SetFloat(KeyMusic, v.Music);
            store.SetFloat(KeySfx, v.Sfx);
            store.Save();
        }

        public static string LoadLastRoom(ISettingsStore store, string fallback) =>
            store == null ? fallback : store.GetString(KeyLastRoom, fallback);

        public static void SaveLastRoom(ISettingsStore store, string room)
        {
            if (store == null || string.IsNullOrWhiteSpace(room)) return;
            store.SetString(KeyLastRoom, room);
            store.Save();
        }
    }

    /// <summary>
    /// The live volume settings: loaded from PlayerPrefs, applied in every scene (menu and match) by a small persistent
    /// applier. Non-music audio goes through AudioListener.volume; MusicService's sources ignore the listener and get
    /// master x music on top of their own level, so the three sliders stay independent without touching gameplay code.
    /// </summary>
    public static class GameAudioSettings
    {
        static AudioVolumes? s_current;

        public static AudioVolumes Current
        {
            get
            {
                if (!s_current.HasValue) s_current = AudioSettingsStore.Load(PlayerPrefsStore.Instance);
                return s_current.Value;
            }
        }

        public static void Set(AudioVolumes v, bool save = true)
        {
            s_current = v.Clamped();
            if (save) AudioSettingsStore.Save(PlayerPrefsStore.Instance, s_current.Value);
            AudioSettingsApplier.ApplyNow();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_current = null;
    }

    public class AudioSettingsApplier : MonoBehaviour
    {
        static AudioSettingsApplier s_instance;

        MusicService _music;
        float _musicBase = 0.65f;
        float _nextApply;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_instance != null) return;
            var go = new GameObject("[AudioSettings]");
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<AudioSettingsApplier>();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyNow();
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => ApplyNow();

        public static void ApplyNow()
        {
            if (s_instance != null) s_instance.Apply();
            else AudioListener.volume = GameAudioSettings.Current.ListenerVolume;
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        void Update()
        {
            // services are created lazily by gameplay scenes: re-apply a few times per second (cheap, no scanning)
            if (Time.unscaledTime < _nextApply) return;
            _nextApply = Time.unscaledTime + 0.5f;
            Apply();
        }

        void Apply()
        {
            var v = GameAudioSettings.Current;
            AudioListener.volume = v.ListenerVolume;

            var music = MusicService.Instance;
            if (music == null) return;
            if (music != _music)
            {
                _music = music;
                _musicBase = music.MasterVolume;   // the service's own designed level, captured once per instance
                foreach (var src in music.GetComponents<AudioSource>()) src.ignoreListenerVolume = true;
            }
            music.MasterVolume = _musicBase * v.MusicScale;
        }
    }
}
