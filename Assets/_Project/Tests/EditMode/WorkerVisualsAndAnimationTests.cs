using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEditor;
using UnityEditor.Animations;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class WorkerVisualsAndAnimationTests
    {
        private const string WorkerPrefabPath = "Assets/_Project/Prefabs/Units/P_Unit_Worker.prefab";
        private const string PeasantMalePrefabPath = "Assets/_Project/Prefabs/Units/Peasants/P_Unit_PeasantMale.prefab";
        private const string PeasantFemalePrefabPath = "Assets/_Project/Prefabs/Units/Peasants/P_Unit_PeasantFemale.prefab";
        private const string WorkerControllerPath = "Assets/_Project/Art/Animations/Controllers/AC_Unit_Peasant_Worker.controller";

        [Test]
        public void WorkerPrefab_ExistsAndHasAllRequiredComponents()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorkerPrefabPath);
            Assert.IsNotNull(prefab, $"Worker prefab not found at {WorkerPrefabPath}");

            // Verify Components
            var unit = prefab.GetComponent<Unit>();
            Assert.IsNotNull(unit, "Unit component missing");
            Assert.AreEqual(UnitRole.Worker, unit.Role, "Unit role must be Worker");
            Assert.AreEqual(80, unit.MaxHp, "Worker HP should match game design (80)");

            var movement = prefab.GetComponent<UnitMovement>();
            Assert.IsNotNull(movement, "UnitMovement component missing");

            var unitAnim = prefab.GetComponent<UnitAnimator>();
            Assert.IsNotNull(unitAnim, "UnitAnimator component missing");

            var selectable = prefab.GetComponent<Selectable>();
            Assert.IsNotNull(selectable, "Selectable component missing");

            var builder = prefab.GetComponent<WorkerBuilder>();
            Assert.IsNotNull(builder, "WorkerBuilder component missing");

            var gatherer = prefab.GetComponent<Gatherer>();
            Assert.IsNotNull(gatherer, "Gatherer component missing");

            var agent = prefab.GetComponent<NavMeshAgent>();
            Assert.IsNotNull(agent, "NavMeshAgent component missing");
            Assert.AreEqual(0.35f, agent.radius, 0.05f, "NavMeshAgent radius should be ~0.35");
            Assert.AreEqual(1.8f, agent.height, 0.1f, "NavMeshAgent height should be ~1.8");

            var collider = prefab.GetComponent<CapsuleCollider>();
            Assert.IsNotNull(collider, "CapsuleCollider component missing");
            Assert.AreEqual(0.35f, collider.radius, 0.05f, "CapsuleCollider radius should be ~0.35");
            Assert.AreEqual(1.8f, collider.height, 0.1f, "CapsuleCollider height should be ~1.8");
            Assert.AreEqual(0.9f, collider.center.y, 0.1f, "CapsuleCollider center Y should be ~0.9");
        }

        [Test]
        public void WorkerPrefab_VisualHierarchy_UsesKayKitModelAndController()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorkerPrefabPath);
            Assert.IsNotNull(prefab);

            var visual = prefab.transform.Find("Visual");
            Assert.IsNotNull(visual, "Worker prefab must have a 'Visual' child GameObject");

            var animator = visual.GetComponent<Animator>();
            Assert.IsNotNull(animator, "Visual child must have an Animator component");
            Assert.IsNotNull(animator.runtimeAnimatorController, "Animator must have runtimeAnimatorController assigned");
            Assert.AreEqual("AC_Unit_Peasant_Worker", animator.runtimeAnimatorController.name, "Controller must be AC_Unit_Peasant_Worker");

            // Verify KayKit rig structure (Rig_Medium)
            var rigMedium = visual.Find("Rig_Medium");
            Assert.IsNotNull(rigMedium, "Visual must contain KayKit Rig_Medium bone hierarchy");
            Assert.IsNotNull(rigMedium.Find("root"), "Rig_Medium must contain root bone");

            // Verify textured renderers exist
            var renderers = visual.GetComponentsInChildren<SkinnedMeshRenderer>();
            Assert.IsTrue(renderers.Length > 0, "Visual must have SkinnedMeshRenderers");
            foreach (var r in renderers)
            {
                Assert.IsNotNull(r.sharedMaterial, $"Renderer {r.name} must have a sharedMaterial assigned (not missing material)");
            }
        }

        [Test]
        public void PeasantMaleAndFemale_Prefabs_UseKayKitRigAndWorkerComponents()
        {
            var malePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PeasantMalePrefabPath);
            Assert.IsNotNull(malePrefab, "P_Unit_PeasantMale not found");
            Assert.IsNotNull(malePrefab.GetComponent<WorkerBuilder>(), "P_Unit_PeasantMale must have WorkerBuilder");
            Assert.IsNotNull(malePrefab.GetComponent<Gatherer>(), "P_Unit_PeasantMale must have Gatherer");
            Assert.IsNotNull(malePrefab.transform.Find("Visual/Rig_Medium"), "P_Unit_PeasantMale must use KayKit Rig_Medium");

            var femalePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PeasantFemalePrefabPath);
            Assert.IsNotNull(femalePrefab, "P_Unit_PeasantFemale not found");
            Assert.IsNotNull(femalePrefab.GetComponent<WorkerBuilder>(), "P_Unit_PeasantFemale must have WorkerBuilder");
            Assert.IsNotNull(femalePrefab.GetComponent<Gatherer>(), "P_Unit_PeasantFemale must have Gatherer");
            Assert.IsNotNull(femalePrefab.transform.Find("Visual/Rig_Medium"), "P_Unit_PeasantFemale must use KayKit Rig_Medium");
        }

        [Test]
        public void WorkerAnimatorController_HasAllRequiredParametersAndStates()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(WorkerControllerPath);
            Assert.IsNotNull(controller, $"Worker controller not found at {WorkerControllerPath}");

            // Verify Parameters
            bool hasSpeed = false;
            bool hasIsMoving = false;
            bool hasIsWalking = false;
            bool hasWork = false;
            bool hasGathering = false;
            bool hasAttack = false;
            bool hasDie = false;
            bool hasHit = false;

            foreach (var p in controller.parameters)
            {
                if (p.name == "Speed") hasSpeed = true;
                if (p.name == "IsMoving") hasIsMoving = true;
                if (p.name == "IsWalking") hasIsWalking = true;
                if (p.name == "Work") hasWork = true;
                if (p.name == "Gathering") hasGathering = true;
                if (p.name == "Attack") hasAttack = true;
                if (p.name == "Die") hasDie = true;
                if (p.name == "Hit") hasHit = true;
            }

            Assert.IsTrue(hasSpeed, "Controller missing Speed parameter");
            Assert.IsTrue(hasIsMoving, "Controller missing IsMoving parameter");
            Assert.IsTrue(hasIsWalking, "Controller missing IsWalking parameter");
            Assert.IsTrue(hasWork, "Controller missing Work parameter");
            Assert.IsTrue(hasGathering, "Controller missing Gathering parameter");
            Assert.IsTrue(hasAttack, "Controller missing Attack parameter");
            Assert.IsTrue(hasDie, "Controller missing Die parameter");
            Assert.IsTrue(hasHit, "Controller missing Hit parameter");

            // Verify States
            var sm = controller.layers[0].stateMachine;
            bool hasIdleState = false;
            bool hasWalkState = false;
            bool hasWorkState = false;
            bool hasAttackState = false;
            bool hasDieState = false;

            foreach (var childState in sm.states)
            {
                if (childState.state.name == "Idle") hasIdleState = true;
                if (childState.state.name == "Walk") hasWalkState = true;
                if (childState.state.name == "Work") hasWorkState = true;
                if (childState.state.name == "Attack") hasAttackState = true;
                if (childState.state.name == "Die") hasDieState = true;
            }

            Assert.IsTrue(hasIdleState, "Controller missing Idle state");
            Assert.IsTrue(hasWalkState, "Controller missing Walk state");
            Assert.IsTrue(hasWorkState, "Controller missing Work state");
            Assert.IsTrue(hasAttackState, "Controller missing Attack state");
            Assert.IsTrue(hasDieState, "Controller missing Die state");
        }

        [Test]
        public void UnitAnimator_SetWorking_DrivesWorkAndGatheringParameters()
        {
            var go = new GameObject("TestWorker");
            var visual = new GameObject("Visual");
            visual.transform.SetParent(go.transform);

            var animator = visual.AddComponent<Animator>();
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(WorkerControllerPath);
            animator.runtimeAnimatorController = controller;

            var unitAnim = go.AddComponent<UnitAnimator>();

            // Test SetWorking(true)
            unitAnim.SetWorking(true);
            Assert.IsTrue(animator.GetBool("Work"), "Work bool should be true when SetWorking(true)");
            Assert.IsTrue(animator.GetBool("Gathering"), "Gathering bool should be true when SetWorking(true)");

            // Test SetWorking(false)
            unitAnim.SetWorking(false);
            Assert.IsFalse(animator.GetBool("Work"), "Work bool should be false when SetWorking(false)");
            Assert.IsFalse(animator.GetBool("Gathering"), "Gathering bool should be false when SetWorking(false)");

            Object.DestroyImmediate(go);
        }

        [Test]
        public void ProductionQueue_WorkerDefId_LoadsWorkerPrefab()
        {
            // Verify P_Unit_Worker is loadable via AssetDatabase and has Unit component
            var workerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorkerPrefabPath);
            Assert.IsNotNull(workerPrefab);
            var unit = workerPrefab.GetComponent<Unit>();
            Assert.IsNotNull(unit);
            Assert.AreEqual(UnitRole.Worker, unit.Role);
        }

        // U1: idle builders packed together; avoidance reported agent.velocity 0.5-7 m/s with zero displacement,
        // and the walk animation followed that velocity ("walking in place" for > 70 s).
        [Test]
        public void Locomotion_FollowsRealDisplacement_NotAgentVelocity()
        {
            const float dt = 1f / 60f;
            float speed = 0f;
            for (int i = 0; i < 600; i++)   // 10 s standing in a crowd: no displacement at all
            {
                speed = UnitAnimator.SmoothLocomotionSpeed(speed, Vector3.zero, dt);
            }
            Assert.IsFalse(UnitAnimator.IsLocomoting(speed, UnitAnimator.LocomotionThreshold));

            for (int i = 0; i < 30; i++)    // walking 3.5 m/s
            {
                speed = UnitAnimator.SmoothLocomotionSpeed(speed, new Vector3(3.5f * dt, 0f, 0f), dt);
            }
            Assert.IsTrue(UnitAnimator.IsLocomoting(speed, UnitAnimator.LocomotionThreshold));
            Assert.AreEqual(3.5f, speed, 0.2f);

            float jitter = 0f;               // avoidance nudges back and forth a few mm per frame
            for (int i = 0; i < 600; i++)
            {
                jitter = UnitAnimator.SmoothLocomotionSpeed(jitter, new Vector3((i % 2 == 0 ? 1f : -1f) * 0.002f, 0f, 0f), dt);
            }
            Assert.IsFalse(UnitAnimator.IsLocomoting(jitter, UnitAnimator.LocomotionThreshold));

            float warped = UnitAnimator.SmoothLocomotionSpeed(0f, new Vector3(30f, 0f, 0f), dt);
            Assert.AreEqual(0f, warped, 1e-4f, "a warp/teleport is not walking");

            float falling = UnitAnimator.SmoothLocomotionSpeed(0f, new Vector3(0f, -1f, 0f), dt);
            Assert.AreEqual(0f, falling, 1e-4f, "only ground travel counts");
        }
    }
}
