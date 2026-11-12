using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Holds portrait rig prefab, transparent mouth decal material, and phoneme textures
    /// so the 3D Tactical Advisor viewport works identically in Editor, Play Mode, and builds.
    /// </summary>
    [CreateAssetMenu(fileName = "McpPortraitCatalog", menuName = "Emberfront/UI/MCP Portrait Catalog")]
    public class McpPortraitCatalog : ScriptableObject
    {
        [Header("Default Commander Visual")]
        public GameObject defaultUnitPrefab;
        public Material mouthDecalMaterial;

        [Header("Idle & Expression Mouth Shapes")]
        public Texture2D smileTexture;
        public Texture2D grinTexture;
        public Texture2D snarlTexture;

        [Header("Speech Phoneme Viseme Textures")]
        public List<Texture2D> speechVisemeTextures = new List<Texture2D>();
    }
}
