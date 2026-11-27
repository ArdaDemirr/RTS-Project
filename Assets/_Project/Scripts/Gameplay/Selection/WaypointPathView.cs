using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Local (issuing machine) record of the move targets each unit still has ahead, for the Shift waypoint view
    /// (TASKS 3.1). The host owns the real queue in UnitMovement; a client never receives it, so this book mirrors the
    /// orders the local player sent and trims reached points (exactly from UnitMovement on the authority, by distance on a client).
    /// </summary>
    public class WaypointRouteBook
    {
        public class Route
        {
            public readonly List<Vector3> Points = new List<Vector3>();
            public float ArriveRadius = 2f;
            public bool Queued;   // at least one Shift point: only those routes are drawn
            public float RecordedAt;   // unscaled time of the last order (the command may reach the executor a tick later)
        }

        readonly Dictionary<Selectable, Route> _routes = new Dictionary<Selectable, Route>();
        readonly List<Selectable> _scratch = new List<Selectable>();

        public int Count => _routes.Count;

        /// <summary>Reach radius around an order point: a formation slot can be a few metres away from it.</summary>
        public static float ArriveRadiusFor(int groupSize, float spacing) => 1.5f + spacing * Mathf.Sqrt(Mathf.Max(1, groupSize)) * 0.75f;

        public Route Get(Selectable unit) => unit != null && _routes.TryGetValue(unit, out var r) ? r : null;

        /// <summary>Plain order: the route becomes [target]. Shift order: target is appended.</summary>
        public void Record(IEnumerable<Selectable> units, Vector3 target, bool queue, float arriveRadius)
        {
            if (units == null) return;
            foreach (var u in units)
            {
                if (u == null) continue;
                if (!queue || !_routes.TryGetValue(u, out var route))
                {
                    route = new Route();
                    _routes[u] = route;
                }
                route.Points.Add(target);
                route.ArriveRadius = arriveRadius;
                route.Queued |= queue;
                route.RecordedAt = Time.unscaledTime;
            }
        }

        public void Clear(IEnumerable<Selectable> units)
        {
            if (units == null) return;
            foreach (var u in units) if (u != null) _routes.Remove(u);
        }

        public void ClearAll() => _routes.Clear();

        /// <summary>Drops reached points, dead/destroyed units and finished routes.</summary>
        public void Prune()
        {
            _scratch.Clear();
            foreach (var kv in _routes)
            {
                var u = kv.Key;
                var route = kv.Value;
                if (u == null) { _scratch.Add(u); continue; }

                var unit = u.GetComponent<Unit>();
                if (unit != null && unit.IsDead) { _scratch.Add(u); continue; }

                var move = u.Movement != null ? u.Movement : u.GetComponent<UnitMovement>();
                if (GameAuthority.IsAuthority && move != null)
                {
                    if (Time.unscaledTime - route.RecordedAt < 0.5f) continue;   // order may not be executed yet
                    // the authority knows the real queue: keep only as many points as legs remain
                    int remaining = move.HasActiveLeg ? move.QueuedWaypoints.Count + 1 : 0;
                    while (route.Points.Count > remaining) route.Points.RemoveAt(0);
                }
                else
                {
                    Vector3 p = u.transform.position;
                    while (route.Points.Count > 0)
                    {
                        Vector3 d = route.Points[0] - p; d.y = 0f;
                        if (d.sqrMagnitude > route.ArriveRadius * route.ArriveRadius) break;
                        route.Points.RemoveAt(0);
                    }
                }
                if (route.Points.Count == 0) _scratch.Add(u);
            }
            foreach (var u in _scratch) _routes.Remove(u);
        }
    }

    /// <summary>Draws the selected own units' Shift routes: a dashed line (RallyPoint style) plus a small disc per waypoint.</summary>
    public class WaypointPathView : MonoBehaviour
    {
        const float DashSpacing = 0.7f;
        const float DashLength = 0.35f;
        const int InitialDashes = 240;
        const int MaxDashesCap = 1200;
        const int InitialMarkers = 24;
        const int MaxMarkersCap = 64;
        const float Lift = 0.25f;

        static readonly Color PathColor = new Color(0.3f, 1f, 0.55f, 1f);

        GameObject _root;
        Material _mat;
        readonly List<Transform> _dashes = new List<Transform>();
        readonly List<Transform> _markers = new List<Transform>();
        int _dashUsed, _markerUsed;

        // grouping: units that share a route (same order points) draw one line from their centre
        readonly Dictionary<string, (Vector3 sum, int n, List<Vector3> pts)> _groups = new Dictionary<string, (Vector3, int, List<Vector3>)>();

        public int ActiveDashCount => _dashUsed;
        public int ActiveMarkerCount => _markerUsed;

        public void Draw(WaypointRouteBook book, IReadOnlyList<Selectable> selected)
        {
            _groups.Clear();
            if (book != null && selected != null)
            {
                for (int i = 0; i < selected.Count; i++)
                {
                    var s = selected[i];
                    var route = book.Get(s);
                    if (route == null || !route.Queued || route.Points.Count == 0) continue;
                    var unit = s.GetComponent<Unit>();
                    if (unit != null && unit.Owner != GameAuthority.LocalSlot) continue;

                    string key = KeyOf(route.Points);
                    if (_groups.TryGetValue(key, out var g)) _groups[key] = (g.sum + s.transform.position, g.n + 1, g.pts);
                    else _groups[key] = (s.transform.position, 1, route.Points);
                }
            }

            _dashUsed = 0; _markerUsed = 0;
            if (_groups.Count > 0)
            {
                EnsureBuilt();

                // Compute total path length across all active groups so even massive multi-leg cross-map routes
                // ALWAYS draw 100% immediately on click instead of hitting the dash pool cap and creeping forward.
                float totalDist = 0f;
                foreach (var g in _groups.Values)
                {
                    Vector3 f = g.sum / g.n;
                    for (int i = 0; i < g.pts.Count; i++)
                    {
                        totalDist += Vector3.Distance(f, g.pts[i]);
                        f = g.pts[i];
                    }
                }
                float effectiveSpacing = Mathf.Max(DashSpacing, totalDist / (MaxDashesCap - 16));

                foreach (var g in _groups.Values)
                {
                    Vector3 from = g.sum / g.n;
                    for (int i = 0; i < g.pts.Count; i++)
                    {
                        AddDashes(from, g.pts[i], effectiveSpacing);
                        AddMarker(g.pts[i]);
                        from = g.pts[i];
                    }
                }
            }
            HideUnused();
        }

        static string KeyOf(List<Vector3> pts)
        {
            var last = pts[pts.Count - 1];
            return pts.Count + ":" + Mathf.RoundToInt(last.x * 10f) + ":" + Mathf.RoundToInt(last.z * 10f) + ":" +
                   Mathf.RoundToInt(pts[0].x * 10f) + ":" + Mathf.RoundToInt(pts[0].z * 10f);
        }

        void AddDashes(Vector3 a, Vector3 b, float spacing)
        {
            a.y += Lift; b.y += Lift;
            Vector3 delta = b - a;
            float dist = delta.magnitude;
            if (dist < 0.05f) return;
            int count = Mathf.Max(1, Mathf.FloorToInt(dist / spacing));
            float step = dist / count;
            float dashLen = Mathf.Min(Mathf.Max(DashLength, spacing * 0.48f), step * 0.6f);
            Quaternion rot = Quaternion.LookRotation(delta / dist);
            for (int i = 0; i < count && _dashUsed < MaxDashesCap; i++)
            {
                if (_dashUsed >= _dashes.Count)
                {
                    _dashes.Add(MakePart(PrimitiveType.Cube, "Dash", new Vector3(0.1f, 0.05f, 0.3f)));
                }
                var d = _dashes[_dashUsed++];
                if (!d.gameObject.activeSelf) d.gameObject.SetActive(true);
                d.position = a + delta / dist * (step * (i + 0.5f));
                d.rotation = rot;
                d.localScale = new Vector3(0.1f, 0.05f, dashLen);
            }
        }

        void AddMarker(Vector3 p)
        {
            if (_markerUsed >= MaxMarkersCap) return;
            if (_markerUsed >= _markers.Count)
            {
                _markers.Add(MakePart(PrimitiveType.Cylinder, "Waypoint", new Vector3(0.6f, 0.02f, 0.6f)));
            }
            var m = _markers[_markerUsed++];
            if (!m.gameObject.activeSelf) m.gameObject.SetActive(true);
            m.position = p + Vector3.up * 0.06f;
        }

        void HideUnused()
        {
            for (int i = _dashUsed; i < _dashes.Count; i++) if (_dashes[i] != null && _dashes[i].gameObject.activeSelf) _dashes[i].gameObject.SetActive(false);
            for (int i = _markerUsed; i < _markers.Count; i++) if (_markers[i] != null && _markers[i].gameObject.activeSelf) _markers[i].gameObject.SetActive(false);
        }

        void EnsureBuilt()
        {
            if (_root != null) return;
            _mat = new Material(RuntimeShaders.Unlit) { color = PathColor };
            if (_mat.HasProperty("_BaseColor")) _mat.SetColor("_BaseColor", PathColor);

            _root = new GameObject("WaypointPathView");
            for (int i = 0; i < InitialDashes; i++) _dashes.Add(MakePart(PrimitiveType.Cube, "Dash", new Vector3(0.1f, 0.05f, 0.3f)));
            for (int i = 0; i < InitialMarkers; i++) _markers.Add(MakePart(PrimitiveType.Cylinder, "Waypoint", new Vector3(0.6f, 0.02f, 0.6f)));
        }

        Transform MakePart(PrimitiveType type, string partName, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = partName;
            go.layer = 2;   // Ignore Raycast: never blocks clicks
            var col = go.GetComponent<Collider>();
            if (col != null) SafeDestroy(col);
            go.transform.SetParent(_root.transform, false);
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return go.transform;
        }

        static void SafeDestroy(Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void OnDisable()
        {
            if (_root != null) _root.SetActive(false);
        }

        void OnEnable()
        {
            if (_root != null) _root.SetActive(true);
        }

        void OnDestroy()
        {
            if (_root != null) SafeDestroy(_root);
            if (_mat != null) SafeDestroy(_mat);
        }
    }
}
