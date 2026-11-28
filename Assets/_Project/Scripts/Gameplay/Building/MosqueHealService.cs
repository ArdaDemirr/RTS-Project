using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Host-authoritative Mosque (Cami) Area Heal ability ("Şifa Duası") + client ground-circle targeting cursor.
    /// Activated from Cami's [Q] slot: displays an AoE-style ground circle cursor, and on left-click channels
    /// a 2.0-second purple-cross healing aura that restores HP to all friendly living units inside the circle.
    /// Pure Gameplay layer - zero Fusion dependency.
    /// </summary>
    public class MosqueHealService : MonoBehaviour
    {
        public const float RadiusMeters = 12.0f;
        public const float DurationSeconds = 2.0f;
        public const float CooldownSeconds = 25.0f;
        public const int TotalHealAmount = 80;
        public const int GoldCost = 75;
        public const int PulseCount = 4; // t = 0.0s, 0.67s, 1.33s, 2.0s (4 x 20 HP = 80 HP over 2s)
        // no cast range in buildings.json: ~the Cami's vision (28 m) so the circle stays around the mosque, AoE-style
        public const float MaxCastRangeMeters = 30.0f;
        public const string OutOfRangeReason = "Hedef Cami'ye çok uzak.";

        public static readonly ResourceBag CostBag = new ResourceBag(0, 0, GoldCost, 0);
        public static readonly Color PurpleCrossColor = new Color(0.76f, 0.30f, 1.0f, 1.0f);
        public static readonly Color PurpleGlowSoft = new Color(0.85f, 0.50f, 1.0f, 0.90f);
        public static readonly Color OutOfRangeColor = new Color(1.0f, 0.30f, 0.30f, 1.0f);

        private class ActiveHealZone
        {
            public PlayerSlot Owner;
            public Vector3 Center;
            public float Radius;
            public float Elapsed;
            public float Duration;
            public int PulsesApplied;
            public GameObject GroundRingGo;
            public bool VisualOnly;   // client replay of a host cast: VFX only, the host applies the healing
        }

        private static MosqueHealService _instance;
        public static MosqueHealService Instance => _instance;

        private readonly Dictionary<PlayerSlot, float> _cooldownUntil = new Dictionary<PlayerSlot, float>();
        // host: casts so far + last cast point per player; PlayerStateNet replicates them so clients replay the VFX
        private readonly Dictionary<PlayerSlot, int> _castCount = new Dictionary<PlayerSlot, int>();
        private readonly Dictionary<PlayerSlot, Vector3> _lastCastCenter = new Dictionary<PlayerSlot, Vector3>();
        private readonly List<ActiveHealZone> _activeZones = new List<ActiveHealZone>();
        private float _simClock;

        // Ground-circle targeting state (local player UI)
        private bool _isTargeting;
        private Building _sourceBuilding;
        private GameObject _cursorRingGo;
        private LineRenderer _cursorOuterLine;
        private LineRenderer _cursorInnerLine;

        public static bool IsTargetingActive => _instance != null && _instance._isTargeting;
        public bool IsTargeting => _isTargeting;
        public Building TargetingBuilding => _sourceBuilding;
        public int ActiveZoneCount => _activeZones.Count;

        public static event Action<PlayerSlot, Vector3> OnAreaHealCast;
        /// <summary>Local targeting click refused (e.g. out of range): Turkish reason for the HUD feed.</summary>
        public static event Action<string> TargetingRefused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            OnAreaHealCast = null;
            TargetingRefused = null;
        }

        public static MosqueHealService EnsureExists()
        {
            if (_instance != null) return _instance;
            var found = FindAnyObjectByType<MosqueHealService>();
            if (found != null)
            {
                _instance = found;
                return found;
            }
            var go = new GameObject("MosqueHealService");
            _instance = go.AddComponent<MosqueHealService>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void OnEnable()
        {
            SelectionManager.SelectionChanged += HandleSelectionChanged;
        }

        private void OnDisable()
        {
            SelectionManager.SelectionChanged -= HandleSelectionChanged;
        }

        private void HandleSelectionChanged()
        {
            if (!_isTargeting) return;
            var sel = SelectionManager.Instance;
            var primary = sel != null ? sel.PrimarySelected : null;
            if (primary == null || primary.GetComponent<Building>() != _sourceBuilding)
            {
                CancelTargeting();
            }
        }

        private void OnDestroy()
        {
            CancelTargeting();
            for (int i = 0; i < _activeZones.Count; i++)
            {
                if (_activeZones[i].GroundRingGo != null) DestroySafe(_activeZones[i].GroundRingGo);
            }
            _activeZones.Clear();
            if (_instance == this) _instance = null;
        }

        public void ResetForTest()
        {
            CancelTargeting();
            _cooldownUntil.Clear();
            _castCount.Clear();
            _lastCastCenter.Clear();
            for (int i = 0; i < _activeZones.Count; i++)
            {
                if (_activeZones[i].GroundRingGo != null) DestroySafe(_activeZones[i].GroundRingGo);
            }
            _activeZones.Clear();
            _simClock = 0f;
        }

        public float GetRemainingCooldown(PlayerSlot slot)
        {
            if (!_cooldownUntil.TryGetValue(slot, out float readyAt)) return 0f;
            return Mathf.Max(0f, readyAt - _simClock);
        }

        public bool IsReady(PlayerSlot slot) => GetRemainingCooldown(slot) <= 0.01f;

        public int GetCastCount(PlayerSlot slot) => _castCount.TryGetValue(slot, out int n) ? n : 0;

        public Vector3 GetLastCastCenter(PlayerSlot slot) => _lastCastCenter.TryGetValue(slot, out var c) ? c : Vector3.zero;

        /// <summary>Client: the host's remaining cooldown for this player (PlayerStateNet), so the [Q] slot shows it.</summary>
        public void ApplyNetworkCooldown(PlayerSlot slot, float remainingSeconds)
        {
            if (remainingSeconds <= 0.01f) _cooldownUntil.Remove(slot);
            else _cooldownUntil[slot] = _simClock + remainingSeconds;
        }

        /// <summary>Pure range rule (host check + local cursor): target within MaxCastRangeMeters of the Cami (flat distance).</summary>
        public static bool IsInCastRange(Vector3 mosquePosition, Vector3 target)
        {
            float dx = target.x - mosquePosition.x, dz = target.z - mosquePosition.z;
            return dx * dx + dz * dz <= MaxCastRangeMeters * MaxCastRangeMeters;
        }

        /// <summary>World VFX of a cast: always for own casts, for the opponent's only where the local player can see.</summary>
        public static bool ShouldShowCastVisuals(PlayerSlot caster, Vector3 center)
        {
            if (caster == GameAuthority.LocalSlot) return true;
            var vis = VisibilityService.Instance;
            return vis == null || vis.IsVisibleTo(GameAuthority.LocalSlot, center);
        }

        public bool CanCast(PlayerSlot slot, Building mosque, out string reason)
        {
            reason = string.Empty;
            if (mosque == null || mosque.IsDead)
            {
                reason = "Cami bulunamadı.";
                return false;
            }
            if (mosque.Owner != slot)
            {
                reason = "Bu bina size ait değil.";
                return false;
            }
            if (!mosque.IsConstructed)
            {
                reason = "Cami henüz tamamlanmadı.";
                return false;
            }
            if (mosque.CanonicalBuildingId != "church")
            {
                reason = "Yalnızca Cami üzerinden kullanılabilir.";
                return false;
            }
            float rem = GetRemainingCooldown(slot);
            if (rem > 0.01f)
            {
                reason = $"Şifa Duası doluyor ({Mathf.CeilToInt(rem)}sn).";
                return false;
            }
            var ps = PlayerState.Get(slot);
            if (ps != null && !ps.CanAfford(CostBag))
            {
                reason = "Yetersiz Altın.";
                return false;
            }
            return true;
        }

        public bool TryCastAreaHeal(PlayerSlot slot, Building mosque, Vector3 center, out string failReason)
        {
            if (!CanCast(slot, mosque, out failReason)) return false;
            if (!IsInCastRange(mosque.transform.position, center))
            {
                failReason = OutOfRangeReason;
                return false;
            }

            var ps = PlayerState.Get(slot);
            if (ps != null && !ps.TrySpendResources(CostBag))
            {
                failReason = "Yetersiz Altın.";
                return false;
            }

            _cooldownUntil[slot] = _simClock + CooldownSeconds;
            _castCount[slot] = GetCastCount(slot) + 1;
            _lastCastCenter[slot] = center;
            bool showVfx = Application.isPlaying && ShouldShowCastVisuals(slot, center);

            var zone = new ActiveHealZone
            {
                Owner = slot,
                Center = center,
                Radius = RadiusMeters,
                Elapsed = 0f,
                Duration = DurationSeconds,
                PulsesApplied = 0,
                GroundRingGo = showVfx ? CreateActiveZoneVisual(center, RadiusMeters) : null
            };

            // Apply Pulse 1 immediately on cast so units receive instant feedback, then 3 more pulses across 2.0s
            int perPulse = TotalHealAmount / PulseCount;
            ApplyHealPulse(zone, perPulse, spawnUnitVfx: showVfx);
            zone.PulsesApplied = 1;

            _activeZones.Add(zone);
            OnAreaHealCast?.Invoke(slot, center);

            if (showVfx)
            {
                SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomSpellCast(), center, 0.85f);
            }

            return true;
        }

        /// <summary>
        /// Client replay of a cast the host executed (PlayerStateNet saw the cast counter grow): ring, purple crosses
        /// and sound at the cast point, no healing (the host heals; HP arrives through UnitNetSync). Returns false when
        /// the point is hidden by fog for the local player.
        /// </summary>
        public bool PlayRemoteCast(PlayerSlot slot, Vector3 center)
        {
            if (!ShouldShowCastVisuals(slot, center)) return false;
            bool playing = Application.isPlaying;
            var zone = new ActiveHealZone
            {
                Owner = slot,
                Center = center,
                Radius = RadiusMeters,
                Duration = DurationSeconds,
                VisualOnly = true,
                GroundRingGo = playing ? CreateActiveZoneVisual(center, RadiusMeters) : null
            };
            ApplyHealPulse(zone, 0, spawnUnitVfx: playing);
            zone.PulsesApplied = 1;
            _activeZones.Add(zone);
            if (playing) SoundEffectCatalog.PlayAtPosition(SoundEffectCatalog.Instance?.GetRandomSpellCast(), center, 0.85f);
            return true;
        }

        private void Update()
        {
            Tick(Time.deltaTime);
            if (_isTargeting)
            {
                UpdateTargetingInput();
            }
        }

        /// <summary>Advances cooldowns and active 2.0s healing zones (public for deterministic EditMode tests).</summary>
        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            _simClock += dt;

            int perPulse = TotalHealAmount / PulseCount;
            float pulseInterval = DurationSeconds / (PulseCount - 1); // 0.6667s between pulses 1..4

            for (int i = _activeZones.Count - 1; i >= 0; i--)
            {
                var z = _activeZones[i];
                z.Elapsed += dt;

                while (z.PulsesApplied < PulseCount && z.Elapsed + 0.0001f >= z.PulsesApplied * pulseInterval)
                {
                    ApplyHealPulse(z, perPulse, spawnUnitVfx: z.GroundRingGo != null && z.PulsesApplied == 2);
                    z.PulsesApplied++;
                }

                if (z.GroundRingGo != null)
                {
                    float alpha = Mathf.Clamp01(1f - (z.Elapsed / Mathf.Max(0.1f, z.Duration)) * 0.45f);
                    var lr = z.GroundRingGo.GetComponent<LineRenderer>();
                    if (lr != null)
                    {
                        Color c = PurpleCrossColor;
                        c.a = alpha;
                        lr.startColor = lr.endColor = c;
                    }
                }

                if (z.Elapsed >= z.Duration)
                {
                    while (z.PulsesApplied < PulseCount)
                    {
                        ApplyHealPulse(z, perPulse, spawnUnitVfx: false);
                        z.PulsesApplied++;
                    }
                    if (z.GroundRingGo != null) DestroySafe(z.GroundRingGo);
                    _activeZones.RemoveAt(i);
                }
            }
        }

        private static void ApplyHealPulse(ActiveHealZone zone, int amount, bool spawnUnitVfx)
        {
            float rSqr = zone.Radius * zone.Radius;
            var units = Unit.Active;
            int vfxSpawned = 0;

            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || u.IsDead || u.IsGarrisoned) continue;
                if (u.Owner != zone.Owner) continue;
                if (u.Role == UnitRole.Animal || u.Role == UnitRole.Beast) continue;

                Vector3 diff = u.transform.position - zone.Center;
                diff.y = 0f;
                if (diff.sqrMagnitude <= rSqr)
                {
                    if (!zone.VisualOnly) u.Heal(amount);
                    if (spawnUnitVfx && vfxSpawned < 16)
                    {
                        SpawnPurpleCrossOnUnit(u.transform);
                        vfxSpawned++;
                    }
                }
            }
        }

        // ── Ground-Circle Cursor Targeting (Local UI) ───────────────────────────────

        public void BeginTargeting(Building mosque)
        {
            if (mosque == null || mosque.IsDead || !mosque.IsConstructed) return;
            if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing)
            {
                BuildingPlacementManager.Instance.CancelPlacement();
            }

            _sourceBuilding = mosque;
            _isTargeting = true;
            EnsureCursorRing();
            if (_cursorRingGo != null) _cursorRingGo.SetActive(true);
            UpdateCursorRingPosition();
        }

        public void CancelTargeting()
        {
            _isTargeting = false;
            _sourceBuilding = null;
            if (_cursorRingGo != null) _cursorRingGo.SetActive(false);
        }

        private void UpdateTargetingInput()
        {
            if (_sourceBuilding == null || _sourceBuilding.IsDead || !_sourceBuilding.IsConstructed)
            {
                CancelTargeting();
                return;
            }

            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && !TextInputFocus.IsTyping)
            {
                CancelTargeting();
                return;
            }

            var mouse = Mouse.current;
            if (mouse == null) return;

            if (mouse.rightButton.wasPressedThisFrame)
            {
                CancelTargeting();
                return;
            }

            Vector3 worldPoint = UpdateCursorRingPosition(out bool validGround);

            if (mouse.leftButton.wasPressedThisFrame)
            {
                Vector2 mouseScreen = mouse.position.ReadValue();
                if (SelectionManager.IsPointerOverUI(mouseScreen))
                {
                    return;
                }

                if (validGround && !IsInCastRange(_sourceBuilding.transform.position, worldPoint))
                {
                    // keep targeting so the player can pick a closer point
                    SfxService.PlayNotEnoughResources();
                    TargetingRefused?.Invoke(OutOfRangeReason);
                    return;
                }
                if (validGround)
                {
                    CommandBus.Submit(new CastAreaHealCommand
                    {
                        Building = EntityRegistry.IdOf(_sourceBuilding),
                        Center = worldPoint
                    });
                    CancelTargeting();
                }
            }
        }

        private Vector3 UpdateCursorRingPosition() => UpdateCursorRingPosition(out _);

        private Vector3 UpdateCursorRingPosition(out bool valid)
        {
            valid = false;
            var cam = Camera.main;
            var mouse = Mouse.current;
            if (cam == null || mouse == null) return Vector3.zero;

            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            Vector3 hitPos = Vector3.zero;

            int groundLayer = LayerMask.NameToLayer("Ground");
            int mask = groundLayer != -1 ? (1 << groundLayer) : Physics.DefaultRaycastLayers;
            if (Physics.Raycast(ray, out RaycastHit hit, 500f, mask, QueryTriggerInteraction.Ignore))
            {
                hitPos = hit.point;
                valid = true;
            }
            else
            {
                Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
                if (groundPlane.Raycast(ray, out float enter))
                {
                    hitPos = ray.GetPoint(enter);
                    valid = true;
                }
            }

            if (valid && _cursorRingGo != null)
            {
                _cursorRingGo.transform.position = hitPos + Vector3.up * 0.12f;
                if (_cursorOuterLine != null)
                {
                    bool inRange = _sourceBuilding == null || IsInCastRange(_sourceBuilding.transform.position, hitPos);
                    _cursorOuterLine.startColor = _cursorOuterLine.endColor = inRange ? PurpleCrossColor : OutOfRangeColor;
                }
                float pulse = 0.88f + 0.10f * Mathf.Sin(Time.unscaledTime * 5.0f);
                if (_cursorInnerLine != null)
                {
                    _cursorInnerLine.transform.localScale = new Vector3(pulse, 1f, pulse);
                }
            }
            return hitPos;
        }

        private void EnsureCursorRing()
        {
            if (_cursorRingGo != null) return;

            _cursorRingGo = new GameObject("AreaHealCursorRing");
            _cursorOuterLine = BuildCircleLine(_cursorRingGo, RadiusMeters, 64, 0.22f, PurpleCrossColor);

            var innerGo = new GameObject("InnerPulseRing");
            innerGo.transform.SetParent(_cursorRingGo.transform, false);
            _cursorInnerLine = BuildCircleLine(innerGo, RadiusMeters * 0.92f, 48, 0.10f, new Color(0.92f, 0.72f, 1f, 0.55f));
        }

        // ── Purple Cross & Ground Circle VFX ────────────────────────────────────────

        private static GameObject CreateActiveZoneVisual(Vector3 center, float radius)
        {
            var root = new GameObject("AreaHealZone_VFX");
            root.transform.position = center + Vector3.up * 0.12f;

            BuildCircleLine(root, radius, 64, 0.24f, PurpleCrossColor);

            // Spawn central Purple Cross VFX (vfx_Heal_02 + vfx_Heal_01 tinted royal purple, or procedural cross fallback)
            SpawnPurpleHealPrefabOrFallback(root.transform, Vector3.up * 0.25f, 1.8f);

            // Spawn 4 perimeter purple crosses around the healing circle
            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(ang) * radius * 0.55f, 0.2f, Mathf.Sin(ang) * radius * 0.55f);
                SpawnPurpleHealPrefabOrFallback(root.transform, offset, 1.1f);
            }

            return root;
        }

        private static void SpawnPurpleCrossOnUnit(Transform unitTransform)
        {
            if (unitTransform == null) return;
            var holder = new GameObject("UnitPurpleHeal_VFX");
            holder.transform.SetParent(unitTransform, false);
            holder.transform.localPosition = Vector3.up * 1.1f;
            SpawnPurpleHealPrefabOrFallback(holder.transform, Vector3.zero, 0.95f);
            Destroy(holder, DurationSeconds + 0.6f);
        }

        private static void SpawnPurpleHealPrefabOrFallback(Transform parent, Vector3 localPos, float scale)
        {
            var cat = RuntimeAssetCatalog.Instance;
            GameObject crossPrefab = cat != null ? cat.areaHealCrossPrefab : null;
            GameObject sparklePrefab = cat != null ? cat.areaHealSparklePrefab : null;

#if UNITY_EDITOR
            if (crossPrefab == null)
            {
                crossPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_Heal_02.prefab");
            }
            if (sparklePrefab == null)
            {
                sparklePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/_Project/Art/VFX/GabrielAguiarProductions/FreeQuickEffectsVol1/Prefabs/vfx_Heal_01.prefab");
            }
#endif

            bool spawnedAny = false;
            if (crossPrefab != null)
            {
                var inst = Instantiate(crossPrefab, parent);
                inst.transform.localPosition = localPos;
                inst.transform.localScale = Vector3.one * scale;
                TintParticlesPurple(inst);
                spawnedAny = true;
            }
            if (sparklePrefab != null)
            {
                var inst2 = Instantiate(sparklePrefab, parent);
                inst2.transform.localPosition = localPos;
                inst2.transform.localScale = Vector3.one * (scale * 0.85f);
                TintParticlesPurple(inst2);
                spawnedAny = true;
            }

            if (!spawnedAny)
            {
                BuildProceduralPurpleSparkles(parent, localPos, scale);
            }
        }

        private static void TintParticlesPurple(GameObject vfxRoot)
        {
            var systems = vfxRoot.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                var ps = systems[i];
                var main = ps.main;
                main.startColor = new ParticleSystem.MinMaxGradient(PurpleCrossColor, PurpleGlowSoft);

                var col = ps.colorOverLifetime;
                if (col.enabled)
                {
                    var g = new Gradient();
                    g.SetKeys(
                        new[] { new GradientColorKey(PurpleGlowSoft, 0f), new GradientColorKey(PurpleCrossColor, 0.5f), new GradientColorKey(new Color(0.55f, 0.15f, 0.90f), 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.2f), new GradientAlphaKey(0.85f, 0.7f), new GradientAlphaKey(0f, 1f) }
                    );
                    col.color = g;
                }
                ps.Clear();
                ps.Play();
            }
        }

        private static void BuildProceduralPurpleSparkles(Transform parent, Vector3 localPos, float scale)
        {
            var go = new GameObject("ProceduralPurpleHeal");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            go.GetComponent<ParticleSystemRenderer>().material = RuntimeShaders.NewSoftParticleMaterial();

            var main = ps.main;
            main.playOnAwake = false;
            main.duration = DurationSeconds;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.0f * scale, 2.2f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f * scale, 0.55f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(PurpleCrossColor, PurpleGlowSoft);
            main.gravityModifier = -0.25f;

            var em = ps.emission;
            em.rateOverTime = 18f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.6f * scale;

            ps.Play();
        }

        private static LineRenderer BuildCircleLine(GameObject host, float radius, int segments, float width, Color color)
        {
            var lr = host.GetComponent<LineRenderer>();
            if (lr == null) lr = host.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = segments;
            lr.startWidth = lr.endWidth = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            var shader = RuntimeShaders.ParticlesUnlit ?? Shader.Find("Sprites/Default");
            if (shader != null) lr.material = new Material(shader);
            lr.startColor = lr.endColor = color;

            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
            return lr;
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
