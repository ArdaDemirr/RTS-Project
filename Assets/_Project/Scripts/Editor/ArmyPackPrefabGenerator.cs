#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Emberfront.Core;
using Emberfront.Gameplay;

namespace Emberfront.Editor
{
    public static class ArmyPackPrefabGenerator
    {
        private const string ArmyPackModelsDir = "Assets/ThirdParty/army pack/Models/Characters";
        private const string OutputDir = "Assets/_Project/Prefabs/Final Prefabs/Units";
        private const string GreenPlasticMatPath = "Assets/ThirdParty/army pack/Core/Materials/ImphenziaPixPal_URP.mat";
        private const string MouthMatPath = "Assets/ThirdParty/army pack/Materials/SMILE.mat";
        private const string BaseColorTexPath = "Assets/ThirdParty/army pack/Core/Textures/ImphenziaPixPal_BaseColor.png";
        private const string SmileTexPath = "Assets/ThirdParty/army pack/Core/Textures/MouthShapes/SMILE.png";

        private const string MeleeControllerPath = "Assets/_Project/Art/Animations/Controllers/AC_Unit_Adventurer_Melee.controller";
        private const string RangedControllerPath = "Assets/_Project/Art/Animations/Controllers/AC_Unit_Adventurer_Ranged.controller";
        private const string HorseControllerPath = "Assets/_Project/Art/Animations/Controllers/Animals/AC_Animal_horse.controller";

        private const float UnitScale = 1.25f;

        private struct UnitDef
        {
            public string Name;
            public string UnitId;
            public string DisplayName;
            public UnitRole Role;
            public ArmorClass ArmorClass;
            public bool IsCavalry;
            public int MaxHp;
            public int AttackDamage;
            public float AttackRange;
            public float AttackCooldown;
            public float MoveSpeed;
            public string PreferredControllerPath;
        }

