using System.Collections.Generic;
using System.IO;
using Emberfront.AI.Validation;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using UnityEngine;

namespace Emberfront.Tests.EditMode.AI
{
    /// <summary>Tiny EditMode world for AI plan tests: P1 state, tech manager, a few buildings and units.</summary>
    internal sealed class AiTestWorld
    {
        readonly List<GameObject> _spawned = new List<GameObject>();
        public PlayerState Player;

        public static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

        public static string ReadRepoFile(string relativePath) => File.ReadAllText(Path.Combine(ProjectRoot, relativePath));

        public void SetUp(ResourceBag resources, int pop = 0, int cap = 20)
        {
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();

            var playerGo = new GameObject("AiTest_PlayerState");
            _spawned.Add(playerGo);
            Player = playerGo.AddComponent<PlayerState>();
            Player.ResetForTest(resources, pop, cap);

            var tmGo = new GameObject("AiTest_TechManager");
            _spawned.Add(tmGo);
            tmGo.AddComponent<TechManager>().ResetForTest(PlayerSlot.P1);
        }

        public void TearDown()
        {
            foreach (var go in _spawned) if (go != null) Object.DestroyImmediate(go);
            _spawned.Clear();
        }

        public Building AddBuilding(string defId, PlayerSlot owner = PlayerSlot.P1, bool constructed = true)
        {
            var go = new GameObject("AiTest_" + defId);
            _spawned.Add(go);
            go.AddComponent<BoxCollider>();
            var b = go.AddComponent<Building>();
            b.SetOwner(owner);
            b.Initialize(defId, defId, 1000, new Vector2Int(4, 4));
            b.SetConstructionProgress(constructed ? 1f : 0f);
            return b;
        }

        public Unit AddUnit(string defId, UnitRole role, PlayerSlot owner = PlayerSlot.P1)
        {
            var go = new GameObject("AiTest_" + defId);
            _spawned.Add(go);
            var u = go.AddComponent<Unit>();
            u.Initialize(defId, defId, role, 50, 5, 3f, owner);
            return u;
        }

        public static ActionPlan Plan(params AiAction[] actions) =>
            new ActionPlan { summary = "test plan", confidence = 0.5, actions = new List<AiAction>(actions) };

        public static AiAction Train(string unit, int? count = 1) =>
            new AiAction { action_type = AiActionTypes.TrainUnit, unit_type = unit, count = count, reason = "test" };
    }
}
