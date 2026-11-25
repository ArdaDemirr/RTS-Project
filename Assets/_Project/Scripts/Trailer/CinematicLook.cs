using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Emberfront.Trailer
{
    /// <summary>
    /// Trailer v2 look (editor-only assembly): a runtime-only global Volume (priority 1000, profile created in memory,
    /// no asset touched) with ACES tonemapping, subtle bloom, warm grading, vignette, light film grain, Bokeh depth of
    /// field and optional camera motion blur; plus the X-ray silhouette renderer features switch.
    /// <see cref="Restore"/> puts everything back (features active again, volume destroyed).
    /// </summary>
    public static class CinematicLook
    {
        static GameObject _go;
        static VolumeProfile _profile;
        public static DepthOfField Dof;
        public static Bloom Bloom;
        public static ColorAdjustments Color;
        public static WhiteBalance White;
        public static Vignette Vignette;
        public static FilmGrain Grain;
        public static MotionBlur Blur;
        public static Tonemapping Tone;
        public static ChromaticAberration Chroma;

        static readonly string[] XrayFeatures = { "UnitStencilMask", "UnitOcclusionSilhouette" };
        static readonly List<ScriptableRendererFeature> _disabled = new List<ScriptableRendererFeature>();

        public static bool Active => _go != null;

        /// <summary>Creates (or resets) the cinematic volume. warmth -1..1, exposure in EV.</summary>
        public static void Apply(float exposure = 0.45f,float warmth = 0.5f, float contrast = 14f, float saturation = 6f, float vignette = 0.3f)
        {
            if (_go == null)
            {
                _go = new GameObject("TrailerLookVolume");
                var vol = _go.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.priority = 1000f;
                _profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _profile.name = "TrailerLookProfile (runtime)";
                vol.sharedProfile = _profile;
                Tone = _profile.Add<Tonemapping>(true);
                Bloom = _profile.Add<Bloom>(true);
                Color = _profile.Add<ColorAdjustments>(true);
                White = _profile.Add<WhiteBalance>(true);
                Vignette = _profile.Add<Vignette>(true);
                Grain = _profile.Add<FilmGrain>(true);
                Dof = _profile.Add<DepthOfField>(true);
                Blur = _profile.Add<MotionBlur>(true);
                Chroma = _profile.Add<ChromaticAberration>(true);
            }
            Tone.mode.value = TonemappingMode.ACES;
            Bloom.threshold.value = 1.05f; Bloom.intensity.value = 0.35f; Bloom.scatter.value = 0.6f;
            Bloom.tint.value = new UnityEngine.Color(1f, 0.86f, 0.7f);
            Color.postExposure.value = exposure; Color.contrast.value = contrast; Color.saturation.value = saturation;
            Color.colorFilter.value = UnityEngine.Color.Lerp(UnityEngine.Color.white, new UnityEngine.Color(1f, 0.9f, 0.78f), Mathf.Clamp01(warmth));
            White.temperature.value = 14f * warmth; White.tint.value = 2f * warmth;
            Vignette.intensity.value = vignette; Vignette.smoothness.value = 0.45f; Vignette.color.value = new UnityEngine.Color(0.08f, 0.04f, 0.02f);
            Grain.type.value = FilmGrainLookup.Thin1; Grain.intensity.value = 0.12f; Grain.response.value = 0.85f;
            Dof.mode.value = DepthOfFieldMode.Off;
            Blur.mode.value = MotionBlurMode.CameraOnly; Blur.quality.value = MotionBlurQuality.High; Blur.intensity.value = 0f; Blur.clamp.value = 0.05f;
            Chroma.intensity.value = 0.06f;
        }

        /// <summary>Bokeh DoF. focalLength mm, aperture f-stop. focus &lt;= 0 turns it off.</summary>
        public static void SetDof(float focus, float aperture = 4f, float focalLength = 70f)
        {
            if (Dof == null) return;
            if (focus <= 0f) { Dof.mode.value = DepthOfFieldMode.Off; return; }
            Dof.mode.value = DepthOfFieldMode.Bokeh;
            Dof.focusDistance.value = Mathf.Max(0.3f, focus);
            Dof.aperture.value = aperture;
            Dof.focalLength.value = focalLength;
            Dof.bladeCount.value = 7; Dof.bladeCurvature.value = 1f;
        }

        public static void SetMotionBlur(float intensity) { if (Blur != null) Blur.intensity.value = Mathf.Clamp01(intensity); }

        // ── X-ray silhouettes (URP RenderObjects features on PC_Renderer) ──
        static IEnumerable<ScriptableRendererFeature> Features()
        {
            var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (rp == null) yield break;
            var f = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
            var list = f != null ? f.GetValue(rp) as ScriptableRendererData[] : null;
            if (list == null || list.Length == 0 || list[0] == null) yield break;
            foreach (var rf in list[0].rendererFeatures) if (rf != null) yield return rf;
        }

        public static void SilhouettesOff()
        {
            foreach (var rf in Features())
                if (System.Array.IndexOf(XrayFeatures, rf.name) >= 0 && rf.isActive)
                {
                    rf.SetActive(false);
                    if (!_disabled.Contains(rf)) _disabled.Add(rf);
                }
        }

        /// <summary>Re-activates the silhouette features (always; also those another session may have left off).</summary>
        public static void SilhouettesOn()
        {
            foreach (var rf in _disabled) if (rf != null) rf.SetActive(true);
            _disabled.Clear();
            foreach (var rf in Features())
                if (System.Array.IndexOf(XrayFeatures, rf.name) >= 0 && !rf.isActive) rf.SetActive(true);
        }

        public static string FeatureState()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var rf in Features()) sb.Append(rf.name).Append('=').Append(rf.isActive).Append(' ');
            return sb.ToString();
        }

        /// <summary>Removes the volume and re-enables the silhouettes.</summary>
        public static void Restore()
        {
            SilhouettesOn();
            if (_go != null) Object.Destroy(_go);
            if (_profile != null) Object.Destroy(_profile);
            _go = null; _profile = null;
            Dof = null; Bloom = null; Color = null; White = null; Vignette = null; Grain = null; Blur = null; Tone = null; Chroma = null;
        }
    }
}
