// Owner: Can [B] / Tools
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using Emberfront.Gameplay;
using Object = UnityEngine.Object;

namespace Emberfront.Editor
{
    /// <summary>
    /// Editor automation tool to generate complete, modular RTS Unit prefabs
    /// from raw ThirdParty models (KayKit Adventurers, Skeletons, Modular Characters, Animals).
    /// Creates dedicated Animator Controllers (Melee, Ranged, Mage, Worker, Skeleton, Animals),
    /// configures NavMeshAgent, UnitMovement, UnitAnimator, Selectable, and Unit components,
    /// sets Layer 7 (Unit), centers visual meshes, and provides sample army spawning in the active scene.
    ///
    /// Run via menu: Tools -> Emberfront -> Generate RTS Unit Prefabs
    /// </summary>
    public static class RTSUnitPrefabBuilder
    {
        private const string UnitsFolder = "Assets/_Project/Prefabs/Units";
        private const string AdventurersFolder = "Assets/_Project/Prefabs/Units/Adventurers";
        private const string SkeletonsFolder = "Assets/_Project/Prefabs/Units/Skeletons";
        private const string PeasantsFolder = "Assets/_Project/Prefabs/Units/Peasants";
        private const string AnimalsFolder = "Assets/_Project/Prefabs/Units/Animals";
        private const string ControllersFolder = "Assets/_Project/Art/Animations/Controllers";
        private const string AnimalControllersFolder = "Assets/_Project/Art/Animations/Controllers/Animals";

        // Animation source packs
        private const string GeneralAnimsPath = "Assets/ThirdParty/KayKit_Character_Animations_1.1/Animations/fbx/Rig_Medium/Rig_Medium_General.fbx";
        private const string MovementBasicAnimsPath = "Assets/ThirdParty/KayKit_Character_Animations_1.1/Animations/fbx/Rig_Medium/Rig_Medium_MovementBasic.fbx";
        private const string CombatMeleeAnimsPath = "Assets/ThirdParty/KayKit_Character_Animations_1.1/Animations/fbx/Rig_Medium/Rig_Medium_CombatMelee.fbx";
        private const string CombatRangedAnimsPath = "Assets/ThirdParty/KayKit_Character_Animations_1.1/Animations/fbx/Rig_Medium/Rig_Medium_CombatRanged.fbx";
        private const string ToolsAnimsPath = "Assets/ThirdParty/KayKit_Character_Animations_1.1/Animations/fbx/Rig_Medium/Rig_Medium_Tools.fbx";
        private const string SpecialAnimsPath = "Assets/ThirdParty/KayKit_Character_Animations_1.1/Animations/fbx/Rig_Medium/Rig_Medium_Special.fbx";

        [InitializeOnLoadMethod]
        private static void OnEditorLoaded()
        {
            EditorApplication.delayCall += () =>
            {
                DebugAnimationPaths();
            };
        }

        [MenuItem("Tools/Emberfront/Debug Animation Paths", priority = 99)]
        public static void DebugAnimationPaths()
        {
            var clip = FindClipInFbx(MovementBasicAnimsPath, "Walking_A");
            if (clip != null)
            {
                var bindings = AnimationUtility.GetCurveBindings(clip);
                Debug.Log($"[DebugAnim] Walking_A has {bindings.Length} curve bindings.");
                for (int i = 0; i < Mathf.Min(8, bindings.Length); i++)
                {
                    Debug.Log($"[DebugAnim] Walking_A binding[{i}]: path='{bindings[i].path}', type={bindings[i].type.Name}, prop={bindings[i].propertyName}");
                }
            }
            else
            {
                Debug.LogWarning("[DebugAnim] Walking_A clip NOT found!");
            }

            var horseClip = FindClipInFbx("Assets/ThirdParty/Ultimate Animated Animals/FBX/Horse.fbx", "Walk");
            if (horseClip != null)
            {
                var hBindings = AnimationUtility.GetCurveBindings(horseClip);
                Debug.Log($"[DebugAnim] Horse Walk has {hBindings.Length} curve bindings.");
                for (int i = 0; i < Mathf.Min(5, hBindings.Length); i++)
                {
                    Debug.Log($"[DebugAnim] Horse binding[{i}]: path='{hBindings[i].path}', type={hBindings[i].type.Name}, prop={hBindings[i].propertyName}");
                }
            }
        }

        [MenuItem("Tools/Emberfront/Configure Animation Clip Loops", priority = 21)]
        public static void ConfigureAllAnimationClipLoops()
        {
            var fbxPaths = new List<string>
            {
                GeneralAnimsPath,
                MovementBasicAnimsPath,
                ToolsAnimsPath,
                SpecialAnimsPath
            };

            string animalsFbxDir = "Assets/ThirdParty/Ultimate Animated Animals/FBX";
            if (Directory.Exists(animalsFbxDir))
            {
                foreach (var file in Directory.GetFiles(animalsFbxDir, "*.fbx"))
                {
                    fbxPaths.Add(file.Replace("\\", "/"));
                }
            }

            foreach (var path in fbxPaths)
            {
                ConfigureFbxLooping(path);
            }

            Debug.Log($"[RTSUnitPrefabBuilder] Successfully configured continuous looping on {fbxPaths.Count} animation packs!");
        }

