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

        /// <summary>True when the BUILD searches around the own base: "center"/no zone, unless the zone came from EXPAND_TERRITORY (literal map zone).</summary>
        public static bool UsesBaseZone(AiAction a) => !a.zone_literal && IsBaseZone(a.target_zone);

        public static bool TryGetAnchor(PlayerSlot slot, AiAction a, out Vector3 anchor)
        {
            if (!a.zone_literal) return TryGetAnchor(slot, a.target_zone, out anchor);
            if (!string.IsNullOrEmpty(a.target_zone) && ZoneMap.TryGetCenter(a.target_zone, out anchor)) return true;
            var tc = AiWorldQuery.TownCenter(slot);
            if (tc != null) { anchor = tc.transform.position; return true; }
            anchor = default;
            return false;
        }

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
            // anchored at a zone center: try the center itself and small rings first (a scout's explored trail can be narrower than MinRadius)
            bool atZoneCenter = zone != null && ZoneMap.TryGetCenter(zone, out var zc0)
                                && new Vector2(zc0.x - anchor.x, zc0.z - anchor.z).sqrMagnitude < 1f;
            for (float r = atZoneCenter ? 0f : MinRadius; r <= MaxRadius; r += Step)
            {
                int steps = r <= 0f ? 1 : Mathf.Max(8, Mathf.RoundToInt(2f * Mathf.PI * r / Step));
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

        /// <summary>
        /// EXPAND_TERRITORY to a concrete BUILD: building_type defaults to watch_tower; an explicit target_zone must be a real
        /// zone without enemy buildings; without one the zone nearest to the own town center (not the base zone) that is
        /// explored, enemy-free and has a free spot wins. Deterministic: same world, same answer.
        /// </summary>
        public static bool TryResolveExpansion(PlayerSlot slot, AiAction a, out AiAction resolved, out string code, out string message)
        {
            resolved = null; code = null; message = null;
            string type = string.IsNullOrEmpty(a.building_type) ? AiPlanLimits.DefaultExpandBuilding : a.building_type;
            resolved = new AiAction { action_type = AiActionTypes.Build, building_type = type, count = a.count, reason = a.reason };

            if (!string.IsNullOrEmpty(a.target_zone))
            {
                if (!AiPlanValidator.IsZone(a.target_zone)) { code = ErrorCodes.InvalidZone; message = $"unknown zone '{a.target_zone}'"; return false; }
                if (AiWorldQuery.EnemyBuildingInZone(slot, a.target_zone)) { code = ErrorCodes.InvalidTarget; message = $"{a.target_zone} holds enemy buildings"; return false; }
                resolved.target_zone = a.target_zone;
                resolved.zone_literal = true;   // "center" is the map's center zone here, never the own base
                return true;
            }

            var tc = AiWorldQuery.TownCenter(slot);
            var origin = tc != null ? tc.transform.position : Vector3.zero;
            string baseZone = tc != null ? ZoneMap.ZoneOf(origin) : null;
            var candidates = new List<(float d, string zone)>();
            foreach (var z in ZoneMap.Ids)
            {
                if (z == baseZone) continue;
                if (!ZoneMap.TryGetCenter(z, out var zc)) continue;
                if (!CommandExecutor.GroundExploredBy(slot, zc)) continue;
                if (AiWorldQuery.EnemyBuildingInZone(slot, z)) continue;
                candidates.Add(((zc - origin).sqrMagnitude, z));
            }
            candidates.Sort((x, y) => x.d != y.d ? x.d.CompareTo(y.d) : string.CompareOrdinal(x.zone, y.zone));

            var placement = BuildingPlacementManager.Instance;
            var entry = AiWorldQuery.FindPlacementEntry(type);
            foreach (var c in candidates)
            {
                resolved.zone_literal = true;
                if (placement == null || entry == null) { resolved.target_zone = c.zone; return true; }   // no catalog (tests): zone check only
                var padded = new Vector2Int(entry.size.x + FootprintPadding, entry.size.y + FootprintPadding);
                var rot = Quaternion.Euler(0f, placement.FixedPlacementYAngle, 0f);
                float spacing = Mathf.Max(entry.size.x, entry.size.y) + FootprintPadding;
                ZoneMap.TryGetCenter(c.zone, out var anchor);
                if (TryFindSpot(placement, slot, anchor, padded, new Vector2(entry.size.x, entry.size.y), rot, c.zone, null, spacing, out _))
                { resolved.target_zone = c.zone; return true; }
            }
            code = ErrorCodes.NoPlacement;
            message = "no explored, enemy-free zone with a free spot to expand into";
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
