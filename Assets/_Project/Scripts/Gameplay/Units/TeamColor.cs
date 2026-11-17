using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Recolors a toy soldier per owner by swapping its green body material for a blue (P1) or red (P2) one.
    /// Also manages unit layer assignment and X-Ray occlusion silhouette colors for all units:
    /// - Friendly (P1): Electric Blue
    /// - Enemy (P2): Crimson Red
    /// - Wildlife / Animals: Warm Caramel/Brown (matching Minimap animal blips)
    /// - Neutral: Amber Gold
    /// Applied when the owner is known (Start) and whenever Unit.SetOwner/Initialize change it. No per-frame work.
    /// </summary>
    [DisallowMultipleComponent]
    public class TeamColor : MonoBehaviour
    {
        private static readonly int CustomSilhouetteColorId = Shader.PropertyToID("_CustomSilhouetteColor");
        private static readonly int CustomSilhouetteColorInstancedId = Shader.PropertyToID("_CustomSilhouetteColor_Instanced");

        [SerializeField] private Material p1Material;
        [SerializeField] private Material p2Material;
        [SerializeField] private string sourceMaterialName = "M_ToySoldier_Green";

        [Header("X-Ray Silhouette Settings")]
        [SerializeField] private Color p1Silhouette = new Color(0.18f, 0.65f, 1.0f, 0.90f); // Electric Blue
        [SerializeField] private Color p2Silhouette = new Color(1.0f, 0.22f, 0.22f, 0.90f); // Crimson Red
        [SerializeField] private Color animalSilhouette = new Color(0.62f, 0.38f, 0.16f, 0.90f); // Minimap Animal Brown
        [SerializeField] private Color neutralSilhouette = new Color(1.0f, 0.80f, 0.20f, 0.85f); // Amber Gold

        private Unit _unit;
        private Renderer[] _renderers;
        private Material[][] _original;
        private MaterialPropertyBlock _mpb;

        public Material MaterialFor(PlayerSlot slot) => slot == PlayerSlot.P1 ? p1Material : slot == PlayerSlot.P2 ? p2Material : null;

        public Color AnimalSilhouetteColor => animalSilhouette;

        public Color GetSilhouetteColor(PlayerSlot slot)
        {
            if (_unit == null) TryGetComponent(out _unit);

            bool isAnimal = (_unit != null && (_unit.Role == UnitRole.Animal || _unit.Role == UnitRole.Beast)) ||
                            TryGetComponent<AnimalAI>(out _);

            if (isAnimal)
            {
                return animalSilhouette;
            }

            switch (slot)
            {
                case PlayerSlot.P1:
                    return p1Silhouette;
                case PlayerSlot.P2:
                    return p2Silhouette;
                default:
                    return neutralSilhouette;
            }
        }

        public Color CurrentSilhouetteColor => GetSilhouetteColor(_unit != null ? _unit.Owner : PlayerSlot.None);

        private void Start() => Refresh();

        public void Refresh()
        {
            if (_unit == null) TryGetComponent(out _unit);
            PlayerSlot owner = _unit != null ? _unit.Owner : PlayerSlot.None;

            if (_renderers == null || _renderers.Length == 0)
            {
                _renderers = GetComponentsInChildren<Renderer>(true);
                if (_renderers.Length == 0)
                {
                    _renderers = null;
                    if (!IsInvoking(nameof(Refresh))) Invoke(nameof(Refresh), 0.5f);
                    return;
                }
                _original = new Material[_renderers.Length][];
                for (int i = 0; i < _renderers.Length; i++) _original[i] = _renderers[i].sharedMaterials;
            }

            int silhouetteLayer = LayerMask.NameToLayer("SilhouetteUnit");
            if (silhouetteLayer == -1) silhouetteLayer = 15;

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            Color silColor = GetSilhouetteColor(owner);
            _mpb.SetColor(CustomSilhouetteColorId, silColor);
            _mpb.SetColor(CustomSilhouetteColorInstancedId, silColor);

            Material target = owner == PlayerSlot.P1 ? p1Material : owner == PlayerSlot.P2 ? p2Material : null;
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;

                // All unit child renderers participate in the silhouette pass (layer 15)
                // while unit root GameObject with colliders stays on Layer 7 for raycasting/selection.
                if (r.gameObject.layer != silhouetteLayer)
                {
                    r.gameObject.layer = silhouetteLayer;
                }

                // Swap team material (only applies if unit has toy soldier material)
                if (_original != null && i < _original.Length && _original[i] != null)
                {
                    Material[] mats = (Material[])_original[i].Clone();
                    bool changed = false;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (target != null && mats[m] != null && mats[m].name == sourceMaterialName)
                        {
                            mats[m] = target;
                            changed = true;
                        }
                    }
                    r.sharedMaterials = changed ? mats : _original[i];
                }

                // Apply silhouette color property block
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
