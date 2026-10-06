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
    [RequireComponent(typeof(Building))]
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

        public Building Building => _building;
        public float BuildTime => buildTime;
        public float CurrentProgress => currentProgress;
        public bool IsComplete => isComplete;
        public bool RequireWorkers { get => requireWorkers; set => requireWorkers = value; }
        public int AssignedWorkerCount => _assignedWorkers.Count;

        public event Action<ConstructionSite> OnConstructionCompleted;
        public event Action<float> OnProgressChanged;

        private void Awake()
        {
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

            // Apply starting foundation visual (sunk into ground)
            ApplyVisualProgress(0.0f);

            // Spawn or attach World-Space Construction UI
            SetupConstructionUI();

            // Spawn scaffolding if available
            SetupScaffolding();
        }

        private void SetupConstructionUI()
        {
            if (_ui != null || !Application.isPlaying) return;

            var uiGo = new GameObject("UI_ConstructionProgress");
            uiGo.transform.SetParent(transform, false);

            float buildingHeight = _boxCollider != null ? _boxCollider.size.y : 3.0f;
            _ui = uiGo.AddComponent<ConstructionUI>();
            _ui.Initialize(_building.BuildingName, buildingHeight);
            _ui.UpdateProgress(0f, 0, _building.CurrentHp, _building.MaxHp);
        }

        private void SetupScaffolding()
        {
#if UNITY_EDITOR
            if (_scaffoldInstance != null || !Application.isPlaying) return;

            const string scaffoldPath = "Assets/ThirdParty/KayKit_Medieval_Hexagon_Pack_1.0_FREE/Assets/fbx(unity)/buildings/neutral/building_scaffolding.fbx";
            var scaffoldAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(scaffoldPath);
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
#endif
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
                    // Official Gameplan Formula: Rate = (n^0.7) / buildTime
                    rate = Mathf.Pow(activeWorkers, 0.7f) / Mathf.Max(1.0f, buildTime);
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
            if (_visualRoot == null) return;

            float factor = Mathf.Clamp01(progress);
            _visualRoot.localScale = _originalVisualScale; // Preserve true scale without sideways distortion

            // Sunk depth: at progress 0, sunk by 92% of height so only foundation rim is visible.
            // As progress increases towards 100%, smoothly raises up to original localPosition.
            float sunkDepth = (1.0f - factor) * (_totalBuildingHeight * 0.92f);
            _visualRoot.localPosition = new Vector3(_originalVisualPos.x, _originalVisualPos.y - sunkDepth, _originalVisualPos.z);
        }

        /// <summary>
        /// Finalizes construction, fires completion event, spawns celebration VFX, and frees all workers.
        /// </summary>
        public void Complete()
        {
            if (isComplete) return;
            isComplete = true;
            currentProgress = 1.0f;

            // Ensure building has full HP and is fully operational
            _building.SetConstructionProgress(1.0f);
            _building.SetCurrentHp(_building.MaxHp);

            // Restore original visual scale
            if (_visualRoot != null)
            {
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
            for (int i = 0; i < _assignedWorkers.Count; i++)
            {
                var w = _assignedWorkers[i];
                if (w != null)
                {
                    w.CancelTask();
                }
            }
            _assignedWorkers.Clear();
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
