using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>Plain data for one possible target, so target selection can be tested without scene objects.</summary>
    public struct DefenseCandidate
    {
        public Vector3 Position;
        public PlayerSlot Owner;
        public bool IsDead;
        public bool IsAnimal;

        public DefenseCandidate(Vector3 position, PlayerSlot owner, bool isDead, bool isAnimal)
        {
            Position = position; Owner = owner; IsDead = isDead; IsAnimal = isAnimal;
        }
    }

    /// <summary>Pure rules for building defence (no Unity scene access).</summary>
    public static class BuildingDefenseRules
    {
        /// <summary>Only a finished, standing building of a real player shoots.</summary>
        public static bool CanFire(bool isConstructed, bool isDead, PlayerSlot owner)
            => isConstructed && !isDead && (owner == PlayerSlot.P1 || owner == PlayerSlot.P2);

        /// <summary>Enemy player units only: own units, neutral units and animals are ignored.</summary>
        public static bool IsHostile(PlayerSlot defender, DefenseCandidate c)
            => !c.IsDead && !c.IsAnimal && c.Owner != PlayerSlot.None && c.Owner != defender;

        /// <summary>Range in the data counts from the building's edge, so the footprint radius is added.</summary>
        public static float Reach(float range, float footprintRadius) => Mathf.Max(0f, range) + Mathf.Max(0f, footprintRadius);

        /// <summary>Index of the nearest hostile candidate within reach (ground distance), or -1.</summary>
        public static int SelectNearest(Vector3 origin, float reach, PlayerSlot defender, IReadOnlyList<DefenseCandidate> candidates)
        {
            if (candidates == null || reach <= 0f) return -1;
            int best = -1;
            float bestSqr = reach * reach;
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (!IsHostile(defender, c)) continue;
                float dx = c.Position.x - origin.x, dz = c.Position.z - origin.z;
                float d = dx * dx + dz * dz;
                if (d <= bestSqr) { bestSqr = d; best = i; }
            }
            return best;
        }

        /// <summary>Arrow damage: combat.json multiplier for the building id (1.0 when it has no row) minus target armor.</summary>
        public static int Damage(int baseDamage, float multiplier, int targetArmor)
            => GameRules.CalculateDamage(baseDamage, multiplier, 0, targetArmor, 0);
    }

    /// <summary>
    /// Data-driven building defence: a completed building whose buildings.json entry has an "attack" block shoots an
    /// arrow (the archers' Projectile) at the nearest enemy unit in range. The host/offline authority picks targets and
    /// the projectile deals damage on arrival; clients get ShotCount/LastShotTarget through BuildingNetSync and spawn a
    /// visual-only arrow (no target, zero damage). Added at runtime by Building.EnsureDefense. No Fusion here.
    /// </summary>
    [DisallowMultipleComponent]
    public class BuildingDefense : MonoBehaviour
    {
        const float IdleScanInterval = 0.25f;

        Building _building;
        float _cooldown;
        int _remoteShotCount;
        bool _remoteInit;
        static readonly List<DefenseCandidate> _candidates = new List<DefenseCandidate>(64);
        static readonly List<Unit> _units = new List<Unit>(64);

        /// <summary>Shots fired so far (host); replicated so clients can replay arrows.</summary>
        public int ShotCount { get; private set; }
        /// <summary>Where the last arrow was aimed (host); replicated with ShotCount.</summary>
        public Vector3 LastShotTarget { get; private set; }

        Building Owner => _building != null ? _building : (_building = GetComponent<Building>());

        /// <summary>The attack block for this building, or null when it has none.</summary>
        public BuildingAttackDef Attack
        {
            get
            {
                var b = Owner;
                if (b == null) return null;
                return GameDatabase.TryGetBuilding(b.CanonicalBuildingId, out var def) && def.HasAttack ? def.attack : null;
            }
        }

        void Update()
        {
            // only the authority picks targets and deals damage; clients replay shots via ApplyRemoteShots
            if (!GameAuthority.IsAuthority) return;
            Tick(Time.deltaTime);
        }

        /// <summary>Advance the shot timer and fire when ready. Returns true when an arrow was fired.</summary>
        public bool Tick(float dt)
        {
            var b = Owner;
            if (b == null || !BuildingDefenseRules.CanFire(b.IsConstructed, b.IsDead, b.Owner)) return false;
            var attack = Attack;
            if (attack == null) return false;

            _cooldown -= dt;
            if (_cooldown > 0f) return false;

            var target = FindTarget(b, attack);
            if (target == null) { _cooldown = IdleScanInterval; return false; }

            Fire(b, attack, target);
            _cooldown = attack.interval;
            return true;
        }

        Unit FindTarget(Building b, BuildingAttackDef attack)
        {
            _candidates.Clear();
            _units.Clear();
            var active = Unit.Active;
            for (int i = 0; i < active.Count; i++)
            {
                var u = active[i];
                if (u == null || u.IsGarrisoned) continue;
                bool animal = u.Role == UnitRole.Animal || u.Role == UnitRole.Beast;
                _units.Add(u);
                _candidates.Add(new DefenseCandidate(u.transform.position, u.Owner, u.IsDead, animal));
            }
            var pState = PlayerState.Get(b.Owner);
            float extraRange = pState?.TechEffects != null ? pState.TechEffects.GetBuildingRangeBonus(b.CanonicalBuildingId) : 0f;
            int idx = BuildingDefenseRules.SelectNearest(transform.position, BuildingDefenseRules.Reach(attack.range + extraRange, b.FootprintRadius), b.Owner, _candidates);
            return idx >= 0 ? _units[idx] : null;
        }

        void Fire(Building b, BuildingAttackDef attack, Unit target)
        {
            var pState = PlayerState.Get(b.Owner);
            int age = pState != null ? pState.Age : 1;
            int baseDmg = GameDatabase.TryGetBuilding(b.CanonicalBuildingId, out var bDef) ? bDef.GetAttackDamageForAge(age) : attack.damage;
            int techAtkBonus = pState?.TechEffects != null ? pState.TechEffects.GetBuildingAttackBonus(b.CanonicalBuildingId) : 0;
            float mult = GameDatabase.Multiplier(b.CanonicalBuildingId, target.ArmorClass);
            int damage = BuildingDefenseRules.Damage(baseDmg + techAtkBonus, mult, target.EffectiveArmor);
            Vector3 aim = target.transform.position;
            Projectile.Spawn(ProjectileType.Arrow, MuzzlePosition(), target, null, aim, damage, null);
            LastShotTarget = aim;
            ShotCount++;

            // Additional defense arrows based on garrisoned unit count (TASKS 3.6)
            if (TryGetComponent<BuildingGarrison>(out var garrison) && garrison.Count > 0)
            {
                int extraArrows = Mathf.Min(garrison.Count, 8);
                for (int i = 0; i < extraArrows; i++)
                {
                    Unit extraTarget = target;
                    if (_units.Count > 1)
                    {
                        int rndIdx = UnityEngine.Random.Range(0, _units.Count);
                        var cand = _units[rndIdx];
                        if (cand != null && !cand.IsDead && !cand.IsGarrisoned && cand.Owner != b.Owner)
                        {
                            extraTarget = cand;
                        }
                    }

                    Vector3 extraAim = extraTarget.transform.position;
                    Vector3 jitter = new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(-0.2f, 0.35f), UnityEngine.Random.Range(-0.35f, 0.35f));
                    Projectile.Spawn(ProjectileType.Arrow, MuzzlePosition() + jitter, extraTarget, null, extraAim, damage, null);
                    ShotCount++;
                }
            }

            // the Projectile reports no attacker for building arrows, so tell the unit who shot it (idle soldiers fight back)
            if (target.TryGetComponent<UnitCombat>(out var combat)) combat.HandleAttackedByBuilding(b);
        }

        Vector3 MuzzlePosition()
        {
            // top of the building (collider bounds when present), slightly below the roof line
            if (TryGetComponent<Collider>(out var col) && col.enabled)
            {
                var bounds = col.bounds;
                return new Vector3(bounds.center.x, Mathf.Max(bounds.center.y, bounds.max.y - 0.5f), bounds.center.z);
            }
            return transform.position + Vector3.up * 4f;
        }

        /// <summary>
        /// Client side: the host's shot counter changed, so show an arrow flying to where the host aimed. The arrow has
        /// no target and zero damage: HP still comes only from the host's replicated state.
        /// </summary>
        public void ApplyRemoteShots(int shotCount, Vector3 target)
        {
            if (!_remoteInit) { _remoteInit = true; _remoteShotCount = shotCount; return; }
            if (shotCount == _remoteShotCount) return;
            int diff = Mathf.Clamp(shotCount - _remoteShotCount, 1, 9);
            _remoteShotCount = shotCount;
            for (int i = 0; i < diff; i++)
            {
                Vector3 jitter = i == 0 ? Vector3.zero : new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(-0.2f, 0.35f), UnityEngine.Random.Range(-0.35f, 0.35f));
                Projectile.Spawn(ProjectileType.Arrow, MuzzlePosition() + jitter, null, null, target, 0, null);
            }
        }
    }
}
