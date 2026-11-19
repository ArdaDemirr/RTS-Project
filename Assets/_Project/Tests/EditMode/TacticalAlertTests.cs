using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class TacticalAlertTests
    {
        private List<GameObject> _createdObjects;
        private TacticalAlertService _alertService;
        private MinimapUI _minimap;

        [SetUp]
        public void SetUp()
        {
            _createdObjects = new List<GameObject>();
            GameAuthority.LocalSlot = PlayerSlot.P1;

            // Setup Minimap
            var canvasGo = new GameObject("TestCanvas", typeof(Canvas));
            _createdObjects.Add(canvasGo);

            var minimapGo = new GameObject("MinimapPanel", typeof(RectTransform), typeof(MinimapUI));
            minimapGo.transform.SetParent(canvasGo.transform, false);
            _createdObjects.Add(minimapGo);

            var mapDisplayGo = new GameObject("MapDisplay", typeof(RectTransform), typeof(RawImage));
            mapDisplayGo.transform.SetParent(minimapGo.transform, false);

            _minimap = minimapGo.GetComponent<MinimapUI>();
            var fi = typeof(MinimapUI).GetField("mapDisplay", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (fi != null) fi.SetValue(_minimap, mapDisplayGo.GetComponent<RawImage>());
            _minimap.EnsureMinimapContainers();

            // Setup TacticalAlertService
            var alertGo = new GameObject("TacticalAlertService", typeof(TacticalAlertService));
            _createdObjects.Add(alertGo);
            _alertService = alertGo.GetComponent<TacticalAlertService>();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdObjects.Count; i++)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
            GameAuthority.LocalSlot = PlayerSlot.P1;
        }

        [Test]
        public void FriendlyUnit_TakingDamage_TriggersAlertAndMinimapPing()
        {
            // The EditMode scene may contain a camera that sees this position; force off-screen so the alert is not filtered
            _alertService.ViewportFilterOverride = pos => false;

            var unitGo = new GameObject("TestUnit", typeof(UnityEngine.AI.NavMeshAgent), typeof(UnitMovement), typeof(Selectable), typeof(Unit));
            _createdObjects.Add(unitGo);
            var unit = unitGo.GetComponent<Unit>();
            unit.SetOwner(PlayerSlot.P1);
            unitGo.transform.position = new Vector3(100f, 0f, 150f);

            bool alertFired = false;
            Vector3 alertPos = Vector3.zero;
            AlertType alertType = AlertType.Worker;

            void OnAlert(Vector3 pos, AlertType type)
            {
                alertFired = true;
                alertPos = pos;
                alertType = type;
            }

            TacticalAlertService.OnAlertTriggered += OnAlert;
            try
            {
                unit.TakeDamage(10);
            }
            finally
            {
                TacticalAlertService.OnAlertTriggered -= OnAlert;
            }

            Assert.IsTrue(alertFired, "TacticalAlertService.OnAlertTriggered should fire for friendly unit taking damage.");
            Assert.AreEqual(new Vector3(100f, 0f, 150f), alertPos);
            Assert.AreEqual(new Vector3(100f, 0f, 150f), _alertService.LastAlertPosition);
            Assert.AreEqual(1, _minimap.ActivePings.Count, "Minimap should have exactly 1 active ping.");
        }

        [Test]
        public void Animal_TakingDamage_DoesNotTriggerUnderAttackAlert()
        {
            var animalGo = new GameObject("TestAnimal", typeof(UnityEngine.AI.NavMeshAgent), typeof(UnitMovement), typeof(Selectable), typeof(Unit));
            _createdObjects.Add(animalGo);
            var animal = animalGo.GetComponent<Unit>();

            // Set role to Animal
            var roleField = typeof(Unit).GetField("role", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (roleField != null) roleField.SetValue(animal, UnitRole.Animal);

            bool alertFired = false;
            void OnAlert(Vector3 pos, AlertType type) => alertFired = true;

            TacticalAlertService.OnAlertTriggered += OnAlert;
            try
            {
                animal.TakeDamage(10);
            }
            finally
            {
                TacticalAlertService.OnAlertTriggered -= OnAlert;
            }

            Assert.IsFalse(alertFired, "Hunting an animal must not trigger an Under Attack alert.");
            Assert.AreEqual(0, _minimap.ActivePings.Count, "Minimap should have 0 active pings for animal hunting.");
        }

        [Test]
        public void EnemyUnit_TakingDamage_DoesNotTriggerAlertForLocalPlayer()
        {
            var enemyGo = new GameObject("EnemyUnit", typeof(UnityEngine.AI.NavMeshAgent), typeof(UnitMovement), typeof(Selectable), typeof(Unit));
            _createdObjects.Add(enemyGo);
            var enemy = enemyGo.GetComponent<Unit>();
            enemy.SetOwner(PlayerSlot.P2);

            bool alertFired = false;
            void OnAlert(Vector3 pos, AlertType type) => alertFired = true;

            TacticalAlertService.OnAlertTriggered += OnAlert;
            try
            {
                enemy.TakeDamage(15);
            }
            finally
            {
                TacticalAlertService.OnAlertTriggered -= OnAlert;
            }

            Assert.IsFalse(alertFired, "Enemy units taking damage must not trigger an alert for local player.");
            Assert.AreEqual(0, _minimap.ActivePings.Count);
        }

        [Test]
        public void FriendlyBuilding_TakingDamage_TriggersBuildingAlert()
        {
            _alertService.ViewportFilterOverride = pos => false;

            var bGo = new GameObject("TestBuilding", typeof(Building));
            _createdObjects.Add(bGo);
            var b = bGo.GetComponent<Building>();
            b.SetOwner(PlayerSlot.P1);
            bGo.transform.position = new Vector3(200f, 0f, 220f);

            bool alertFired = false;
            AlertType alertType = AlertType.Military;

            void OnAlert(Vector3 pos, AlertType type)
            {
                alertFired = true;
                alertType = type;
            }

            TacticalAlertService.OnAlertTriggered += OnAlert;
            try
            {
                b.TakeDamage(25);
            }
            finally
            {
                TacticalAlertService.OnAlertTriggered -= OnAlert;
            }

            Assert.IsTrue(alertFired, "Friendly building taking damage must trigger an alert.");
            Assert.AreEqual(AlertType.Building, alertType);
            Assert.AreEqual(new Vector3(200f, 0f, 220f), _alertService.LastAlertPosition);
            Assert.AreEqual(1, _minimap.ActivePings.Count);
        }

        [Test]
        public void MinimapPing_ProximityWithin18Meters_RefreshesExistingPingInsteadOfSpawningDuplicate()
        {
            Vector3 pos1 = new Vector3(100f, 0f, 100f);
            Vector3 pos2 = new Vector3(108f, 0f, 106f); // ~10m away

            _minimap.TriggerAttackPing(pos1);
            Assert.AreEqual(1, _minimap.ActivePings.Count);

            _minimap.TriggerAttackPing(pos2);
            Assert.AreEqual(1, _minimap.ActivePings.Count, "Ping close to an existing one should refresh rather than create duplicates.");

            Vector3 posFar = new Vector3(250f, 0f, 250f); // ~200m away
            _minimap.TriggerAttackPing(posFar);
            Assert.AreEqual(2, _minimap.ActivePings.Count, "Ping at a separate front must spawn a second active ping.");
        }

        [Test]
        public void ProceduralAlertClip_GeneratesValidAudioClipWithoutErrors()
        {
            AudioClip clip = _alertService.GetProceduralAlertClip();

            Assert.IsNotNull(clip, "Procedural alert clip should be created.");
            Assert.AreEqual(44100, clip.frequency);
            Assert.Greater(clip.samples, 0);

            float[] samples = new float[100];
            clip.GetData(samples, 0);

            bool hasNonZero = false;
            for (int i = 0; i < samples.Length; i++)
            {
                if (Mathf.Abs(samples[i]) > 0.001f)
                {
                    hasNonZero = true;
                    break;
                }
            }
            Assert.IsTrue(hasNonZero, "AudioClip must contain valid audio wave samples.");
        }

        [Test]
        public void JumpToLastAlert_CentersCameraOnLastAttackedLocation()
        {
            var camGo = new GameObject("CameraRig", typeof(RTSCameraController));
            _createdObjects.Add(camGo);
            var camCtrl = camGo.GetComponent<RTSCameraController>();
            camCtrl.SetPositionInstant(new Vector3(10f, 0f, 10f));

            _alertService.TriggerAlert(new Vector3(180f, 0f, 180f), AlertType.Military);
            _alertService.JumpToLastAlert();

            Assert.AreEqual(180f, camCtrl.transform.position.x, 2.0f);
            Assert.AreEqual(180f, camCtrl.transform.position.z, 2.0f);
        }

        [Test]
        public void OnScreenCombat_SuppressesAudibleAlertAndMinimapPing()
        {
            _alertService.ViewportFilterOverride = pos => true; // Simulates combat is in player's camera view

            var unitGo = new GameObject("TestUnit", typeof(UnityEngine.AI.NavMeshAgent), typeof(UnitMovement), typeof(Selectable), typeof(Unit));
            _createdObjects.Add(unitGo);
            var unit = unitGo.GetComponent<Unit>();
            unit.SetOwner(PlayerSlot.P1);
            unitGo.transform.position = new Vector3(50f, 0f, 50f);

            bool alertFired = false;
            TacticalAlertService.OnAlertTriggered += (pos, type) => alertFired = true;

            unit.TakeDamage(10);

            Assert.IsFalse(alertFired, "On-screen combat should suppress alarm horn and minimap ping.");
            Assert.AreEqual(1, _alertService.ActiveClusters.Count, "Cluster should still be tracked for awareness.");
            Assert.IsTrue(_alertService.ActiveClusters[0].Acknowledged, "On-screen cluster should immediately be marked acknowledged.");
        }

        [Test]
        public void OffScreenCombat_TriggersAlertAndMinimapPing()
        {
            _alertService.ViewportFilterOverride = pos => false; // Simulates combat is off-screen

            var unitGo = new GameObject("TestUnit", typeof(UnityEngine.AI.NavMeshAgent), typeof(UnitMovement), typeof(Selectable), typeof(Unit));
            _createdObjects.Add(unitGo);
            var unit = unitGo.GetComponent<Unit>();
            unit.SetOwner(PlayerSlot.P1);
            unitGo.transform.position = new Vector3(150f, 0f, 150f);

            bool alertFired = false;
            TacticalAlertService.OnAlertTriggered += (pos, type) => alertFired = true;

            unit.TakeDamage(10);

            Assert.IsTrue(alertFired, "Off-screen combat should alert the player.");
            Assert.AreEqual(1, _alertService.ActiveClusters.Count);
            Assert.IsFalse(_alertService.ActiveClusters[0].Acknowledged, "Off-screen combat starts unacknowledged until looked at.");
        }

        [Test]
        public void ContinuousDamage_InSameCluster_DoesNotRepeatedlyAlert()
        {
            _alertService.ViewportFilterOverride = pos => false;
            _alertService.SetTestTime(10f);

            int alertCount = 0;
            void OnAlert(Vector3 pos, AlertType type) => alertCount++;
            TacticalAlertService.OnAlertTriggered += OnAlert;

            try
            {
                // First hit at (100, 0, 100) -> Alert 1
                _alertService.TriggerAlert(new Vector3(100f, 0f, 100f), AlertType.Military);
                Assert.AreEqual(1, alertCount);

                // Continuous hits every second in the same sector (distance < clusterRadius of 25m)
                for (int sec = 1; sec <= 10; sec++)
                {
                    _alertService.SetTestTime(10f + sec);
                    _alertService.TriggerAlert(new Vector3(105f, 0f, 102f), AlertType.Military);
                }

                // Should NOT have spammed 11 alerts; ongoing combat in same cluster remains throttled!
                Assert.AreEqual(1, alertCount, "Continuous damage in the same battle sector must not re-spam alert alarms.");
            }
            finally
            {
                TacticalAlertService.OnAlertTriggered -= OnAlert;
            }
        }

        [Test]
        public void PlayerLookingAtFight_AcknowledgesCluster_AndPreventsFurtherAlerts()
        {
            _alertService.ViewportFilterOverride = pos => false;
            _alertService.SetTestTime(0f);

            int alertCount = 0;
            void OnAlert(Vector3 pos, AlertType type) => alertCount++;
            TacticalAlertService.OnAlertTriggered += OnAlert;

            try
            {
                _alertService.TriggerAlert(new Vector3(50f, 0f, 50f), AlertType.Military);
                Assert.AreEqual(1, alertCount);
                Assert.IsFalse(_alertService.ActiveClusters[0].Acknowledged);

                // Player pans camera and looks at the fight
                _alertService.ViewportFilterOverride = pos => true;
                _alertService.UpdateClusters();
                Assert.IsTrue(_alertService.ActiveClusters[0].Acknowledged, "Cluster must become acknowledged when seen on screen.");

                // Player looks away; the fight keeps going (hits every 5s keep the cluster alive, gap < clusterCooldown)
                // until t = 30s (> repeatAlertCooldown of 25s)
                _alertService.ViewportFilterOverride = pos => false;
                for (float t = 5f; t <= 30f; t += 5f)
                {
                    _alertService.SetTestTime(t);
                    _alertService.TriggerAlert(new Vector3(52f, 0f, 50f), AlertType.Military);
                }

                // Since player already acknowledged this fight, it should not sound alarm again
                Assert.AreEqual(1, alertCount, "Acknowledged combat must not re-trigger sound alerts.");
            }
            finally
            {
                TacticalAlertService.OnAlertTriggered -= OnAlert;
            }
        }

        [Test]
        public void WorkerRaid_EscalatesAlert_EvenInExistingMilitaryCluster()
        {
            _alertService.ViewportFilterOverride = pos => false;
            _alertService.SetTestTime(10f);

            int alertCount = 0;
            AlertType lastType = AlertType.Military;
            void OnAlert(Vector3 pos, AlertType type)
            {
                alertCount++;
                lastType = type;
            }
            TacticalAlertService.OnAlertTriggered += OnAlert;

            try
            {
                // Military engagement starts
                _alertService.TriggerAlert(new Vector3(100f, 0f, 100f), AlertType.Military);
                Assert.AreEqual(1, alertCount);

                // 2 seconds later, a worker is attacked in that same cluster
                _alertService.SetTestTime(12f);
                _alertService.TriggerAlert(new Vector3(105f, 0f, 100f), AlertType.Worker);

                Assert.AreEqual(2, alertCount, "Worker raid must escalate and trigger a high-priority alert even if battle already exists.");
                Assert.AreEqual(AlertType.Worker, lastType);
            }
            finally
            {
                TacticalAlertService.OnAlertTriggered -= OnAlert;
            }
        }

        [Test]
        public void DifferentFront_MoreThanClusterRadius_TriggersSeparateAlert()
        {
            _alertService.ViewportFilterOverride = pos => false;
            _alertService.SetTestTime(10f);

            int alertCount = 0;
            void OnAlert(Vector3 pos, AlertType type) => alertCount++;
            TacticalAlertService.OnAlertTriggered += OnAlert;

            try
            {
                // Battle front 1
                _alertService.TriggerAlert(new Vector3(50f, 0f, 50f), AlertType.Military);
                Assert.AreEqual(1, alertCount);

                // Battle front 2 (far away, > 25m)
                _alertService.TriggerAlert(new Vector3(150f, 0f, 150f), AlertType.Military);
                Assert.AreEqual(2, alertCount, "A separate battle front must trigger its own alert.");
                Assert.AreEqual(2, _alertService.ActiveClusters.Count);
            }
            finally
            {
                TacticalAlertService.OnAlertTriggered -= OnAlert;
            }
        }

        [Test]
        public void ExpiredCluster_AfterCooldown_TriggersNewAlert()
        {
            _alertService.ViewportFilterOverride = pos => false;
            _alertService.SetTestTime(0f);

            int alertCount = 0;
            void OnAlert(Vector3 pos, AlertType type) => alertCount++;
            TacticalAlertService.OnAlertTriggered += OnAlert;

            try
            {
                _alertService.TriggerAlert(new Vector3(50f, 0f, 50f), AlertType.Military);
                Assert.AreEqual(1, alertCount);

                // Combat ends and 15 seconds pass (> clusterCooldown of 12s)
                _alertService.SetTestTime(15f);
                _alertService.TriggerAlert(new Vector3(50f, 0f, 50f), AlertType.Military);

                Assert.AreEqual(2, alertCount, "After combat quiet cooldown expires, a new attack at that location must alert again.");
            }
            finally
            {
                TacticalAlertService.OnAlertTriggered -= OnAlert;
            }
        }
    }
}
