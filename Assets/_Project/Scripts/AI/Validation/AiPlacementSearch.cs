using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;

namespace Emberfront.AI.Validation
{
    /// <summary>
    /// Ring search for an AI BUILD spot, shared by the validator (preview) and the executor so both agree.
    /// A spot is only accepted when the whole footprint lies on ground explored by the issuer (the host rule in
    /// CommandExecutor.GroundExploredBy), is free, and (optionally) lies in the requested zone.
    /// </summary>
    public static class AiPlacementSearch
    {
        public const float MinRadius = 9f;
        public const float MaxRadius = 45f;
        public const float Step = 3f;
        public const int FootprintPadding = 2;   // keep a lane free around AI-placed buildings

        /// <summary>"center" means around the player's own town center, not the map center.</summary>
        public static bool IsBaseZone(string zone) => string.IsNullOrEmpty(zone) || string.Equals(zone, "center", StringComparison.OrdinalIgnoreCase);

        /// <summary>Search anchor: own town center for the base zone, else the zone center (falls back to the town center).</summary>
        public static bool TryGetAnchor(PlayerSlot slot, string zone, out Vector3 anchor)
        {
            var tc = AiWorldQuery.TownCenter(slot);
            if (tc != null && (IsBaseZone(zone) || ZoneMap.ZoneOf(tc.transform.position) == zone)) { anchor = tc.transform.position; return true; }
            if (!string.IsNullOrEmpty(zone) && ZoneMap.TryGetCenter(zone, out var zc)) { anchor = zc; return true; }
            if (tc != null) { anchor = tc.transform.position; return true; }
            anchor = default;
            return false;
        }

        /// <summary>True when centre, corners and edge midpoints of the footprint all pass isExplored.</summary>
        public static bool FootprintExplored(Vector3 center, Vector2 size, Quaternion rotation, Func<Vector3, bool> isExplored)
        {
            float hx = size.x * 0.5f, hz = size.y * 0.5f;
            for (int ix = -1; ix <= 1; ix++)
                for (int iz = -1; iz <= 1; iz++)
                {
                    var p = center + rotation * new Vector3(ix * hx, 0f, iz * hz);
                    if (!isExplored(p)) return false;
                }
            return true;
        }

        public static bool FootprintExploredBy(PlayerSlot slot, Vector3 center, Vector2 size, Quaternion rotation)
            => FootprintExplored(center, size, rotation, p => CommandExecutor.GroundExploredBy(slot, p));

        public static bool TryFindSpot(BuildingPlacementManager placement, PlayerSlot slot, Vector3 anchor, Vector2Int paddedSize,
                                       Vector2 realSize, Quaternion rotation, string zone, List<Vector3> usedSpots, float spacing,
                                       out Vector3 spot)
            => TryFindSpot(placement, anchor, paddedSize, realSize, rotation, zone, usedSpots, spacing,
                           p => CommandExecutor.GroundExploredBy(slot, p), out spot);

        public static bool TryFindSpot(BuildingPlacementManager placement, Vector3 anchor, Vector2Int paddedSize, Vector2 realSize,
                                       Quaternion rotation, string zone, List<Vector3> usedSpots, float spacing,
                                       Func<Vector3, bool> isExplored, out Vector3 spot)
        {
            var terrain = Terrain.activeTerrain;
            for (float r = MinRadius; r <= MaxRadius; r += Step)
            {
                int steps = Mathf.Max(8, Mathf.RoundToInt(2f * Mathf.PI * r / Step));
                for (int i = 0; i < steps; i++)
                {
                    float ang = (i * 360f / steps) * Mathf.Deg2Rad;
                    var p = anchor + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                    p.x = Mathf.Round(p.x);   // same 1 m grid snap as manual placement
                    p.z = Mathf.Round(p.z);
                    p.y = terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : anchor.y;

                    if (zone != null && ZoneMap.ZoneOf(p) != zone) continue;
                    if (TooClose(p, usedSpots, spacing)) continue;
                    if (!FootprintExplored(p, realSize, rotation, isExplored)) continue;
                    if (!placement.IsSpotFree(p, paddedSize, rotation)) continue;
                    spot = p;
                    return true;
                }
            }
            spot = default;
            return false;
        }

        static bool TooClose(Vector3 p, List<Vector3> used, float spacing)
        {
            if (used == null) return false;
            foreach (var u in used)
            {
                var d = u - p; d.y = 0f;
                if (d.sqrMagnitude < spacing * spacing) return true;
            }
            return false;
        }
    }
}