        [MenuItem("Emberfront/Army Pack/Generate All 9 Unit Prefabs")]
        public static void GenerateAllPrefabs()
        {
            Debug.Log("[ArmyPack] Starting generation for all 9 unit prefabs...");

            if (!Directory.Exists(OutputDir))
            {
                Directory.CreateDirectory(OutputDir);
                AssetDatabase.Refresh();
            }

            // 1. Ensure Materials & Textures from ThirdParty/army pack are perfectly initialized
            var greenMat = SetupGreenMaterial();
            var mouthMat = SetupMouthMaterial();

            if (greenMat == null || mouthMat == null)
            {
                Debug.LogError("[ArmyPack] Failed to initialize materials from ThirdParty/army pack. Aborting.");
                return;
            }

            // 2. Remap materials on FBX ModelImporters
            RemapFbxMaterials(greenMat, mouthMat);

            // 3. Define all 9 unit configurations
            var units = new UnitDef[]
            {
                new UnitDef {
                    Name = "GreenSoldier_Base",
                    UnitId = "greensoldier_base",
                    DisplayName = "Green Soldier (Base)",
                    Role = UnitRole.Melee,
                    ArmorClass = ArmorClass.Infantry,
                    IsCavalry = false,
                    MaxHp = 150,
                    AttackDamage = 10,
                    AttackRange = 1.5f,
                    AttackCooldown = 1.2f,
                    MoveSpeed = 4.0f,
                    PreferredControllerPath = MeleeControllerPath
                },
                new UnitDef {
                    Name = "GreenSoldier_Swordsman",
                    UnitId = "greensoldier_swordsman",
                    DisplayName = "Green Swordsman",
                    Role = UnitRole.Melee,
                    ArmorClass = ArmorClass.Infantry,
                    IsCavalry = false,
                    MaxHp = 180,
                    AttackDamage = 15,
                    AttackRange = 1.5f,
                    AttackCooldown = 1.2f,
                    MoveSpeed = 4.0f,
                    PreferredControllerPath = MeleeControllerPath
                },
                new UnitDef {
                    Name = "GreenSoldier_Spearman",
                    UnitId = "greensoldier_spearman",
                    DisplayName = "Green Spearman",
                    Role = UnitRole.Melee,
                    ArmorClass = ArmorClass.Infantry,
                    IsCavalry = false,
                    MaxHp = 170,
                    AttackDamage = 16,
                    AttackRange = 2.0f,
                    AttackCooldown = 1.3f,
                    MoveSpeed = 4.0f,
                    PreferredControllerPath = MeleeControllerPath
                },
                new UnitDef {
                    Name = "GreenSoldier_Rifleman",
                    UnitId = "greensoldier_rifleman",
                    DisplayName = "Green Rifleman",
                    Role = UnitRole.Ranged,
                    ArmorClass = ArmorClass.Ranged,
                    IsCavalry = false,
                    MaxHp = 140,
                    AttackDamage = 22,
                    AttackRange = 10.0f,
                    AttackCooldown = 1.8f,
                    MoveSpeed = 3.8f,
                    PreferredControllerPath = RangedControllerPath
                },
                new UnitDef {
                    Name = "GreenSoldier_Archer",
                    UnitId = "greensoldier_archer",
                    DisplayName = "Green Archer",
                    Role = UnitRole.Ranged,
                    ArmorClass = ArmorClass.Ranged,
                    IsCavalry = false,
                    MaxHp = 130,
                    AttackDamage = 18,
                    AttackRange = 8.5f,
                    AttackCooldown = 1.4f,
                    MoveSpeed = 4.0f,
                    PreferredControllerPath = RangedControllerPath
                },
                new UnitDef {
                    Name = "GreenSoldier_HorseSword",
                    UnitId = "greensoldier_horsesword",
                    DisplayName = "Green Cavalry Swordsman",
                    Role = UnitRole.Cavalry,
                    ArmorClass = ArmorClass.Cavalry,
                    IsCavalry = true,
                    MaxHp = 260,
                    AttackDamage = 20,
                    AttackRange = 1.8f,
                    AttackCooldown = 1.2f,
                    MoveSpeed = 7.5f,
                    PreferredControllerPath = HorseControllerPath
                },
                new UnitDef {
                    Name = "GreenSoldier_HorseSpear",
                    UnitId = "greensoldier_horsespear",
                    DisplayName = "Green Lancer",
                    Role = UnitRole.Cavalry,
                    ArmorClass = ArmorClass.Cavalry,
                    IsCavalry = true,
                    MaxHp = 250,
                    AttackDamage = 22,
                    AttackRange = 2.4f,
                    AttackCooldown = 1.3f,
                    MoveSpeed = 7.5f,
                    PreferredControllerPath = HorseControllerPath
                },
                new UnitDef {
                    Name = "GreenSoldier_HorseRifle",
                    UnitId = "greensoldier_horserifle",
                    DisplayName = "Green Dragoon",
                    Role = UnitRole.Cavalry,
                    ArmorClass = ArmorClass.Cavalry,
                    IsCavalry = true,
                    MaxHp = 220,
                    AttackDamage = 24,
                    AttackRange = 9.0f,
                    AttackCooldown = 1.8f,
                    MoveSpeed = 7.0f,
                    PreferredControllerPath = HorseControllerPath
                },
                new UnitDef {
                    Name = "GreenSoldier_HorseArcher",
                    UnitId = "greensoldier_horsearcher",
                    DisplayName = "Green Horse Archer",
                    Role = UnitRole.Cavalry,
                    ArmorClass = ArmorClass.Cavalry,
                    IsCavalry = true,
                    MaxHp = 200,
                    AttackDamage = 18,
                    AttackRange = 8.0f,
                    AttackCooldown = 1.4f,
                    MoveSpeed = 7.5f,
                    PreferredControllerPath = HorseControllerPath
                }
            };

            int successCount = 0;
            foreach (var def in units)
            {
                if (CreatePrefabForUnit(def, greenMat, mouthMat))
                {
                    successCount++;
                }
            }

            // 4. Apply user rendering preferences (LOD bias 3.5 & full camera edge shadows)
            ApplyUserRenderingPreferences();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"<color=green><b>[ArmyPack] Successfully built and saved {successCount}/9 unit prefabs in: {OutputDir}</b></color>");
        }

        public static void ApplyUserRenderingPreferences()
        {
            // 1. Set LOD Bias to 3.5
            QualitySettings.lodBias = 3.5f;

            // 2. Configure QualitySettings levels for full view rendering
            for (int i = 0; i < QualitySettings.count; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.lodBias = 3.5f;
                QualitySettings.shadowDistance = 200f;
                QualitySettings.shadowCascades = 4;
            }

            // 3. Configure PC_RPAsset via SerializedObject using ScriptableObject
            string[] urpPaths = new string[] { "Assets/Settings/PC_RPAsset.asset", "Assets/Settings/Mobile_RPAsset.asset" };
            foreach (var path in urpPaths)
            {
                var rpAsset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (rpAsset != null)
                {
                    SerializedObject so = new SerializedObject(rpAsset);

                    var shadowDistProp = so.FindProperty("m_ShadowDistance");
                    if (shadowDistProp != null) shadowDistProp.floatValue = 200f;

                    var cascadesProp = so.FindProperty("m_ShadowCascadeCount");
                    if (cascadesProp != null) cascadesProp.intValue = 4;

                    var shadowResProp = so.FindProperty("m_MainLightShadowmapResolution");
                    if (shadowResProp != null) shadowResProp.intValue = 4096;

                    var cascade4SplitProp = so.FindProperty("m_Cascade4Split");
                    if (cascade4SplitProp != null) cascade4SplitProp.vector3Value = new Vector3(0.067f, 0.20f, 0.467f);

                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(rpAsset);
                }
            }

            AssetDatabase.SaveAssets();
        }

