using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Manages the under-construction state of an RTS building entity.
    /// Tracks assigned workers, calculates effective build speed based on the official formula:
    ///   Rate = (n^0.7) / buildTime  (where n is active workers),
    /// scales building HP proportionally from 10% to 100%, drives visual vertical growth from
    /// foundation level, manages World-Space progress UI, and triggers celebratory completion VFX.
    /// </summary>
    [DisallowMultipleComponent]
    public class ConstructionSite : MonoBehaviour
    {
        [Header("Construction Tuning")]
        [Tooltip("Total seconds for 1 worker to complete construction from 0% to 100%")]
        [SerializeField] private float buildTime = 20.0f;

        [Tooltip("Current build progress (0.0 to 1.0)")]
        [Range(0f, 1f)]
        [SerializeField] private float currentProgress = 0.0f;

        [Tooltip("If true, requires at least 1 actively hammering worker to make progress")]
        [SerializeField] private bool requireWorkers = true;

        [Header("State")]
        [SerializeField] private bool isComplete = false;

        private Building _building;
        private BoxCollider _boxCollider;
        private Transform _visualRoot;
        private Vector3 _originalVisualScale = Vector3.one;
        private Vector3 _originalVisualPos = Vector3.zero;

        private ConstructionUI _ui;
        private GameObject _scaffoldInstance;
        private readonly List<WorkerBuilder> _assignedWorkers = new List<WorkerBuilder>();

        private static readonly string[] StagePrefabPaths = new string[]
        {
            "Assets/_Project/Prefabs/Final Prefabs/Buildings/neutral/building_stage_1.prefab",
            "Assets/_Project/Prefabs/Final Prefabs/Buildings/neutral/building_stage_2.prefab",
            "Assets/_Project/Prefabs/Final Prefabs/Buildings/neutral/building_stage_3.prefab",
            "Assets/_Project/Prefabs/Final Prefabs/Buildings/neutral/building_stage_4.prefab"
        };

        private static readonly string[] FarmStagePrefabPaths = new string[]
        {
            "Assets/_Project/Prefabs/Final Prefabs/Buildings/farm/farm_dirt_stage_1.prefab",
            "Assets/_Project/Prefabs/Final Prefabs/Buildings/farm/farm_dirt_stage_2.prefab",
            "Assets/_Project/Prefabs/Final Prefabs/Buildings/farm/farm_dirt_stage_3.prefab",
            "Assets/_Project/Prefabs/Final Prefabs/Buildings/farm/farm_wheat_stage_1.prefab",
            "Assets/_Project/Prefabs/Final Prefabs/Buildings/farm/farm_wheat_stage_2.prefab"
        };

        private GameObject _currentStageInstance;
        private int _currentStageIndex = -1;
        private int _lastDustStage = -1;

        public bool IsWallOrGate => _building != null && (WallLineLayout.IsWallId(_building.BuildingId) || WallGate.IsGateId(_building.BuildingId));
        public bool IsFarm => _building != null && _building.CanonicalBuildingId == "farm";

        public Building Building => _building;
        public float BuildTime => buildTime;
        public float CurrentProgress => currentProgress;
        public bool IsComplete => isComplete;
        public bool RequireWorkers { get => requireWorkers; set => requireWorkers = value; }
        public int AssignedWorkerCount => _assignedWorkers.Count;

        /// <summary>
        /// Local position of "Visual" when the building stands finished. A wall/gate site sinks "Visual" below the
        /// ground and raises it with progress, so anything parented under it mid-build must be placed against this
        /// rest pose (else it ends up floating by the sink depth once the wall is done).
        /// </summary>
        public Vector3 RestVisualLocalPosition => _visualRoot != null ? _originalVisualPos : (transform.Find("Visual")?.localPosition ?? Vector3.zero);

        public event Action<ConstructionSite> OnConstructionCompleted;
        /// <summary>Static twin of <see cref="OnConstructionCompleted"/>; also fires on clients (Complete() runs from network progress).</summary>
        public static event Action<ConstructionSite> AnyConstructionCompleted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticEvents()
        {
            AnyConstructionCompleted = null;
        }
        public event Action<float> OnProgressChanged;

        private static readonly List<ConstructionSite> _allSites = new List<ConstructionSite>();
        public static IReadOnlyList<ConstructionSite> AllSites => _allSites;

        private void RegisterSite()
        {
            if (!_allSites.Contains(this))
            {
                _allSites.Add(this);
            }
        }

        private void OnEnable()
        {
            RegisterSite();
        }

        private void OnDisable()
        {
            _allSites.Remove(this);
        }

        /// <summary>
        /// Finds the closest incomplete construction site belonging to the specified owner within maxDistance.
        /// Used by workers to auto-chain to the next nearby unfinished building (Age of Empires style).
        /// </summary>
        public static ConstructionSite FindClosestIncomplete(Vector3 position, PlayerSlot owner, float maxDistance = 50f)
        {
            if (_allSites.Count == 0)
            {
                var found = UnityEngine.Object.FindObjectsByType<ConstructionSite>(FindObjectsSortMode.None);
                for (int j = 0; j < found.Length; j++)
                {
                    if (found[j] != null && !found[j].IsComplete && !_allSites.Contains(found[j]))
                    {
                        _allSites.Add(found[j]);
                    }
                }
            }

            ConstructionSite bestSite = null;
            float bestDistSq = maxDistance * maxDistance;

            for (int i = 0; i < _allSites.Count; i++)
            {
                var site = _allSites[i];
                if (site == null || site.IsComplete) continue;
                var b = site._building != null ? site._building : site.GetComponent<Building>();
                if (b != null && b.Owner != owner) continue;

                float distSq = (site.transform.position - position).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestSite = site;
                }
            }

            return bestSite;
        }

        private void Awake()
        {
            RegisterSite();
            if (_building == null) _building = GetComponent<Building>();
            if (_boxCollider == null) _boxCollider = GetComponent<BoxCollider>();

            CacheVisualHierarchy();
        }

        private float _totalBuildingHeight = 4.0f;

        private void CacheVisualHierarchy()
        {
            var visual = transform.Find("Visual");
            if (visual != null)
            {
                _visualRoot = visual;
                _originalVisualScale = visual.localScale;
                _originalVisualPos = visual.localPosition;

                float measuredHeight = 0f;
                var renderers = visual.GetComponentsInChildren<Renderer>();
                if (renderers != null && renderers.Length > 0)
                {
                    Bounds b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                    measuredHeight = b.size.y;
                }

                if (_boxCollider != null && _boxCollider.size.y > measuredHeight)
                {
                    measuredHeight = _boxCollider.size.y;
                }

                _totalBuildingHeight = Mathf.Max(3.0f, measuredHeight);
            }
        }

        /// <summary>
        /// Initializes the construction site, setting up starting HP (10%), visual progression,
        /// and World-Space UI.
        /// </summary>
        public void Initialize(Building building, float customBuildTime = -1f)
        {
            RegisterSite();
            _building = building;
            if (_boxCollider == null) _boxCollider = GetComponent<BoxCollider>();
            CacheVisualHierarchy();

            // Determine build time from GameDatabase if not specified
            if (customBuildTime > 0f)
            {
                buildTime = customBuildTime;
            }
            else if (GameDatabase.TryGetBuilding(_building.BuildingId, out BuildingDef def) && def.build_time > 0f)
            {
                buildTime = def.build_time;
            }
            else
            {
                buildTime = 20.0f;
            }

            currentProgress = 0.0f;
            isComplete = false;

            // Set construction progress to 0 FIRST so isConstructed is false before HP changes!
            _building.SetConstructionProgress(0.0f);

            // Start at 10% health
            int initialHp = Mathf.Max(1, Mathf.RoundToInt(_building.MaxHp * 0.1f));
            _building.SetCurrentHp(initialHp);

            // Hide the fully constructed building visual while building is under construction, UNLESS it's a wall or gate
            if (_visualRoot != null)
            {
                _visualRoot.gameObject.SetActive(IsWallOrGate);
                if (IsWallOrGate)
                {
                    _visualRoot.localScale = _originalVisualScale;
                    _visualRoot.localPosition = new Vector3(_originalVisualPos.x, _originalVisualPos.y - _totalBuildingHeight * 0.85f, _originalVisualPos.z);
                }
            }

            // Apply starting foundation visual (Stage 1 or ground trench for walls)
            ApplyVisualProgress(0.0f);

            // Spawn or attach World-Space Construction UI
            SetupConstructionUI();
        }

        private void SetupConstructionUI()
        {
            if (_ui != null || !Application.isPlaying) return;

            var uiGo = new GameObject("UI_ConstructionProgress");
            uiGo.transform.SetParent(transform, false);

            float buildingHeight = _boxCollider != null ? _boxCollider.size.y : 3.0f;
            if (IsWallOrGate || IsFarm) buildingHeight = Mathf.Min(buildingHeight, 1.8f);
            _ui = uiGo.AddComponent<ConstructionUI>();
            _ui.Initialize(_building.BuildingName, buildingHeight);
            _ui.UpdateProgress(0f, 0, _building.CurrentHp, _building.MaxHp);
        }

        private void SetupScaffolding()
        {
            if (IsWallOrGate || _scaffoldInstance != null || !Application.isPlaying) return;

            // Build-safe: Resources/RuntimeAssetCatalog references building_scaffolding.fbx (AssetDatabase is editor only).
            var scaffoldAsset = RuntimeAssetCatalog.Instance != null ? RuntimeAssetCatalog.Instance.scaffoldPrefab : null;
            if (scaffoldAsset != null)
            {
                _scaffoldInstance = Instantiate(scaffoldAsset, transform);
                _scaffoldInstance.name = "Scaffolding_Visual";
                _scaffoldInstance.transform.localPosition = Vector3.zero;
                _scaffoldInstance.transform.localRotation = Quaternion.identity;

                float sizeMax = Mathf.Max(_building.SizeInTiles.x, _building.SizeInTiles.y);
                float sc = (sizeMax / 4.0f) * 1.8f;
                _scaffoldInstance.transform.localScale = new Vector3(sc, sc * 0.7f, sc);

                // Strip any colliders from the cosmetic scaffolding
                foreach (var c in _scaffoldInstance.GetComponentsInChildren<Collider>())
                {
                    SafeDestroy(c);
                }
            }
        }

        private void Update()
        {
            if (isComplete) return;

            // Clean up missing / dead workers
            CleanupWorkerList();

            int activeWorkers = GetActiveWorkerCount();

            // Calculate progress increment
            if (activeWorkers > 0 || !requireWorkers)
            {
                float rate;
                if (activeWorkers > 0)
                {
                    // Official Gameplan Formula: Rate = (n^0.7) / buildTime * buildSpeedMultiplier (Treadmill Crane)
                    float speedMult = 1.0f;
                    if (_building != null)
                    {
                        var ps = PlayerState.Get(_building.Owner);
                        if (ps != null && ps.TechEffects != null) speedMult = ps.TechEffects.BuildSpeedMultiplier;
                    }
                    rate = (Mathf.Pow(activeWorkers, 0.7f) / Mathf.Max(1.0f, buildTime)) * speedMult;
                }
                else
                {
                    // Passive build test mode
                    rate = 1.0f / Mathf.Max(1.0f, buildTime);
                }

                currentProgress = Mathf.Clamp01(currentProgress + rate * Time.deltaTime);

                // Scale health from 10% to 100%
                int newHp = Mathf.Clamp(
                    Mathf.RoundToInt(_building.MaxHp * Mathf.Lerp(0.1f, 1.0f, currentProgress)),
                    1,
                    _building.MaxHp
                );
                _building.SetCurrentHp(newHp);
                _building.SetConstructionProgress(currentProgress);

                // Drive visual vertical rise
                ApplyVisualProgress(currentProgress);

                // Update UI
                if (_ui != null)
                {
                    _ui.UpdateProgress(currentProgress, activeWorkers, _building.CurrentHp, _building.MaxHp);
                }

                OnProgressChanged?.Invoke(currentProgress);

                // Check completion
                if (currentProgress >= 1.0f)
                {
                    Complete();
                }
            }
            else
            {
                // Idle waiting for workers: update UI with 0 workers
                if (_ui != null)
                {
                    _ui.UpdateProgress(currentProgress, 0, _building.CurrentHp, _building.MaxHp);
                }
            }
        }

        private void ApplyVisualProgress(float progress)
        {
            if (isComplete) return;

            if (IsWallOrGate)
            {
                if (_visualRoot != null)
                {
                    if (!_visualRoot.gameObject.activeSelf) _visualRoot.gameObject.SetActive(true);
                    float yOffset = -_totalBuildingHeight * 0.85f * (1f - progress);
                    _visualRoot.localPosition = new Vector3(_originalVisualPos.x, _originalVisualPos.y + yOffset, _originalVisualPos.z);
                }

                int milestone = Mathf.FloorToInt(progress * 4f);
                if (milestone > _lastDustStage && milestone > 0 && milestone < 4)
                {
                    _lastDustStage = milestone;
                    RTSVfxUtility.SpawnDepletionPuff(transform.position + Vector3.up * 0.2f, new Color(0.75f, 0.7f, 0.6f, 0.7f), 1.2f);
                }
                return;
            }

            // TASKS 7.28: Dedicated 5-stage farm construction visuals (farm_dirt_stage_1..3 -> farm_wheat_stage_1..2)
            if (IsFarm)
            {
                int farmStage = Mathf.Clamp(Mathf.FloorToInt(progress * FarmStagePrefabPaths.Length), 0, FarmStagePrefabPaths.Length - 1);
                if (farmStage != _currentStageIndex || _currentStageInstance == null)
                {
                    SwitchFarmStage(farmStage);
                }
                return;
            }

            // Progressive construction stages: 0 (0-25%), 1 (25-50%), 2 (50-75%), 3 (75-100%)
            int stage = Mathf.Clamp(Mathf.FloorToInt(progress * 4f), 0, 3);
            if (stage != _currentStageIndex || _currentStageInstance == null)
            {
                SwitchStage(stage);
            }
        }

        private void SwitchFarmStage(int stage)
        {
            if (_currentStageInstance != null)
            {
                SafeDestroy(_currentStageInstance);
                _currentStageInstance = null;
            }

            _currentStageIndex = stage;
            string path = FarmStagePrefabPaths[stage];
            GameObject stagePrefab = RuntimeAssetCatalog.FarmStagePrefab(stage);
            if (stagePrefab == null)
            {
                Debug.LogWarning($"[ConstructionSite] RuntimeAssetCatalog has no farm stage {stage + 1} ({path}).");
                return;
            }

            _currentStageInstance = Instantiate(stagePrefab, transform);
            _currentStageInstance.name = $"FarmStageVisual_{stage + 1}";
            _currentStageInstance.transform.localPosition = Vector3.zero;
            _currentStageInstance.transform.localRotation = Quaternion.identity;

            // Match the finished farm_red footprint (5.15m x 4.36m) so stages never pop in size on completion
            var stageRenderers = _currentStageInstance.GetComponentsInChildren<Renderer>(true);
            float scaleX = 0.58f, scaleZ = 0.60f, scaleY = 0.59f;
            if (stageRenderers.Length > 0)
            {
                Bounds sb = stageRenderers[0].bounds;
                for (int i = 1; i < stageRenderers.Length; i++) sb.Encapsulate(stageRenderers[i].bounds);
                float targetW = _building != null && _building.SizeInTiles.x > 0 ? _building.SizeInTiles.x : 5.15f;
                float targetD = _building != null && _building.SizeInTiles.y > 0 ? _building.SizeInTiles.y : 4.36f;
                if (sb.size.x > 0.1f && sb.size.z > 0.1f)
                {
                    scaleX = Mathf.Clamp(targetW / sb.size.x, 0.25f, 2.0f);
                    scaleZ = Mathf.Clamp(targetD / sb.size.z, 0.25f, 2.0f);
                    scaleY = (scaleX + scaleZ) * 0.5f;
                }
            }
            _currentStageInstance.transform.localScale = new Vector3(scaleX, scaleY, scaleZ);

            StripStageNonCosmetics(_currentStageInstance);

            if (Application.isPlaying)
            {
                RTSVfxUtility.SpawnDepletionPuff(transform.position + Vector3.up * 0.35f, new Color(0.55f, 0.42f, 0.24f, 0.78f), 1.3f);
            }
        }

        private void StripStageNonCosmetics(GameObject stageInstance)
        {
            foreach (var fx in stageInstance.GetComponentsInChildren<BuildingDamageFX>()) SafeDestroy(fx);
            foreach (var hp in stageInstance.GetComponentsInChildren<UnitHealthBar>()) SafeDestroy(hp);
            foreach (var ind in stageInstance.GetComponentsInChildren<SelectionIndicator>()) SafeDestroy(ind);
            foreach (var sel in stageInstance.GetComponentsInChildren<Selectable>()) SafeDestroy(sel);
            foreach (var b in stageInstance.GetComponentsInChildren<Building>()) SafeDestroy(b);
            foreach (var obs in stageInstance.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>()) SafeDestroy(obs);
            foreach (var c in stageInstance.GetComponentsInChildren<Collider>()) SafeDestroy(c);
        }

        private void SwitchStage(int stage)
        {
            if (_currentStageInstance != null)
            {
                SafeDestroy(_currentStageInstance);
                _currentStageInstance = null;
            }

            _currentStageIndex = stage;
            string path = StagePrefabPaths[stage];
            GameObject stagePrefab = null;
            // Build-safe: Resources/RuntimeAssetCatalog references building_stage_1..4 (AssetDatabase is editor only).
            stagePrefab = RuntimeAssetCatalog.StagePrefab(stage);
            if (stagePrefab == null) Debug.LogWarning($"[ConstructionSite] RuntimeAssetCatalog has no construction stage {stage + 1} ({path}).");

            if (stagePrefab != null)
            {
                _currentStageInstance = Instantiate(stagePrefab, transform);
                _currentStageInstance.name = $"StageVisual_{stage + 1}";
                _currentStageInstance.transform.localPosition = Vector3.zero;
                _currentStageInstance.transform.localRotation = Quaternion.identity;

                // Scale stage model to match building footprint
                float footprintScale = Mathf.Max(_building.SizeInTiles.x, _building.SizeInTiles.y) / 4.0f;
                float sc = Mathf.Clamp(footprintScale, 0.75f, 2.2f);
                _currentStageInstance.transform.localScale = Vector3.one * sc;

                // Strip any colliders or non-cosmetic components from cosmetic stage
                foreach (var fx in _currentStageInstance.GetComponentsInChildren<BuildingDamageFX>()) SafeDestroy(fx);
                foreach (var hp in _currentStageInstance.GetComponentsInChildren<UnitHealthBar>()) SafeDestroy(hp);
                foreach (var ind in _currentStageInstance.GetComponentsInChildren<SelectionIndicator>()) SafeDestroy(ind);
                foreach (var sel in _currentStageInstance.GetComponentsInChildren<Selectable>()) SafeDestroy(sel);
                foreach (var b in _currentStageInstance.GetComponentsInChildren<Building>()) SafeDestroy(b);
                foreach (var obs in _currentStageInstance.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>()) SafeDestroy(obs);
                foreach (var c in _currentStageInstance.GetComponentsInChildren<Collider>()) SafeDestroy(c);

                // Small puff of construction dust when advancing stage
                RTSVfxUtility.SpawnDepletionPuff(transform.position + Vector3.up * 0.5f, new Color(0.75f, 0.7f, 0.6f, 0.8f), 1.5f);
            }
        }

        /// <summary>
        /// Finalizes construction, fires completion event, spawns celebration VFX, and frees all workers.
        /// </summary>
        /// <summary>Online client: show the host's progress (workers only build on the host).</summary>
        public void ApplyNetworkProgress(float progress)
        {
            if (isComplete) return;
            currentProgress = Mathf.Clamp01(progress);
            _building.SetConstructionProgress(currentProgress);
            ApplyVisualProgress(currentProgress);
            if (_ui != null) _ui.UpdateProgress(currentProgress, 0, _building.CurrentHp, _building.MaxHp);
            OnProgressChanged?.Invoke(currentProgress);
            if (currentProgress >= 1.0f) Complete();
        }

        public void Complete()
        {
            if (isComplete) return;
            isComplete = true;
            currentProgress = 1.0f;
            _allSites.Remove(this);

            // Ensure building has full HP and is fully operational
            _building.SetConstructionProgress(1.0f);
            _building.SetCurrentHp(_building.MaxHp);

            // Destroy active construction stage visual
            if (_currentStageInstance != null)
            {
                SafeDestroy(_currentStageInstance);
                _currentStageInstance = null;
            }

            // Restore and activate original completed visual
            if (_visualRoot != null)
            {
                _visualRoot.gameObject.SetActive(true);
                _visualRoot.localScale = _originalVisualScale;
                _visualRoot.localPosition = _originalVisualPos;
            }

            // Remove scaffolding
            if (_scaffoldInstance != null)
            {
                SafeDestroy(_scaffoldInstance);
                _scaffoldInstance = null;
            }

            // Hide and destroy progress UI
            if (_ui != null)
            {
                SafeDestroy(_ui.gameObject);
                _ui = null;
            }

            // Spawn celebratory completion particle burst
            ConstructionVFX.SpawnCompletionCelebration(transform.position, _building.SizeInTiles);

            // Notify all assigned workers that construction is complete
            for (int i = 0; i < _assignedWorkers.Count; i++)
            {
                var w = _assignedWorkers[i];
                if (w != null)
                {
                    w.OnSiteCompleted();
                }
            }
            _assignedWorkers.Clear();

            // Register building with PlayerState and update population cap
            var player = PlayerState.Get(_building.Owner) ?? PlayerState.Local;
            if (player != null)
            {
                player.RegisterBuildingCompleted(_building.CanonicalBuildingId);
                player.RecalculatePopulation();
            }

            OnConstructionCompleted?.Invoke(this);
            AnyConstructionCompleted?.Invoke(this);
            Debug.Log($"[ConstructionSite] {_building.BuildingName} completed construction and is now fully operational!");
        }

        /// <summary>
        /// Instantly completes construction (ideal for sandbox/debug testing).
        /// </summary>
        public void InstantComplete()
        {
            Complete();
        }

        public void AssignWorker(WorkerBuilder worker)
        {
            if (worker == null) return;
            if (!_assignedWorkers.Contains(worker))
            {
                _assignedWorkers.Add(worker);
            }
        }

        public void UnassignWorker(WorkerBuilder worker)
        {
            if (worker != null)
            {
                _assignedWorkers.Remove(worker);
            }
        }

        public int GetActiveWorkerCount()
        {
            int count = 0;
            for (int i = 0; i < _assignedWorkers.Count; i++)
            {
                var w = _assignedWorkers[i];
                if (w != null && w.IsActivelyBuilding)
                {
                    count++;
                }
            }
            return count;
        }

        private void CleanupWorkerList()
        {
            for (int i = _assignedWorkers.Count - 1; i >= 0; i--)
            {
                if (_assignedWorkers[i] == null || _assignedWorkers[i].gameObject == null)
                {
                    _assignedWorkers.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Calculates the best position for a worker to stand along the building perimeter on the NavMesh.
        /// </summary>
        public Vector3 GetClosestBuildPosition(Vector3 workerPosition)
        {
            Collider col = _boxCollider != null ? (Collider)_boxCollider : GetComponent<Collider>();
            Vector3 closest = col != null ? col.ClosestPoint(workerPosition) : transform.position;

            Vector3 dir = (workerPosition - closest);
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = (closest - transform.position);
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            }
            dir.Normalize();

            Vector3 target = closest + dir * 1.5f;

            if (NavMesh.SamplePosition(target, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
            {
                return hit.position;
            }

            return target;
        }

        /// <summary>
        /// Gets horizontal distance from a point to the nearest exterior point on the building's collider.
        /// </summary>
        public float GetDistanceToSite(Vector3 point)
        {
            Collider col = _boxCollider != null ? (Collider)_boxCollider : GetComponent<Collider>();
            if (col != null)
            {
                Vector3 closest = col.ClosestPoint(point);
                Vector3 diff = point - closest;
                diff.y = 0f;
                return diff.magnitude;
            }

            Vector3 diffCenter = point - transform.position;
            diffCenter.y = 0f;
            return diffCenter.magnitude;
        }

        private void OnDestroy()
        {
            _allSites.Remove(this);

            for (int i = 0; i < _assignedWorkers.Count; i++)
            {
                var w = _assignedWorkers[i];
                if (w != null)
                {
                    w.AbandonTask();   // also stops its walk to the vanished site
                }
            }
            _assignedWorkers.Clear();

            if (_currentStageInstance != null)
            {
                SafeDestroy(_currentStageInstance);
                _currentStageInstance = null;
            }
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }
    }
}
