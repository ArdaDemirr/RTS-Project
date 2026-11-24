using System;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberfront.UI
{
    [Flags]
    public enum CursorSelection : byte
    {
        None = 0,
        Worker = 1,
        Military = 2,
        Building = 4,
        Ranged = 8
    }

    public enum CursorHover : byte
    {
        None = 0,
        Ground = 1,
        Enemy = 2,          // enemy unit/building or huntable animal
        Resource = 3,       // gatherable ResourceNode (any type)
        OwnRepairable = 4,  // own unfinished or damaged building
        OwnOther = 5,
        Tree = 6,           // wood node
        Mine = 7,           // gold / stone node
        Food = 8,           // food node (farm, berries, carcass)
        Animal = 9          // huntable animal (alive)
    }

    /// <summary>Pure decision logic: selection kind + hover target -> cursor kind.</summary>
    public static class CursorContext
    {
        public static CursorKind Decide(CursorSelection sel, CursorHover hover, bool overUi, bool placing, bool placementValid)
        {
            if (overUi) return CursorKind.Default;
            if (placing) return placementValid ? CursorKind.Valid : CursorKind.Invalid;

            bool worker = (sel & CursorSelection.Worker) != 0;
            bool military = (sel & CursorSelection.Military) != 0;
            bool building = (sel & CursorSelection.Building) != 0;
            bool ranged = (sel & CursorSelection.Ranged) != 0;

            switch (hover)
            {
                case CursorHover.Enemy:
                    if (ranged) return CursorKind.Shoot;
                    return military ? CursorKind.Attack : CursorKind.Default;
                case CursorHover.Resource:
                    return worker ? CursorKind.Gather : CursorKind.Default;
                case CursorHover.Tree:
                    return worker ? CursorKind.Chop : CursorKind.Default;
                case CursorHover.Mine:
                    return worker ? CursorKind.Mine : CursorKind.Default;
                case CursorHover.Food:
                    return worker ? CursorKind.Harvest : CursorKind.Default;
                case CursorHover.Animal:
                    if (worker) return CursorKind.Hunt;
                    if (ranged) return CursorKind.Shoot;
                    return military ? CursorKind.Attack : CursorKind.Default;
                case CursorHover.OwnRepairable:
                    return worker ? CursorKind.Build : CursorKind.Select;
                case CursorHover.OwnOther:
                    return CursorKind.Select;
                case CursorHover.Ground:
                    return (worker || military || building) ? CursorKind.Move : CursorKind.Default;
                default:
                    return CursorKind.Default;
            }
        }
    }

    /// <summary>
    /// Self-bootstrapping contextual mouse cursor. Polls at ~20 Hz, classifies what is under the mouse
    /// and swaps the hardware cursor via Cursor.SetCursor with procedural textures.
    /// </summary>
    public class CursorService : MonoBehaviour
    {
        const float PollInterval = 0.05f;
        const float MovePulseDuration = 0.48f;
        const float MovePulseFrameTime = 0.12f;

        static CursorService _instance;

        float _nextPoll;
        float _movePulseStart;
        float _movePulseUntil;
        CursorKind _current = CursorKind.Default;
        bool _applied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (_instance != null) return;
            var existing = FindAnyObjectByType<CursorService>();
            if (existing != null) { _instance = existing; return; }
            var go = new GameObject("[CursorService]");
            _instance = go.AddComponent<CursorService>();
            DontDestroyOnLoad(go);
        }

        void OnApplicationFocus(bool focus)
        {
            if (focus) _applied = false; // re-apply after alt-tab
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        }

        void Update()
        {
            // Trigger 2-frame Move1 <-> Move2 animation on right-click move order
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame)
            {
                var sm = SelectionManager.Instance;
                Vector2 pos = mouse.position.ReadValue();
                if (sm != null && !SelectionManager.IsPointerOverUI(pos))
                {
                    var sel = ClassifySelection(sm);
                    if ((sel & (CursorSelection.Worker | CursorSelection.Military | CursorSelection.Building)) != 0)
                    {
                        _movePulseStart = Time.unscaledTime;
                        _movePulseUntil = Time.unscaledTime + MovePulseDuration;
                    }
                }
            }

            if (Time.unscaledTime < _movePulseUntil)
            {
                int frame = Mathf.FloorToInt((Time.unscaledTime - _movePulseStart) / MovePulseFrameTime);
                Apply((frame & 1) == 0 ? CursorKind.Move : CursorKind.MoveAlt);
                return;
            }

            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollInterval;

            CursorKind kind = CursorKind.Default;
            try { kind = Evaluate(); }
            catch (Exception) { kind = CursorKind.Default; }
            Apply(kind);
        }

        void Apply(CursorKind kind)
        {
            if (_applied && kind == _current) return;
            _current = kind;
            _applied = true;
            var tex = CursorArt.Get(kind);
            var hotspot = CursorArt.HotspotForTexture(kind, tex);
            // ForceSoftware renders at true texture size (64x64) instead of Windows' 32x32 hardware limit.
            Cursor.SetCursor(tex, hotspot, CursorMode.ForceSoftware);
        }

        CursorKind Evaluate()
        {
            var sm = SelectionManager.Instance;
            var mouse = Mouse.current;
            if (sm == null || mouse == null) return CursorKind.Default;

            Vector2 pos = mouse.position.ReadValue();
            if (pos.x < 0 || pos.y < 0 || pos.x > Screen.width || pos.y > Screen.height) return CursorKind.Default;

            bool overUi = SelectionManager.IsPointerOverUI(pos);
            if (overUi) return CursorKind.Default;

            var pm = BuildingPlacementManager.Instance;
            bool placing = pm != null && pm.IsPlacing;
            if (placing) return CursorContext.Decide(CursorSelection.None, CursorHover.None, false, true, pm.IsCurrentPositionValid);

            var cam = Camera.main;
            if (cam == null) return CursorKind.Default;

            var sel = ClassifySelection(sm);
            var hover = ClassifyHover(cam.ScreenPointToRay(pos));
            return CursorContext.Decide(sel, hover, false, false, true);
        }

        static CursorSelection ClassifySelection(SelectionManager sm)
        {
            var result = CursorSelection.None;
            var list = sm.SelectedUnits;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (s == null) continue;
                if (s.TryGetComponent<Unit>(out var u))
                {
                    if (u.IsDead || u.Owner != GameAuthority.LocalSlot) continue;
                    if (u.Role == UnitRole.Worker) result |= CursorSelection.Worker;
                    else if (u.Role != UnitRole.Animal)
                    {
                        result |= CursorSelection.Military;
                        if (u.Role == UnitRole.Ranged || u.AttackRange > 3.5f)
                        {
                            result |= CursorSelection.Ranged;
                        }
                    }
                }
                else if (s.TryGetComponent<Building>(out var b))
                {
                    if (!b.IsDead && b.Owner == GameAuthority.LocalSlot) result |= CursorSelection.Building;
                }
            }
            return result;
        }

        static CursorHover ResourceHover(ResourceNode node)
        {
            switch (node.ResourceType)
            {
                case ResourceType.Wood: return CursorHover.Tree;
                case ResourceType.Gold:
                case ResourceType.Stone: return CursorHover.Mine;
                case ResourceType.Food: return CursorHover.Food;
                default: return CursorHover.Resource;
            }
        }

        static CursorHover ClassifyHover(Ray ray)
        {
            if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, ~0, QueryTriggerInteraction.Ignore))
                return CursorHover.None;
            if (VisibilityService.IsHiddenFromLocal(hit.collider)) return CursorHover.Ground;

            var local = GameAuthority.LocalSlot;

            var unit = hit.collider.GetComponentInParent<Unit>();
            if (unit != null)
            {
                if (unit.IsDead)
                {
                    var carcass = unit.GetComponent<ResourceNode>();
                    return carcass != null && !carcass.IsDepleted ? ResourceHover(carcass) : CursorHover.Ground;
                }
                var animalAi = unit.GetComponent<AnimalAI>();
                bool animal = unit.Role == UnitRole.Animal || animalAi != null;
                if (animal) return animalAi == null || animalAi.IsHuntable ? CursorHover.Animal : CursorHover.Enemy;
                if (unit.Owner == PlayerSlot.None || unit.Owner != local) return CursorHover.Enemy;
                return CursorHover.OwnOther;
            }

            var node = hit.collider.GetComponentInParent<ResourceNode>() ??
                       hit.collider.GetComponentInChildren<ResourceNode>();
            var building = hit.collider.GetComponentInParent<Building>();
            if (node == null && building != null)
            {
                node = building.GetComponentInChildren<ResourceNode>();
            }

            if (node != null)
                return !node.IsDepleted && node.IsUsableBy(local) ? ResourceHover(node) : CursorHover.OwnOther;

            if (building != null && !building.IsDead)
            {
                if (building.Owner != local) return CursorHover.Enemy;
                bool needsWork = !building.IsConstructed || building.CurrentHp < building.MaxHp;
                return needsWork ? CursorHover.OwnRepairable : CursorHover.OwnOther;
            }

            return CursorHover.Ground;
        }
    }
}
