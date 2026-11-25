using System.Collections.Generic;
using System.Reflection;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Trailer
{
    /// <summary>
    /// Runtime staging helpers for trailer shots (editor-only assembly): spawn units / finished buildings / construction
    /// sites for either player, issue orders as either player through the normal command path, reveal the map,
    /// hide UI and debug overlays, and tweak the light. Nothing here is saved: everything lives only in Play mode.
    /// </summary>
    public static class TrailerStage
    {
        public static readonly List<Unit> Spawned = new List<Unit>();

        // ── terrain / navmesh ────────────────────────────────────────────
        public static Vector3 Ground(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y;
            if (NavMesh.SamplePosition(p, out var hit, 4f, NavMesh.AllAreas)) return hit.position;
            return p;
        }

        public static float GroundY(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            return t != null ? t.SampleHeight(p) + t.transform.position.y : 0f;
        }

        // ── spawning ─────────────────────────────────────────────────────
        public static Unit SpawnUnit(string defId, PlayerSlot owner, Vector3 pos, float yaw)
        {
            var prefab = UnitPrefabCatalog.Find(defId);
            if (prefab == null) { Debug.LogWarning($"[TRAILER] no prefab for {defId}"); return null; }
            pos = Ground(pos);
            var go = EntitySpawner.Instantiate(prefab, pos, Quaternion.Euler(0f, yaw, 0f));
            var u = go.GetComponent<Unit>();
            if (u == null) return null;
            u.SetOwner(owner);
            var g = go.GetComponent<Gatherer>(); if (g != null) g.SetOwner(owner);
            var agent = go.GetComponent<NavMeshAgent>();
            if (agent != null && agent.isActiveAndEnabled) agent.Warp(pos);
            PlayerState.Get(owner)?.AddPopulation(GameDatabaseProxy.Pop(defId));
            Spawned.Add(u);
            return u;
        }

        /// <summary>Block of units: rows x cols around center, facing yaw (deg), spacing metres.</summary>
        public static List<Unit> SpawnBlock(string defId, PlayerSlot owner, Vector3 center, float yaw, int rows, int cols, float spacing, List<Unit> into = null)
        {
            into ??= new List<Unit>();
            var rot = Quaternion.Euler(0f, yaw, 0f);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var local = new Vector3((c - (cols - 1) * 0.5f) * spacing, 0f, -(r - (rows - 1) * 0.5f) * spacing);
                    var u = SpawnUnit(defId, owner, center + rot * local, yaw);
                    if (u != null) into.Add(u);
                }
            return into;
        }

        public static BuildingPlacementEntry Entry(string buildingId)
        {
            var bpm = BuildingPlacementManager.Instance;
            return bpm != null ? bpm.FindEntry(buildingId) : null;
        }

        /// <summary>Construction site with the given builders (empty list = no builder auto-assigned within 50 m is still possible).</summary>
        public static Building SpawnSite(string buildingId, PlayerSlot owner, Vector3 pos, float yaw, IReadOnlyList<Unit> workers, float buildTime = -1f)
        {
            var bpm = BuildingPlacementManager.Instance;
            var e = Entry(buildingId);
            if (bpm == null || e == null) { Debug.LogWarning($"[TRAILER] no placement entry for {buildingId}"); return null; }
            var b = bpm.SpawnSite(e, Ground(pos), Quaternion.Euler(0f, yaw, 0f), owner, workers ?? new List<Unit>());
            if (b != null && buildTime > 0f && b.Site != null) SetField(b.Site, "buildTime", buildTime);
            return b;
        }

        /// <summary>A finished building (site completed instantly), workers nearby are released again.</summary>
        public static Building SpawnBuilding(string buildingId, PlayerSlot owner, Vector3 pos, float yaw)
        {
            var b = SpawnSite(buildingId, owner, pos, yaw, new List<Unit>());
            if (b == null) return null;
            var site = b.Site;
            if (site != null && !site.IsComplete) site.InstantComplete();
            b.SetCurrentHp(b.MaxHp);
            return b;
        }

        // ── orders (normal command path, issued as the given player) ─────
        public static void SubmitAs(PlayerSlot slot, GameCommand cmd)
        {
            var prev = GameAuthority.LocalSlot;
            GameAuthority.LocalSlot = slot;
            try { CommandBus.Submit(cmd); }
            finally { GameAuthority.LocalSlot = prev; }
        }

        public static Emberfront.Core.EntityId[] Ids(IReadOnlyList<Unit> units)
        {
            var list = new List<Unit>();
            foreach (var u in units) if (u != null && !u.IsDead) list.Add(u);
            return EntityRegistry.IdsOf(list);
        }

        public static void MoveFormation(PlayerSlot slot, IReadOnlyList<Unit> units, Vector3 target, float facingYaw, MilitaryFormation formation = MilitaryFormation.Default)
        {
            SubmitAs(slot, new MoveCommand
            {
                Units = Ids(units), Target = Ground(target), Formation = (byte)formation,
                HasFacing = true, FacingYaw = facingYaw
            });
        }

        public static void MoveEach(IReadOnlyList<Unit> units, Vector3 delta)
        {
            foreach (var u in units)
                if (u != null && !u.IsDead && u.Movement != null) u.Movement.MoveTo(Ground(u.transform.position + delta));
        }

        public static void SetStance(IReadOnlyList<Unit> units, UnitStance stance)
        {
            foreach (var u in units)
            {
                if (u == null) continue;
                var c = u.GetComponent<UnitCombat>();
                if (c != null) c.SetStance(stance);
            }
        }

        /// <summary>Each attacker charges the nearest live enemy among targets (direct, like a player's attack order).</summary>
        public static void AttackNearest(IReadOnlyList<Unit> attackers, IReadOnlyList<Unit> targets)
        {
            foreach (var a in attackers)
            {
                if (a == null || a.IsDead) continue;
                Unit best = null; float bd = float.MaxValue;
                foreach (var t in targets)
                {
                    if (t == null || t.IsDead) continue;
                    float d = (t.transform.position - a.transform.position).sqrMagnitude;
                    if (d < bd) { bd = d; best = t; }
                }
                var c = a.GetComponent<UnitCombat>();
                if (best != null && c != null) c.CommandAttack(best, true);
            }
        }

        public static void AttackBuilding(IReadOnlyList<Unit> attackers, Building target)
        {
            foreach (var a in attackers)
            {
                var c = a != null && !a.IsDead ? a.GetComponent<UnitCombat>() : null;
                if (c != null && target != null) c.CommandAttack(target, true);
            }
        }

        public static void Gather(Unit worker, ResourceNode node)
        {
            if (worker == null || node == null) return;
            var g = worker.GetComponent<Gatherer>() ?? worker.gameObject.AddComponent<Gatherer>();
            g.CommandGather(node);
        }

        public static ResourceNode NearestNode(Vector3 p, ResourceType type, float maxDist = 60f)
        {
            ResourceNode best = null; float bd = maxDist * maxDist;
            foreach (var n in ResourceNode.AllNodes)
            {
                if (n == null || n.IsDepleted || n.ResourceType != type || n.IsFarmField) continue;
                if (n.GetComponent<Unit>() != null) continue;
                float d = (n.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = n; }
            }
            return best;
        }

        /// <summary>Nearest point to pref (spiral search, 2 m steps) with no resource node, building or unit within radius.</summary>
        public static Vector3 ClearSpot(Vector3 pref, float radius, float search = 40f)
        {
            for (float r = 0f; r <= search; r += 2f)
            {
                int steps = r < 0.1f ? 1 : Mathf.Max(6, Mathf.CeilToInt(2f * Mathf.PI * r / 2f));
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    var c = pref + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    if (IsClear(c, radius)) return Ground(c);
                }
            }
            return Ground(pref);
        }

        public static bool IsClear(Vector3 c, float radius)
        {
            float r2 = radius * radius;
            foreach (var n in ResourceNode.AllNodes) if (n != null && Flat2(n.transform.position, c) < r2) return false;
            foreach (var b in Building.Active) if (b != null && !b.IsDead && Flat2(b.transform.position, c) < (radius + b.FootprintRadius) * (radius + b.FootprintRadius)) return false;
            foreach (var u in Unit.Active) if (u != null && !u.IsDead && Flat2(u.transform.position, c) < r2) return false;
            return true;
        }

        static float Flat2(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return dx * dx + dz * dz; }

        /// <summary>Unit direction from the centre of nearby trees towards p (the open side of a forest edge).</summary>
        public static Vector3 AwayFromForest(Vector3 p, float range = 18f)
        {
            Vector3 s = Vector3.zero; int n = 0;
            foreach (var r in ResourceNode.AllNodes)
                if (r != null && r.ResourceType == ResourceType.Wood && Flat2(r.transform.position, p) < range * range) { s += r.transform.position; n++; }
            if (n == 0) return Vector3.back;
            var d = p - s / n; d.y = 0f;
            return d.sqrMagnitude > 0.01f ? d.normalized : Vector3.back;
        }

        public static Vector3 Centroid(IReadOnlyList<Unit> units, Vector3 fallback)
        {
            Vector3 s = Vector3.zero; int n = 0;
            foreach (var u in units) if (u != null && !u.IsDead) { s += u.transform.position; n++; }
            return n > 0 ? s / n : fallback;
        }

        public static void GiveResources(PlayerSlot slot, int each = 20000)
        {
            var ps = PlayerState.Get(slot);
            if (ps == null) return;
            ps.AddResources(new ResourceBag(each, each, each, each));
            ps.AddPopCap(300);
            if (ps.Age < 2) ps.SetAge(2);   // all trained unit types available
        }

        // ── fog / UI / overlays ──────────────────────────────────────────
        static readonly MethodInfo ApplyLocalView = typeof(VisibilityService).GetMethod("ApplyToLocalView", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>Marks every fog cell Visible for both players and re-applies the local view (call every frame).</summary>
        public static void RevealAll()
        {
            var vs = VisibilityService.Instance;
            if (vs == null) return;
            for (int s = 0; s < 2; s++)
            {
                var g = vs.GridOf((PlayerSlot)s);
                if (g == null) continue;
                var raw = g.Raw;
                for (int i = 0; i < raw.Length; i++) raw[i] = (byte)FogCell.Visible;
            }
            ApplyLocalView?.Invoke(vs, null);
        }

        /// <summary>Hides the IMGUI lobby, legacy OnGUI buttons, session notices and the cursor.</summary>
        public static void HideDebugOverlays()
        {
            MatchController.SuppressLegacyOnGui = true;
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                if (mb == null) continue;
                string n = mb.GetType().Name;
                if (n == "NetworkLobbyUI" || n == "SessionEndNotice" || n == "ResourceHUD" || n == "ProductionUI" || n == "CursorService")
                    mb.enabled = false;
            }
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = false;
        }

        public static void SetHudVisible(bool visible)
        {
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
                if (c != null && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay && c.gameObject.name.Contains("TacticalHUD"))
                    c.enabled = visible;
        }

        /// <summary>World-space canvases (health bars, construction bars) off: call each frame for clean cinematic shots.</summary>
        public static void HideWorldUi()
        {
            foreach (var c in Object.FindObjectsByType<Canvas>())
                if (c != null && c.renderMode == RenderMode.WorldSpace && c.enabled) c.enabled = false;
        }

        public static void ClearSelection()
        {
            var sm = SelectionManager.Instance;
            if (sm != null && sm.SelectedCount > 0) sm.DeselectAll();
        }

        // v2: every root screen-space canvas (HUD, AI panel, feeds, chat) + TopBarUI's IMGUI seam strip
        static readonly Dictionary<Canvas, bool> _overlayOriginal = new Dictionary<Canvas, bool>();
        static readonly List<Behaviour> _topBars = new List<Behaviour>();

        public static void SetAllOverlaysVisible(bool visible)
        {
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (c == null || !c.isRootCanvas || c.renderMode == RenderMode.WorldSpace) continue;
                if (!_overlayOriginal.ContainsKey(c)) _overlayOriginal[c] = c.enabled;
                bool want = visible && _overlayOriginal[c];
                if (c.enabled != want) c.enabled = want;
            }
            if (_topBars.Count == 0)
                foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                    if (mb != null && mb.GetType().Name == "TopBarUI") _topBars.Add(mb);
            foreach (var tb in _topBars) if (tb != null && tb.enabled != visible) tb.enabled = visible;
        }

        public static void RestoreOverlayCanvases()
        {
            foreach (var kv in _overlayOriginal) if (kv.Key != null) kv.Key.enabled = kv.Value;
            _overlayOriginal.Clear();
            foreach (var tb in _topBars) if (tb != null) tb.enabled = true;
            _topBars.Clear();
        }

        /// <summary>Spawns units in a loose, slightly irregular block (rows x cols, jitter metres) so lines look alive.</summary>
        public static List<Unit> SpawnLoose(string defId, PlayerSlot owner, Vector3 center, float yaw, int rows, int cols, float spacing, float jitter, List<Unit> into = null)
        {
            into ??= new List<Unit>();
            var rot = Quaternion.Euler(0f, yaw, 0f);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var local = new Vector3((c - (cols - 1) * 0.5f) * spacing + Random.Range(-jitter, jitter), 0f,
                                            -(r - (rows - 1) * 0.5f) * spacing + Random.Range(-jitter, jitter));
                    var u = SpawnUnit(defId, owner, center + rot * local, yaw + Random.Range(-8f, 8f));
                    if (u != null) into.Add(u);
                }
            return into;
        }

        /// <summary>Removes every unit of the owner within radius (clears a stage of scene clutter, e.g. starting workers).</summary>
        public static void ClearUnits(Vector3 c, float radius, bool includeAnimals = false)
        {
            var kill = new List<Unit>();
            foreach (var u in Unit.Active)
            {
                if (u == null || u.IsDead || Flat2(u.transform.position, c) > radius * radius) continue;
                bool animal = u.Role == UnitRole.Animal || u.Role == UnitRole.Beast;
                if (animal && !includeAnimals) continue;
                kill.Add(u);
            }
            foreach (var u in kill) if (u != null) EntitySpawner.Destroy(u.gameObject);
        }

        /// <summary>Warm, low "golden hour" key light. strength 0..1 blends from the scene light to the golden look.</summary>
        public static void GoldenLight(float yaw = 300f, float pitch = 24f, float intensity = 2.3f, Color? tint = null)
        {
            foreach (var l in Object.FindObjectsByType<Light>())
            {
                if (l.type != LightType.Directional || l.name != "Directional Light") continue;
                l.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
                l.color = tint ?? new Color(1f, 0.80f, 0.58f);
                l.intensity = intensity;
                l.shadowStrength = 0.85f;
            }
        }

        public static void SetField(object target, string field, object value)
        {
            var f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f != null) f.SetValue(target, value);
        }

        public static object GetField(object target, string field)
        {
            var f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return f?.GetValue(target);
        }

        public static object Call(object target, string method, params object[] args)
        {
            var m = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return m?.Invoke(target, args);
        }
    }

    static class GameDatabaseProxy
    {
        public static int Pop(string defId) =>
            Emberfront.Data.GameDatabase.TryGetUnit(defId, out var d) ? Mathf.Max(1, d.pop) : 1;
    }
}
