using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// 3x3 zone grid over the real map bounds (+z = north, +x = east). Zone ids are the contract shared with the AI layer
    /// (ai/contracts/README.md). Bounds come from the active Terrain, else the camera controller's map bounds,
    /// else GameData map.json, else 128 m.
    /// </summary>
    public static class ZoneMap
    {
        static readonly string[] _ids =
        {
            "south_west", "south", "south_east",
            "west", "center", "east",
            "north_west", "north", "north_east"
        };
        static readonly IReadOnlyList<string> _idsView = Array.AsReadOnly(_ids);

        public static IReadOnlyList<string> Ids => _idsView;

        // Cached bounds: x/y = min corner (x, z), z/w = size (x, z)
        static bool _hasBounds;
        static Vector4 _bounds;
        static Terrain _terrain;          // non-null when the bounds came from a terrain
        static bool _hasOverride;
        static Vector4 _override;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _hasBounds = false;
            _terrain = null;
            _hasOverride = false;
            _boundsFromTerrain = false;
        }

        /// <summary>Forces known bounds (tests, tools). Call ClearOverride to go back to automatic bounds.</summary>
        public static void SetBoundsOverride(Vector2 minXZ, Vector2 sizeXZ)
        {
            _hasOverride = true;
            _override = new Vector4(minXZ.x, minXZ.y, Mathf.Max(0.001f, sizeXZ.x), Mathf.Max(0.001f, sizeXZ.y));
        }

        public static void ClearOverride()
        {
            _hasOverride = false;
            _hasBounds = false;
            _terrain = null;
        }

        /// <summary>Drops the cached bounds (next call recomputes from the scene).</summary>
        public static void Invalidate()
        {
            _hasBounds = false;
            _terrain = null;
        }

        static Vector4 Bounds()
        {
            if (_hasOverride) return _override;
            // a destroyed terrain (scene change) invalidates a terrain-based cache; Unity's == null check catches it
            if (_hasBounds && (_boundsFromTerrain ? _terrain != null : Terrain.activeTerrain == null)) return _bounds;
            _bounds = Compute(out _terrain);
            _boundsFromTerrain = _terrain != null;
            _hasBounds = true;
            return _bounds;
        }
        static bool _boundsFromTerrain;

        static Vector4 Compute(out Terrain terrain)
        {
            terrain = Terrain.activeTerrain;
            if (terrain != null && terrain.terrainData != null)
            {
                Vector3 p = terrain.transform.position, s = terrain.terrainData.size;
                if (s.x > 0.01f && s.z > 0.01f) return new Vector4(p.x, p.z, s.x, s.z);
            }
            terrain = null;

            var cam = UnityEngine.Object.FindFirstObjectByType<RTSCameraController>();
            if (cam != null)
            {
                Vector2 min = cam.MinMapBounds, max = cam.MaxMapBounds;
                if (max.x - min.x > 0.01f && max.y - min.y > 0.01f) return new Vector4(min.x, min.y, max.x - min.x, max.y - min.y);
            }

            float size = 128f;
            var asset = Resources.Load<TextAsset>("GameData/map");
            if (asset != null)
            {
                try
                {
                    var def = JsonUtility.FromJson<MapSizeDto>(asset.text);
                    if (def != null && def.size != null && def.size.Length >= 2 && def.size[0] > 0 && def.size[1] > 0)
                        return new Vector4(0f, 0f, def.size[0], def.size[1]);
                }
                catch { /* fall through to the default */ }
            }
            return new Vector4(0f, 0f, size, size);
        }

        [Serializable]
        class MapSizeDto { public int[] size; }

        /// <summary>Zone id of a world position; positions outside the map clamp to the nearest edge zone.</summary>
        public static string ZoneOf(Vector3 worldPos)
        {
            var b = Bounds();
            float u = (worldPos.x - b.x) / b.z;
            float v = (worldPos.z - b.y) / b.w;
            if (float.IsNaN(u) || float.IsNaN(v)) return _ids[4];
            int ix = Mathf.Clamp(Mathf.FloorToInt(u * 3f), 0, 2);
            int iz = Mathf.Clamp(Mathf.FloorToInt(v * 3f), 0, 2);
            return _ids[iz * 3 + ix];
        }

        /// <summary>Center of a zone on the ground (terrain height sampled when a terrain exists).</summary>
        public static bool TryGetCenter(string zoneId, out Vector3 center)
        {
            center = default;
            int idx = Array.IndexOf(_ids, zoneId);
            if (idx < 0) return false;
            var b = Bounds();
            int ix = idx % 3, iz = idx / 3;
            float x = b.x + b.z * (ix + 0.5f) / 3f;
            float z = b.y + b.w * (iz + 0.5f) / 3f;
            float y = 0f;
            if (!_hasOverride)
            {
                var t = _terrain != null ? _terrain : Terrain.activeTerrain;
                if (t != null) y = t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y;
            }
            center = new Vector3(x, y, z);
            return true;
        }
    }
}
