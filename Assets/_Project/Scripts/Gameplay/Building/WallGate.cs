using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// TASKS 5.1 gate (wall_door). The gate always carves the NavMesh like a wall, so it blocks everyone. On the host
    /// (where pathing runs) a finished gate adds NavMesh links across its doorway in a per-team area
    /// (<see cref="P1GateArea"/> / <see cref="P2GateArea"/>). Every unit's agent area mask contains only its own team's
    /// gate area, so own units plan paths through the gate from any distance while enemies cannot use it at all.
    /// Enemies that somehow end up on one of these links (mask changed after planning) are put back where they came from.
    /// Visual (every peer): a procedural door leaf sinks into the ground while an own unit is near.
    /// Added to gate sites by BuildingPlacementManager.SpawnSite (host) and BuildingNetSync (clients).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Building))]
    public class WallGate : MonoBehaviour
    {
        /// <summary>Visual only: the door opens while an own unit is this close.</summary>
        public const float OpenRadius = 7f;
        /// <summary>NavMesh area index of P1's gate links (unnamed area, cost 1).</summary>
        public const int P1GateArea = 29;
        /// <summary>NavMesh area index of P2's gate links.</summary>
        public const int P2GateArea = 30;
        public const int AllGateAreasMask = (1 << P1GateArea) | (1 << P2GateArea);
        /// <summary>Opening the links run through (also the door leaf width).</summary>
        public const float DoorWidth = 3f;
        /// <summary>Links per agent type, side by side across the doorway (more than one unit can cross at once).</summary>
        public const int LanesPerAgentType = 3;
        const float LinkClearance = 0.7f;      // past the carve (agent radius) on each side
        const float CheckInterval = 0.25f;
        const float DoorSpeed = 2.5f;          // fraction of full travel per second

        static readonly List<WallGate> _gates = new List<WallGate>();
        static int _enforcedFrame = -1;

        Building _building;
        float _timer;
        readonly List<NavMeshLinkInstance> _links = new List<NavMeshLinkInstance>();
        PlayerSlot _linkOwner = PlayerSlot.None;
        Vector3 _linkPos;
        Quaternion _linkRot;

        Transform _door;
        Renderer _doorRenderer, _visualRef;
        float _doorHeight, _door01;

        public bool IsOpen { get; private set; }
        public int LinkCount => _links.Count;
        public static IReadOnlyList<WallGate> Active => _gates;

        public static bool IsGateId(string buildingId) => BuildingDef.NormalizeId(buildingId) == "wall_door";

        /// <summary>Pure rule for the door visual: open only when finished and an own unit is near.</summary>
        public static bool ShouldOpen(bool constructed, bool ownUnitNear) => constructed && ownUnitNear;

        /// <summary>Gate link area of a team, -1 for neutral.</summary>
        public static int GateAreaFor(PlayerSlot owner) =>
            owner == PlayerSlot.P1 ? P1GateArea : owner == PlayerSlot.P2 ? P2GateArea : -1;

        /// <summary>Agent area mask for a unit of this team: its own gate area on, every other team's gate area off.</summary>
        public static int AreaMaskFor(int currentMask, PlayerSlot owner)
        {
            int mask = currentMask & ~AllGateAreasMask;
            int area = GateAreaFor(owner);
            if (area >= 0) mask |= 1 << area;
            return mask;
        }

        /// <summary>Only the gate owner's units may cross.</summary>
        public static bool MayCross(PlayerSlot gateOwner, PlayerSlot unitOwner) =>
            gateOwner != PlayerSlot.None && unitOwner == gateOwner;

        /// <summary>
        /// World endpoints of one link lane: through the gate along its local Z (the wall runs along local X),
        /// lateral metres off the centre, reaching clearance past each face of a gate halfDepth thick.
        /// </summary>
        public static void LinkEndpoints(Vector3 center, Quaternion rotation, float halfDepth, float clearance, float lateral,
                                         out Vector3 start, out Vector3 end)
        {
            Vector3 across = rotation * Vector3.forward;
            Vector3 side = rotation * Vector3.right;
            Vector3 c = center + side * lateral;
            float reach = halfDepth + clearance;
            start = c - across * reach;
            end = c + across * reach;
        }

        /// <summary>Lateral offsets of the lanes, centred in the doorway.</summary>
        public static float LaneOffset(int lane, int lanes, float width)
        {
            if (lanes <= 1) return 0f;
            float step = width * 0.6f / (lanes - 1);
            return -width * 0.3f + step * lane;
        }

        void Awake() => _building = GetComponent<Building>();

        void OnEnable() { if (!_gates.Contains(this)) _gates.Add(this); }

        void OnDisable()
        {
            _gates.Remove(this);
            RemoveLinks();
        }

        void OnDestroy()
        {
            _gates.Remove(this);
            RemoveLinks();
        }

        void Update()
        {
            if (_building == null) _building = GetComponent<Building>();
            if (_building == null) return;
            bool passable = _building.IsConstructed && !_building.IsDead;

            if (GameAuthority.IsAuthority) EnforceTeamMasks();

            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                _timer = CheckInterval;
                if (GameAuthority.IsAuthority) UpdateLinks(passable);
                IsOpen = ShouldOpen(passable, OwnUnitNear());
            }
            AnimateDoor(passable);
        }

        // ── Pathing (host) ──────────────────────────────────────────────

        void UpdateLinks(bool passable)
        {
            if (!passable) { RemoveLinks(); return; }
            bool moved = (transform.position - _linkPos).sqrMagnitude > 0.01f || Quaternion.Angle(transform.rotation, _linkRot) > 0.5f;
            if (_links.Count > 0 && _linkOwner == _building.Owner && !moved) return;
            BuildLinks();
        }

        void BuildLinks()
        {
            RemoveLinks();
            _linkOwner = _building.Owner;
            _linkPos = transform.position;
            _linkRot = transform.rotation;
            int area = GateAreaFor(_linkOwner);
            if (area < 0) return;

            var box = GetComponent<BoxCollider>();
            float halfDepth = box != null ? box.size.z * Mathf.Abs(transform.lossyScale.z) * 0.5f : 0.8f;
            Vector3 center = box != null ? transform.TransformPoint(new Vector3(box.center.x, 0f, box.center.z)) : transform.position;

            int types = NavMesh.GetSettingsCount();
            for (int t = 0; t < types; t++)
            {
                var settings = NavMesh.GetSettingsByIndex(t);
                for (int lane = 0; lane < LanesPerAgentType; lane++)
                {
                    LinkEndpoints(center, transform.rotation, halfDepth, settings.agentRadius + LinkClearance,
                                  LaneOffset(lane, LanesPerAgentType, DoorWidth), out var a, out var b);
                    var data = new NavMeshLinkData
                    {
                        startPosition = Snap(a),
                        endPosition = Snap(b),
                        width = 0f,
                        costModifier = -1f,
                        bidirectional = true,
                        area = area,
                        agentTypeID = settings.agentTypeID
                    };
                    var link = NavMesh.AddLink(data);
                    if (!NavMesh.IsLinkValid(link)) continue;
                    NavMesh.SetLinkOwner(link, this);
                    _links.Add(link);
                }
            }
        }

        static Vector3 Snap(Vector3 p) => NavMesh.SamplePosition(p, out var hit, 2f, NavMesh.AllAreas) ? hit.position : p;

        void RemoveLinks()
        {
            for (int i = 0; i < _links.Count; i++) if (NavMesh.IsLinkValid(_links[i])) NavMesh.RemoveLink(_links[i]);
            _links.Clear();
        }

        /// <summary>
        /// Once per frame while any gate exists (host): every unit's agent mask allows only its own team's gate links,
        /// so spawned units are covered before they plan; an enemy already on a gate link is sent back to its start.
        /// </summary>
        static void EnforceTeamMasks()
        {
            if (_enforcedFrame == Time.frameCount) return;
            _enforcedFrame = Time.frameCount;
            var units = Unit.Active;
            if (units == null) return;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null) continue;
                var agent = u.Agent;
                if (agent == null) continue;
                int mask = AreaMaskFor(agent.areaMask, u.Owner);
                if (agent.areaMask != mask) agent.areaMask = mask;

                if (!agent.isActiveAndEnabled || !agent.isOnNavMesh || !agent.isOnOffMeshLink) continue;
                var data = agent.currentOffMeshLinkData;
                var gate = GateNear(data.startPos);
                if (gate == null || MayCross(gate._linkOwner, u.Owner)) continue;
                agent.Warp(data.startPos);
                agent.ResetPath();
            }
        }

        static WallGate GateNear(Vector3 linkStart)
        {
            for (int i = 0; i < _gates.Count; i++)
            {
                var g = _gates[i];
                if (g == null || g._links.Count == 0) continue;
                Vector3 d = linkStart - g._linkPos; d.y = 0f;
                if (d.sqrMagnitude <= 36f) return g;   // lanes start within ~3 m of the gate centre
            }
            return null;
        }

        bool OwnUnitNear()
        {
            var units = Unit.Active;
            if (units == null) return false;
            Vector3 c = transform.position;
            float r2 = OpenRadius * OpenRadius;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || u.IsDead || u.Owner != _building.Owner) continue;
                Vector3 d = u.transform.position - c; d.y = 0f;
                if (d.sqrMagnitude <= r2) return true;
            }
            return false;
        }

        // ── Door visual (every peer) ────────────────────────────────────

        void AnimateDoor(bool passable)
        {
            if (_door == null && !BuildDoor()) return;
            float target = IsOpen ? 1f : 0f;
            _door01 = Mathf.MoveTowards(_door01, target, DoorSpeed * Time.deltaTime);
            float y = _doorHeight * 0.5f - _doorHeight * 0.97f * Mathf.SmoothStep(0f, 1f, _door01);
            _door.localPosition = new Vector3(_door.localPosition.x, y, _door.localPosition.z);

            // follows the gate's own model: hidden in fog, during construction and once the gate is destroyed
            bool visible = passable && _visualRef != null && _visualRef.gameObject.activeInHierarchy && !_visualRef.forceRenderingOff;
            _doorRenderer.forceRenderingOff = !visible;
        }

        bool BuildDoor()
        {
            var visualRoot = transform.Find("Visual");
            _visualRef = visualRoot != null ? visualRoot.GetComponentInChildren<Renderer>(true) : null;
            if (_visualRef == null) return false;

            var box = GetComponent<BoxCollider>();
            float wallHeight = box != null ? box.size.y : 3.4f;
            float depth = box != null ? box.size.z : 1.5f;
            _doorHeight = wallHeight * 0.62f;

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "GateDoor";
            var col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(box != null ? box.center.x : 0f, _doorHeight * 0.5f, box != null ? box.center.z : 0f);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(DoorWidth * 0.95f, _doorHeight, Mathf.Clamp(depth * 0.25f, 0.2f, 0.4f));

            _doorRenderer = go.GetComponent<Renderer>();
            var mat = new Material(RuntimeShaders.Lit) { name = "M_GateDoor" };
            var wood = new Color(0.47f, 0.31f, 0.17f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", wood);
            mat.color = wood;
            _doorRenderer.sharedMaterial = mat;
            _doorRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _door = go.transform;
            return true;
        }
    }
}