        private static void ConfigureFbxLooping(string fbxPath)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null) return;

            var clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
            {
                clips = importer.defaultClipAnimations;
            }
            if (clips == null || clips.Length == 0) return;

            bool changed = false;
            for (int i = 0; i < clips.Length; i++)
            {
                string name = clips[i].name;
                bool shouldLoop = name.IndexOf("Idle", StringComparison.OrdinalIgnoreCase) >= 0
                               || name.IndexOf("Walk", StringComparison.OrdinalIgnoreCase) >= 0
                               || name.IndexOf("Run", StringComparison.OrdinalIgnoreCase) >= 0
                               || name.IndexOf("Gallop", StringComparison.OrdinalIgnoreCase) >= 0
                               || name.IndexOf("Work", StringComparison.OrdinalIgnoreCase) >= 0
                               || name.IndexOf("Hammer", StringComparison.OrdinalIgnoreCase) >= 0
                               || name.IndexOf("Eating", StringComparison.OrdinalIgnoreCase) >= 0;

                // Exceptions: Hit reactions or death containing idle keyword shouldn't loop
                if (name.IndexOf("Hit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Death", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    shouldLoop = false;
                }

                if (clips[i].loopTime != shouldLoop)
                {
                    clips[i].loopTime = shouldLoop;
                    clips[i].loopPose = shouldLoop;
                    changed = true;
                }
            }

            if (changed)
            {
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
        }

        [MenuItem("Tools/Emberfront/Generate RTS Unit Prefabs", priority = 22)]
        public static void GenerateAllUnitPrefabs()
        {
            EnsureLayersExist();
            EnsureFoldersExist();
            ConfigureAllAnimationClipLoops();

            int unitLayer = LayerMask.NameToLayer("Unit");
            if (unitLayer == -1) unitLayer = 7;

            // 1. Build Shared Humanoid & Skeleton Animator Controllers
            var meleeController = BuildHumanoidController(
                $"{ControllersFolder}/AC_Unit_Adventurer_Melee.controller",
                idlePattern: "Idle_A",
                walkPattern: "Walking_A",
                runPattern: "Running_A",
                attackFbx: CombatMeleeAnimsPath,
                attackPattern: "Melee_1H_Attack_Chop",
                workPattern: "Work_A"
            );

            var rangedController = BuildHumanoidController(
                $"{ControllersFolder}/AC_Unit_Adventurer_Ranged.controller",
                idlePattern: "Idle_A",
                walkPattern: "Walking_A",
                runPattern: "Running_A",
                attackFbx: CombatRangedAnimsPath,
                attackPattern: "Ranged_Bow_Release",
                workPattern: null
            );

            var mageController = BuildHumanoidController(
                $"{ControllersFolder}/AC_Unit_Adventurer_Mage.controller",
                idlePattern: "Idle_B",
                walkPattern: "Walking_B",
                runPattern: "Running_A",
                attackFbx: CombatRangedAnimsPath,
                attackPattern: "Ranged_Magic_Spellcasting",
                workPattern: null
            );

            var workerController = BuildHumanoidController(
                $"{ControllersFolder}/AC_Unit_Peasant_Worker.controller",
                idlePattern: "Idle_A",
                walkPattern: "Walking_A",
                runPattern: "Running_A",
                attackFbx: CombatMeleeAnimsPath,
                attackPattern: "Melee_1H_Attack_Chop",
                workPattern: "Hammering"
            );

            var skeletonController = BuildSkeletonController(
                $"{ControllersFolder}/AC_Unit_Skeleton.controller"
            );

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 2. Generate KayKit Adventurers (6)
            GenerateAdventurers(unitLayer, meleeController, rangedController, mageController, workerController);

            // 3. Generate Skeletons (4)
            GenerateSkeletons(unitLayer, skeletonController, mageController);

            // 4. Generate Modular Peasants & Rangers (4)
            GeneratePeasantsAndRangers(unitLayer, workerController, rangedController);

            // 5. Generate Animals (12)
            GenerateAnimals(unitLayer);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[RTSUnitPrefabBuilder] Successfully created 26 fully functional RTS unit prefabs in Assets/_Project/Prefabs/Units/!");
        }

        // ──────────────────────────────────────────────────────────────────────
        // 1. Adventurers Generator
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateAdventurers(int unitLayer, RuntimeAnimatorController melee, RuntimeAnimatorController ranged, RuntimeAnimatorController mage, RuntimeAnimatorController worker = null)
        {
            string baseFbx = "Assets/ThirdParty/KayKit_Adventurers_2.0_FREE/Characters/fbx";

            // Barbarian (Melee Tank)
            CreateUnitPrefab(
                "barbarian", "Barbarian", UnitRole.Melee,
                $"{baseFbx}/Barbarian.fbx",
                $"{AdventurersFolder}/P_Unit_Barbarian.prefab",
                melee, unitLayer, hp: 160, attackDamage: 18, speed: 4.5f, scaleFactor: 1.0f,
                colliderRadius: 0.45f, colliderHeight: 2.0f
            );

            // Knight (Heavy Melee)
            CreateUnitPrefab(
                "knight", "Knight", UnitRole.Melee,
                $"{baseFbx}/Knight.fbx",
                $"{AdventurersFolder}/P_Unit_Knight.prefab",
                melee, unitLayer, hp: 200, attackDamage: 15, speed: 4.0f, scaleFactor: 1.0f,
                colliderRadius: 0.42f, colliderHeight: 1.9f
            );

            // Mage (Ranged Magic)
            CreateUnitPrefab(
                "mage", "Mage", UnitRole.Mage,
                $"{baseFbx}/Mage.fbx",
                $"{AdventurersFolder}/P_Unit_Mage.prefab",
                mage, unitLayer, hp: 80, attackDamage: 24, speed: 4.2f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            // Ranger (Archer)
            CreateUnitPrefab(
                "ranger", "Ranger", UnitRole.Ranged,
                $"{baseFbx}/Ranger.fbx",
                $"{AdventurersFolder}/P_Unit_Ranger.prefab",
                ranged, unitLayer, hp: 100, attackDamage: 14, speed: 4.8f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            // Rogue (Fast Melee)
            CreateUnitPrefab(
                "rogue", "Rogue", UnitRole.Melee,
                $"{baseFbx}/Rogue.fbx",
                $"{AdventurersFolder}/P_Unit_Rogue.prefab",
                melee, unitLayer, hp: 110, attackDamage: 20, speed: 5.5f, scaleFactor: 1.0f,
                colliderRadius: 0.32f, colliderHeight: 1.75f
            );

            // Rogue Hooded (Builder / Worker)
            CreateUnitPrefab(
                "rogue_hooded", "Rogue (Hooded)", UnitRole.Worker,
                $"{baseFbx}/Rogue_Hooded.fbx",
                $"{AdventurersFolder}/P_Unit_RogueHooded.prefab",
                worker ?? melee, unitLayer, hp: 110, attackDamage: 20, speed: 5.5f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );
        }

        // ──────────────────────────────────────────────────────────────────────
        // 2. Skeletons Generator
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateSkeletons(int unitLayer, RuntimeAnimatorController skeletonCtrl, RuntimeAnimatorController mageCtrl)
        {
            string baseFbx = "Assets/ThirdParty/KayKit_Skeletons_1.1_FREE/characters/fbx";

            CreateUnitPrefab(
                "skeleton_warrior", "Skeleton Warrior", UnitRole.Melee,
                $"{baseFbx}/Skeleton_Warrior.fbx",
                $"{SkeletonsFolder}/P_Unit_SkeletonWarrior.prefab",
                skeletonCtrl, unitLayer, hp: 90, attackDamage: 12, speed: 4.0f, scaleFactor: 1.0f,
                colliderRadius: 0.38f, colliderHeight: 1.85f
            );

            CreateUnitPrefab(
                "skeleton_mage", "Skeleton Mage", UnitRole.Mage,
                $"{baseFbx}/Skeleton_Mage.fbx",
                $"{SkeletonsFolder}/P_Unit_SkeletonMage.prefab",
                mageCtrl, unitLayer, hp: 70, attackDamage: 20, speed: 3.8f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            CreateUnitPrefab(
                "skeleton_minion", "Skeleton Minion", UnitRole.Melee,
                $"{baseFbx}/Skeleton_Minion.fbx",
                $"{SkeletonsFolder}/P_Unit_SkeletonMinion.prefab",
                skeletonCtrl, unitLayer, hp: 60, attackDamage: 8, speed: 4.2f, scaleFactor: 0.8f,
                colliderRadius: 0.28f, colliderHeight: 1.35f
            );

            CreateUnitPrefab(
                "skeleton_rogue", "Skeleton Rogue", UnitRole.Melee,
                $"{baseFbx}/Skeleton_Rogue.fbx",
                $"{SkeletonsFolder}/P_Unit_SkeletonRogue.prefab",
                skeletonCtrl, unitLayer, hp: 85, attackDamage: 16, speed: 5.0f, scaleFactor: 1.0f,
                colliderRadius: 0.32f, colliderHeight: 1.75f
            );
        }

        // ──────────────────────────────────────────────────────────────────────
        // 3. Workers & Peasants Generator (KayKit Textured & Animated)
        // ──────────────────────────────────────────────────────────────────────
        [MenuItem("Tools/Emberfront/Generate Worker Prefab", priority = 15)]
        public static void GenerateWorkerPrefabOnly()
        {
            EnsureFolder(UnitsFolder);
            EnsureFolder(PeasantsFolder);
            EnsureFolder(ControllersFolder);

            int unitLayer = LayerMask.NameToLayer("Unit");
            if (unitLayer == -1) unitLayer = 7;

            var workerController = BuildHumanoidController(
                $"{ControllersFolder}/AC_Unit_Peasant_Worker.controller",
                idlePattern: "Idle_A",
                walkPattern: "Walking_A",
                runPattern: "Running_A",
                attackFbx: CombatMeleeAnimsPath,
                attackPattern: "Melee_1H_Attack_Chop",
                workPattern: "Hammering"
            );

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string kaykitFbx = "Assets/ThirdParty/KayKit_Adventurers_2.0_FREE/Characters/fbx";

            // 1. Dedicated Worker Prefab
            CreateUnitPrefab(
                "worker", "Worker", UnitRole.Worker,
                $"{kaykitFbx}/Rogue_Hooded.fbx",
                $"{UnitsFolder}/P_Unit_Worker.prefab",
                workerController, unitLayer, hp: 80, attackDamage: 6, speed: 4.2f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            // 2. Peasant Male
            CreateUnitPrefab(
                "peasant_male", "Worker (Male)", UnitRole.Worker,
                $"{kaykitFbx}/Rogue_Hooded.fbx",
                $"{PeasantsFolder}/P_Unit_PeasantMale.prefab",
                workerController, unitLayer, hp: 80, attackDamage: 6, speed: 4.2f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            // 3. Peasant Female
            CreateUnitPrefab(
                "peasant_female", "Worker (Female)", UnitRole.Worker,
                $"{kaykitFbx}/Rogue.fbx",
                $"{PeasantsFolder}/P_Unit_PeasantFemale.prefab",
                workerController, unitLayer, hp: 80, attackDamage: 6, speed: 4.2f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[RTSUnitPrefabBuilder] Successfully created and refreshed textured KayKit Worker/Peasant prefabs!");
        }

        private static void GeneratePeasantsAndRangers(int unitLayer, RuntimeAnimatorController workerCtrl, RuntimeAnimatorController rangedCtrl)
        {
            string kaykitFbx = "Assets/ThirdParty/KayKit_Adventurers_2.0_FREE/Characters/fbx";

            // Dedicated Worker Prefab
            CreateUnitPrefab(
                "worker", "Worker", UnitRole.Worker,
                $"{kaykitFbx}/Rogue_Hooded.fbx",
                $"{UnitsFolder}/P_Unit_Worker.prefab",
                workerCtrl, unitLayer, hp: 80, attackDamage: 6, speed: 4.2f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            // Peasant Male
            CreateUnitPrefab(
                "peasant_male", "Worker (Male)", UnitRole.Worker,
                $"{kaykitFbx}/Rogue_Hooded.fbx",
                $"{PeasantsFolder}/P_Unit_PeasantMale.prefab",
                workerCtrl, unitLayer, hp: 80, attackDamage: 6, speed: 4.2f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            // Peasant Female
            CreateUnitPrefab(
                "peasant_female", "Worker (Female)", UnitRole.Worker,
                $"{kaykitFbx}/Rogue.fbx",
                $"{PeasantsFolder}/P_Unit_PeasantFemale.prefab",
                workerCtrl, unitLayer, hp: 80, attackDamage: 6, speed: 4.2f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            // Ranger Male
            CreateUnitPrefab(
                "ranger_male", "City Guard (Male)", UnitRole.Ranged,
                $"{kaykitFbx}/Ranger.fbx",
                $"{PeasantsFolder}/P_Unit_RangerMale.prefab",
                rangedCtrl, unitLayer, hp: 120, attackDamage: 12, speed: 4.6f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );

            // Ranger Female
            CreateUnitPrefab(
                "ranger_female", "City Guard (Female)", UnitRole.Ranged,
                $"{kaykitFbx}/Ranger.fbx",
                $"{PeasantsFolder}/P_Unit_RangerFemale.prefab",
                rangedCtrl, unitLayer, hp: 120, attackDamage: 12, speed: 4.6f, scaleFactor: 1.0f,
                colliderRadius: 0.35f, colliderHeight: 1.8f
            );
        }

        // ──────────────────────────────────────────────────────────────────────
        // 4. Animals Generator (12 Animals)
        // ──────────────────────────────────────────────────────────────────────
        private static void GenerateAnimals(int unitLayer)
        {
            string baseFbx = "Assets/ThirdParty/Ultimate Animated Animals/FBX";

            var animalSpecs = new (string id, string name, string fbx, UnitRole role, int hp, int dmg, float spd, float rad, float hgt)[]
            {
                ("horse", "Horse", "Horse.fbx", UnitRole.Cavalry, 180, 8, 8.0f, 0.70f, 1.85f),
                ("horse_white", "Royal Steed", "Horse_White.fbx", UnitRole.Cavalry, 220, 10, 8.5f, 0.75f, 1.95f),
                ("bull", "War Bull", "Bull.fbx", UnitRole.Beast, 250, 22, 4.5f, 0.80f, 1.60f),
                ("cow", "Cow", "Cow.fbx", UnitRole.Beast, 140, 4, 3.5f, 0.70f, 1.45f),
                ("stag", "Great Horned Stag", "Stag.fbx", UnitRole.Beast, 130, 14, 7.2f, 0.55f, 1.70f),
                ("deer", "Forest Deer", "Deer.fbx", UnitRole.Beast, 65, 4, 7.0f, 0.45f, 1.40f),
                ("donkey", "Pack Donkey", "Donkey.fbx", UnitRole.Beast, 120, 6, 4.5f, 0.50f, 1.30f),
                ("alpaca", "Alpaca", "Alpaca.fbx", UnitRole.Beast, 85, 5, 5.0f, 0.45f, 1.35f),
                ("wolf", "Dire Wolf", "Wolf.fbx", UnitRole.Beast, 90, 15, 6.5f, 0.40f, 0.95f),
                ("husky", "Scout Dog", "Husky.fbx", UnitRole.Beast, 75, 10, 6.2f, 0.35f, 0.80f),
                ("shibainu", "Loyal Shiba", "ShibaInu.fbx", UnitRole.Beast, 60, 9, 6.0f, 0.28f, 0.65f),
                ("fox", "Red Fox", "Fox.fbx", UnitRole.Beast, 45, 6, 6.0f, 0.22f, 0.55f),
            };

            foreach (var a in animalSpecs)
            {
                string fullFbx = $"{baseFbx}/{a.fbx}";
                BuildAnimalController(
                    $"{AnimalControllersFolder}/AC_Animal_{a.id}.controller",
                    fullFbx
                );
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            foreach (var a in animalSpecs)
            {
                string fullFbx = $"{baseFbx}/{a.fbx}";
                var animalCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimalControllersFolder}/AC_Animal_{a.id}.controller");

                CreateUnitPrefab(
                    a.id, a.name, a.role,
                    fullFbx,
                    $"{AnimalsFolder}/P_Unit_Animal_{a.id}.prefab",
                    animalCtrl, unitLayer,
                    hp: a.hp, attackDamage: a.dmg, speed: a.spd,
                    scaleFactor: 1.0f,
                    colliderRadius: a.rad, colliderHeight: a.hgt
                );
            }
        }

        // ──────────────────────────────────────────────────────────────────────
        // Prefab Construction Core
        // ──────────────────────────────────────────────────────────────────────
        private static void CreateUnitPrefab(
            string unitId,
            string unitName,
            UnitRole role,
            string fbxPath,
            string targetPrefabPath,
            RuntimeAnimatorController controller,
            int unitLayer,
            int hp,
            int attackDamage,
            float speed,
            float scaleFactor = 1.0f,
            float colliderRadius = 0.35f,
            float colliderHeight = 1.8f)
        {
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (modelAsset == null)
            {
                Debug.LogWarning($"[RTSUnitPrefabBuilder] Unit model not found at: {fbxPath}");
                return;
            }

            string prefabName = Path.GetFileNameWithoutExtension(targetPrefabPath);
            var rootGo = new GameObject(prefabName);
            rootGo.layer = unitLayer;

            // 1. Visual Hierarchy
            var visualGo = Object.Instantiate(modelAsset, rootGo.transform);
            visualGo.name = "Visual";
            visualGo.transform.localPosition = Vector3.zero;
            visualGo.transform.localRotation = Quaternion.identity;
            visualGo.transform.localScale = Vector3.one * scaleFactor;

            if (PrefabUtility.IsPartOfAnyPrefab(visualGo))
            {
                PrefabUtility.UnpackPrefabInstance(visualGo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            // Strip nested colliders from visual child (we manage collider on root)
            foreach (var c in visualGo.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
            }

            SetLayerRecursively(visualGo, unitLayer);

            // 2. Animator Component (placed directly on visualGo so generic animation curve paths match bone hierarchy)
            var animator = visualGo.GetComponent<Animator>();
            if (animator == null)
            {
                animator = visualGo.AddComponent<Animator>();
            }
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var soAnim = new SerializedObject(animator);
            var propCtrl = soAnim.FindProperty("m_Controller");
            if (propCtrl != null && controller != null)
            {
                propCtrl.objectReferenceValue = controller;
                soAnim.ApplyModifiedPropertiesWithoutUndo();
            }

            // 3. CapsuleCollider
            var col = rootGo.AddComponent<CapsuleCollider>();
            col.radius = colliderRadius;
            col.height = colliderHeight;
            col.center = new Vector3(0, colliderHeight * 0.5f, 0);

            // 4. NavMeshAgent
            var agent = rootGo.AddComponent<NavMeshAgent>();
            agent.radius = colliderRadius;
            agent.height = colliderHeight;
            agent.speed = speed;
            agent.acceleration = 14f;
            agent.angularSpeed = 480f;
            agent.stoppingDistance = 0.25f;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            // 5. UnitMovement
            var movement = rootGo.AddComponent<UnitMovement>();

            // 6. UnitAnimator
            var unitAnim = rootGo.AddComponent<UnitAnimator>();
            var soUnitAnim = new SerializedObject(unitAnim);
            var animProp = soUnitAnim.FindProperty("animator");
            if (animProp != null)
            {
                animProp.objectReferenceValue = animator;
                soUnitAnim.ApplyModifiedPropertiesWithoutUndo();
            }

            // 7. Selectable
            var selectable = rootGo.AddComponent<Selectable>();

            // 8. Unit
            var unitComp = rootGo.GetComponent<Unit>() ?? rootGo.AddComponent<Unit>();
            unitComp.Initialize(unitId, unitName, role, hp, attackDamage, speed);

            // 9. Worker Components (WorkerBuilder & Gatherer)
            if (role == UnitRole.Worker)
            {
                if (rootGo.GetComponent<WorkerBuilder>() == null)
                {
                    rootGo.AddComponent<WorkerBuilder>();
                }
                if (rootGo.GetComponent<Gatherer>() == null)
                {
                    rootGo.AddComponent<Gatherer>();
                }
            }

            var soUnit = new SerializedObject(unitComp);
            var propSel = soUnit.FindProperty("selectable");
            if (propSel != null) propSel.objectReferenceValue = selectable;
            var propMov = soUnit.FindProperty("movement");
            if (propMov != null) propMov.objectReferenceValue = movement;
            var propUnitAnim = soUnit.FindProperty("unitAnimator");
            if (propUnitAnim != null) propUnitAnim.objectReferenceValue = unitAnim;
            var propAgent = soUnit.FindProperty("agent");
            if (propAgent != null) propAgent.objectReferenceValue = agent;
            var propCol = soUnit.FindProperty("unitCollider");
            if (propCol != null) propCol.objectReferenceValue = col;
            soUnit.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(rootGo, targetPrefabPath);
            Object.DestroyImmediate(rootGo);

            Debug.Log($"[RTSUnitPrefabBuilder] Created RTS Unit Prefab: {targetPrefabPath}");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Animator Controller Builders
        // ──────────────────────────────────────────────────────────────────────
        private static RuntimeAnimatorController BuildHumanoidController(
            string controllerPath,
            string idlePattern,
            string walkPattern,
            string runPattern,
            string attackFbx,
            string attackPattern,
            string workPattern)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            }
            else
            {
                while (controller.parameters.Length > 0)
                {
                    controller.RemoveParameter(0);
                }
                while (controller.layers.Length > 0)
                {
                    controller.RemoveLayer(0);
                }
                controller.AddLayer("Base Layer");
            }

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsWalking", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Work", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Gathering", AnimatorControllerParameterType.Bool);

            var rootSm = controller.layers[0].stateMachine;

            var idleClip = FindClipInFbx(GeneralAnimsPath, idlePattern);
            var walkClip = FindClipInFbx(MovementBasicAnimsPath, walkPattern);
            var runClip = FindClipInFbx(MovementBasicAnimsPath, runPattern);
            var attackClip = !string.IsNullOrEmpty(attackFbx) ? FindClipInFbx(attackFbx, attackPattern) : null;
            var dieClip = FindClipInFbx(GeneralAnimsPath, "Death_A");
            var hitClip = FindClipInFbx(GeneralAnimsPath, "Hit_A");
            var workClip = !string.IsNullOrEmpty(workPattern) ? FindClipInFbx(ToolsAnimsPath, workPattern) : null;

            SetupLocomotionStateMachine(rootSm, idleClip, walkClip, runClip, attackClip, dieClip, hitClip, workClip);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static RuntimeAnimatorController BuildSkeletonController(string controllerPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (existing != null)
            {
                AssetDatabase.DeleteAsset(controllerPath);
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsWalking", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Work", AnimatorControllerParameterType.Bool);

            var rootSm = controller.layers[0].stateMachine;

            var idleClip = FindClipInFbx(SpecialAnimsPath, "Skeletons_Idle") ?? FindClipInFbx(GeneralAnimsPath, "Idle_A");
            var walkClip = FindClipInFbx(SpecialAnimsPath, "Skeletons_Walking") ?? FindClipInFbx(MovementBasicAnimsPath, "Walking_A");
            var runClip = walkClip;
            var attackClip = FindClipInFbx(CombatMeleeAnimsPath, "Melee_1H_Attack_Slice_Horizontal");
            var dieClip = FindClipInFbx(SpecialAnimsPath, "Skeletons_Death") ?? FindClipInFbx(GeneralAnimsPath, "Death_A");
            var hitClip = FindClipInFbx(GeneralAnimsPath, "Hit_A");

            SetupLocomotionStateMachine(rootSm, idleClip, walkClip, runClip, attackClip, dieClip, hitClip, null);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static RuntimeAnimatorController BuildAnimalController(string controllerPath, string animalFbxPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (existing != null)
            {
                AssetDatabase.DeleteAsset(controllerPath);
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsWalking", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Work", AnimatorControllerParameterType.Bool);

            var rootSm = controller.layers[0].stateMachine;

            var idleClip = FindClipInFbx(animalFbxPath, "Idle");
            var walkClip = FindClipInFbx(animalFbxPath, "Walk");
            var runClip = FindClipInFbx(animalFbxPath, "Gallop") ?? walkClip;
            var attackClip = FindClipInFbx(animalFbxPath, "Attack_Headbutt") ?? FindClipInFbx(animalFbxPath, "Attack");
            var dieClip = FindClipInFbx(animalFbxPath, "Death");
            var hitClip = FindClipInFbx(animalFbxPath, "Idle_HitReact_Left") ?? FindClipInFbx(animalFbxPath, "Idle_HitReact_Right");

            SetupLocomotionStateMachine(rootSm, idleClip, walkClip, runClip, attackClip, dieClip, hitClip, null);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void SetupLocomotionStateMachine(
            AnimatorStateMachine sm,
            AnimationClip idleClip,
            AnimationClip walkClip,
            AnimationClip runClip,
            AnimationClip attackClip,
            AnimationClip dieClip,
            AnimationClip hitClip,
            AnimationClip workClip)
        {
            var idleState = sm.AddState("Idle");
            idleState.motion = idleClip;

            var walkState = sm.AddState("Walk");
            walkState.motion = walkClip ?? idleClip;

            var runState = sm.AddState("Run");
            runState.motion = runClip ?? walkState.motion;

            // Idle -> Walk
            var toWalk = idleState.AddTransition(walkState);
            toWalk.hasExitTime = false;
            toWalk.duration = 0.15f;
            toWalk.AddCondition(AnimatorConditionMode.If, 0, "IsMoving");

            var toWalkWalking = idleState.AddTransition(walkState);
            toWalkWalking.hasExitTime = false;
            toWalkWalking.duration = 0.15f;
            toWalkWalking.AddCondition(AnimatorConditionMode.If, 0, "IsWalking");

            // Walk -> Idle
            var toIdle = walkState.AddTransition(idleState);
            toIdle.hasExitTime = false;
            toIdle.duration = 0.15f;
            toIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsMoving");

            var toIdleWalking = walkState.AddTransition(idleState);
            toIdleWalking.hasExitTime = false;
            toIdleWalking.duration = 0.15f;
            toIdleWalking.AddCondition(AnimatorConditionMode.IfNot, 0, "IsWalking");

            // Walk -> Run
            var toRun = walkState.AddTransition(runState);
            toRun.hasExitTime = false;
            toRun.duration = 0.2f;
            toRun.AddCondition(AnimatorConditionMode.Greater, 4.5f, "Speed");

            // Run -> Walk
            var toWalkFromRun = runState.AddTransition(walkState);
            toWalkFromRun.hasExitTime = false;
            toWalkFromRun.duration = 0.2f;
            toWalkFromRun.AddCondition(AnimatorConditionMode.Less, 4.5f, "Speed");

            // Run -> Idle
            var toIdleFromRun = runState.AddTransition(idleState);
            toIdleFromRun.hasExitTime = false;
            toIdleFromRun.duration = 0.15f;
            toIdleFromRun.AddCondition(AnimatorConditionMode.IfNot, 0, "IsMoving");

            var toIdleFromRunWalking = runState.AddTransition(idleState);
            toIdleFromRunWalking.hasExitTime = false;
            toIdleFromRunWalking.duration = 0.15f;
            toIdleFromRunWalking.AddCondition(AnimatorConditionMode.IfNot, 0, "IsWalking");

            // Attack
            if (attackClip != null)
            {
                var attackState = sm.AddState("Attack");
                attackState.motion = attackClip;

                var anyToAttack = sm.AddAnyStateTransition(attackState);
                anyToAttack.hasExitTime = false;
                anyToAttack.duration = 0.1f;
                anyToAttack.AddCondition(AnimatorConditionMode.If, 0, "Attack");

                var attackToIdle = attackState.AddTransition(idleState);
                attackToIdle.hasExitTime = true;
                attackToIdle.exitTime = 0.85f;
                attackToIdle.duration = 0.15f;
            }

            // Work / Build
            if (workClip != null)
            {
                var workState = sm.AddState("Work");
                workState.motion = workClip;

                // Idle -> Work
                var idleToWork = idleState.AddTransition(workState);
                idleToWork.hasExitTime = false;
                idleToWork.duration = 0.15f;
                idleToWork.AddCondition(AnimatorConditionMode.If, 0, "Work");

                var idleToWorkGath = idleState.AddTransition(workState);
                idleToWorkGath.hasExitTime = false;
                idleToWorkGath.duration = 0.15f;
                idleToWorkGath.AddCondition(AnimatorConditionMode.If, 0, "Gathering");

                // Walk -> Work
                var walkToWork = walkState.AddTransition(workState);
                walkToWork.hasExitTime = false;
                walkToWork.duration = 0.15f;
                walkToWork.AddCondition(AnimatorConditionMode.If, 0, "Work");

                var walkToWorkGath = walkState.AddTransition(workState);
                walkToWorkGath.hasExitTime = false;
                walkToWorkGath.duration = 0.15f;
                walkToWorkGath.AddCondition(AnimatorConditionMode.If, 0, "Gathering");

                // Work -> Idle
                var workToIdle = workState.AddTransition(idleState);
                workToIdle.hasExitTime = false;
                workToIdle.duration = 0.15f;
                workToIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "Work");

                // Work -> Walk
                var workToWalk = workState.AddTransition(walkState);
                workToWalk.hasExitTime = false;
                workToWalk.duration = 0.15f;
                workToWalk.AddCondition(AnimatorConditionMode.If, 0, "IsMoving");

                var workToWalkWalking = workState.AddTransition(walkState);
                workToWalkWalking.hasExitTime = false;
                workToWalkWalking.duration = 0.15f;
                workToWalkWalking.AddCondition(AnimatorConditionMode.If, 0, "IsWalking");
            }

            // Hit Reaction
            if (hitClip != null)
            {
                var hitState = sm.AddState("Hit");
                hitState.motion = hitClip;

                var anyToHit = sm.AddAnyStateTransition(hitState);
                anyToHit.hasExitTime = false;
                anyToHit.duration = 0.05f;
                anyToHit.AddCondition(AnimatorConditionMode.If, 0, "Hit");

                var hitToIdle = hitState.AddTransition(idleState);
                hitToIdle.hasExitTime = true;
                hitToIdle.exitTime = 0.7f;
                hitToIdle.duration = 0.15f;
            }

            // Die
            if (dieClip != null)
            {
                var dieState = sm.AddState("Die");
                dieState.motion = dieClip;

                var anyToDie = sm.AddAnyStateTransition(dieState);
                anyToDie.hasExitTime = false;
                anyToDie.duration = 0.1f;
                anyToDie.AddCondition(AnimatorConditionMode.If, 0, "Die");
            }
        }

        private static AnimationClip FindClipInFbx(string fbxPath, string clipNamePattern)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            if (assets == null) return null;

            AnimationClip bestMatch = null;
            foreach (var a in assets)
            {
                if (a is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    if (string.Equals(clip.name, clipNamePattern, StringComparison.OrdinalIgnoreCase))
                    {
                        return clip;
                    }
                    if (clip.name.EndsWith("|" + clipNamePattern, StringComparison.OrdinalIgnoreCase))
                    {
                        return clip;
                    }
                    if (clip.name.IndexOf(clipNamePattern, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (bestMatch == null) bestMatch = clip;
                    }
                }
            }
            return bestMatch;
        }

        // ──────────────────────────────────────────────────────────────────────
        // 5. Scene Showcase Spawner
        // ──────────────────────────────────────────────────────────────────────
        [MenuItem("Tools/Emberfront/Spawn Test Units in Current Scene", priority = 23)]
        public static void SpawnTestUnitsInScene()
        {
            ClearExistingTestArmy();

            var armyRoot = new GameObject("TestArmy_Showcase");
            Undo.RegisterCreatedObjectUndo(armyRoot, "Spawn Test Units");

            Vector3 baseOrigin = new Vector3(50f, 0f, 30f);
            if (Terrain.activeTerrain != null)
            {
                baseOrigin.y = Terrain.activeTerrain.SampleHeight(baseOrigin);
            }

            // Find all generated unit prefabs
            var guids = AssetDatabase.FindAssets("t:Prefab P_Unit_", new[] { UnitsFolder });
            if (guids.Length == 0)
            {
                Debug.LogWarning("[RTSUnitPrefabBuilder] No unit prefabs found! Please run 'Generate RTS Unit Prefabs' first.");
                return;
            }

            int cols = 6;
            float spacingX = 2.5f;
            float spacingZ = 3.0f;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;

                int row = i / cols;
                int col = i % cols;

                Vector3 spawnPos = baseOrigin + new Vector3(col * spacingX, 0f, row * spacingZ);
                if (NavMesh.SamplePosition(spawnPos, out NavMeshHit navHit, 5.0f, NavMesh.AllAreas))
                {
                    spawnPos = navHit.position;
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, armyRoot.transform);
                instance.transform.position = spawnPos;
                instance.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // Face towards camera view

                var agent = instance.GetComponent<NavMeshAgent>();
                if (agent != null && !agent.isOnNavMesh)
                {
                    agent.Warp(spawnPos);
                }
            }

            EditorUtility.SetDirty(armyRoot);
            Debug.Log($"[RTSUnitPrefabBuilder] Spawned {guids.Length} test RTS units in active scene under 'TestArmy_Showcase'!");
        }

        [MenuItem("Tools/Emberfront/Clear Test Units from Current Scene", priority = 24)]
        public static void ClearExistingTestArmy()
        {
            var existing = GameObject.Find("TestArmy_Showcase");
            if (existing != null)
            {
                Undo.DestroyObjectImmediate(existing);
                Debug.Log("[RTSUnitPrefabBuilder] Cleared previous TestArmy_Showcase from scene.");
            }
        }

        // ──────────────────────────────────────────────────────────────────────
        // Utilities
        // ──────────────────────────────────────────────────────────────────────
        private static void CenterVisualAtOrigin(GameObject visualGo, Transform rootTransform)
        {
            var renderers = visualGo.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            Bounds rawBounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                rawBounds.Encapsulate(renderers[i].bounds);
            }

            Vector3 offset = new Vector3(
                -(rawBounds.center.x - rootTransform.position.x),
                -(rawBounds.min.y - rootTransform.position.y),
                -(rawBounds.center.z - rootTransform.position.z)
            );

            visualGo.transform.localPosition = offset;
        }

        private static void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        private static void EnsureFoldersExist()
        {
            EnsureFolder(UnitsFolder);
            EnsureFolder(AdventurersFolder);
            EnsureFolder(SkeletonsFolder);
            EnsureFolder(PeasantsFolder);
            EnsureFolder(AnimalsFolder);
            EnsureFolder(ControllersFolder);
            EnsureFolder(AnimalControllersFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string leaf = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static void EnsureLayersExist()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layersProp = tagManager.FindProperty("layers");

            SetLayerIfEmpty(layersProp, 7, "Unit");
            SetLayerIfEmpty(layersProp, 8, "Building");
            SetLayerIfEmpty(layersProp, 9, "ResourceNode");

            tagManager.ApplyModifiedProperties();
        }

        private static void SetLayerIfEmpty(SerializedProperty layersProp, int index, string layerName)
        {
            if (index < layersProp.arraySize)
            {
                var element = layersProp.GetArrayElementAtIndex(index);
                if (string.IsNullOrEmpty(element.stringValue))
                {
                    element.stringValue = layerName;
                }
            }
        }
    }
}
