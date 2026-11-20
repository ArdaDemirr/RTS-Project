using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    public enum SfxId
    {
        Select = 0,
        MoveAck,
        AttackAck,
        BuildPlaced,
        BuildComplete,
        UnitTrained,
        Hit,
        Death,
        NotEnoughResources,
        AgeUp
    }

    /// <summary>
    /// Procedural "toy room" sound effects: short, soft, plasticky. No audio files; every clip is synthesized
    /// once from sines and filtered noise (marimba-like decays, small clacks) and cached.
    /// Render() is pure (deterministic, no Unity objects) so it can be unit tested; Get() wraps it in an AudioClip.
    /// </summary>
    public static class SfxSynth
    {
        public const int SampleRate = 22050;
        public const float PeakTarget = 0.85f;
        const float TwoPi = Mathf.PI * 2f;

        static readonly Dictionary<SfxId, AudioClip> _cache = new Dictionary<SfxId, AudioClip>();

        public static int IdCount => Enum.GetValues(typeof(SfxId)).Length;

        public static float Duration(SfxId id)
        {
            switch (id)
            {
                case SfxId.Select: return 0.07f;
                case SfxId.MoveAck: return 0.14f;
                case SfxId.AttackAck: return 0.16f;
                case SfxId.BuildPlaced: return 0.18f;
                case SfxId.BuildComplete: return 0.55f;
                case SfxId.UnitTrained: return 0.26f;
                case SfxId.Hit: return 0.09f;
                case SfxId.Death: return 0.24f;
                case SfxId.NotEnoughResources: return 0.26f;
                case SfxId.AgeUp: return 1.1f;
                default: return 0.1f;
            }
        }

        public static int SampleCount(SfxId id) => Mathf.Max(1, Mathf.RoundToInt(Duration(id) * SampleRate));

        /// <summary>Relative loudness of each sound (applied by the service on top of the master volume).</summary>
        public static float BaseGain(SfxId id)
        {
            switch (id)
            {
                case SfxId.Select: return 0.45f;
                case SfxId.MoveAck: return 0.5f;
                case SfxId.AttackAck: return 0.55f;
                case SfxId.Hit: return 0.5f;
                case SfxId.Death: return 0.6f;
                case SfxId.NotEnoughResources: return 0.55f;
                case SfxId.AgeUp: return 0.8f;
                default: return 0.7f;
            }
        }

        /// <summary>Cached clip for the sound; created on first use.</summary>
        public static AudioClip Get(SfxId id)
        {
            if (_cache.TryGetValue(id, out var clip) && clip != null) return clip;
            float[] data = Render(id);
            clip = AudioClip.Create("sfx_" + id, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            clip.hideFlags = HideFlags.HideAndDontSave;
            _cache[id] = clip;
            return clip;
        }

        public static void ClearCache()
        {
            foreach (var kv in _cache)
            {
                if (kv.Value != null) UnityEngine.Object.DestroyImmediate(kv.Value);
            }
            _cache.Clear();
        }

        /// <summary>Synthesizes the raw mono samples (peak-normalized to PeakTarget, never above 1).</summary>
        public static float[] Render(SfxId id)
        {
            var b = new float[SampleCount(id)];
            switch (id)
            {
                case SfxId.Select:
                    Tone(b, 0f, 0.06f, 1500f, 1100f, 1f, 55f, 0.2f);
                    Noise(b, 0f, 0.012f, 0.3f, 200f, 0.5f, 11);
                    break;
                case SfxId.MoveAck:
                    Tone(b, 0f, 0.06f, 520f, 520f, 1f, 30f, 0.3f);
                    Tone(b, 0.06f, 0.07f, 700f, 700f, 1f, 30f, 0.3f);
                    break;
                case SfxId.AttackAck:
                    Tone(b, 0f, 0.07f, 330f, 300f, 1f, 24f, 0.6f);
                    Tone(b, 0.07f, 0.08f, 440f, 400f, 1f, 24f, 0.6f);
                    Noise(b, 0f, 0.015f, 0.25f, 150f, 0.4f, 23);
                    break;
                case SfxId.BuildPlaced:
                    Tone(b, 0f, 0.16f, 200f, 90f, 1f, 22f, 0.15f);
                    Noise(b, 0f, 0.03f, 0.5f, 90f, 0.35f, 31);
                    break;
                case SfxId.BuildComplete:
                    float[] arp = { 523.25f, 659.25f, 783.99f };
                    for (int i = 0; i < arp.Length; i++) Tone(b, i * 0.1f, 0.3f, arp[i], arp[i], 1f, 9f, 0.35f);
                    Tone(b, 0.3f, 0.24f, 1046.5f, 1046.5f, 0.6f, 8f, 0.2f);
                    break;
                case SfxId.UnitTrained:
                    Tone(b, 0f, 0.12f, 660f, 660f, 1f, 18f, 0.3f);
                    Tone(b, 0.09f, 0.16f, 880f, 880f, 1f, 16f, 0.3f);
                    break;
                case SfxId.Hit:
                    Noise(b, 0f, 0.05f, 1f, 90f, 0.45f, 41);
                    Tone(b, 0f, 0.06f, 900f, 600f, 0.7f, 70f, 0.5f);
                    break;
                case SfxId.Death:
                    Noise(b, 0f, 0.05f, 0.9f, 80f, 0.4f, 53);
                    Tone(b, 0f, 0.08f, 700f, 450f, 0.7f, 50f, 0.5f);
                    Noise(b, 0.08f, 0.06f, 0.8f, 60f, 0.3f, 59);
                    Tone(b, 0.08f, 0.14f, 420f, 180f, 0.8f, 28f, 0.4f);
                    break;
                case SfxId.NotEnoughResources:
                    Tone(b, 0f, 0.1f, 150f, 140f, 1f, 16f, 1.2f);
                    Tone(b, 0.12f, 0.12f, 140f, 120f, 1f, 14f, 1.2f);
                    break;
                case SfxId.AgeUp:
                    float[] fan = { 523.25f, 659.25f, 783.99f, 1046.5f };
                    float[] at = { 0f, 0.14f, 0.28f, 0.45f };
                    for (int i = 0; i < fan.Length; i++)
                    {
                        float len = i == fan.Length - 1 ? 0.6f : 0.25f;
                        float decay = i == fan.Length - 1 ? 4f : 8f;
                        Tone(b, at[i], len, fan[i], fan[i], 1f, decay, 0.4f);
                        Tone(b, at[i], len, fan[i] * 1.5f, fan[i] * 1.5f, 0.25f, decay + 3f, 0f);
                    }
                    break;
            }
            Finish(b);
            return b;
        }

        // Sine (+ optional 2nd harmonic for a woody/plastic edge) with pitch glide, fast attack, exponential decay.
        static void Tone(float[] b, float start, float dur, float f0, float f1, float amp, float decay, float harm2)
        {
            int s0 = Mathf.RoundToInt(start * SampleRate);
            int n = Mathf.RoundToInt(dur * SampleRate);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                int idx = s0 + i;
                if (idx >= b.Length) break;
                float t = i / (float)SampleRate;
                float k = n > 1 ? i / (float)(n - 1) : 0f;
                float f = Mathf.Lerp(f0, f1, k);
                phase += TwoPi * f / SampleRate;
                float env = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t * decay) * Mathf.Min(1f, (n - i) / 110f);
                b[idx] += amp * env * (Mathf.Sin(phase) + harm2 * Mathf.Sin(2f * phase) * 0.5f);
            }
        }

        // Deterministic low-passed noise burst (click/clack body). alpha: 0..1, smaller = darker.
        static void Noise(float[] b, float start, float dur, float amp, float decay, float alpha, uint seed)
        {
            int s0 = Mathf.RoundToInt(start * SampleRate);
            int n = Mathf.RoundToInt(dur * SampleRate);
            uint x = seed * 2654435761u + 12345u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                int idx = s0 + i;
                if (idx >= b.Length) break;
                x ^= x << 13; x ^= x >> 17; x ^= x << 5;
                float white = (x & 0xFFFFFF) / (float)0x7FFFFF - 1f;
                lp += alpha * (white - lp);
                float t = i / (float)SampleRate;
                float env = Mathf.Min(1f, t / 0.001f) * Mathf.Exp(-t * decay) * Mathf.Min(1f, (n - i) / 60f);
                b[idx] += amp * env * lp * 2f;
            }
        }

        static void Finish(float[] b)
        {
            float peak = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                if (float.IsNaN(b[i]) || float.IsInfinity(b[i])) b[i] = 0f;
                peak = Mathf.Max(peak, Mathf.Abs(b[i]));
            }
            if (peak < 1e-6f) return;
            float g = PeakTarget / peak;
            for (int i = 0; i < b.Length; i++) b[i] *= g;
            // tiny fade-in/out so nothing clicks at the clip edges
            int fade = Mathf.Min(48, b.Length / 4);
            for (int i = 0; i < fade; i++)
            {
                float f = i / (float)fade;
                b[i] *= f;
                b[b.Length - 1 - i] *= f;
            }
        }
    }
}
