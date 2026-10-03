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
    [RequireComponent(typeof(Building))]
    public class BuildingDamageFX : MonoBehaviour
    {
        private Building _building;
        private BoxCollider _boxCollider;
        private Transform _visualRoot;

        private GameObject _roofFire;
        private GameObject _bodyFire;
        private GameObject _baseFire;

        public bool RoofFireActive => _roofFire != null && _roofFire.activeSelf;
        public bool BodyFireActive => _bodyFire != null && _bodyFire.activeSelf;
        public bool BaseFireActive => _baseFire != null && _baseFire.activeSelf;

        private bool _isCollapsing = false;

        private void Awake()
        {
            _building = GetComponent<Building>();
            _boxCollider = GetComponent<BoxCollider>();
            _visualRoot = transform.Find("Visual");

            _building.OnHpChanged += HandleHpChanged;
            _building.OnBuildingDestroyed += HandleBuildingDestroyed;
            _building.OnConstructionProgressChanged += HandleConstructionProgress;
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

        private void HandleBuildingDestroyed(Building bldg)
        {
            if (_isCollapsing) return;
            _isCollapsing = true;

            // Turn off local fires
            DisableFire(_roofFire);
            DisableFire(_bodyFire);
            DisableFire(_baseFire);

            // Spawn ground burning ruin effect on the terrain where the building stood
            Vector2 size = bldg.SizeInTiles;
            RTSVfxUtility.SpawnBurningRuin(transform.position, size, 5.5f);

            // Start smooth sink/shrink collapse coroutine
            StartCoroutine(CollapseRoutine());
        }

        private IEnumerator CollapseRoutine()
        {
            // Immediate collider and obstacle disable so units can freely walk through the rubble
            var cols = GetComponentsInChildren<Collider>();
            foreach (var col in cols) col.enabled = false;

            var obs = GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (obs != null) obs.enabled = false;

            float duration = 2.2f;
            float elapsed = 0f;

            Vector3 startPos = _visualRoot != null ? _visualRoot.localPosition : Vector3.zero;
            Vector3 startScale = _visualRoot != null ? _visualRoot.localScale : Vector3.one;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                if (_visualRoot != null)
                {
                    // Shrink downwards into the ground
                    float currentYScale = Mathf.Lerp(startScale.y, 0.01f, t);
                    _visualRoot.localScale = new Vector3(startScale.x, currentYScale, startScale.z);
                    _visualRoot.localPosition = new Vector3(startPos.x, startPos.y - t * 2.0f, startPos.z);
                }

                yield return null;
            }

            // Building is completely gone
            Destroy(gameObject);
        }
    }
}
