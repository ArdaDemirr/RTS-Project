using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// One place for shaders that runtime code creates materials from. Shader.Find only works in a build when something
    /// in the build references the shader (and its keyword variants), so each shader is taken from a reference material
    /// under Resources/ShaderRefs (always shipped). Shader.Find is only a last-resort fallback.
    /// </summary>
    public static class RuntimeShaders
    {
        public const string UnlitName = "Universal Render Pipeline/Unlit";
        public const string LitName = "Universal Render Pipeline/Lit";
        public const string ParticlesUnlitName = "Universal Render Pipeline/Particles/Unlit";
        public const string SelectionBeamName = "Custom/SelectionBeam";

        static Shader _unlit, _lit, _particlesUnlit, _selectionBeam;

        /// <summary>URP Unlit (ShaderRefs/URP_Unlit + URP_Unlit_Transparent keep opaque and transparent variants).</summary>
        public static Shader Unlit => Resolve(ref _unlit, "ShaderRefs/URP_Unlit", UnlitName);
        /// <summary>URP Lit (ShaderRefs/URP_Lit).</summary>
        public static Shader Lit => Resolve(ref _lit, "ShaderRefs/URP_Lit", LitName);
        /// <summary>URP Particles/Unlit (ShaderRefs/URP_ParticlesUnlit).</summary>
        public static Shader ParticlesUnlit => Resolve(ref _particlesUnlit, "ShaderRefs/URP_ParticlesUnlit", ParticlesUnlitName);
        /// <summary>Custom/SelectionBeam (ShaderRefs/SelectionBeam).</summary>
        public static Shader SelectionBeam => Resolve(ref _selectionBeam, "ShaderRefs/SelectionBeam", SelectionBeamName);

        /// <summary>
        /// New soft round alpha-blended particle material (URP Particles/Unlit transparent + T_SoftParticle texture) from
        /// Resources/ShaderRefs/URP_ParticlesUnlit_Soft. Vertex colour (startColor / colorOverLifetime alpha) fades it.
        /// Falls back to a plain Particles/Unlit material if the reference is missing.
        /// </summary>
        public static Material NewSoftParticleMaterial()
        {
            var refMat = Resources.Load<Material>("ShaderRefs/URP_ParticlesUnlit_Soft");
            if (refMat != null) return new Material(refMat) { name = "M_RTS_SoftParticle" };
            Debug.LogWarning("[RuntimeShaders] Resources/ShaderRefs/URP_ParticlesUnlit_Soft.mat missing: particles render as opaque squares.");
            return new Material(ParticlesUnlit) { name = "M_RTS_SoftParticle" };
        }

        /// <summary>Reference material in Resources/ShaderRefs (null if missing).</summary>
        public static Material RefMaterial(string resourcesPath) => Resources.Load<Material>(resourcesPath);

        static Shader Resolve(ref Shader cache, string refMaterialPath, string shaderName)
        {
            if (cache != null) return cache;
            var refMat = Resources.Load<Material>(refMaterialPath);
            if (refMat != null && refMat.shader != null && refMat.shader.isSupported) cache = refMat.shader;
            if (cache == null) cache = Shader.Find(shaderName);
            if (cache == null)
            {
                Debug.LogWarning($"[RuntimeShaders] Shader '{shaderName}' not found (Resources/{refMaterialPath}.mat missing?): using Sprites/Default.");
                cache = Shader.Find("Sprites/Default");
            }
            return cache;
        }
    }
}
