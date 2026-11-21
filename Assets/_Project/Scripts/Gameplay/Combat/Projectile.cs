using UnityEngine;

namespace Emberfront.Gameplay
{
    public enum ProjectileType
    {
        Arrow,
        Fireball,
        MagicOrb,
        Bullet
    }

    /// <summary>
    /// Handles physical projectile flight (ballistic arrows, homing fireballs/spells),
    /// impact VFX, and delivers authoritative damage on arrival.
    /// Strictly separated from Fusion networking.
    /// </summary>
    [DisallowMultipleComponent]
    public class Projectile : MonoBehaviour
    {
        [Header("Projectile Configuration")]
        [SerializeField] private ProjectileType projectileType = ProjectileType.Arrow;
        [SerializeField] private float speed = 22f;
        [SerializeField] private float arcHeight = 1.0f;

        private Unit _targetUnit;
        private Building _targetBuilding;
        private Vector3 _targetPos;
        private int _damage;
        private Unit _attacker;

        private Vector3 _startPos;
        private float _totalDist;
        private float _traveledDist;
        private bool _isInitialized;

        public static Projectile Spawn(
            ProjectileType type,
            Vector3 spawnPos,
            Unit targetUnit,
            Building targetBuilding,
            Vector3 targetPos,
            int damage,
            Unit attacker)
        {
            var projGo = new GameObject($"Projectile_{type}");
            projGo.transform.position = spawnPos;

            var proj = projGo.AddComponent<Projectile>();
            proj.Initialize(type, spawnPos, targetUnit, targetBuilding, targetPos, damage, attacker);
            return proj;
        }

        public void Initialize(
            ProjectileType type,
            Vector3 spawnPos,
            Unit targetUnit,
            Building targetBuilding,
            Vector3 targetPos,
            int damage,
            Unit attacker)
        {
            projectileType = type;
            _startPos = spawnPos;
            _targetUnit = targetUnit;
            _targetBuilding = targetBuilding;
            _targetPos = targetPos;
            _damage = damage;
            _attacker = attacker;

            Vector3 dest = GetCurrentTargetPoint();
            _totalDist = Vector3.Distance(_startPos, dest);
            _traveledDist = 0f;

            if (projectileType == ProjectileType.Arrow)
            {
                speed = 24f;
                arcHeight = Mathf.Clamp(_totalDist * 0.12f, 0.4f, 2.2f);
                CreateArrowVisual();
            }
            else if (projectileType == ProjectileType.Fireball)
            {
                speed = 16f;
                arcHeight = Mathf.Clamp(_totalDist * 0.05f, 0.1f, 0.6f);
                CreateFireballVisual();
            }
            else if (projectileType == ProjectileType.Bullet)
            {
                speed = 55f;
                arcHeight = 0.05f;
                CreateBulletVisual();
            }
            else // MagicOrb
            {
                speed = 18f;
                arcHeight = 0.2f;
                CreateMagicOrbVisual();
            }

            _isInitialized = true;
        }

        private Vector3 GetCurrentTargetPoint()
        {
            if (_targetUnit != null)
            {
                if (_targetUnit.Collider != null)
                {
                    return _targetUnit.Collider.bounds.center;
                }
                return _targetUnit.transform.position + Vector3.up * 0.9f;
            }

            if (_targetBuilding != null)
            {
                var col = _targetBuilding.GetComponent<Collider>();
                if (col != null)
                {
                    return col.bounds.center;
                }
                return _targetBuilding.transform.position + Vector3.up * 1.5f;
            }

            return _targetPos + Vector3.up * 0.5f;
        }

        private void Update()
        {
            if (!_isInitialized) return;

            Vector3 dest = GetCurrentTargetPoint();
            _totalDist = Vector3.Distance(_startPos, dest);

            _traveledDist += speed * Time.deltaTime;
            float progress = Mathf.Clamp01(_traveledDist / Mathf.Max(0.001f, _totalDist));

            Vector3 horizontal = Vector3.Lerp(_startPos, dest, progress);
            float arcY = Mathf.Sin(progress * Mathf.PI) * arcHeight;
            Vector3 nextPos = new Vector3(horizontal.x, horizontal.y + arcY, horizontal.z);

            Vector3 dir = nextPos - transform.position;
            if (dir.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }
            transform.position = nextPos;

            // Arrival check
            float distToTarget = Vector3.Distance(transform.position, dest);
            if (progress >= 1.0f || distToTarget < 0.4f)
            {
                OnHit();
            }
        }

