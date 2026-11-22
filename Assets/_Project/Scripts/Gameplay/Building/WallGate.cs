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

        Transform _doorRoot;
        Transform _leftHinge, _rightHinge;
        Renderer _leftRenderer, _rightRenderer, _visualRef;
        BoxCollider _barrierCollider;
        float _doorHeight, _door01;
        bool _wasOpen;

        public bool IsOpen { get; private set; }
        public int LinkCount => _links.Count;
        public static IReadOnlyList<WallGate> Active => _gates;
        public BoxCollider BarrierCollider => _barrierCollider;
        public Transform LeftHinge => _leftHinge;
        public Transform RightHinge => _rightHinge;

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
                bool nextOpen = ShouldOpen(passable, OwnUnitNear());
                if (nextOpen != IsOpen)
                {
                    IsOpen = nextOpen;
                    OnOpenStateChanged(IsOpen);
                }
            }

            if (passable)
            {
                EnforceEnemyBreachBarrier();
            }
            AnimateDoor(passable);
        }

        void OnOpenStateChanged(bool open)
        {
            var catalog = SoundEffectCatalog.Instance;
            if (catalog != null)
            {
                var clip = open ? catalog.GetRandomGateOpen() : catalog.GetRandomGateClose();
                if (clip != null)
                {
                    SoundEffectCatalog.PlayAtPosition(clip, transform.position, 0.85f);
                }
            }
        }

        void EnforceEnemyBreachBarrier()
        {
            var box = GetComponent<BoxCollider>();
            float halfDepth = box != null ? box.size.z * Mathf.Abs(transform.lossyScale.z) * 0.5f : 0.8f;
            float halfWidth = DoorWidth * 0.5f + 0.35f;
            float depthLimit = halfDepth + 0.9f;

            var units = Unit.Active;
            if (units == null) return;

            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || u.IsDead) continue;

                // Friendly units: ignore collision with barrier collider when open
                if (u.Owner == _building.Owner)
                {
                    if (_barrierCollider != null && u.Collider != null)
                    {
                        Physics.IgnoreCollision(u.Collider, _barrierCollider, IsOpen);
                    }
                    continue;
                }

                // Enemy units: ALWAYS block collision with barrier collider
                if (_barrierCollider != null && u.Collider != null)
                {
                    Physics.IgnoreCollision(u.Collider, _barrierCollider, false);
                }

                // If authority/host, prevent enemy agent from penetrating the doorway threshold
                if (GameAuthority.IsAuthority && u.Agent != null && u.Agent.isActiveAndEnabled)
                {
                    Vector3 localPos = transform.InverseTransformPoint(u.transform.position);
                    // Check if within doorway box: X within door width, Y near ground, Z within gate thickness
                    if (Mathf.Abs(localPos.x) <= halfWidth && Mathf.Abs(localPos.z) <= depthLimit && localPos.y >= -1f && localPos.y <= 4f)
                    {
                        // Repel outwards along local Z
                        float sign = localPos.z >= 0f ? 1f : -1f;
                        localPos.z = sign * (depthLimit + 0.25f);
                        Vector3 repelledPos = transform.TransformPoint(localPos);
                        u.Agent.Warp(repelledPos);
                        u.Agent.ResetPath();
                    }
                }
            }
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
            if (_doorRoot == null && !BuildDoor()) return;
            float target = IsOpen ? 1f : 0f;
            _door01 = Mathf.MoveTowards(_door01, target, DoorSpeed * Time.deltaTime);
            float angle = Mathf.SmoothStep(0f, 95f, _door01);
            if (_leftHinge != null) _leftHinge.localRotation = Quaternion.Euler(0f, -angle, 0f);
            if (_rightHinge != null) _rightHinge.localRotation = Quaternion.Euler(0f, angle, 0f);

            // follows the gate's own model: hidden in fog, during construction and once the gate is destroyed
            bool visible = passable && _visualRef != null && _visualRef.gameObject.activeInHierarchy && !_visualRef.forceRenderingOff;
            if (_leftRenderer != null) _leftRenderer.forceRenderingOff = !visible;
            if (_rightRenderer != null) _rightRenderer.forceRenderingOff = !visible;
            if (_barrierCollider != null) _barrierCollider.enabled = passable;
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

            var rootGo = new GameObject("GateDoorRoot");
            rootGo.transform.SetParent(transform, false);
            rootGo.transform.localPosition = new Vector3(box != null ? box.center.x : 0f, 0f, box != null ? box.center.z : 0f);
            rootGo.transform.localRotation = Quaternion.identity;
            _doorRoot = rootGo.transform;

            _barrierCollider = rootGo.AddComponent<BoxCollider>();
            _barrierCollider.size = new Vector3(DoorWidth, wallHeight, Mathf.Clamp(depth * 0.5f, 0.4f, 0.8f));
            _barrierCollider.center = new Vector3(0f, wallHeight * 0.5f, 0f);
            _barrierCollider.isTrigger = false;

            var mat = new Material(RuntimeShaders.Lit) { name = "M_GateDoor" };
            var wood = new Color(0.47f, 0.31f, 0.17f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", wood);
            mat.color = wood;

            float halfWidth = DoorWidth * 0.5f;
            float wingThickness = Mathf.Clamp(depth * 0.22f, 0.15f, 0.3f);

            // Left wing & hinge
            var leftHingeGo = new GameObject("LeftHinge");
            leftHingeGo.transform.SetParent(_doorRoot, false);
            leftHingeGo.transform.localPosition = new Vector3(-halfWidth, 0f, 0f);
            _leftHinge = leftHingeGo.transform;

            var leftWing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftWing.name = "LeftWing";
            var colL = leftWing.GetComponent<Collider>();
            if (colL != null) { if (Application.isPlaying) Destroy(colL); else DestroyImmediate(colL); }
            leftWing.transform.SetParent(_leftHinge, false);
            leftWing.transform.localPosition = new Vector3(halfWidth * 0.5f, _doorHeight * 0.5f, 0f);
            leftWing.transform.localRotation = Quaternion.identity;
            leftWing.transform.localScale = new Vector3(halfWidth * 0.98f, _doorHeight, wingThickness);
            _leftRenderer = leftWing.GetComponent<Renderer>();
            _leftRenderer.sharedMaterial = mat;
            _leftRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Right wing & hinge
            var rightHingeGo = new GameObject("RightHinge");
            rightHingeGo.transform.SetParent(_doorRoot, false);
            rightHingeGo.transform.localPosition = new Vector3(halfWidth, 0f, 0f);
            _rightHinge = rightHingeGo.transform;

            var rightWing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rightWing.name = "RightWing";
            var colR = rightWing.GetComponent<Collider>();
            if (colR != null) { if (Application.isPlaying) Destroy(colR); else DestroyImmediate(colR); }
            rightWing.transform.SetParent(_rightHinge, false);
            rightWing.transform.localPosition = new Vector3(-halfWidth * 0.5f, _doorHeight * 0.5f, 0f);
            rightWing.transform.localRotation = Quaternion.identity;
            rightWing.transform.localScale = new Vector3(halfWidth * 0.98f, _doorHeight, wingThickness);
            _rightRenderer = rightWing.GetComponent<Renderer>();
            _rightRenderer.sharedMaterial = mat;
            _rightRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            return true;
        }
    }
}
