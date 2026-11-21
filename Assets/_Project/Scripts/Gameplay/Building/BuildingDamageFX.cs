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
                EnsureFire(ref _roofFire, GetRoofOffset(), 0.9f);
            }
            else
            {
                DisableFire(_roofFire);
            }

            // 2. Body Fire (HP <= 50%)
            if (ratio <= 0.50f && ratio > 0f)
            {
                EnsureFire(ref _bodyFire, GetBodyOffset(), 1.1f);
            }
            else
            {
                DisableFire(_bodyFire);
            }

            // 3. Base / Foundation Fire (HP <= 25%)
            if (ratio <= 0.25f && ratio > 0f)
            {
                EnsureFire(ref _baseFire, GetBaseOffset(), 1.3f);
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

            // 4. Positional 3D Fire Audio
            if (ratio <= 0.35f && ratio > 0f)
            {
                EnsureFireAudio(AmbienceService.FireBigClip, 0.95f);
            }
            else if (ratio <= 0.75f && ratio > 0f)
            {
                EnsureFireAudio(AmbienceService.FireMediumClip, 0.75f);
            }
            else
            {
                StopFireAudio();
            }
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

        private void EnsureFire(ref GameObject fireGo, Vector3 localPos, float scale)
        {
            if (fireGo == null)
            {
                fireGo = RTSVfxUtility.CreateFireSmokeEffect(transform, localPos, scale);
            }
            else if (!fireGo.activeSelf)
            {
                fireGo.SetActive(true);
            }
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
                _fireAudioSource.spatialBlend = 1.0f; // 3D positional sound
                _fireAudioSource.rolloffMode = AudioRolloffMode.Linear;
                _fireAudioSource.minDistance = 6.0f;
                _fireAudioSource.maxDistance = 42.0f;
                _fireAudioSource.dopplerLevel = 0f;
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

            _fireAudioSource.volume = targetVolume;
        }

        private void StopFireAudio()
        {
            if (_fireAudioSource != null && _fireAudioSource.isPlaying)
            {
                _fireAudioSource.Stop();
            }
        }

        private const string DestroyedPrefabPath = "Assets/_Project/Prefabs/Final Prefabs/Buildings/neutral/building_destroyed.prefab";

        /// <summary>Seconds the ruins burn before sinking, and how long they sink.</summary>
        public const float RuinsHoldSeconds = 4.0f;
        public const float RuinsSinkSeconds = 1.5f;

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

            // Hide intact building visual
            if (_visualRoot != null)
            {
                _visualRoot.gameObject.SetActive(false);
            }

            // Every peer runs this (host: TakeDamage/Demolish; client: replicated HP reaching 0 via BuildingNetSync).
            // The visuals live on their own objects, so the host's despawn of this building never cuts them short.
            PlayDestructionVisuals(transform.position, transform.rotation, bldg.SizeInTiles, bldg.Owner);
            _destructionPlayed = true;

            if (Application.isPlaying) StartCoroutine(RemoveAfterCollapse());
        }

        /// <summary>
        /// Marks the destruction visuals as already shown (BuildingNetSync's despawn fallback played them).
        /// </summary>
        public void MarkDestructionPlayed() => _destructionPlayed = true;

        /// <summary>
        /// Cosmetic destruction: plastic shards in the team colour, a light-grey smoke cloud, burning ground fires and the
        /// ruins model (RuntimeAssetCatalog) with fire and crackle audio that burns, sinks and removes itself.
        /// Independent of the building object (safe to call on a client right before/after the host despawns it).
        /// Returns the ruins instance (null when the catalog has no ruins prefab).
        /// </summary>
        public static GameObject PlayDestructionVisuals(Vector3 position, Quaternion rotation, Vector2Int sizeInTiles, Emberfront.Core.PlayerSlot owner)
        {
            float footprint = Mathf.Max(sizeInTiles.x, sizeInTiles.y);
            float sc = Mathf.Clamp(footprint / 4.0f, 0.75f, 2.2f);

            // toy look: the building bursts into plastic chips and a puff of cotton smoke
            RTSVfxUtility.SpawnPlasticShards(position + Vector3.up * 1.2f, RTSVfxUtility.TeamShardColor(owner),
                Mathf.Clamp(Mathf.RoundToInt(14 * sc), 10, 30), 1.6f * sc);
            RTSVfxUtility.SpawnSmokeBurst(position + Vector3.up * 0.8f, 1.2f * sc, Mathf.Clamp(Mathf.RoundToInt(12 * sc), 8, 24));

            // Spawn ground burning ruin effect on the terrain where the building stood
            RTSVfxUtility.SpawnBurningRuin(position, sizeInTiles, RuinsHoldSeconds + 1.5f);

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

            // Attach additional fire & smoke effect on top of the rubble
            RTSVfxUtility.CreateFireSmokeEffect(ruinsInstance.transform, new Vector3(0f, 0.5f, 0f), 1.4f * sc);

            // 3D Positional burning ruins fire crackle audio
            AudioSource ruinsAudio = null;
            var bigFireClip = AmbienceService.FireBigClip;
            if (bigFireClip != null)
            {
                ruinsAudio = ruinsInstance.AddComponent<AudioSource>();
                ruinsAudio.playOnAwake = false;
                ruinsAudio.loop = true;
                ruinsAudio.spatialBlend = 1.0f;
                ruinsAudio.rolloffMode = AudioRolloffMode.Linear;
                ruinsAudio.minDistance = 6.0f;
                ruinsAudio.maxDistance = 42.0f;
                ruinsAudio.volume = Mathf.Clamp(0.85f * sc, 0.65f, 1.0f);
                ruinsAudio.clip = bigFireClip;
                if (Application.isPlaying) ruinsAudio.Play();
            }

            if (Application.isPlaying) ruinsInstance.AddComponent<RuinsLifetime>().Begin(sc, ruinsAudio);
            return ruinsInstance;
        }

        // the building itself (host: despawn on every peer; offline: destroy) once the ruins have sunk
        private IEnumerator RemoveAfterCollapse()
        {
            yield return new WaitForSeconds(RuinsHoldSeconds + RuinsSinkSeconds);
            EntitySpawner.Destroy(gameObject);
        }

        /// <summary>Keeps the ruins burning, then sinks and dissolves them into the ground and removes them.</summary>
        private class RuinsLifetime : MonoBehaviour
        {
            public void Begin(float scale, AudioSource audio) => StartCoroutine(Run(scale, audio));

            private IEnumerator Run(float sc, AudioSource ruinsAudio)
            {
                yield return new WaitForSeconds(RuinsHoldSeconds);

                float elapsed = 0f;
                Vector3 startPos = transform.position;
                float initialVolume = ruinsAudio != null ? ruinsAudio.volume : 0f;
                while (elapsed < RuinsSinkSeconds)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / RuinsSinkSeconds);
                    transform.position = startPos - new Vector3(0f, t * 1.8f, 0f);
                    transform.localScale = Vector3.one * (sc * Mathf.Lerp(1f, 0.1f, t));
                    if (ruinsAudio != null) ruinsAudio.volume = Mathf.Lerp(initialVolume, 0f, t);
                    yield return null;
                }
                Destroy(gameObject);
            }
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