        private void OnHit()
        {
            Vector3 hitPos = transform.position;

            if (projectileType == ProjectileType.Fireball)
            {
                RTSVfxUtility.SpawnMagicExplosionFX(hitPos, new Color(1.0f, 0.45f, 0.08f), 1.2f);
                SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomSpellImpact(), hitPos, 0.85f);
            }
            else if (projectileType == ProjectileType.MagicOrb)
            {
                RTSVfxUtility.SpawnMagicExplosionFX(hitPos, new Color(0.2f, 0.8f, 1.0f), 0.9f);
                SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomSpellImpact(), hitPos, 0.85f);
            }
            else if (projectileType == ProjectileType.Bullet)
            {
                RTSVfxUtility.SpawnCombatImpactFX(hitPos, new Color(1.0f, 0.9f, 0.3f), 0.65f);
                SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomBulletRicochet(), hitPos, 0.75f);
            }
            else // Arrow
            {
                RTSVfxUtility.SpawnCombatImpactFX(hitPos, new Color(1.0f, 0.85f, 0.35f), 0.8f);
                SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomArrowHit(), hitPos, 0.75f);
            }

            // Deliver damage
            if (_targetUnit != null && !_targetUnit.IsDead)
            {
                _targetUnit.TakeDamage(_damage, _attacker);
            }
            else if (_targetBuilding != null && !_targetBuilding.IsDead)
            {
                _targetBuilding.TakeDamage(_damage);
            }

            SafeDestroy(gameObject);
        }

        private void CreateArrowVisual()
        {
            // Sleek procedural arrow: slender wooden shaft with iron tip
            var shaftGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shaftGo.name = "ArrowShaft";
            shaftGo.transform.SetParent(transform, false);
            shaftGo.transform.localScale = new Vector3(0.04f, 0.35f, 0.04f);
            shaftGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var col = shaftGo.GetComponent<Collider>();
            if (col != null) SafeDestroy(col);

            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
            mat.color = new Color(0.45f, 0.28f, 0.15f); // Wood brown
            shaftGo.GetComponent<MeshRenderer>().material = mat;

            // Arrow Tip
            var tipGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tipGo.name = "ArrowTip";
            tipGo.transform.SetParent(transform, false);
            tipGo.transform.localPosition = new Vector3(0f, 0f, 0.35f);
            tipGo.transform.localScale = new Vector3(0.08f, 0.08f, 0.08f);
            tipGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var tipCol = tipGo.GetComponent<Collider>();
            if (tipCol != null) SafeDestroy(tipCol);

            var tipMat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
            tipMat.color = new Color(0.8f, 0.82f, 0.85f); // Steel
            tipGo.GetComponent<MeshRenderer>().material = tipMat;

            // Subtle flight trail
            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.material = mat;
            trail.startWidth = 0.06f;
            trail.endWidth = 0.0f;
            trail.time = 0.18f;
            trail.startColor = new Color(1f, 1f, 1f, 0.5f);
            trail.endColor = new Color(1f, 1f, 1f, 0f);
        }

        private void CreateFireballVisual()
        {
            // Glowing fiery sphere
            var sphereGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphereGo.name = "FireballCore";
            sphereGo.transform.SetParent(transform, false);
            sphereGo.transform.localScale = Vector3.one * 0.38f;

            var col = sphereGo.GetComponent<Collider>();
            if (col != null) SafeDestroy(col);

            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
            mat.color = new Color(1.0f, 0.55f, 0.05f, 0.95f);
            sphereGo.GetComponent<MeshRenderer>().material = mat;

            // Flame Trail
            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.material = mat;
            trail.startWidth = 0.32f;
            trail.endWidth = 0.02f;
            trail.time = 0.35f;
            trail.startColor = new Color(1.0f, 0.8f, 0.2f, 0.9f);
            trail.endColor = new Color(0.9f, 0.1f, 0.0f, 0.0f);
        }

        private void CreateBulletVisual()
        {
            var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = "BulletCore";
            cyl.transform.SetParent(transform, false);
            cyl.transform.localScale = new Vector3(0.04f, 0.15f, 0.04f);
            cyl.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var col = cyl.GetComponent<Collider>();
            if (col != null) SafeDestroy(col);

            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
            mat.color = new Color(1.0f, 0.9f, 0.4f, 1f);
            cyl.GetComponent<MeshRenderer>().material = mat;

            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.material = mat;
            trail.startWidth = 0.08f;
            trail.endWidth = 0.01f;
            trail.time = 0.15f;
            trail.startColor = new Color(1.0f, 0.9f, 0.3f, 0.8f);
            trail.endColor = new Color(1.0f, 0.4f, 0.1f, 0.0f);
        }

        private void CreateMagicOrbVisual()
        {
            // Arcane cyan glowing sphere
            var sphereGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphereGo.name = "MagicOrbCore";
            sphereGo.transform.SetParent(transform, false);
            sphereGo.transform.localScale = Vector3.one * 0.32f;

            var col = sphereGo.GetComponent<Collider>();
            if (col != null) SafeDestroy(col);

            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
            mat.color = new Color(0.2f, 0.85f, 1.0f, 0.95f);
            sphereGo.GetComponent<MeshRenderer>().material = mat;

            // Arcane Trail
            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.material = mat;
            trail.startWidth = 0.26f;
            trail.endWidth = 0.02f;
            trail.time = 0.3f;
            trail.startColor = new Color(0.3f, 0.9f, 1.0f, 0.85f);
            trail.endColor = new Color(0.1f, 0.2f, 0.8f, 0.0f);
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }
    }
}
