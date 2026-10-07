using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Handles visual model upgrading for buildings as players advance through Ages (Age I -> Age II -> Age III).
    /// Switches between FirstAge, SecondAge, and ThirdAge models/prefabs (e.g. TownCenter, Barracks, Archery, Walls).
    /// Pure Gameplay layer - does NOT depend on Fusion.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Building))]
    public class BuildingAgeVisuals : MonoBehaviour
    {
        [Header("Explicit Age Visual GameObjects (Optional)")]
        [SerializeField] private GameObject age1Visual;
        [SerializeField] private GameObject age2Visual;
        [SerializeField] private GameObject age3Visual;

        [Header("Prefab Swap Settings")]
        [SerializeField] private string age2ModelPath = "";
        [SerializeField] private string age3ModelPath = "";

        private Building _building;
        private int _currentAppliedAge = 1;
        private GameObject _dynamicVisualInstance;
        private bool _isSwapping = false;

        private void Awake()
        {
            // Do not run on nested visual children
            if (transform.parent != null && transform.parent.GetComponentInParent<Building>() != null)
            {
                enabled = false;
                return;
            }

            _building = GetComponent<Building>();
            AutoConfigureModelPaths();
        }

        private void Start()
        {
            RefreshVisualForCurrentAge();
            TechManager.OnAgeAdvanced += HandleAgeAdvanced;
        }

        private void OnDestroy()
        {
            TechManager.OnAgeAdvanced -= HandleAgeAdvanced;
            if (_dynamicVisualInstance != null)
            {
                DestroyImmediate(_dynamicVisualInstance);
                _dynamicVisualInstance = null;
            }
        }

        private void AutoConfigureModelPaths()
        {
            if (_building == null) return;
            string bId = _building.CanonicalBuildingId;

            if (bId == "town_center")
            {
                age2ModelPath = "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/TownCenter_SecondAge_Level3.fbx";
            }
            else if (bId == "barracks")
            {
                age2ModelPath = "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Barracks_SecondAge_Level3.fbx";
            }
            else if (bId == "archery_range")
            {
                age2ModelPath = "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Archery_SecondAge_Level3.fbx";
            }
            else if (bId == "wall")
            {
                age2ModelPath = "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/Wall_SecondAge.fbx";
            }
            else if (bId == "wall_door" || bId == "walldoor")
            {
                age2ModelPath = "Assets/ThirdParty/Ultimate Fantasy RTS/FBX/WallTowers_Door_SecondAge.fbx";
            }
        }

        public void RefreshVisualForCurrentAge()
        {
            if (_building == null) return;

            var player = PlayerState.Get(_building.Owner) ?? PlayerState.Local;
            int playerAge = player != null ? player.Age : 1;

            if (playerAge != _currentAppliedAge && playerAge >= 2)
            {
                ApplyAgeVisual(playerAge, playEffects: false);
            }
            else
            {
                _currentAppliedAge = playerAge;
            }
        }

        private void HandleAgeAdvanced(PlayerSlot slot, int newAge)
        {
            if (_building != null && _building.Owner == slot && newAge > _currentAppliedAge)
            {
                ApplyAgeVisual(newAge, playEffects: true);
            }
        }

        public void ApplyAgeVisual(int age, bool playEffects = true)
        {
            _currentAppliedAge = age;

            // 1. If explicit GameObjects assigned in inspector
            if (age1Visual != null || age2Visual != null || age3Visual != null)
            {
                if (age1Visual != null) age1Visual.SetActive(age == 1);
                if (age2Visual != null) age2Visual.SetActive(age == 2);
                if (age3Visual != null) age3Visual.SetActive(age >= 3);
            }
            // 2. Otherwise, check for dynamic model replacement
            else if (age >= 2 && !string.IsNullOrEmpty(age2ModelPath))
            {
                SwapToAgeModel(age == 2 ? age2ModelPath : (string.IsNullOrEmpty(age3ModelPath) ? age2ModelPath : age3ModelPath));
            }

            if (playEffects && _building != null && _building.IsConstructed)
            {
                // Play celebratory transformation puff & dust
                RTSVfxUtility.SpawnPlacementDust(transform.position, 2.5f);
                RTSVfxUtility.SpawnCombatImpactFX(transform.position + Vector3.up * 2f, new Color(1f, 0.85f, 0.2f), 1.5f);
            }
        }

        private void SwapToAgeModel(string modelPath)
        {
            if (_isSwapping || string.IsNullOrEmpty(modelPath)) return;
            _isSwapping = true;

            try
            {
#if UNITY_EDITOR
                var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                if (asset != null)
                {
                    // If the asset is a full prefab with a "Visual" child, use that visual child; otherwise use the model root
                    Transform sourceVisual = asset.transform.Find("Visual");
                    GameObject sourceToInstantiate = sourceVisual != null ? sourceVisual.gameObject : asset;

                    // Deactivate existing Visual children on this building
                    for (int i = 0; i < transform.childCount; i++)
                    {
                        var child = transform.GetChild(i);
                        if (child.name.StartsWith("Visual") || (!child.name.Contains("Collider") && !child.name.Contains("Obstacle") && !child.name.Contains("HealthBar") && !child.name.Contains("SelectionIndicator") && !child.name.Contains("RallyPoint")))
                        {
                            child.gameObject.SetActive(false);
                        }
                    }

                    if (_dynamicVisualInstance != null)
                    {
                        DestroyImmediate(_dynamicVisualInstance);
                        _dynamicVisualInstance = null;
                    }

                    _dynamicVisualInstance = Instantiate(sourceToInstantiate, transform);
                    _dynamicVisualInstance.transform.localPosition = Vector3.zero;
                    _dynamicVisualInstance.transform.localRotation = Quaternion.identity;
                    _dynamicVisualInstance.name = $"Visual_Age_{_currentAppliedAge}";
                    _dynamicVisualInstance.SetActive(true);

                    // Strictly strip ALL extraneous gameplay components (Colliders, Obstacles, MonoBehaviours) from the visual instance
                    var components = _dynamicVisualInstance.GetComponentsInChildren<Component>(true);
                    for (int i = 0; i < components.Length; i++)
                    {
                        var comp = components[i];
                        if (comp == null) continue;
                        if (comp is Transform || comp is MeshFilter || comp is MeshRenderer || comp is SkinnedMeshRenderer || comp is Animation || comp is Animator)
                        {
                            continue;
                        }
                        DestroyImmediate(comp);
                    }
                }
#endif
            }
            finally
            {
                _isSwapping = false;
            }
        }
    }
}
