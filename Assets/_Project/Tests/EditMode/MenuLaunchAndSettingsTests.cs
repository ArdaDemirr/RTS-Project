using System.Collections.Generic;
using Emberfront.Network.Bootstrap;
using Emberfront.UI.Menu;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    /// <summary>Main menu (TASKS 1.11 / 7.23): -host/-join parsing, room names and volume settings persistence.</summary>
    public class MenuLaunchAndSettingsTests
    {
        class MemoryStore : ISettingsStore
        {
            public readonly Dictionary<string, object> Values = new Dictionary<string, object>();
            public int Saves;
            public bool HasKey(string key) => Values.ContainsKey(key);
            public float GetFloat(string key, float fallback) => Values.TryGetValue(key, out var v) && v is float f ? f : fallback;
            public void SetFloat(string key, float value) => Values[key] = value;
            public string GetString(string key, string fallback) => Values.TryGetValue(key, out var v) && v is string s ? s : fallback;
            public void SetString(string key, string value) => Values[key] = value;
            public void Save() => Saves++;
        }

        // ---------------------------------------------------------------- launch args

        [Test]
        public void HostArg_ParsesModeAndRoom()
        {
            Assert.IsTrue(MatchLaunch.TryParseArgs(new[] { "Emberfront.exe", "-host", "Oda" }, out var mode, out var room));
            Assert.AreEqual(LaunchMode.Host, mode);
            Assert.AreEqual("Oda", room);
        }

        [Test]
        public void JoinArg_IsCaseInsensitiveAndTrimmed()
        {
            Assert.IsTrue(MatchLaunch.TryParseArgs(new[] { "x.exe", "-region", "eu", "-JOIN", "  Demo Oda " }, out var mode, out var room));
            Assert.AreEqual(LaunchMode.Join, mode);
            Assert.AreEqual("Demo Oda", room);
        }

        [Test]
        public void NoNetworkArgs_ShowsMenu()
        {
            Assert.IsFalse(MatchLaunch.TryParseArgs(new[] { "x.exe", "-region", "eu" }, out var mode, out _));
            Assert.AreEqual(LaunchMode.None, mode);
            Assert.IsFalse(MatchLaunch.TryParseArgs(null, out _, out _));
            Assert.IsFalse(MatchLaunch.TryParseArgs(new string[0], out _, out _));
        }

        [Test]
        public void FlagWithoutRoom_IsIgnored()
        {
            Assert.IsFalse(MatchLaunch.TryParseArgs(new[] { "x.exe", "-host" }, out _, out _));
            Assert.IsFalse(MatchLaunch.TryParseArgs(new[] { "x.exe", "-host", "-region", "eu" }, out _, out _));
            Assert.IsFalse(MatchLaunch.TryParseArgs(new[] { "x.exe", "-join", "   " }, out _, out _));
        }

        [Test]
        public void FirstNetworkArgWins()
        {
            Assert.IsTrue(MatchLaunch.TryParseArgs(new[] { "x.exe", "-join", "A", "-host", "B" }, out var mode, out var room));
            Assert.AreEqual(LaunchMode.Join, mode);
            Assert.AreEqual("A", room);
        }

        [Test]
        public void NormalizeRoom_DefaultsTrimsAndCaps()
        {
            Assert.AreEqual(MatchLaunch.DefaultRoom, MatchLaunch.NormalizeRoom(null));
            Assert.AreEqual(MatchLaunch.DefaultRoom, MatchLaunch.NormalizeRoom("   "));
            Assert.AreEqual("Oda1", MatchLaunch.NormalizeRoom(" Oda\t1\n"));
            Assert.AreEqual("Çağ Şövalyeleri", MatchLaunch.NormalizeRoom("Çağ Şövalyeleri"));
            string longName = new string('x', MatchLaunch.MaxRoomLength + 10);
            Assert.AreEqual(MatchLaunch.MaxRoomLength, MatchLaunch.NormalizeRoom(longName).Length);
        }

        [Test]
        public void MenuError_IsConsumedOnce()
        {
            MatchLaunch.TakeError(out _, out _);   // drain anything left over
            Assert.IsFalse(MatchLaunch.TakeError(out var title, out var text));
            Assert.IsNull(title);
            Assert.IsNull(text);
        }

        // ---------------------------------------------------------------- settings

        [Test]
        public void EmptyStore_LoadsFullVolume()
        {
            Assert.AreEqual(AudioVolumes.Default, AudioSettingsStore.Load(new MemoryStore()));
            Assert.AreEqual(AudioVolumes.Default, AudioSettingsStore.Load(null));
        }

        [Test]
        public void SaveThenLoad_RoundTrips()
        {
            var store = new MemoryStore();
            var v = new AudioVolumes(0.8f, 0.25f, 0.6f);
            AudioSettingsStore.Save(store, v);
            Assert.AreEqual(1, store.Saves);
            Assert.AreEqual(v, AudioSettingsStore.Load(store));
            Assert.AreEqual(0.25f, store.GetFloat(AudioSettingsStore.KeyMusic, -1f), 1e-5f);
        }

        [Test]
        public void OutOfRangeValues_AreClamped()
        {
            var store = new MemoryStore();
            store.SetFloat(AudioSettingsStore.KeyMaster, 3f);
            store.SetFloat(AudioSettingsStore.KeyMusic, -1f);
            store.SetFloat(AudioSettingsStore.KeySfx, float.NaN);
            var v = AudioSettingsStore.Load(store);
            Assert.AreEqual(1f, v.Master, 1e-5f);
            Assert.AreEqual(0f, v.Music, 1e-5f);
            Assert.AreEqual(1f, v.Sfx, 1e-5f);   // NaN falls back to the default
        }

        [Test]
        public void ChannelsCombineWithMaster()
        {
            var v = new AudioVolumes(0.5f, 0.4f, 0.8f);
            Assert.AreEqual(0.4f, v.ListenerVolume, 1e-5f);   // master x sfx
            Assert.AreEqual(0.2f, v.MusicScale, 1e-5f);       // master x music
            Assert.AreEqual(0f, new AudioVolumes(0f, 1f, 1f).MusicScale, 1e-5f);
        }

        [Test]
        public void LastRoom_IsRemembered()
        {
            var store = new MemoryStore();
            Assert.AreEqual("Oda", AudioSettingsStore.LoadLastRoom(store, "Oda"));
            AudioSettingsStore.SaveLastRoom(store, "Sinif");
            Assert.AreEqual("Sinif", AudioSettingsStore.LoadLastRoom(store, "Oda"));
            AudioSettingsStore.SaveLastRoom(store, "  ");   // blank is not stored
            Assert.AreEqual("Sinif", AudioSettingsStore.LoadLastRoom(store, "Oda"));
        }
    }
}
