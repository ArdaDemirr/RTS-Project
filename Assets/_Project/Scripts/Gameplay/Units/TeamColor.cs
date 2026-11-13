using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Recolors a toy soldier per owner by swapping its green body material for a blue (P1) or red (P2) one.
    /// Applied when the owner is known (Start) and whenever Unit.SetOwner/Initialize change it. No per-frame work.
    /// Other owners (neutral, animals) keep the original material.
    /// </summary>
    [DisallowMultipleComponent]
    public class TeamColor : MonoBehaviour
    {
        [SerializeField] private Material p1Material;
        [SerializeField] private Material p2Material;
        [SerializeField] private string sourceMaterialName = "M_ToySoldier_Green";

        private Unit _unit;
        private Renderer[] _renderers;
        private Material[][] _original;
        private PlayerSlot? _applied;

        public Material MaterialFor(PlayerSlot slot) => slot == PlayerSlot.P1 ? p1Material : slot == PlayerSlot.P2 ? p2Material : null;

        private void Start() => Refresh();

        public void Refresh()
        {
            if (_unit == null && !TryGetComponent(out _unit)) return;
            PlayerSlot owner = _unit.Owner;
            if (_applied == owner) return;

            if (_renderers == null || _renderers.Length == 0)
            {
                _renderers = GetComponentsInChildren<Renderer>(true);
                if (_renderers.Length == 0) { _renderers = null; if (!IsInvoking(nameof(Refresh))) Invoke(nameof(Refresh), 0.5f); return; }
                _original = new Material[_renderers.Length][];
                for (int i = 0; i < _renderers.Length; i++) _original[i] = _renderers[i].sharedMaterials;
            }

            Material target = owner == PlayerSlot.P1 ? p1Material : owner == PlayerSlot.P2 ? p2Material : null;
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;
                Material[] mats = (Material[])_original[i].Clone();
                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (target != null && mats[m] != null && mats[m].name == sourceMaterialName) { mats[m] = target; changed = true; }
                }
                r.sharedMaterials = changed ? mats : _original[i];
            }
            _applied = owner;
        }
    }
}
