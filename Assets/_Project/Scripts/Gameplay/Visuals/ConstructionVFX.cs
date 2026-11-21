using System.Collections;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Handles procedural visual and particle effects for building construction:
    /// 1. Celebratory completion VFX: golden spark burst, ground dust shockwave, and flash.
    /// 2. Hammering impact VFX: subtle sparks and dust puffs at contact points.
    /// Fully procedural and URP-compatible with zero asset dependencies.
    /// </summary>
    public static class ConstructionVFX
    {
        private static Material _particleMat;

        private static Material GetParticleMaterial()
        {
            if (_particleMat == null)
            {
                // Soft round transparent particle; alpha from colorOverLifetime fades it out.
                _particleMat = RuntimeShaders.NewSoftParticleMaterial();
            }
            return _particleMat;
        }

        /// <summary>Fades particles out over their lifetime (alpha 1 until holdUntil, then to 0).</summary>
        private static void AddAlphaFade(ParticleSystem ps, float holdUntil)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, holdUntil), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        /// <summary>
        /// Spawns a festive completion particle effect at the completed building.
        /// Features a burst of upward sparks/confetti and an expanding dust ring at the base.
        /// </summary>
        public static GameObject SpawnCompletionCelebration(Vector3 position, Vector2Int buildingSize)
        {
            var rootGo = new GameObject("VFX_BuildingCompletion");
            rootGo.transform.position = position;

            float radius = Mathf.Max(buildingSize.x, buildingSize.y) * 0.5f;

            // 1. Golden Sparks / Confetti Fountain
            var sparksGo = new GameObject("SparksBurst");
            sparksGo.transform.SetParent(rootGo.transform, false);
            sparksGo.transform.localPosition = Vector3.up * 0.5f;

            var psSparks = sparksGo.AddComponent<ParticleSystem>();
            psSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var pRenderer = sparksGo.GetComponent<ParticleSystemRenderer>();
            pRenderer.material = GetParticleMaterial();

            var main = psSparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1.0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 11f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            main.gravityModifier = 0.85f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            // Golden / amber / cyan celebratory gradient
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.88f, 0.3f), 0.0f),
                    new GradientColorKey(new Color(1f, 0.5f, 0.1f), 0.6f),
                    new GradientColorKey(new Color(0.2f, 0.9f, 1f), 1.0f)
                },
                new[]
                {
                    new GradientAlphaKey(1.0f, 0.0f),
                    new GradientAlphaKey(1.0f, 0.7f),
                    new GradientAlphaKey(0.0f, 1.0f)
                }
            );
            main.startColor = new ParticleSystem.MinMaxGradient(grad);

            AddAlphaFade(psSparks, 0.7f);

            var emission = psSparks.emission;
            emission.enabled = true;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 90, 130) });

            var shape = psSparks.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = radius * 0.7f;

            var sizeOverLife = psSparks.sizeOverLifetime;
            sizeOverLife.enabled = true;
            var curve = new AnimationCurve();
            curve.AddKey(0.0f, 1.0f);
            curve.AddKey(0.8f, 0.8f);
            curve.AddKey(1.0f, 0.0f);
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, curve);

            // 2. Base Dust Ring Shockwave
            var dustGo = new GameObject("DustShockwave");
            dustGo.transform.SetParent(rootGo.transform, false);
            dustGo.transform.localPosition = new Vector3(0f, 0.1f, 0f);

            var psDust = dustGo.AddComponent<ParticleSystem>();
            psDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var dustRenderer = dustGo.GetComponent<ParticleSystemRenderer>();
            dustRenderer.material = GetParticleMaterial();

            var dustMain = psDust.main;
            dustMain.playOnAwake = false;
            dustMain.loop = false;
            dustMain.duration = 1.0f;
            dustMain.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.6f);
            dustMain.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 6.5f);
            dustMain.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            dustMain.gravityModifier = 0.05f;
            dustMain.startColor = new Color(0.9f, 0.85f, 0.75f, 0.35f);

            var dustFade = psDust.colorOverLifetime;
            dustFade.enabled = true;
            var dustGrad = new Gradient();
            dustGrad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            dustFade.color = dustGrad;

            var dustEmission = psDust.emission;
            dustEmission.enabled = true;
            dustEmission.rateOverTime = 0;
            dustEmission.SetBursts(new[] { new ParticleSystem.Burst(0.05f, 40, 60) });

            var dustShape = psDust.shape;
            dustShape.enabled = true;
            dustShape.shapeType = ParticleSystemShapeType.Circle;
            dustShape.radius = radius;
            dustShape.rotation = new Vector3(90f, 0f, 0f); // Face flat along ground

            // 3. Play particles
            psSparks.Play();
            psDust.Play();

            // Self-destroy after completion
            if (Application.isPlaying) Object.Destroy(rootGo, 3.5f);
            else Object.DestroyImmediate(rootGo);
            return rootGo;
        }

        /// <summary>
        /// Spawns a small spark / dust puff when a worker hammers on a building.
        /// </summary>
        public static void SpawnHammerSparks(Vector3 hitPoint)
        {
            var sparksGo = new GameObject("VFX_HammerSpark");
            sparksGo.transform.position = hitPoint + Vector3.up * 0.1f;

            var ps = sparksGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var pRenderer = sparksGo.GetComponent<ParticleSystemRenderer>();
            pRenderer.material = GetParticleMaterial();

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.3f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.0f, 4.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
            main.gravityModifier = 1.0f;
            main.startColor = new Color(1f, 0.8f, 0.2f, 0.9f);
            AddAlphaFade(ps, 0.5f);

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 10, 16) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;

            ps.Play();
            if (Application.isPlaying) Object.Destroy(sparksGo, 0.7f);
            else Object.DestroyImmediate(sparksGo);
        }
    }
}
