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

        public static bool IsFarmId(string buildingId) =>
            !string.IsNullOrEmpty(buildingId) && buildingId.Equals("farm", System.StringComparison.OrdinalIgnoreCase);

        /// <summary>Wall piece or gate (buildings.json "wall" / "wall_door", plus prefab/legacy aliases) -> stone ruins.</summary>
        public static bool IsWallId(string buildingId) =>
            !string.IsNullOrEmpty(buildingId) && (WallLineLayout.IsWallId(buildingId) || WallGate.IsGateId(buildingId));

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
            string bid = bldg != null ? bldg.CanonicalBuildingId : null;

            if (Application.isPlaying)
            {
                // Spawn thick collapse smoke/dust curtain & SFX first, then swap intact model -> custom ruins!
                StartCoroutine(CollapseAndSwapRoutine(bldg.SizeInTiles, bldg.Owner, bid));
                StartCoroutine(RemoveAfterCollapse());
            }
            else
            {
                if (_visualRoot != null) _visualRoot.gameObject.SetActive(false);
                PlayDestructionVisuals(transform.position, transform.rotation, bldg.SizeInTiles, bldg.Owner, bid);
            }
        }

        private IEnumerator CollapseAndSwapRoutine(Vector2Int sizeInTiles, Emberfront.Core.PlayerSlot owner, string buildingId)
        {
            Vector3 pos = transform.position;
            Quaternion rot = transform.rotation;
            float footprint = Mathf.Max(sizeInTiles.x, sizeInTiles.y);
            float sc = Mathf.Clamp(footprint / 4.0f, 0.75f, 2.2f);

            if (IsFarmId(buildingId))
            {
                // Farm: warm soil/straw dust cloud + light swap (no stone collapse roar)
                SpawnFarmCollapseBurst(pos, sc);
                yield return new WaitForSeconds(0.18f);
            }
            else if (IsWallId(buildingId))
            {
                // Wall/Gate: crisp rock-wall crumble SFX + grey stone dust cloud
                SpawnWallCollapseBurst(pos, sc);
                yield return new WaitForSeconds(0.22f);
            }
            else
            {
                // Standard building: immediate collapse sound + explosion + thick masking smoke cloud
                PlayCollapseAudio(pos, sc);
                SpawnCollapseMaskCloud(pos, sc);
                yield return new WaitForSeconds(0.45f);
            }

            if (_visualRoot != null) _visualRoot.gameObject.SetActive(false);
            PlayDestructionVisuals(pos, rot, sizeInTiles, owner, buildingId, alreadyPlayedBurst: true);
        }

        private static void SpawnFarmCollapseBurst(Vector3 position, float sc)
        {
            RTSVfxUtility.SpawnDepletionPuff(position + Vector3.up * 0.4f, new Color(0.58f, 0.44f, 0.24f, 0.88f), 1.8f * sc);
            RTSVfxUtility.SpawnDepletionPuff(position + Vector3.up * 0.7f, new Color(0.76f, 0.64f, 0.30f, 0.80f), 1.5f * sc);
            RTSVfxUtility.SpawnPlasticShards(position + Vector3.up * 0.5f, new Color(0.72f, 0.58f, 0.24f, 1f), 14, 1.1f * sc);
            FireFxStyle.Apply(RTSVfxUtility.SpawnSmokeBurst(position + Vector3.up * 0.4f, 1.2f * sc, 10));
        }

        private static void SpawnWallCollapseBurst(Vector3 position, float sc)
        {
            if (Application.isPlaying && SoundEffectCatalog.IsWithinEarshot(position, 85f))
            {
                var cat = RuntimeAssetCatalog.Instance;
                var stoneClip = cat != null ? (cat.buildingCollapseClipAlt ?? cat.buildingCollapseClip) : null;
                SpawnCollapseOneShot(stoneClip, position, 0.90f, 1.05f);
            }
            RTSVfxUtility.SpawnDepletionPuff(position + Vector3.up * 0.6f, new Color(0.55f, 0.54f, 0.52f, 0.90f), 1.6f * sc);
            RTSVfxUtility.SpawnPlasticShards(position + Vector3.up * 0.8f, new Color(0.58f, 0.57f, 0.54f, 1f), 16, 1.25f * sc);
            FireFxStyle.Apply(RTSVfxUtility.SpawnSmokeBurst(position + Vector3.up * 0.6f, 1.4f * sc, 14));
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
            => PlayDestructionVisuals(position, rotation, sizeInTiles, owner, buildingId: null, alreadyPlayedBurst: false);

        public static GameObject PlayDestructionVisuals(Vector3 position, Quaternion rotation, Vector2Int sizeInTiles, Emberfront.Core.PlayerSlot owner, string buildingId)
            => PlayDestructionVisuals(position, rotation, sizeInTiles, owner, buildingId, alreadyPlayedBurst: false);

        private static GameObject PlayDestructionVisuals(Vector3 position, Quaternion rotation, Vector2Int sizeInTiles, Emberfront.Core.PlayerSlot owner, string buildingId, bool alreadyPlayedBurst)
        {
            float footprint = Mathf.Max(sizeInTiles.x, sizeInTiles.y);
            float sc = Mathf.Clamp(footprint / 4.0f, 0.75f, 2.2f);

            // 1. Custom Farm Destruction (scorched dirt patch + light smoldering crop wisps — no stone house rubble!)
            if (IsFarmId(buildingId))
            {
                if (!alreadyPlayedBurst) SpawnFarmCollapseBurst(position, sc);
                return SpawnFarmRuins(position, rotation, sc);
            }

            // 2. Custom Wall / WallGate Destruction (crumbled stone chunks pile — no wooden house rubble or bonfire!)
            if (IsWallId(buildingId))
            {
                if (!alreadyPlayedBurst) SpawnWallCollapseBurst(position, sc);
                return SpawnWallRuins(position, rotation, sizeInTiles, sc);
            }

            // 3. Standard Building Destruction (generic building ruins + 3-stage fire & dark smoke)
            RTSVfxUtility.SpawnPlasticShards(position + Vector3.up * 1.2f, RTSVfxUtility.TeamShardColor(owner),
                Mathf.Clamp(Mathf.RoundToInt(14 * sc), 10, 30), 1.6f * sc);
            if (!alreadyPlayedBurst)
            {
                PlayCollapseAudio(position, sc);
                SpawnCollapseMaskCloud(position, sc);
            }

            // Burning ruin: continuous ground fires + dense dark smoke + roaring crackle until rubble disappears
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

            StripNonCosmeticComponents(ruinsInstance);
            if (Application.isPlaying) ruinsInstance.AddComponent<RuinsLifetime>().Begin(sc, RuinsDebrisSeconds, RuinsDebrisSinkSeconds);
            return ruinsInstance;
        }

        private static GameObject SpawnFarmRuins(Vector3 position, Quaternion rotation, float sc)
        {
            var ruinsRoot = new GameObject("Ruins_Farm");
            ruinsRoot.transform.SetPositionAndRotation(position, rotation);

            // Clean flat scorched-earth ground patch (no broken Building prefab components or house rubble)
            var patch = GameObject.CreatePrimitive(PrimitiveType.Quad);
            patch.name = "ScorchedSoil";
            SafeDestroy(patch.GetComponent<Collider>());
            patch.transform.SetParent(ruinsRoot.transform, false);
            patch.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            patch.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            patch.transform.localScale = new Vector3(3.4f * sc, 3.4f * sc, 1f);
            var mr = patch.GetComponent<MeshRenderer>();
            var soilMat = new Material(RuntimeShaders.Unlit);
            Color scorchedCol = new Color(0.16f, 0.12f, 0.08f, 0.90f);
            soilMat.color = scorchedCol;
            if (soilMat.HasProperty("_BaseColor")) soilMat.SetColor("_BaseColor", scorchedCol);
            if (soilMat.HasProperty("_Surface")) soilMat.SetFloat("_Surface", 1f);
            if (soilMat.HasProperty("_ZWrite")) soilMat.SetFloat("_ZWrite", 0f);
            soilMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 5;
            mr.sharedMaterial = soilMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ruinsRoot.AddComponent<OwnedMaterial>().Material = soilMat;   // runtime material: destroyed with the ruin

            // 2 low burning crop fires + dark smoke wisps + 3D fire crackle audio that burn and die down smoothly
            if (Application.isPlaying)
            {
                for (int i = 0; i < 2; i++)
                {
                    float offset = (i == 0 ? -0.75f : 0.75f) * sc;
                    CreatePackFireWithSmoke(
                        ruinsRoot.transform,
                        new Vector3(offset, 0.08f, (i == 0 ? 0.35f : -0.35f) * sc),
                        0.85f * sc,
                        tier: 0,
                        useFloorFire: false);
                }

                AudioSource src = null;
                var clip = ResolveMediumFireClip();
                if (clip != null)
                {
                    src = ruinsRoot.AddComponent<AudioSource>();
                    FireFxStyle.ConfigureFireSource(src);
                    src.clip = clip;
                    src.volume = FireFxStyle.RuinFireVolume(sc * 0.75f, 1f);
                    src.Play();
                }

                ruinsRoot.AddComponent<RuinFireFader>().Begin(src, sc * 0.75f);
                ruinsRoot.AddComponent<RuinsLifetime>().Begin(1f, holdSeconds: 12f, sinkSeconds: 2.5f);
            }
            return ruinsRoot;
        }

        private static GameObject SpawnWallRuins(Vector3 position, Quaternion rotation, Vector2Int sizeInTiles, float sc)
        {
            var ruinsRoot = new GameObject("Ruins_Wall");
            ruinsRoot.transform.SetPositionAndRotation(position, rotation);

            var cat = RuntimeAssetCatalog.Instance;
            GameObject largeChunk = cat != null ? cat.wallRubbleLargePrefab : null;
            GameObject smallChunk = cat != null ? cat.wallRubbleSmallPrefab : null;

            float halfSpan = Mathf.Clamp(Mathf.Max(sizeInTiles.x, sizeInTiles.y) * 0.45f, 0.6f, 1.8f);
            int count = largeChunk != null || smallChunk != null ? 4 : 0;
            for (int i = 0; i < count; i++)
            {
                GameObject prefab = (i % 2 == 0) ? (largeChunk ?? smallChunk) : (smallChunk ?? largeChunk);
                if (prefab == null) continue;

                float along = Mathf.Lerp(-halfSpan, halfSpan, count > 1 ? (float)i / (count - 1) : 0.5f);
                float cross = Random.Range(-0.35f, 0.35f);
                var piece = Instantiate(prefab, ruinsRoot.transform, false);
                piece.transform.localPosition = new Vector3(along, 0f, cross);
                piece.transform.localRotation = Quaternion.Euler(Random.Range(-10f, 10f), Random.Range(0f, 360f), Random.Range(-10f, 10f));
                piece.transform.localScale = prefab.transform.localScale * Random.Range(0.85f, 1.25f);
                StripNonCosmeticComponents(piece);
            }

            // 2 burning fire + dark smoke emitters over the crumbled stone wall + subtle crackle audio
            if (Application.isPlaying)
            {
                for (int i = 0; i < 2; i++)
                {
                    float along = (i == 0 ? -0.45f : 0.45f) * halfSpan;
                    CreatePackFireWithSmoke(
                        ruinsRoot.transform,
                        new Vector3(along, 0.12f, Random.Range(-0.2f, 0.2f)),
                        0.95f * Mathf.Min(sc, 1.3f),
                        tier: 1,
                        useFloorFire: false);
                }

                AudioSource src = null;
                var clip = ResolveMediumFireClip();
                if (clip != null)
                {
                    src = ruinsRoot.AddComponent<AudioSource>();
                    FireFxStyle.ConfigureFireSource(src);
                    src.clip = clip;
                    src.volume = FireFxStyle.RuinFireVolume(sc * 0.8f, 1f);
                    src.Play();
                }

                ruinsRoot.AddComponent<RuinFireFader>().Begin(src, sc * 0.8f);
                ruinsRoot.AddComponent<RuinsLifetime>().Begin(1f, holdSeconds: 14f, sinkSeconds: 2.5f);
            }
            return ruinsRoot;
        }

        private static void StripNonCosmeticComponents(GameObject go)
        {
            if (go == null) return;
            // Remove dependent gameplay components BEFORE Building to avoid RequireComponent errors
            foreach (var av in go.GetComponentsInChildren<BuildingAgeVisuals>(true)) SafeDestroy(av);
            foreach (var pq in go.GetComponentsInChildren<ProductionQueue>(true)) SafeDestroy(pq);
            foreach (var rp in go.GetComponentsInChildren<RallyPoint>(true)) SafeDestroy(rp);
            foreach (var bg in go.GetComponentsInChildren<BuildingGarrison>(true)) SafeDestroy(bg);
            foreach (var bd in go.GetComponentsInChildren<BuildingDefense>(true)) SafeDestroy(bd);
            foreach (var wg in go.GetComponentsInChildren<WallGate>(true)) SafeDestroy(wg);
            foreach (var fx in go.GetComponentsInChildren<BuildingDamageFX>(true)) SafeDestroy(fx);
            foreach (var hp in go.GetComponentsInChildren<UnitHealthBar>(true)) SafeDestroy(hp);
            foreach (var ind in go.GetComponentsInChildren<SelectionIndicator>(true)) SafeDestroy(ind);
            foreach (var sel in go.GetComponentsInChildren<Selectable>(true)) SafeDestroy(sel);
            foreach (var rn in go.GetComponentsInChildren<ResourceNode>(true)) SafeDestroy(rn);
            foreach (var b in go.GetComponentsInChildren<Building>(true)) SafeDestroy(b);
            foreach (var o in go.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true)) SafeDestroy(o);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) SafeDestroy(c);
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

        /// <summary>Destroys a material created at runtime for this ruin when the ruin goes away (no leaked Material).</summary>
        public class OwnedMaterial : MonoBehaviour
        {
            public Material Material;

            private void OnDestroy()
            {
                if (Material != null) SafeDestroy(Material);
                Material = null;
            }
        }

        /// <summary>Debris lingers, then sinks and dissolves into the ground and is removed.</summary>
        private class RuinsLifetime : MonoBehaviour
        {
            public void Begin(float scale, float holdSeconds = RuinsDebrisSeconds, float sinkSeconds = RuinsDebrisSinkSeconds)
                => StartCoroutine(Run(scale, holdSeconds, sinkSeconds));

            private IEnumerator Run(float sc, float holdSeconds, float sinkSeconds)
            {
                yield return new WaitForSeconds(holdSeconds);

                float elapsed = 0f;
                Vector3 startPos = transform.position;
                Vector3 baseScale = transform.localScale;
                while (elapsed < sinkSeconds)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / sinkSeconds);
                    transform.position = startPos - new Vector3(0f, t * 1.8f, 0f);
                    transform.localScale = baseScale * Mathf.Lerp(1f, 0.1f, t);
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
