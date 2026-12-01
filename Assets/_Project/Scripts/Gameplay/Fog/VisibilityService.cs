using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Fog of war (plan §7.9, Task C11): one FogGrid per player, refreshed every fog.update_interval_seconds.
    /// The local player's grid drives the ground overlay and hides enemy/neutral units outside vision.
    /// AI and UI must read enemies through GetVisibleEnemies (single source of truth).
    /// </summary>
    public class VisibilityService : MonoBehaviour, IVisibilityService
    {
        const float DefaultVision = 8f;
        const float OverlayHeight = 0.28f;   // base clearance above flat terrain; steep mountain slopes add extra clearance
        const int OverlayGridCells = 256;    // exact 1:1 match with 257x257 Terrain heightmap so steep ridges never poke through fog

        public static VisibilityService Instance { get; private set; }

        readonly FogGrid[] _grids = new FogGrid[2];   // index = (int)PlayerSlot (P1 = 0, P2 = 1)
        readonly Dictionary<GameObject, bool> _shown = new Dictionary<GameObject, bool>();   // currently rendered for the local player
        readonly List<Renderer> _rendererBuffer = new List<Renderer>();
        readonly List<Canvas> _canvasBuffer = new List<Canvas>();
        readonly List<IEntityView> _visibleBuffer = new List<IEntityView>();
        // Perf: "is this node/selectable handled by another rule?" never changes for an object, but answering it with
        // TryGetComponent for ~1000 trees + ~1100 selectables every refresh cost ~3.5 ms spikes (childroom). Cached per object.
        readonly Dictionary<Component, bool> _skipByOtherRule = new Dictionary<Component, bool>(ReferenceComparer.Instance);
        float _interval = 0.25f, _nextRefresh;
        Texture2D _fogTexture;
        Mesh _overlayMesh;
        Vector2 _overlayOrigin, _overlaySize;
        Color32[] _pixels;
        // AoE-style dark shadow fog: unexplored = solid black, explored = deep dark shadow veil, visible = clear.
        // Visible keeps the dark shadow RGB (alpha 0) so bilinear edges fade cleanly without a milky grey halo.
        static readonly Color32 FogVisible = new Color32(10, 12, 16, 0);
        static readonly Color32 FogExplored = new Color32(8, 10, 14, 168);
        static readonly Color32 FogUnexplored = new Color32(0, 0, 0, 255);

        /// <summary>Wildlife rule: a moving animal is drawn only while its current cell is Visible.</summary>
        public static bool IsAnimalShown(FogCell cell) => cell == FogCell.Visible;

        public FogGrid GridOf(PlayerSlot slot) => slot == PlayerSlot.P1 || slot == PlayerSlot.P2 ? _grids[(int)slot] : null;

        void Awake()
        {
            Instance = this;
            if (!GameDatabase.IsLoaded) GameDatabase.LoadAll();
            float cell = GameDatabase.Config?.fog?.cell_size ?? 2f;
            _interval = Mathf.Max(0.05f, GameDatabase.Config?.fog?.update_interval_seconds ?? 0.25f);

            // map.json says 128 m but the generated terrain is larger: the real terrain bounds win
            var terrain = Terrain.activeTerrain;
            Vector2 origin = terrain ? new Vector2(terrain.transform.position.x, terrain.transform.position.z) : Vector2.zero;
            Vector2 size = terrain ? new Vector2(terrain.terrainData.size.x, terrain.terrainData.size.z) : new Vector2(384f, 384f);
            for (int i = 0; i < _grids.Length; i++) _grids[i] = new FogGrid(origin, size, cell);

            GameServices.Visibility = this;
            BuildOverlay(origin, size);
            Refresh();
        }

        void Start()
        {
            RebuildOverlayForTerrain();
            Refresh();
        }

        public void InitializeForTest(Vector2 origin, Vector2 size, float cell = 2f)
        {
            Instance = this;
            for (int i = 0; i < _grids.Length; i++) _grids[i] = new FogGrid(origin, size, cell);
            GameServices.Visibility = this;
        }

        /// <summary>
        /// Clears all explored/visible fog state and re-evaluates vision from scratch for the current LocalSlot.
        /// Called when a multiplayer client finishes connecting so no pre-connect host base fog ever leaks.
        /// </summary>
        public void ResetFogGrids()
        {
            if (_grids == null) return;
            for (int i = 0; i < _grids.Length; i++)
            {
                var g = _grids[i];
                if (g == null) continue;
                System.Array.Clear(g.Raw, 0, g.Raw.Length);
                _trackers[i] = null;
            }
            _shown.Clear();
            Refresh();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (ReferenceEquals(GameServices.Visibility, this)) GameServices.Visibility = null;
            if (_fogTexture) Destroy(_fogTexture);
            if (_overlayMesh) Destroy(_overlayMesh);
        }

        void Update()
        {
            if (Time.time < _nextRefresh) return;
            _nextRefresh = Time.time + _interval;
            Refresh();
        }

        // Incremental: per-grid FogVisionTracker keeps cached footprints + per-cell ref counts; only moved/new/removed sources are recomputed.
        const float MoveThreshold = 0.02f;   // metres; sources moving less keep their cached footprint
        readonly FogVisionTracker[] _trackers = new FogVisionTracker[2];

        public void Refresh()
        {
            if (_grids == null) return;
            for (int i = 0; i < _grids.Length; i++)
            {
                var g = _grids[i];
                if (g == null) { _trackers[i] = null; continue; }
                if (_trackers[i] == null || _trackers[i].Grid != g) _trackers[i] = new FogVisionTracker(g, MoveThreshold);
                _trackers[i].BeginPass();
            }

            var units = Unit.Active;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || u.IsDead || GridOf(u.Owner) == null) continue;
                _trackers[(int)u.Owner].Submit(u, u.transform.position, VisionOf(u));
            }
            var buildings = Building.Active;
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null || b.IsDead || GridOf(b.Owner) == null) continue;
                float r = b.EffectiveVisionRadius;
                if (r > 0f) _trackers[(int)b.Owner].Submit(b, b.transform.position, r);
            }
            for (int i = 0; i < _trackers.Length; i++) _trackers[i]?.EndPass();

            ApplyToLocalView();
            if (Debug.isDebugBuild && GameAuthority.IsOnline && Time.unscaledTime >= _nextDiagLog) LogDiagnostics();   // editor/dev builds only: it reveals enemy positions
        }

        // Online debugging aid (client enemy-visibility bug): every 5 s one line per peer with the inputs the fog uses.
        float _nextDiagLog;
        void LogDiagnostics()
        {
            _nextDiagLog = Time.unscaledTime + 5f;
            var local = GameAuthority.LocalSlot;
            var grid = GridOf(local);
            if (grid == null) { Debug.Log($"[FOG] local={local} has no grid"); return; }
            int own = 0, ownSources = 0, enemies = 0, enemyInVision = 0, enemyShown = 0, enemyRendering = 0;
            float nearest = float.MaxValue; string nearestInfo = "-";
            var units = Unit.Active;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null) continue;
                if (u.Owner == local) { own++; if (!u.IsDead) ownSources++; continue; }
                if (u.Owner != PlayerSlot.P1 && u.Owner != PlayerSlot.P2) continue;
                enemies++;
                var cell = grid.Get(u.transform.position);
                if (cell == FogCell.Visible) enemyInVision++;
                if (_shown.TryGetValue(u.gameObject, out bool s) && s) enemyShown++;
                var r = u.GetComponentInChildren<Renderer>(true);
                if (r != null && !r.forceRenderingOff && r.enabled && r.gameObject.activeInHierarchy) enemyRendering++;
                for (int j = 0; j < units.Count; j++)
                {
                    var o = units[j];
                    if (o == null || o.Owner != local) continue;
                    float d = Vector3.Distance(o.transform.position, u.transform.position);
                    if (d < nearest) { nearest = d; nearestInfo = $"{u.name}@{u.transform.position:F0} cell={cell} vs own {o.name}@{o.transform.position:F0} dead={o.IsDead}"; }
                }
            }
            Debug.Log($"[FOG] local={local} authority={GameAuthority.IsAuthority} units={units.Count} own={own} ownAlive={ownSources} " +
                      $"enemies={enemies} inVision={enemyInVision} shownFlag={enemyShown} rendering={enemyRendering} nearest={nearest:F1}m {nearestInfo}");
        }

        public static float VisionOf(Unit u) =>
            GameDatabase.TryGetUnit(u.UnitId, out var d) && d.vision > 0f ? d.vision : DefaultVision;

        public static float VisionOf(Building b) =>
            b != null && !b.IsDead ? b.CurrentVision : 0f;

        public static float EffectiveVisionOf(Building b) =>
            b != null && !b.IsDead ? b.EffectiveVisionRadius : 0f;

        // ── IVisibilityService ─────────────────────────────────────────────

        public bool IsVisibleTo(PlayerSlot viewer, Vector3 worldPos)
        {
            var g = GridOf(viewer);
            return g != null && g.Get(worldPos) == FogCell.Visible;
        }

        /// <summary>XZ half extents of the building footprint (size in tiles, 1 tile = 1 m, rotated by the building's yaw).</summary>
        public static Vector2 FootprintHalfExtents(Building b)
        {
            var size = b.SizeInTiles;
            float w = Mathf.Max(1, size.x) * 0.5f, d = Mathf.Max(1, size.y) * 0.5f;
            float yaw = b.transform.eulerAngles.y * Mathf.Deg2Rad;
            float c = Mathf.Abs(Mathf.Cos(yaw)), s = Mathf.Abs(Mathf.Sin(yaw));
            return new Vector2(c * w + s * d, s * w + c * d);
        }

        /// <summary>True when any part of the building footprint lies in a cell of at least the given fog state.</summary>
        public static bool FootprintSeen(FogGrid grid, Building b, FogCell min)
        {
            if (grid == null || b == null) return false;
            var h = FootprintHalfExtents(b);
            return grid.AnyCellAtLeast(b.transform.position, h.x, h.y, min);
        }

        /// <summary>Building visible right now: any part of its footprint is within vision (not just its centre).</summary>
        public bool IsBuildingVisibleTo(PlayerSlot viewer, Building b) =>
            b != null && (b.Owner == viewer || FootprintSeen(GridOf(viewer), b, FogCell.Visible));

        public bool IsEntityVisibleTo(PlayerSlot viewer, IEntityView entity) =>
            entity != null && (entity.Owner == viewer || IsVisibleTo(viewer, entity.Position));

        /// <summary>Enemy units and buildings standing in a currently Visible cell. Neutral wildlife is not an enemy.</summary>
        public IReadOnlyList<IEntityView> GetVisibleEnemies(PlayerSlot viewer)
        {
            _visibleBuffer.Clear();
            if (GridOf(viewer) == null) return _visibleBuffer.ToArray();
            var units = Unit.Active;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u != null && !u.IsDead && IsEnemy(u.Owner, viewer) && IsVisibleTo(viewer, u.transform.position))
                    _visibleBuffer.Add(new EntityView(u));
            }
            var buildings = Building.Active;
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b != null && !b.IsDead && IsEnemy(b.Owner, viewer) && FootprintSeen(GridOf(viewer), b, FogCell.Visible))
                    _visibleBuffer.Add(new EntityView(b));
            }
            return _visibleBuffer.ToArray();   // copy: callers (AI snapshot) keep the list after the next refresh
        }

        public string ZoneOf(Vector3 worldPos) => ZoneMap.ZoneOf(worldPos);

        static bool IsEnemy(PlayerSlot owner, PlayerSlot viewer) =>
            owner != viewer && (owner == PlayerSlot.P1 || owner == PlayerSlot.P2);

        // ── Local view: ground overlay + hiding units ──────────────────────

        void ApplyToLocalView()
        {
            var local = GameAuthority.LocalSlot;
            var grid = GridOf(local);
            if (grid == null) return;

            // 1. Units: local player's units always visible. Animals follow FOW Snapshot (stay visible as static once explored).
            // Enemy military and workers are only drawn inside current direct vision (plan §7.9: enemy units disappear in fog).
            var units = Unit.Active;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null) continue;
                // Hunted animal carcasses converted to ResourceNode follow the ResourceNode visibility rule below
                if (u.IsDead && u.GetComponent<ResourceNode>() != null) continue;

                if (u.Role == UnitRole.Animal)
                {
                    // Live animals move, so they are drawn only inside current vision (like enemy units); never in explored/black fog.
                    bool visible = IsAnimalShown(grid.Get(u.transform.position));
                    SetShown(u.gameObject, visible);   // also deselects an animal that left vision
                    SetAnimalAnimation(u.gameObject, visible);
                }
                else if (u.Owner == local)
                {
                    SetShown(u.gameObject, true);
                }
                else
                {
                    SetShown(u.gameObject, grid.Get(u.transform.position) == FogCell.Visible);
                }
            }

            // 2. Enemy buildings stay drawn once their cell has been explored (FOW Snapshot)
            var buildings = Building.Active;
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null) continue;
                bool isOwn = b.Owner == local;
                bool inVis = FootprintSeen(grid, b, FogCell.Visible);
                bool inExp = inVis || FootprintSeen(grid, b, FogCell.Explored);
                SetShown(b.gameObject, isOwn || inExp);
            }

            // 3. Trees/rocks/mines/carcasses: hide until explored, remain shown once explored
            var nodes = ResourceNode.AllNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n == null || SkipNode(n)) continue;
                SetShown(n.gameObject, grid.Get(n.transform.position) != FogCell.Unexplored);
            }

            // 4. Anything else selectable (e.g. leftover test capsules without a Unit) must not show inside black fog either
            var selectables = SelectionManager.AllSelectables;
            for (int i = 0; i < selectables.Count; i++)
            {
                var s = selectables[i];
                if (s == null || SkipSelectable(s)) continue;
                SetShown(s.gameObject, grid.Get(s.transform.position) != FogCell.Unexplored);
            }

            // destroyed objects stay as keys; drop the cache when it clearly outgrew the live lists
            if (_skipByOtherRule.Count > 2 * (nodes.Count + selectables.Count) + 256)
            {
                _skipByOtherRule.Clear();
            }

            UpdateOverlayTexture(grid);
        }

        static void SetAnimalAnimation(GameObject go, bool enabled)
        {
            var anim = go.GetComponentInChildren<Animator>();
            if (anim != null) anim.enabled = enabled;
        }

        bool SkipNode(ResourceNode n)
        {
            if (!_skipByOtherRule.TryGetValue(n, out bool skip))
            {
                if (n.TryGetComponent<Unit>(out var u) && u.IsDead)
                {
                    skip = false;
                }
                else
                {
                    skip = n.TryGetComponent<Unit>(out _);
                }
                _skipByOtherRule[n] = skip;
            }
            return skip;
        }

        bool SkipSelectable(Selectable s)
        {
            if (!_skipByOtherRule.TryGetValue(s, out bool skip))
                _skipByOtherRule[s] = skip = s.TryGetComponent<Unit>(out _) || s.TryGetComponent<Building>(out _) || s.TryGetComponent<ResourceNode>(out _);
            return skip;
        }

        sealed class ReferenceComparer : IEqualityComparer<Component>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();
            public bool Equals(Component a, Component b) => ReferenceEquals(a, b);
            public int GetHashCode(Component c) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(c);
        }

        /// <summary>
        /// True when the object (or the unit/building/resource it belongs to) is hidden by fog for the local player.
        /// Selection and orders must ignore such objects, otherwise clicking into the dark reveals what is there.
        /// </summary>
        public static bool IsHiddenFromLocal(Component c)
        {
            if (Instance == null || c == null) return false;
            for (var t = c.transform; t != null; t = t.parent)
                if (Instance._shown.TryGetValue(t.gameObject, out bool shown)) return !shown;
            return false;
        }

        void SetShown(GameObject go, bool shown)
        {
            if (_shown.TryGetValue(go, out bool was) && was == shown) return;
            _shown[go] = shown;

            go.GetComponentsInChildren(true, _rendererBuffer);
            for (int i = 0; i < _rendererBuffer.Count; i++)
            {
                var r = _rendererBuffer[i];
                if (r != null)
                {
                    r.forceRenderingOff = !shown;   // forceRenderingOff leaves 'enabled' to the owning scripts
                }
            }
            go.GetComponentsInChildren(true, _canvasBuffer);
            for (int i = 0; i < _canvasBuffer.Count; i++)
            {
                var c = _canvasBuffer[i];
                if (c != null) c.enabled = shown;                // world-space health bars
            }
            // a selected enemy that walks into fog must not keep showing its HP/info panel
            if (!shown && SelectionManager.Instance != null && go.TryGetComponent<Selectable>(out var sel)) SelectionManager.Instance.DeselectUnit(sel);
        }

        void BuildOverlay(Vector2 origin, Vector2 size)
        {
            _overlayOrigin = origin;
            _overlaySize = size;

            var grid = _grids[0];
            _fogTexture = new Texture2D(grid.Width, grid.Height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,   // soft fog edges
                wrapMode = TextureWrapMode.Clamp,
                name = "FogOfWar"
            };
            _pixels = new Color32[grid.Width * grid.Height];

            var shader = Resources.Load<Shader>("Shaders/FogOverlay");
            if (shader == null) { Debug.LogWarning("[Fog] Shaders/FogOverlay not found: ground overlay disabled."); return; }

            var overlayGo = new GameObject("FogOverlay", typeof(MeshFilter), typeof(MeshRenderer));
            overlayGo.transform.SetParent(transform, false);
            overlayGo.transform.position = Vector3.zero;
            overlayGo.transform.rotation = Quaternion.identity;
            overlayGo.transform.localScale = Vector3.one;

            int groundLayer = LayerMask.NameToLayer("Ground");
            if (groundLayer != -1) overlayGo.layer = groundLayer;

            _overlayMesh = BuildTerrainConformingMesh(origin, size, OverlayGridCells);
            overlayGo.GetComponent<MeshFilter>().sharedMesh = _overlayMesh;

            var mr = overlayGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = new Material(shader) { mainTexture = _fogTexture };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        /// <summary>
        /// Updates the FogOverlay mesh vertex heights to hug the sculpted terrain (hills, basins & mountains).
        /// Called automatically by RTSMapGenerator after runtime terrain sculpting.
        /// </summary>
        public void RebuildOverlayForTerrain()
        {
            if (_overlayMesh == null) return;
            UpdateOverlayVertexHeights(_overlayMesh, _overlayOrigin, _overlaySize, OverlayGridCells);
        }

        private static Mesh BuildTerrainConformingMesh(Vector2 origin, Vector2 size, int cells)
        {
            int vertsPerSide = cells + 1;
            int vertCount = vertsPerSide * vertsPerSide;
            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new int[cells * cells * 6];

            var terrain = Terrain.activeTerrain;
            float baseY = terrain != null ? terrain.transform.position.y : 0f;

            for (int z = 0; z < vertsPerSide; z++)
            {
                float v = z / (float)cells;
                float wz = origin.y + v * size.y;
                for (int x = 0; x < vertsPerSide; x++)
                {
                    float u = x / (float)cells;
                    float wx = origin.x + u * size.x;
                    float wy = terrain != null ? (terrain.SampleHeight(new Vector3(wx, 0f, wz)) + baseY) : 0f;
                    float slope = terrain != null ? terrain.terrainData.GetSteepness(u, v) : 0f;
                    float clearance = OverlayHeight + Mathf.Clamp01(slope / 40f) * 0.75f;
                    int idx = z * vertsPerSide + x;
                    verts[idx] = new Vector3(wx, wy + clearance, wz);
                    uvs[idx] = new Vector2(u, v);
                }
            }

            int ti = 0;
            for (int z = 0; z < cells; z++)
            {
                for (int x = 0; x < cells; x++)
                {
                    int bl = z * vertsPerSide + x;
                    int br = bl + 1;
                    int tl = bl + vertsPerSide;
                    int tr = tl + 1;
                    tris[ti++] = bl;
                    tris[ti++] = tl;
                    tris[ti++] = tr;
                    tris[ti++] = bl;
                    tris[ti++] = tr;
                    tris[ti++] = br;
                }
            }

            var mesh = new Mesh
            {
                name = "FogOverlay_TerrainMesh",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void UpdateOverlayVertexHeights(Mesh mesh, Vector2 origin, Vector2 size, int cells)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null) return;

            int vertsPerSide = cells + 1;
            var verts = mesh.vertices;
            if (verts.Length != vertsPerSide * vertsPerSide) return;

            float baseY = terrain.transform.position.y;
            for (int z = 0; z < vertsPerSide; z++)
            {
                float v = z / (float)cells;
                float wz = origin.y + v * size.y;
                for (int x = 0; x < vertsPerSide; x++)
                {
                    float u = x / (float)cells;
                    float wx = origin.x + u * size.x;
                    float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + baseY;
                    float slope = terrain.terrainData.GetSteepness(u, v);
                    float clearance = OverlayHeight + Mathf.Clamp01(slope / 40f) * 0.75f;
                    int idx = z * vertsPerSide + x;
                    verts[idx].y = wy + clearance;
                }
            }
            mesh.vertices = verts;
            mesh.RecalculateBounds();
        }

        void UpdateOverlayTexture(FogGrid grid)
        {
            if (_fogTexture == null) return;
            var raw = grid.Raw;
            for (int i = 0; i < raw.Length; i++)
                _pixels[i] = raw[i] == (byte)FogCell.Visible ? FogVisible : raw[i] == (byte)FogCell.Explored ? FogExplored : FogUnexplored;
            _fogTexture.SetPixels32(_pixels);
            _fogTexture.Apply(false);
        }

        /// <summary>Read-only IEntityView over a scene unit/building (Core contract; Gameplay types do not implement it directly).</summary>
        sealed class EntityView : IEntityView
        {
            public Emberfront.Core.EntityId Id { get; }
            public EntityKind Kind { get; }
            public string DefId { get; }
            public PlayerSlot Owner { get; }
            public Vector3 Position { get; }
            public bool IsAlive { get; }
            public float HealthNormalized { get; }

            public EntityView(Unit u)
            {
                Id = new Emberfront.Core.EntityId(u.GetHashCode()); Kind = EntityKind.Unit; DefId = u.UnitId; Owner = u.Owner;
                Position = u.transform.position; IsAlive = !u.IsDead; HealthNormalized = u.MaxHp > 0 ? (float)u.CurrentHp / u.MaxHp : 0f;
            }

            public EntityView(Building b)
            {
                Id = new Emberfront.Core.EntityId(b.GetHashCode()); Kind = EntityKind.Building; DefId = b.CanonicalBuildingId; Owner = b.Owner;
                Position = b.transform.position; IsAlive = !b.IsDead; HealthNormalized = b.MaxHp > 0 ? (float)b.CurrentHp / b.MaxHp : 0f;
            }
        }
    }
}
