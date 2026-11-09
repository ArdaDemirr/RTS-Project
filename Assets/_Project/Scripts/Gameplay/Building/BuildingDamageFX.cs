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

        public bool RoofFireActive => _roofFire != null && _roofFire.activeSelf;
        public bool BodyFireActive => _bodyFire != null && _bodyFire.activeSelf;
        public bool BaseFireActive => _baseFire != null && _baseFire.activeSelf;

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

        private const string DestroyedPrefabPath = "Assets/_Project/Prefabs/Final Prefabs/Buildings/neutral/building_destroyed.prefab";

        private void HandleBuildingDestroyed(Building bldg)
        {
            if (_isCollapsing) return;
            _isCollapsing = true;

            // Turn off local damage fires
            DisableFire(_roofFire);
            DisableFire(_bodyFire);
            DisableFire(_baseFire);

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

            // Spawn ground burning ruin effect on the terrain where the building stood
            Vector2 size = bldg.SizeInTiles;
            RTSVfxUtility.SpawnBurningRuin(transform.position, size, 5.5f);

            // Start ruined debris and collapse coroutine
            StartCoroutine(CollapseRoutine(bldg));
        }

        private IEnumerator CollapseRoutine(Building bldg)
        {
            GameObject ruinsInstance = null;
            GameObject destroyedPrefab = null;

#if UNITY_EDITOR
            destroyedPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DestroyedPrefabPath);
#endif
            if (destroyedPrefab == null)
            {
                destroyedPrefab = Resources.Load<GameObject>("building_destroyed");
            }

            float sc = 1.0f;
            if (destroyedPrefab != null)
            {
                ruinsInstance = Instantiate(destroyedPrefab, transform.position, transform.rotation);
                ruinsInstance.name = "Ruins_" + gameObject.name;

                // Scale ruins to match building footprint
                float footprintScale = Mathf.Max(bldg.SizeInTiles.x, bldg.SizeInTiles.y) / 4.0f;
                sc = Mathf.Clamp(footprintScale, 0.75f, 2.2f);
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
            }

            // Keep burning ruins visible for 4.0 seconds
            yield return new WaitForSeconds(4.0f);

            // Sink and dissolve rubble into the ground over 1.5 seconds
            float sinkDuration = 1.5f;
            float elapsed = 0f;
            Vector3 startPos = ruinsInstance != null ? ruinsInstance.transform.position : transform.position;

            while (elapsed < sinkDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / sinkDuration);

                if (ruinsInstance != null)
                {
                    ruinsInstance.transform.position = startPos - new Vector3(0f, t * 1.8f, 0f);
                    ruinsInstance.transform.localScale = Vector3.one * (sc * Mathf.Lerp(1f, 0.1f, t));
                }

                yield return null;
            }

            if (ruinsInstance != null)
            {
                SafeDestroy(ruinsInstance);
            }

            // Building is completely removed from game (online: the host despawns it on every peer)
            EntitySpawner.Destroy(gameObject);
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
