using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Evaluates the ground surface type beneath a world position.
    /// Distinguishes between Dirt (grass/soil/sand/mud), Stone (roads/pavement/rocky terrain/stone structures),
    /// Wood (bridges/docks/wood flooring/farms), and Water (shallows/rivers/water planes).
    /// </summary>
    public static class FootstepSurfaceDetector
    {
        private static Terrain _cachedTerrain;
        private static TerrainData _cachedTerrainData;

        public static SurfaceType Detect(Vector3 worldPos)
        {
            // 1. Raycast downward from slightly above the ground to hit colliders / buildings / bridges / roads
            Vector3 rayStart = worldPos + Vector3.up * 1.5f;
            if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 4.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                var hitGo = hit.collider.gameObject;
                string nameLower = hitGo.name.ToLowerInvariant();

                // Check Water
                if (nameLower.Contains("water") || nameLower.Contains("river") || nameLower.Contains("lake") ||
                    nameLower.Contains("sea") || nameLower.Contains("ocean") || hitGo.layer == LayerMask.NameToLayer("Water"))
                {
                    return SurfaceType.Water;
                }

                // Check Wood (bridges, docks, wooden floors, farms, palisades)
                if (nameLower.Contains("wood") || nameLower.Contains("bridge") || nameLower.Contains("plank") ||
                    nameLower.Contains("dock") || nameLower.Contains("timber") || nameLower.Contains("farm") ||
                    nameLower.Contains("pier"))
                {
                    return SurfaceType.Wood;
                }

                // Check Stone (cobblestone roads, stone structures, rock terrain meshes, foundations)
                if (nameLower.Contains("stone") || nameLower.Contains("rock") || nameLower.Contains("road") ||
                    nameLower.Contains("cobble") || nameLower.Contains("pavement") || nameLower.Contains("wall") ||
                    nameLower.Contains("castle") || nameLower.Contains("barracks") || nameLower.Contains("tower") ||
                    nameLower.Contains("keep"))
                {
                    return SurfaceType.Stone;
                }

                // If hit a Unity TerrainCollider, sample the terrain splatmap layers
                if (hit.collider is TerrainCollider)
                {
                    return DetectTerrainSurface(worldPos);
                }
            }

            // Fallback: check active terrain directly
            return DetectTerrainSurface(worldPos);
        }

        private static SurfaceType DetectTerrainSurface(Vector3 worldPos)
        {
            if (_cachedTerrain == null) _cachedTerrain = Terrain.activeTerrain;
            if (_cachedTerrain == null) return SurfaceType.Dirt;

            if (_cachedTerrainData == null) _cachedTerrainData = _cachedTerrain.terrainData;
            if (_cachedTerrainData == null) return SurfaceType.Dirt;

            Vector3 terrainPos = _cachedTerrain.transform.position;
            float normX = (worldPos.x - terrainPos.x) / _cachedTerrainData.size.x;
            float normZ = (worldPos.z - terrainPos.z) / _cachedTerrainData.size.z;

            if (normX < 0f || normX > 1f || normZ < 0f || normZ > 1f) return SurfaceType.Dirt;

            int mapX = Mathf.FloorToInt(normX * _cachedTerrainData.alphamapWidth);
            int mapZ = Mathf.FloorToInt(normZ * _cachedTerrainData.alphamapHeight);

            mapX = Mathf.Clamp(mapX, 0, _cachedTerrainData.alphamapWidth - 1);
            mapZ = Mathf.Clamp(mapZ, 0, _cachedTerrainData.alphamapHeight - 1);

            float[,,] splatmap = _cachedTerrainData.GetAlphamaps(mapX, mapZ, 1, 1);
            int layerCount = _cachedTerrainData.terrainLayers != null ? _cachedTerrainData.terrainLayers.Length : 0;
            if (layerCount == 0) return SurfaceType.Dirt;

            int dominantLayer = 0;
            float maxWeight = 0f;
            for (int i = 0; i < layerCount; i++)
            {
                float weight = splatmap[0, 0, i];
                if (weight > maxWeight)
                {
                    maxWeight = weight;
                    dominantLayer = i;
                }
            }

            string layerName = _cachedTerrainData.terrainLayers[dominantLayer] != null
                ? _cachedTerrainData.terrainLayers[dominantLayer].name.ToLowerInvariant()
                : "";

            if (layerName.Contains("rock") || layerName.Contains("stone") || layerName.Contains("cobble"))
            {
                return SurfaceType.Stone;
            }

            return SurfaceType.Dirt;
        }
    }
}
