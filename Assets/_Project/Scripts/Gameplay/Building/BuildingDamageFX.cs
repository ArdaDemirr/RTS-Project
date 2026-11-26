using System.Collections;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Manages progressive visual damage fire/smoke states (Roof, Body, Base) on buildings,
    /// animated building collapse/sink upon destruction, and temporary burning ground ruins.
    /// Strictly separated from Fusion networking.
    /// </summary>
    [DisallowMultipleComponent]
    public class BuildingDamageFX : MonoBehaviour
    {
        private Building _building;
        private BoxCollider _boxCollider;
        private Transform _visualRoot;

        private GameObject _roofFire;
        private GameObject _bodyFire;
        private GameObject _baseFire;
        private AudioSource _fireAudioSource;

        public bool RoofFireActive => _roofFire != null && _roofFire.activeSelf;
        public bool BodyFireActive => _bodyFire != null && _bodyFire.activeSelf;
        public bool BaseFireActive => _baseFire != null && _baseFire.activeSelf;
        public bool FireAudioActive => _fireAudioSource != null && _fireAudioSource.isPlaying;

        private bool _isCollapsing = false;

        private void Awake()
        {
            _building = GetComponent<Building>();
            _boxCollider = GetComponent<BoxCollider>();
            _visualRoot = transform.Find("Visual");

            if (_building != null)
            {
                _building.OnHpChanged += HandleHpChanged;
                _building.OnBuildingDestroyed += HandleBuildingDestroyed;
                _building.OnConstructionProgressChanged += HandleConstructionProgress;
            }
        }

        private void Start()
        {
            if (_building != null && (!_building.IsConstructed || _building.ConstructionProgress < 1.0f))
            {
                ExtinguishAllFires();
            }
        }

        private void OnDestroy()
        {
            StopFireAudio();
            if (_building != null)
            {
                _building.OnHpChanged -= HandleHpChanged;
                _building.OnBuildingDestroyed -= HandleBuildingDestroyed;
                _building.OnConstructionProgressChanged -= HandleConstructionProgress;
            }
        }

        private void HandleConstructionProgress(float progress)
        {
            if (progress < 1.0f)
            {
                ExtinguishAllFires();
            }
        }

        public void ExtinguishAllFires()
        {
            DisableFire(_roofFire);
            DisableFire(_bodyFire);
            DisableFire(_baseFire);
            StopFireAudio();
        }

        private void HandleHpChanged(int currentHp, int maxHp)
        {
            if (_isCollapsing || maxHp <= 0) return;

            // Never show damage fire while building is under construction!
            if (_building != null && (!_building.IsConstructed || _building.ConstructionProgress < 1.0f))
            {
                ExtinguishAllFires();
                return;
            }

            float ratio = (float)currentHp / maxHp;

            // 1. Roof Fire (HP <= 75%)
            if (ratio <= 0.75f && ratio > 0f)
            {
                EnsureFire(ref _roofFire, GetRoofOffset(), 0.9f, 0);
            }
            else
            {
                DisableFire(_roofFire);
            }

            // 2. Body Fire (HP <= 50%)
            if (ratio <= 50f / 100f && ratio > 0f)
            {
                EnsureFire(ref _bodyFire, GetBodyOffset(), 1.1f, 1);
            }
            else
            {
                DisableFire(_bodyFire);
            }

            // 3. Base / Foundation Fire (HP <= 25%)
            if (ratio <= 0.25f && ratio > 0f)
            {
                EnsureFire(ref _baseFire, GetBaseOffset(), 1.3f, 2);
            }
            else
            {
                DisableFire(_baseFire);
            }

            // fire and smoke grow with the damage: severity 0 at 75 % HP (first fire), 1 at 0 HP
            float severity = Mathf.Clamp01((0.75f - ratio) / 0.75f);
            if (RoofFireActive) RTSVfxUtility.SetFireSmokeIntensity(_roofFire, severity);
            if (BodyFireActive) RTSVfxUtility.SetFireSmokeIntensity(_bodyFire, severity);
            if (BaseFireActive) RTSVfxUtility.SetFireSmokeIntensity(_baseFire, severity);

            // 4. Positional 3D Fire Audio (prefer Vefects crisp fire loops, fallback to AmbienceService)
            float fireVol = FireFxStyle.DamageFireVolume(ratio);
            if (fireVol <= 0f)
            {
                _fireTargetVolume = 0f; // fade out, Update stops the source
            }
            else
            {
                AudioClip clip = ratio <= FireFxStyle.BigFireRatio ? ResolveBigFireClip() : ResolveMediumFireClip();
                EnsureFireAudio(clip, fireVol);
            }
        }

        private static AudioClip ResolveMediumFireClip()
        {
            var cat = RuntimeAssetCatalog.Instance;
            if (cat != null && cat.fireLoopMediumClip != null) return cat.fireLoopMediumClip;
            return AmbienceService.FireMediumClip;
        }

        private static AudioClip ResolveBigFireClip()
        {
            var cat = RuntimeAssetCatalog.Instance;
            if (cat != null && cat.fireLoopBigClip != null) return cat.fireLoopBigClip;
            return AmbienceService.FireBigClip;
        }

        private Vector3 GetRoofOffset()
        {
            float h = _boxCollider != null ? _boxCollider.size.y : 4f;
            return new Vector3(0.1f, h * 0.92f, 0.1f);
        }

        private Vector3 GetBodyOffset()
        {
            float h = _boxCollider != null ? _boxCollider.size.y : 4f;
            float w = _boxCollider != null ? _boxCollider.size.x * 0.3f : 1.2f;
            return new Vector3(w, h * 0.5f, 0.2f);
        }

        private Vector3 GetBaseOffset()
        {
            float w = _boxCollider != null ? -_boxCollider.size.x * 0.28f : -1.0f;
            return new Vector3(w, 0.2f, -0.3f);
        }

        private void EnsureFire(ref GameObject fireGo, Vector3 localPos, float scale, int tier)
        {
            if (fireGo == null)
            {
                fireGo = CreatePackFireWithSmoke(transform, localPos, scale, tier);
            }
            else if (!fireGo.activeSelf)
            {
                fireGo.SetActive(true);
            }
        }

        private static GameObject CreatePackFireWithSmoke(Transform parent, Vector3 localPos, float scale, int tier, bool useFloorFire = false)
        {
            var cat = RuntimeAssetCatalog.Instance;
            GameObject firePrefab = null;
            if (cat != null)
            {
                if (useFloorFire && cat.fireFloorPrefab != null) firePrefab = cat.fireFloorPrefab;
                else if (tier <= 0) firePrefab = cat.fireSmallPrefab ?? cat.fireMediumPrefab;
                else if (tier == 1) firePrefab = cat.fireMediumPrefab ?? cat.fireBigPrefab;
                else firePrefab = cat.fireBigPrefab ?? cat.fireMediumPrefab;
            }

            if (firePrefab == null)
            {
                var fallback = RTSVfxUtility.CreateFireSmokeEffect(parent, localPos, scale);
                FireFxStyle.Apply(fallback);
                return fallback;
            }

            var root = new GameObject("FireSmoke_VFX");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;

            var fireInst = Instantiate(firePrefab, root.transform, false);
            fireInst.transform.localPosition = Vector3.zero;
            float tierMult = tier <= 0 ? 0.95f : (tier == 1 ? 1.25f : 1.55f);
            fireInst.transform.localScale = Vector3.one * (scale * tierMult);
            StripPrefabAudioAndLights(fireInst);

            if (cat.smokePlumePrefab != null)
            {
                var smokeInst = Instantiate(cat.smokePlumePrefab, root.transform, false);
                smokeInst.name = FireFxStyle.SmokeChildName;
                smokeInst.transform.localPosition = new Vector3(0f, 0.35f * scale, 0f);
                smokeInst.transform.localScale = Vector3.one * (scale * tierMult * 0.95f);
                StripPrefabAudioAndLights(smokeInst);
            }

            return root;
        }

        private static void StripPrefabAudioAndLights(GameObject go)
        {
            if (go == null) return;
            foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) SafeDestroy(a);
            foreach (var l in go.GetComponentsInChildren<Light>(true)) SafeDestroy(l);
        }

        private void DisableFire(GameObject fireGo)
        {
            if (fireGo != null && fireGo.activeSelf)
            {
                fireGo.SetActive(false);
            }
        }

        private void EnsureFireAudio(AudioClip clip, float targetVolume)
        {
            if (clip == null) return;

            if (_fireAudioSource == null)
            {
                _fireAudioSource = gameObject.AddComponent<AudioSource>();
                _fireAudioSource.playOnAwake = false;
                _fireAudioSource.loop = true;
                FireFxStyle.ConfigureFireSource(_fireAudioSource);
                _fireAudioSource.volume = 0f;
            }

            if (_fireAudioSource.clip != clip)
            {
                _fireAudioSource.clip = clip;
                if (Application.isPlaying) _fireAudioSource.Play();
            }
            else if (!_fireAudioSource.isPlaying && Application.isPlaying)
            {
                _fireAudioSource.Play();
            }

            _fireTargetVolume = targetVolume;
        }

        private float _fireTargetVolume;

        private void Update()
        {
            // smooth fade + strict camera earshot gate so fire audio never leaks when panning away across the map
            if (_fireAudioSource == null || !_fireAudioSource.isPlaying) return;
            bool inEarshot = SoundEffectCatalog.IsWithinEarshot(transform.position, FireFxStyle.FireEarshotRadius);
            float effectiveTarget = inEarshot ? _fireTargetVolume : 0f;
            _fireAudioSource.volume = FireFxStyle.StepVolume(_fireAudioSource.volume, effectiveTarget, Time.deltaTime);
            if (_fireTargetVolume <= 0f && _fireAudioSource.volume <= 0.001f) _fireAudioSource.Stop();
        }

        private void StopFireAudio()
        {
            _fireTargetVolume = 0f;
            if (_fireAudioSource != null && _fireAudioSource.isPlaying)
            {
                _fireAudioSource.Stop();
            }
        }

        private const string DestroyedPrefabPath = "Assets/_Project/Prefabs/Final Prefabs/Buildings/neutral/building_destroyed.prefab";

        /// <summary>Seconds until the (invisible) destroyed building object is removed (frees the spot).</summary>
        public const float RuinsHoldSeconds = 4.0f;
        public const float RuinsSinkSeconds = 1.5f;

        /// <summary>Debris (enkaz) model stays this long, then sinks over RuinsDebrisSinkSeconds.</summary>
        public const float RuinsDebrisSeconds = 18.0f;
        public const float RuinsDebrisSinkSeconds = 3.0f;
        /// <summary>Ruin fire & dense smoke burn strongly until rubble sinks, then fade out together with the audio.</summary>
        public const float RuinsFullBurnSeconds = 13.0f;
        public const float RuinsFireSeconds = 20.5f;

        private bool _destructionPlayed;

        /// <summary>True once this building's destruction visuals ran on this peer (guards against playing them twice).</summary>
        public bool DestructionPlayed => _destructionPlayed;

        private void HandleBuildingDestroyed(Building bldg)
        {
            if (_isCollapsing) return;
            _isCollapsing = true;

            // Turn off local damage fires and fire sound
            DisableFire(_roofFire);
            DisableFire(_bodyFire);
            DisableFire(_baseFire);
            StopFireAudio();

            // Immediate collider and obstacle disable so units can freely walk through the ruins
            var cols = GetComponentsInChildren<Collider>();
            foreach (var col in cols) col.enabled = false;

            var obs = GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (obs != null) obs.enabled = false;

            _destructionPlayed = true;

            if (Application.isPlaying)
            {
                // Spawn thick collapse smoke curtain & collapse SFX first, then swap intact model -> ruins inside the smoke!
                StartCoroutine(CollapseAndSwapRoutine(bldg.SizeInTiles, bldg.Owner));
                StartCoroutine(RemoveAfterCollapse());
            }
            else
            {
                if (_visualRoot != null) _visualRoot.gameObject.SetActive(false);
                PlayDestructionVisuals(transform.position, transform.rotation, bldg.SizeInTiles, bldg.Owner);
            }
        }

        private IEnumerator CollapseAndSwapRoutine(Vector2Int sizeInTiles, Emberfront.Core.PlayerSlot owner)
        {
            Vector3 pos = transform.position;
            Quaternion rot = transform.rotation;
            float footprint = Mathf.Max(sizeInTiles.x, sizeInTiles.y);
            float sc = Mathf.Clamp(footprint / 4.0f, 0.75f, 2.2f);

            // 1. Immediate collapse sound + explosion + thick masking smoke cloud
            PlayCollapseAudio(pos, sc);
            SpawnCollapseMaskCloud(pos, sc);

            // Wait 0.45s while the explosion and dense billowing smoke completely mask the intact building -> ruins swap
            yield return new WaitForSeconds(0.45f);

            if (_visualRoot != null) _visualRoot.gameObject.SetActive(false);
            PlayDestructionVisuals(pos, rot, sizeInTiles, owner, alreadyPlayedBurst: true);
        }

        private static void PlayCollapseAudio(Vector3 position, float sc)
        {
            if (!Application.isPlaying) return;
            if (!SoundEffectCatalog.IsWithinEarshot(position, 90f)) return;
            var cat = RuntimeAssetCatalog.Instance;
            if (cat == null) return;

            // Layer BOTH deep rock crumble + sharp structural crack so building collapse is unmistakably punchy
            SpawnCollapseOneShot(cat.buildingCollapseClip, position, 1.0f, 0.84f);
            SpawnCollapseOneShot(cat.buildingCollapseClipAlt, position, 0.95f, 0.96f);
        }

        private static void SpawnCollapseOneShot(AudioClip clip, Vector3 position, float volume, float pitch)
        {
            if (clip == null) return;
            var go = new GameObject("BuildingCollapse_SFX");
            go.transform.position = position;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0.25f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 45f;
            src.maxDistance = 95f;
            src.dopplerLevel = 0f;
            src.pitch = pitch * Random.Range(0.96f, 1.04f);
            src.volume = Mathf.Clamp01(volume);
            src.Play();
            Destroy(go, clip.length + 0.35f);
        }

        private static void SpawnCollapseMaskCloud(Vector3 position, float sc)
        {
            // Heavy dark smoke billows enveloping the entire building footprint to completely mask the model swap
            FireFxStyle.Apply(RTSVfxUtility.SpawnSmokeBurst(position + Vector3.up * (1.2f * sc), 2.8f * sc, Mathf.Clamp(Mathf.RoundToInt(32 * sc), 24, 48)));
            FireFxStyle.Apply(RTSVfxUtility.SpawnSmokeBurst(position + Vector3.up * (0.5f * sc), 2.3f * sc, Mathf.Clamp(Mathf.RoundToInt(24 * sc), 18, 36)));

            var cat = RuntimeAssetCatalog.Instance;
            if (cat != null && Application.isPlaying)
            {
                if (cat.smokePlumePrefab != null)
                {
                    var burstRoot = new GameObject("CollapseSmokeBurst_VFX");
                    burstRoot.transform.position = position;
                    for (int i = 0; i < 4; i++)
                    {
                        float ang = i * 90f * Mathf.Deg2Rad;
                        var plume = Instantiate(cat.smokePlumePrefab, burstRoot.transform, false);
                        plume.transform.localPosition = new Vector3(Mathf.Cos(ang) * 0.95f * sc, 0.25f, Mathf.Sin(ang) * 0.95f * sc);
                        plume.transform.localScale = Vector3.one * (1.85f * sc);
                        StripPrefabAudioAndLights(plume);
                    }
                    // Keep dense collapse smoke emitting for 3.5s so the transition is totally seamless
                    burstRoot.AddComponent<ShortBurstStopper>().Begin(3.5f, 7.0f);
                }

                if (cat.destructionSparksPrefab != null)
                {
                    var boom = Instantiate(cat.destructionSparksPrefab, position + Vector3.up * (1.1f * sc), Quaternion.identity);
                    boom.transform.localScale = Vector3.one * (1.85f * sc);
                    StripPrefabAudioAndLights(boom);
                    Destroy(boom, 4.0f);
                }
            }
        }

        private class ShortBurstStopper : MonoBehaviour
        {
            private float _stopAt, _destroyAt, _age;
            private bool _stopped;
            public void Begin(float stopAfter, float destroyAfter) { _stopAt = stopAfter; _destroyAt = destroyAfter; }
            private void Update()
            {
                _age += Time.deltaTime;
                if (!_stopped && _age >= _stopAt)
                {
                    _stopped = true;
                    foreach (var ps in GetComponentsInChildren<ParticleSystem>(true))
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
                if (_age >= _destroyAt) Destroy(gameObject);
            }
        }

        /// <summary>
        /// Marks the destruction visuals as already shown (BuildingNetSync's despawn fallback played them).
        /// </summary>
        public void MarkDestructionPlayed() => _destructionPlayed = true;

        /// <summary>
        /// Cosmetic destruction: collapse audio, masking dark smoke cloud, shards, burning ground fires and the
        /// ruins model (RuntimeAssetCatalog) with continuous dense smoke/fire until the rubble disappears.
        /// Independent of the building object (safe to call on a client right before/after the host despawns it).
        /// Returns the ruins instance (null when the catalog has no ruins prefab).
        /// </summary>
        public static GameObject PlayDestructionVisuals(Vector3 position, Quaternion rotation, Vector2Int sizeInTiles, Emberfront.Core.PlayerSlot owner)
            => PlayDestructionVisuals(position, rotation, sizeInTiles, owner, alreadyPlayedBurst: false);

        private static GameObject PlayDestructionVisuals(Vector3 position, Quaternion rotation, Vector2Int sizeInTiles, Emberfront.Core.PlayerSlot owner, bool alreadyPlayedBurst)
        {
            float footprint = Mathf.Max(sizeInTiles.x, sizeInTiles.y);
            float sc = Mathf.Clamp(footprint / 4.0f, 0.75f, 2.2f);

            // Shards + collapse smoke & sound (if called directly from network fallback)
            RTSVfxUtility.SpawnPlasticShards(position + Vector3.up * 1.2f, RTSVfxUtility.TeamShardColor(owner),
                Mathf.Clamp(Mathf.RoundToInt(14 * sc), 10, 30), 1.6f * sc);
            if (!alreadyPlayedBurst)
            {
                PlayCollapseAudio(position, sc);
                SpawnCollapseMaskCloud(position, sc);
            }

            // Burning ruin: continuous Vefects ground fires + dense dark smoke + roaring crackle until rubble disappears
            SpawnRuinFire(position, sizeInTiles, sc);

            GameObject destroyedPrefab = null;
            // Build-safe: Resources/RuntimeAssetCatalog references building_destroyed.prefab (AssetDatabase is editor only).
            var catalog = RuntimeAssetCatalog.Instance;
            if (catalog != null) destroyedPrefab = catalog.destroyedBuildingPrefab;
            if (destroyedPrefab == null)
            {
                Debug.LogWarning($"[BuildingDamageFX] RuntimeAssetCatalog has no destroyed building prefab ({DestroyedPrefabPath}).");
                return null;
            }

            var ruinsInstance = Instantiate(destroyedPrefab, position, rotation);
            ruinsInstance.name = "Ruins_Building";
            ruinsInstance.transform.localScale = Vector3.one * sc;

            // Strip any colliders or non-cosmetic components from cosmetic rubble
            foreach (var fx in ruinsInstance.GetComponentsInChildren<BuildingDamageFX>()) SafeDestroy(fx);
            foreach (var hp in ruinsInstance.GetComponentsInChildren<UnitHealthBar>()) SafeDestroy(hp);
            foreach (var ind in ruinsInstance.GetComponentsInChildren<SelectionIndicator>()) SafeDestroy(ind);
            foreach (var sel in ruinsInstance.GetComponentsInChildren<Selectable>()) SafeDestroy(sel);
            foreach (var b in ruinsInstance.GetComponentsInChildren<Building>()) SafeDestroy(b);
            foreach (var o in ruinsInstance.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>()) SafeDestroy(o);
            foreach (var c in ruinsInstance.GetComponentsInChildren<Collider>()) SafeDestroy(c);

            if (Application.isPlaying) ruinsInstance.AddComponent<RuinsLifetime>().Begin(sc);
            return ruinsInstance;
        }

        private static void SpawnRuinFire(Vector3 position, Vector2Int sizeInTiles, float sc)
        {
            var root = new GameObject("BurningRuin_VFX");
            root.transform.position = position;

            float avg = Mathf.Max(2.2f, (sizeInTiles.x + sizeInTiles.y) * 0.5f);
            int points = Mathf.Clamp(Mathf.RoundToInt(avg * 1.1f), 4, 6);
            for (int i = 0; i < points; i++)
            {
                float ang = i * (360f / points) * Mathf.Deg2Rad;
                float rad = i == 0 ? 0.1f : Random.Range(0.45f, avg * 0.36f);
                CreatePackFireWithSmoke(
                    root.transform,
                    new Vector3(Mathf.Cos(ang) * rad, 0.15f, Mathf.Sin(ang) * rad),
                    Random.Range(1.25f, 1.65f) * Mathf.Min(sc, 1.7f),
                    tier: i == 0 ? 2 : 1,
                    useFloorFire: false);
            }

            AudioSource src = null;
            var clip = ResolveBigFireClip();
            if (clip != null)
            {
                src = root.AddComponent<AudioSource>();
                FireFxStyle.ConfigureFireSource(src);
                src.clip = clip;
                src.volume = FireFxStyle.RuinFireVolume(sc, 1f);
            }
            if (Application.isPlaying)
            {
                if (src != null) src.Play();
                root.AddComponent<RuinFireFader>().Begin(src, sc);
            }
            else DestroyImmediate(root);
        }

        // the building itself (host: despawn on every peer; offline: destroy) once the ruins have sunk
        private IEnumerator RemoveAfterCollapse()
        {
            yield return new WaitForSeconds(RuinsHoldSeconds + RuinsSinkSeconds);
            EntitySpawner.Destroy(gameObject);
        }

        /// <summary>Debris lingers, then sinks and dissolves into the ground and is removed.</summary>
        private class RuinsLifetime : MonoBehaviour
        {
            public void Begin(float scale) => StartCoroutine(Run(scale));

            private IEnumerator Run(float sc)
            {
                yield return new WaitForSeconds(RuinsDebrisSeconds);

                float elapsed = 0f;
                Vector3 startPos = transform.position;
                while (elapsed < RuinsDebrisSinkSeconds)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / RuinsDebrisSinkSeconds);
                    transform.position = startPos - new Vector3(0f, t * 1.8f, 0f);
                    transform.localScale = Vector3.one * (sc * Mathf.Lerp(1f, 0.1f, t));
                    yield return null;
                }
                Destroy(gameObject);
            }
        }

        /// <summary>Fades ruin flames, smoke and crackle together according to FireFxStyle.RuinFireFactor.</summary>
        private class RuinFireFader : MonoBehaviour
        {
            private ParticleSystem[] _systems;
            private float[] _baseRate;
            private bool[] _isSmoke;
            private AudioSource _audio;
            private float _scale, _age;

            public void Begin(AudioSource audio, float scale)
            {
                _audio = audio; _scale = scale;
                _systems = GetComponentsInChildren<ParticleSystem>(true);
                _baseRate = new float[_systems.Length];
                _isSmoke = new bool[_systems.Length];
                for (int i = 0; i < _systems.Length; i++)
                {
                    _baseRate[i] = _systems[i].emission.rateOverTime.constant;
                    _isSmoke[i] = _systems[i].gameObject.name == FireFxStyle.SmokeChildName;
                }
            }

            private void Update()
            {
                if (_systems == null) return;
                _age += Time.deltaTime;
                // Stage 3 -> Stage 2 -> Stage 1 -> Extinguish gradual burn-down cycle
                float fireF = FireFxStyle.RuinFireFactor(_age);
                float smokeF = FireFxStyle.RuinSmokeFactor(_age);
                for (int i = 0; i < _systems.Length; i++)
                {
                    if (_systems[i] == null) continue;
                    var em = _systems[i].emission;
                    em.rateOverTime = _baseRate[i] * (_isSmoke[i] ? smokeF : fireF);
                }
                if (_audio != null)
                {
                    bool inEarshot = SoundEffectCatalog.IsWithinEarshot(transform.position, FireFxStyle.FireEarshotRadius);
                    float targetVol = inEarshot ? FireFxStyle.RuinFireVolume(_scale, fireF) : 0f;
                    _audio.volume = FireFxStyle.StepVolume(_audio.volume, targetVol, Time.deltaTime);
                    if (fireF <= 0f && _audio.volume <= 0.001f && _audio.isPlaying) _audio.Stop();
                }
                if (_age >= RuinsFireSeconds + RTSVfxUtility.SmokeLifetime + 0.5f) Destroy(gameObject);
            }
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }

    /// <summary>Fire/smoke look and fire-audio levels (code-only; pure helpers are EditMode-tested).</summary>
    public static class FireFxStyle
    {
        public const string SmokeChildName = "Smoke_Child";
        /// <summary>HP ratio at or below which the big fire loop plays; medium loop up to MediumFireRatio.</summary>
        public const float BigFireRatio = 0.35f, MediumFireRatio = 0.75f;
        public const float MediumFireVolume = 0.90f, BigFireVolume = 1.0f;
        public const float FadeVolumePerSecond = 1.6f;
        // Strict positional 3D falloff + camera earshot cutoff so distant fires are completely silent
        public const float FireMinDistance = 16f, FireMaxDistance = 54f, FireSpatialBlend = 0.95f;
        public const float FireEarshotRadius = 52f;
        public const float RuinBaseVolume = 1.0f;

        // warm, vivid flames
        public static readonly Color FlameStartA = new Color(1.00f, 0.76f, 0.30f, 0.85f);
        public static readonly Color FlameStartB = new Color(0.95f, 0.48f, 0.15f, 0.80f);
        public static readonly Color FlameMid = new Color(0.90f, 0.42f, 0.14f);
        public static readonly Color FlameEnd = new Color(0.25f, 0.17f, 0.12f);
        // deep charcoal fire smoke (dark soot rising into dark grey, never milky cotton)
        public static readonly Color SmokeStartA = new Color(0.92f, 0.90f, 0.90f, 0.92f);
        public static readonly Color SmokeStartB = new Color(0.82f, 0.80f, 0.80f, 0.88f);
        public static readonly Color SmokeDark = new Color(0.10f, 0.10f, 0.11f);
        public static readonly Color SmokeLightEnd = new Color(0.32f, 0.31f, 0.33f);

        public static float DamageFireVolume(float hpRatio)
        {
            if (hpRatio <= 0f || hpRatio > MediumFireRatio) return 0f;
            return hpRatio <= BigFireRatio ? BigFireVolume : MediumFireVolume;
        }

        public static float StepVolume(float current, float target, float dt)
            => Mathf.MoveTowards(current, target, FadeVolumePerSecond * dt);

        /// <summary>
        /// Gradual 3-stage ruin fire burn-down:
        /// - 0..5s: Stage 3 raging ruin (1.0)
        /// - 5..12s: steps down to Stage 2 steady flames (1.0 -> 0.45)
        /// - 12..16.5s: dies out smoothly to 0 (smoke outlasts flames via RuinSmokeFactor)
        /// </summary>
        public static float RuinFireFactor(float age)
        {
            if (age <= 5f) return 1f;
            if (age <= 12f)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 12f, age));
                return Mathf.Lerp(1f, 0.45f, t);
            }
            if (age <= 16.5f)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f, 16.5f, age));
                return Mathf.Lerp(0.45f, 0f, t);
            }
            return 0f;
        }

        /// <summary>
        /// Gradual 3-stage ruin smoke decay:
        /// - 0..5s: Stage 3 dense dark smoke (1.0)
        /// - 5..13s: steps down to Stage 2 steady dark smoke (1.0 -> 0.58)
        /// - 13..20.5s: fades smoothly to 0 as the rubble sinks and vanishes
        /// </summary>
        public static float RuinSmokeFactor(float age)
        {
            if (age <= 5f) return 1f;
            if (age <= 13f)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 13f, age));
                return Mathf.Lerp(1f, 0.58f, t);
            }
            if (age <= BuildingDamageFX.RuinsFireSeconds)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13f, BuildingDamageFX.RuinsFireSeconds, age));
                return Mathf.Lerp(0.58f, 0f, t);
            }
            return 0f;
        }

        public static float RuinFireVolume(float scale, float factor)
            => Mathf.Clamp01(RuinBaseVolume * Mathf.Clamp(0.8f + 0.2f * scale, 0.8f, 1f) * Mathf.Clamp01(factor));

        public static void ConfigureFireSource(AudioSource src)
        {
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = FireSpatialBlend;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = FireMinDistance;
            src.maxDistance = FireMaxDistance;
            src.dopplerLevel = 0f;
        }

        /// <summary>Recolours every particle system of a fire/smoke effect (flames warm orange, smoke dark grey-brown fading lighter).</summary>
        public static void Apply(GameObject fx)
        {
            if (fx == null) return;
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                bool smoke = ps.gameObject.name == SmokeChildName || ps.gameObject.name == "SmokeBurst_VFX";
                var main = ps.main;
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                if (smoke)
                {
                    main.startColor = new ParticleSystem.MinMaxGradient(SmokeStartA, SmokeStartB);
                    g.SetKeys(
                        new[] { new GradientColorKey(SmokeDark, 0f), new GradientColorKey(SmokeLightEnd, 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.12f), new GradientAlphaKey(0.55f, 0.6f), new GradientAlphaKey(0f, 1f) });
                }
                else
                {
                    main.startColor = new ParticleSystem.MinMaxGradient(FlameStartA, FlameStartB);
                    g.SetKeys(
                        new[] { new GradientColorKey(new Color(1f, 0.82f, 0.4f), 0f), new GradientColorKey(FlameMid, 0.55f), new GradientColorKey(FlameEnd, 1f) },
                        new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
                }
                col.color = g;
            }
        }
    }
}
