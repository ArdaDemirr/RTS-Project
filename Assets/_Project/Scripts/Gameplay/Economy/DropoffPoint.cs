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
        [SerializeField] private float dropoffDistance = 3.5f;

        private Building _building;
        private Collider _collider;

        public PlayerSlot Owner => owner;
        public bool AcceptsWood => acceptsWood;
        public bool AcceptsFood => acceptsFood;
        public bool AcceptsGold => acceptsGold;
        public Building Building => _building;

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
        }

        private void OnDestroy()
        {
            _allDropoffs.Remove(this);
        }

        public static void CleanupDeadReferences()
        {
            _allDropoffs.RemoveAll(d => d == null);
        }

        public void Configure(PlayerSlot playerOwner, bool wood, bool food, bool gold, float distance = 3.5f)
        {
            owner = playerOwner;
            acceptsWood = wood;
            acceptsFood = food;
            acceptsGold = gold;
            dropoffDistance = distance;

            if (_building == null) _building = GetComponent<Building>();
            if (_collider == null) _collider = GetComponent<Collider>();

            if (!_allDropoffs.Contains(this))
            {
                _allDropoffs.Add(this);
            }
        }

        private void ConfigureFromBuildingDef()
        {
            if (_building == null) return;

            string id = _building.BuildingId?.ToLowerInvariant();
            if (id == "town_center")
            {
                acceptsWood = true;
                acceptsFood = true;
                acceptsGold = true;
                dropoffDistance = 4.0f;
            }
            else if (id == "lumber_camp")
            {
                acceptsWood = true;
                acceptsFood = false;
                acceptsGold = false;
                dropoffDistance = 2.5f;
            }
            else if (id == "mining_camp")
            {
                acceptsWood = false;
                acceptsFood = false;
                acceptsGold = true;
                dropoffDistance = 2.5f;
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

            switch (type)
            {
                case ResourceType.Wood: return acceptsWood;
                case ResourceType.Food: return acceptsFood;
                case ResourceType.Gold: return acceptsGold;
                default: return false;
            }
        }

        public Vector3 GetClosestDropoffPosition(Vector3 workerPos)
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

            float offsetDist = dropoffDistance;
            if (_collider != null)
            {
                Vector3 closestOnBounds = _collider.ClosestPoint(center + dir * 20f);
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