        private static Material SetupGreenMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(GreenPlasticMatPath);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(BaseColorTexPath);

            if (tex == null)
            {
                Debug.LogError($"[ArmyPack] BaseColor texture not found at: {BaseColorTexPath}");
                return null;
            }

            var urpShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            if (mat == null)
            {
                mat = new Material(urpShader);
                AssetDatabase.CreateAsset(mat, GreenPlasticMatPath);
            }
            else
            {
                mat.shader = urpShader;
            }

            mat.SetTexture("_BaseMap", tex);
            mat.SetTexture("_MainTex", tex);
            mat.color = Color.white;
            mat.SetFloat("_Smoothness", 0.35f);
            mat.SetFloat("_Metallic", 0.0f);
            mat.enableInstancing = true;

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material SetupMouthMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MouthMatPath);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SmileTexPath);

            if (tex == null)
            {
                Debug.LogError($"[ArmyPack] Smile mouth texture not found at: {SmileTexPath}");
                return null;
            }

            var urpShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            if (mat == null)
            {
                mat = new Material(urpShader);
                AssetDatabase.CreateAsset(mat, MouthMatPath);
            }
            else
            {
                mat.shader = urpShader;
            }

            mat.SetTexture("_BaseMap", tex);
            mat.SetTexture("_MainTex", tex);
            mat.color = Color.white;

            // Surface: Transparent
            mat.SetFloat("_Surface", 1); // Transparent
            mat.SetFloat("_Blend", 0);   // Alpha
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.enableInstancing = true;

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void RemapFbxMaterials(Material greenMat, Material mouthMat)
        {
            var files = Directory.GetFiles(ArmyPackModelsDir, "*.fbx");
            foreach (var file in files)
            {
                string assetPath = file.Replace("\\", "/");
                var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (importer == null) continue;

                bool modified = false;
                var map = importer.GetExternalObjectMap();
                foreach (var entry in map)
                {
                    if (entry.Key.type == typeof(Material))
                    {
                        if (entry.Key.name.IndexOf("mouth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            entry.Key.name.IndexOf("smile", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            importer.AddRemap(entry.Key, mouthMat);
                            modified = true;
                        }
                        else
                        {
                            importer.AddRemap(entry.Key, greenMat);
                            modified = true;
                        }
                    }
                }

                if (modified)
                {
                    importer.SaveAndReimport();
                }
            }
        }

        private static bool CreatePrefabForUnit(UnitDef def, Material greenMat, Material mouthMat)
        {
            string fbxPath = $"{ArmyPackModelsDir}/{def.Name}.fbx";
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (modelAsset == null)
            {
                Debug.LogError($"[ArmyPack] Could not find model FBX at: {fbxPath}");
                return false;
            }

            // Load controller
            RuntimeAnimatorController controller = null;
            if (!string.IsNullOrEmpty(def.PreferredControllerPath))
            {
                controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(def.PreferredControllerPath);
            }
            if (controller == null)
            {
                controller = def.IsCavalry
                    ? AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(HorseControllerPath)
                    : AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(MeleeControllerPath);
            }

            // Create temporary root GameObject
            var root = new GameObject(def.Name);
            int unitLayer = LayerMask.NameToLayer("Unit");
            if (unitLayer != -1) root.layer = unitLayer;
            else root.layer = 7;

            // Instantiate Visual child and UNPACK it completely so transform overrides persist!
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform);
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            visual.name = "Visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = new Vector3(UnitScale, UnitScale, UnitScale);

            // Apply materials explicitly to all renderers & their material slots
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                var sharedMats = r.sharedMaterials;
                for (int m = 0; m < sharedMats.Length; m++)
                {
                    string slotName = sharedMats[m] != null ? sharedMats[m].name : "";
                    if (r.name.IndexOf("mouth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        slotName.IndexOf("mouth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        slotName.IndexOf("smile", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        sharedMats[m] = mouthMat;
                    }
                    else
                    {
                        sharedMats[m] = greenMat;
                    }
                }
                r.sharedMaterials = sharedMats;
                EditorUtility.SetDirty(r);
            }

            // Assign animator controller
            var anim = visual.GetComponentInChildren<Animator>();
            if (anim != null && controller != null)
            {
                anim.runtimeAnimatorController = controller;
                anim.Rebind();
                anim.Update(0f);
            }

            // EXACT GROUND FLUSH ALIGNMENT:
            // Infantry FBX models have hip/waist at model origin (0,0,0) and legs extending downward by 0.888m (1.11m at 1.25x scale).
            // Raising Visual Y by 1.11m brings the feet up to exactly Root local Y = 0.0000 (ground level).
            // Cavalry FBX models have hooves already at origin, so they only need +0.005m.
            float yOffset = def.IsCavalry ? 0.005f : (0.888f * UnitScale); // 1.11f for infantry
            visual.transform.localPosition = new Vector3(0, yOffset, 0);

            float totalHeight = def.IsCavalry ? (2.75f * UnitScale) : (1.85f * UnitScale);
            float colRadius = def.IsCavalry ? (0.65f * UnitScale) : (0.35f * UnitScale);
            Vector3 colCenter = new Vector3(0, totalHeight * 0.5f, 0);

            Debug.Log($"[ArmyPack] {def.Name}: Visual Y offset set to {yOffset:F4}m, Total Height={totalHeight:F3}m (Ground Flush at Y=0.0000)");

            // 1. CapsuleCollider (touches ground at Y = 0)
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = colRadius;
            col.height = totalHeight;
            col.center = colCenter;

            // 2. NavMeshAgent (baseOffset = 0 sits cleanly on ground)
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = colRadius;
            agent.height = totalHeight;
            agent.speed = def.MoveSpeed;
            agent.acceleration = def.IsCavalry ? 16f : 14f;
            agent.angularSpeed = 480f;
            agent.stoppingDistance = def.IsCavalry ? 0.35f : 0.25f;
            agent.baseOffset = 0f;

            // 3. UnitMovement
            var movement = root.AddComponent<UnitMovement>();

            // 4. UnitAnimator
            var unitAnim = root.AddComponent<UnitAnimator>();
            var animSo = new SerializedObject(unitAnim);
            var animProp = animSo.FindProperty("animator");
            if (animProp != null)
            {
                animProp.objectReferenceValue = anim;
                animSo.ApplyModifiedProperties();
            }

            // 5. Selectable
            var selectable = root.AddComponent<Selectable>();

            // 6. Unit
            var unit = root.AddComponent<Unit>();
            var unitSo = new SerializedObject(unit);
            SetProp(unitSo, "unitId", def.UnitId);
            SetProp(unitSo, "unitName", def.DisplayName);
            SetPropEnum(unitSo, "role", (int)def.Role);
            SetPropEnum(unitSo, "owner", (int)PlayerSlot.P1);
            SetProp(unitSo, "maxHp", def.MaxHp);
            SetProp(unitSo, "currentHp", def.MaxHp);
            SetProp(unitSo, "attackDamage", def.AttackDamage);
            SetProp(unitSo, "attackRange", def.AttackRange);
            SetProp(unitSo, "attackCooldown", def.AttackCooldown);
            SetProp(unitSo, "armor", def.IsCavalry ? 2 : 0);
            SetPropEnum(unitSo, "armorClass", (int)def.ArmorClass);
            SetProp(unitSo, "moveSpeed", def.MoveSpeed);

            SetPropRef(unitSo, "selectable", selectable);
            SetPropRef(unitSo, "movement", movement);
            SetPropRef(unitSo, "unitAnimator", unitAnim);
            SetPropRef(unitSo, "agent", agent);
            SetPropRef(unitSo, "unitCollider", col);
            unitSo.ApplyModifiedProperties();

            // Save Prefab Asset
            string prefabPath = $"{OutputDir}/{def.Name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            GameObject.DestroyImmediate(root);

            return true;
        }


        private static void SetProp(SerializedObject so, string name, string val)
        {
            var p = so.FindProperty(name);
            if (p != null) p.stringValue = val;
        }

        private static void SetProp(SerializedObject so, string name, int val)
        {
            var p = so.FindProperty(name);
            if (p != null) p.intValue = val;
        }

        private static void SetProp(SerializedObject so, string name, float val)
        {
            var p = so.FindProperty(name);
            if (p != null) p.floatValue = val;
        }

        private static void SetPropEnum(SerializedObject so, string name, int enumVal)
        {
            var p = so.FindProperty(name);
            if (p != null) p.enumValueIndex = enumVal;
        }

        private static void SetPropRef(SerializedObject so, string name, UnityEngine.Object obj)
        {
            var p = so.FindProperty(name);
            if (p != null) p.objectReferenceValue = obj;
        }
    }
}
#endif
