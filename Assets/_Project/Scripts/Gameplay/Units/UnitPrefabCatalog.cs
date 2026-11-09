using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Unit def id → prefab, loaded from Resources/UnitPrefabCatalog. Builds need real references: ProductionQueue's
    /// AssetDatabase paths only work in the editor, so trained units were fallback capsules (and not networked) in builds.
    /// </summary>
    [CreateAssetMenu(menuName = "Emberfront/Unit Prefab Catalog")]
    public class UnitPrefabCatalog : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string id;
            public GameObject prefab;
        }

        public List<Entry> entries = new List<Entry>();

        static UnitPrefabCatalog _instance;

        public static GameObject Find(string unitDefId)
        {
            if (string.IsNullOrEmpty(unitDefId)) return null;
            if (_instance == null) _instance = Resources.Load<UnitPrefabCatalog>("UnitPrefabCatalog");
            if (_instance == null) return null;
            foreach (var e in _instance.entries)
                if (e.prefab != null && string.Equals(e.id, unitDefId, StringComparison.OrdinalIgnoreCase)) return e.prefab;
            return null;
        }
    }
}
