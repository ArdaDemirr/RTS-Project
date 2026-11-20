using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Represents a dropoff location where workers can deposit gathered resources (e.g. Town Center, Camps).
    /// </summary>
    [DisallowMultipleComponent]
    public class DropoffPoint : MonoBehaviour
    {
        private static readonly List<DropoffPoint> _allDropoffs = new List<DropoffPoint>();
        public static IReadOnlyList<DropoffPoint> AllDropoffs => _allDropoffs;

        [Header("Dropoff Settings")]
        [SerializeField] private PlayerSlot owner = PlayerSlot.P1;
        [SerializeField] private bool acceptsWood = true;
        [SerializeField] private bool acceptsFood = true;
        [SerializeField] private bool acceptsGold = true;
        [SerializeField] private bool acceptsStone = true;
        [SerializeField] private float dropoffDistance = 3.5f;

        private Building _building;
        private Collider _collider;
        private bool _isCustomConfigured = false;
        private readonly List<Gatherer> _approachingWorkers = new List<Gatherer>();

        public PlayerSlot Owner => _building != null ? _building.Owner : owner;
        public bool AcceptsWood => acceptsWood;
        public bool AcceptsFood => acceptsFood;
        public bool AcceptsGold => acceptsGold;
        public bool AcceptsStone => acceptsStone;
        public Building Building => _building;
        public float DropoffDistance => dropoffDistance;

        private void Awake()
        {
            _building = GetComponent<Building>();
            _collider = GetComponent<Collider>();
            ConfigureFromBuildingDef();
        }

        private void OnEnable()
        {
            if (!_allDropoffs.Contains(this))
            {
                _allDropoffs.Add(this);
            }
        }

        private void OnDisable()
        {
            _allDropoffs.Remove(this);
            _approachingWorkers.Clear();
        }

        private void OnDestroy()
        {
            _allDropoffs.Remove(this);
            _approachingWorkers.Clear();
        }

        public static void CleanupDeadReferences()
        {
            _allDropoffs.RemoveAll(d => d == null);
        }

        public void RegisterWorker(Gatherer worker)
        {
            _approachingWorkers.RemoveAll(w => w == null);
            if (worker != null && !_approachingWorkers.Contains(worker))
            {
                _approachingWorkers.Add(worker);
            }
        }

        public void UnregisterWorker(Gatherer worker)
        {
            if (worker != null)
            {
                _approachingWorkers.Remove(worker);
            }
        }

        /// <param name="stone">Stone drop-off; null = same as gold (town centre and mining camp take both).</param>
        public void Configure(PlayerSlot playerOwner, bool wood, bool food, bool gold, float distance = 3.5f, bool? stone = null)
        {
            _isCustomConfigured = true;
            owner = playerOwner;
            acceptsWood = wood;
            acceptsFood = food;
            acceptsGold = gold;
            acceptsStone = stone ?? gold;
            dropoffDistance = distance;

            if (_building == null) _building = GetComponent<Building>();
            if (_collider == null) _collider = GetComponent<Collider>();

            if (!_allDropoffs.Contains(this))
            {
                _allDropoffs.Add(this);
            }
        }

        public void ConfigureFromBuildingDef()
        {
            if (_building == null) _building = GetComponent<Building>();
            if (_building == null) return;

            string id = _building.CanonicalBuildingId?.ToLowerInvariant();
            if (string.IsNullOrEmpty(id)) id = _building.BuildingId?.ToLowerInvariant();
            if (string.IsNullOrEmpty(id)) return;

            if (id == "town_center" || id == "towncenter" || id.Contains("town") || id.Contains("center"))
            {
                acceptsWood = true;
                acceptsFood = true;
                acceptsGold = true;
                acceptsStone = true;
                dropoffDistance = 4.2f;
            }
            else if (id == "lumber_camp" || id == "lumbermill" || id.Contains("lumber"))
            {
                acceptsWood = true;
                acceptsFood = false;
                acceptsGold = false;
                acceptsStone = false;
                dropoffDistance = 2.8f;
            }
            else if (id == "mining_camp" || id == "minecamp" || id.Contains("mine"))
            {
                acceptsWood = false;
                acceptsFood = false;
                acceptsGold = true;
                acceptsStone = true;
                dropoffDistance = 2.8f;
            }
            else if (id == "windmill" || id == "mill" || id.Contains("mill") || id.Contains("farm"))
            {
                acceptsWood = false;
                acceptsFood = true;
                acceptsGold = false;
                acceptsStone = false;
                dropoffDistance = 2.8f;
            }
        }

        public bool Accepts(ResourceType type)
        {
            if (_building == null) _building = GetComponent<Building>();
            // Building must be constructed to accept resources
            if (_building != null && !_building.IsConstructed)
            {
                return false;
            }

            if (!_isCustomConfigured)
            {
                ConfigureFromBuildingDef();
            }

            switch (type)
            {
                case ResourceType.Wood: return acceptsWood;
                case ResourceType.Food: return acceptsFood;
                case ResourceType.Gold: return acceptsGold;
                case ResourceType.Stone: return acceptsStone;
                default: return false;
            }
        }

        /// <summary>
        /// Calculates a distributed approach destination along the perimeter of this drop-off building.
        /// Spreads multiple workers into non-overlapping perimeter slots, and supports angle offsets when circling around obstacles.
        /// </summary>
        public Vector3 GetClosestDropoffPosition(Vector3 workerPos, Gatherer worker = null, float angleOffsetDeg = 0f)
        {
            Vector3 center = transform.position;
            Vector3 dir = (workerPos - center);
            dir.y = 0f;

            if (dir.sqrMagnitude < 0.001f)
            {
                dir = Vector3.forward;
            }
            else
            {
                dir.Normalize();
            }

            // Distribute workers into distinct fan-out slots to prevent crowding a single point
            if (worker != null)
            {
                RegisterWorker(worker);
                int slot = _approachingWorkers.IndexOf(worker);
                if (slot > 0)
                {
                    float baseAngle = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    float fanOffset = ((slot % 8) - 3.5f) * 20f;
                    float rad = (baseAngle + fanOffset + angleOffsetDeg) * Mathf.Deg2Rad;
                    dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                }
                else if (Mathf.Abs(angleOffsetDeg) > 0.01f)
                {
                    float baseAngle = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    float rad = (baseAngle + angleOffsetDeg) * Mathf.Deg2Rad;
                    dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                }
            }
            else if (Mathf.Abs(angleOffsetDeg) > 0.01f)
            {
                float baseAngle = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                float rad = (baseAngle + angleOffsetDeg) * Mathf.Deg2Rad;
                dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            }

            float offsetDist = dropoffDistance;
            if (_collider != null)
            {
                Vector3 closestOnBounds = _collider.ClosestPoint(center + dir * 25f);
                offsetDist = Vector3.Distance(center, closestOnBounds) + 0.9f;
            }

            Vector3 candidatePos = center + dir * offsetDist;

            if (NavMesh.SamplePosition(candidatePos, out NavMeshHit hit, 4.0f, NavMesh.AllAreas))
            {
                return hit.position;
            }

            return candidatePos;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, dropoffDistance);
        }
    }

    /// <summary>
    /// Utility for querying nearby dropoff locations.
    /// </summary>
    public static class DropoffLocator
    {
        public static DropoffPoint FindClosest(Vector3 workerPos, ResourceType resourceType, PlayerSlot owner)
        {
            DropoffPoint.CleanupDeadReferences();
            var all = DropoffPoint.AllDropoffs;
            DropoffPoint closest = null;
            float closestDistSqr = float.MaxValue;

            for (int i = 0; i < all.Count; i++)
            {
                var dropoff = all[i];
                if (dropoff == null) continue;
                if (dropoff.Owner != owner && dropoff.Owner != PlayerSlot.None) continue;
                if (!dropoff.Accepts(resourceType)) continue;

                float distSqr = (dropoff.transform.position - workerPos).sqrMagnitude;
                if (distSqr < closestDistSqr)
                {
                    closestDistSqr = distSqr;
                    closest = dropoff;
                }
            }

            return closest;
        }
    }
}
