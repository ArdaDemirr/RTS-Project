using System.Collections;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Utility for creating lightweight procedural visual effects (Fire, Smoke, Depletion puffs, Ruins)
    /// completely without external asset dependencies. 100% compatible with URP and Unity 6.
    /// Strictly separated from Fusion networking.
    /// </summary>
    public static class RTSVfxUtility
    {
        private static Material _particleMat;

        private static Material GetParticleMaterial()
        {
            if (_particleMat != null) return _particleMat;

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                         ?? Shader.Find("Particles/Standard Unlit")
                         ?? Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Sprites/Default");

            _particleMat = new Material(shader);
            _particleMat.name = "M_RTS_ProceduralParticle";
            return _particleMat;
        }

        private static void SafeDestroy(GameObject go, float delay)
        {
            if (go == null) return;
            if (Application.isPlaying)
            {
                Object.Destroy(go, delay);
            }
            else
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// Creates a procedural burning fire and rising smoke particle system attached to a parent.
        /// </summary>
        public static GameObject CreateFireSmokeEffect(Transform parent, Vector3 localPos, float scale = 1.0f)
        {
            var fireGo = new GameObject("FireSmoke_VFX");
            fireGo.transform.SetParent(parent, false);
            fireGo.transform.localPosition = localPos;
            fireGo.transform.localScale = Vector3.one * scale;

            // 1. Flame Particle System
            var ps = fireGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = fireGo.GetComponent<ParticleSystemRenderer>();
            renderer.material = GetParticleMaterial();

            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 1.0f;
            main.loop = true;
            main.startLifetime = 0.7f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f * scale, 2.0f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f * scale, 0.8f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.85f, 0.2f, 0.9f), // Bright yellow-orange
                new Color(1f, 0.35f, 0.05f, 0.85f)  // Intense red-orange
            );
            main.gravityModifier = -0.15f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 18f * scale;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 15f;
            shape.radius = 0.2f * scale;

            var colOverLifetime = ps.colorOverLifetime;
            colOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(new Color(1f, 0.8f, 0.1f), 0f), new GradientColorKey(new Color(0.9f, 0.2f, 0.05f), 0.6f), new GradientColorKey(new Color(0.2f, 0.2f, 0.2f), 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLifetime.color = grad;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            var curve = new AnimationCurve();
            curve.AddKey(0f, 0.5f);
            curve.AddKey(0.3f, 1.0f);
            curve.AddKey(1f, 0.1f);
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, curve);

            // 2. Rising Dark Smoke Child
            var smokeGo = new GameObject("Smoke_Child");
            smokeGo.transform.SetParent(fireGo.transform, false);
            smokeGo.transform.localPosition = Vector3.up * (0.3f * scale);

            var smokePs = smokeGo.AddComponent<ParticleSystem>();
            smokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var smokeRenderer = smokeGo.GetComponent<ParticleSystemRenderer>();
            smokeRenderer.material = GetParticleMaterial();

            var smMain = smokePs.main;
            smMain.playOnAwake = false;
            smMain.duration = 1.0f;
            smMain.loop = true;
            smMain.startLifetime = 1.6f;
            smMain.startSpeed = new ParticleSystem.MinMaxCurve(1.5f * scale, 2.8f * scale);
            smMain.startSize = new ParticleSystem.MinMaxCurve(0.6f * scale, 1.4f * scale);
            smMain.startColor = new Color(0.2f, 0.2f, 0.22f, 0.55f);
            smMain.gravityModifier = -0.2f;
            smMain.simulationSpace = ParticleSystemSimulationSpace.World;

            var smEmission = smokePs.emission;
            smEmission.rateOverTime = 12f * scale;

            var smShape = smokePs.shape;
            smShape.shapeType = ParticleSystemShapeType.Cone;
            smShape.angle = 20f;
            smShape.radius = 0.3f * scale;

            var smCol = smokePs.colorOverLifetime;
            smCol.enabled = true;
            var smGrad = new Gradient();
            smGrad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(new Color(0.25f, 0.25f, 0.25f), 0f), new GradientColorKey(new Color(0.12f, 0.12f, 0.14f), 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0.4f, 0f), new GradientAlphaKey(0.5f, 0.4f), new GradientAlphaKey(0f, 1f) }
            );
            smCol.color = smGrad;

            ps.Play();
            smokePs.Play();

            return fireGo;
        }

        /// <summary>
        /// Spawns a one-shot dust, smoke and debris explosion puff when a rock/gold node is depleted.
        /// </summary>
        public static void SpawnDepletionPuff(Vector3 worldPos, Color mainColor, float scale = 1.0f)
        {
            var puffGo = new GameObject("DepletionPuff_VFX");
            puffGo.transform.position = worldPos;

            var ps = puffGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = puffGo.GetComponent<ParticleSystemRenderer>();
            renderer.material = GetParticleMaterial();

            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = 1.2f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.0f * scale, 4.5f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f * scale, 1.2f * scale);
            main.startColor = mainColor;
            main.gravityModifier = 0.4f;

            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 35) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.5f * scale;

            var colOverLifetime = ps.colorOverLifetime;
            colOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(mainColor, 0f), new GradientColorKey(new Color(0.3f, 0.3f, 0.3f), 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0.4f, 0.6f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLifetime.color = grad;

            ps.Play();
            SafeDestroy(puffGo, 2.0f);
        }

        /// <summary>
        /// Spawns a celebratory dust and stone debris puff when a building is placed, completed, or upgraded.
        /// </summary>
        public static void SpawnPlacementDust(Vector3 worldPos, float scale = 1.0f)
        {
            SpawnDepletionPuff(worldPos, new Color(0.85f, 0.8f, 0.7f, 0.8f), scale);
        }

        /// <summary>
        /// Spawns a burning ruin area with embers and smoke on the ground after a building collapses.
        /// Auto-destroys after the duration expires.
        /// </summary>
        public static void SpawnBurningRuin(Vector3 worldPos, Vector2 size, float duration = 6.0f)
        {
            var ruinGo = new GameObject("BurningRuin_VFX");
            ruinGo.transform.position = worldPos;

            float avgSize = Mathf.Max(2.0f, (size.x + size.y) * 0.5f);
            int firePoints = Mathf.Clamp(Mathf.RoundToInt(avgSize * 0.6f), 2, 5);

            for (int i = 0; i < firePoints; i++)
            {
                float angle = (i * (360f / firePoints)) * Mathf.Deg2Rad;
                float radius = Random.Range(0.5f, avgSize * 0.35f);
                Vector3 offset = new Vector3(Mathf.Cos(angle) * radius, 0.05f, Mathf.Sin(angle) * radius);

                CreateFireSmokeEffect(ruinGo.transform, offset, Random.Range(0.7f, 1.2f));
            }

            // Routine to fade and destroy
            var runner = ruinGo.AddComponent<RuinLifetimeRunner>();
            runner.StartLifetime(duration);
        }

        private class RuinLifetimeRunner : MonoBehaviour
        {
            public void StartLifetime(float duration)
            {
                StartCoroutine(LifetimeRoutine(duration));
            }

            private IEnumerator LifetimeRoutine(float duration)
            {
                yield return new WaitForSeconds(duration);

                // Stop emissions so particles fade naturally
                var pss = GetComponentsInChildren<ParticleSystem>();
                foreach (var ps in pss)
                {
                    var em = ps.emission;
                    em.enabled = false;
                }

                yield return new WaitForSeconds(2.0f);
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// Spawns a sharp spark and hit debris burst at the impact position (e.g. arrow impact or melee strike).
        /// </summary>
        public static void SpawnCombatImpactFX(Vector3 worldPos, Color impactColor, float scale = 0.8f)
        {
            var hitGo = new GameObject("CombatImpact_VFX");
            hitGo.transform.position = worldPos;

            var ps = hitGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = hitGo.GetComponent<ParticleSystemRenderer>();
            renderer.material = GetParticleMaterial();

            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.3f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.0f * scale, 6.0f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f * scale, 0.35f * scale);
            main.startColor = impactColor;
            main.gravityModifier = 0.8f;

            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 18) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f * scale;

            var colOverLifetime = ps.colorOverLifetime;
            colOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(impactColor, 0f), new GradientColorKey(Color.white, 0.4f), new GradientColorKey(new Color(0.2f, 0.2f, 0.2f), 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLifetime.color = grad;

            ps.Play();
            SafeDestroy(hitGo, 1.0f);
        }

        /// <summary>
        /// Builds (without scheduling cleanup) a one-shot burst of small plastic shards in the given colour.
        /// Exposed separately so tests can inspect it; gameplay uses SpawnPlasticShards.
        /// </summary>
        public static GameObject BuildPlasticShards(Vector3 worldPos, Color color, int count, float scale = 1f)
        {
            var go = new GameObject("PlasticShards_VFX");
            go.transform.position = worldPos;

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            go.GetComponent<ParticleSystemRenderer>().material = GetParticleMaterial();

            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.3f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f * scale, 4.0f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f * scale, 0.12f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            // slightly lighter/darker plastic variants of the team colour
            main.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, 0.35f));
            main.gravityModifier = 1.4f;

            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)Mathf.Max(1, count)) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f * scale;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            var curve = new AnimationCurve();
            curve.AddKey(0f, 1f);
            curve.AddKey(0.8f, 1f);
            curve.AddKey(1f, 0f);
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, curve);

            ps.Play();
            return go;
        }

        /// <summary>
        /// Spawns a burst of coloured plastic shards (toy hit effect). Auto-destroys itself.
        /// </summary>
        public static void SpawnPlasticShards(Vector3 worldPos, Color teamColor, int count = 10, float scale = 1f)
        {
            teamColor.a = 1f;
            SafeDestroy(BuildPlasticShards(worldPos, teamColor, count, scale), 1.5f);
        }

        /// <summary>
        /// Spawns a fiery magic explosion burst with sparks and smoke (for Mage Fireballs / Spells).
        /// </summary>
        public static void SpawnMagicExplosionFX(Vector3 worldPos, Color magicColor, float scale = 1.0f)
        {
            var expGo = new GameObject("MagicExplosion_VFX");
            expGo.transform.position = worldPos;

            var ps = expGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = expGo.GetComponent<ParticleSystemRenderer>();
            renderer.material = GetParticleMaterial();

            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.4f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f * scale, 6.5f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f * scale, 0.9f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                magicColor,
                new Color(1.0f, 0.9f, 0.3f, 1.0f)
            );
            main.gravityModifier = -0.1f;

            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 28) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.35f * scale;

            var colOverLifetime = ps.colorOverLifetime;
            colOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(magicColor, 0f), new GradientColorKey(new Color(1f, 0.4f, 0.05f), 0.5f), new GradientColorKey(new Color(0.1f, 0.1f, 0.1f), 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLifetime.color = grad;

            ps.Play();
            SafeDestroy(expGo, 1.5f);
        }

        /// <summary>
        /// Spawns a directional melee slash flash effect in front of an attacker.
        /// </summary>
        public static void SpawnSlashFX(Vector3 worldPos, Vector3 forward, float scale = 0.8f)
        {
            var slashGo = new GameObject("MeleeSlash_VFX");
            slashGo.transform.position = worldPos + forward * 0.4f + Vector3.up * 0.9f;
            slashGo.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

            var ps = slashGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = slashGo.GetComponent<ParticleSystemRenderer>();
            renderer.material = GetParticleMaterial();

            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = 0.25f;
            main.startSpeed = 3.0f * scale;
            main.startSize = new ParticleSystem.MinMaxCurve(0.15f * scale, 0.4f * scale);
            main.startColor = new Color(1f, 0.95f, 0.7f, 0.95f);
            main.gravityModifier = 0.1f;

            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 14) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 45f;
            shape.radius = 0.2f * scale;

            ps.Play();
            SafeDestroy(slashGo, 0.6f);
        }
    }
}

