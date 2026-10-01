using System;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Attached to any unit or entity that can be selected by the player.
    /// Manages selection state and triggers selection visual feedback via SelectionIndicator.
    /// </summary>
    [DisallowMultipleComponent]
    public class Selectable : MonoBehaviour
    {
        [Header("Selection Indicator")]
        [SerializeField] private SelectionIndicator indicator;
        [SerializeField] private Vector3 visualOffset = Vector3.zero;

        private UnitMovement _movement;
        private Collider _cachedCollider;
        private bool _colliderCached = false;

        public bool IsSelected { get; private set; }
        public UnitMovement Movement => _movement;
        public SelectionIndicator Indicator => indicator;

        public Collider GetCollider()
        {
            if (!_colliderCached)
            {
                _cachedCollider = GetComponentInChildren<Collider>();
                _colliderCached = true;
            }
            return _cachedCollider;
        }

        public Bounds GetBounds()
        {
            var col = GetCollider();
            if (col != null) return col.bounds;
            return new Bounds(transform.position + Vector3.up * 0.9f, new Vector3(1.2f, 1.8f, 1.2f));
        }

        public event Action<bool> OnSelectionChanged;

        private void Awake()
        {
            _movement = GetComponent<UnitMovement>();

            // Find existing indicator child or component
            if (indicator == null)
            {
                indicator = GetComponentInChildren<SelectionIndicator>(true);
            }

            if (indicator == null)
            {
                CreateDefaultIndicator();
            }
            else
            {
                indicator.SetSelected(false);
            }
        }

        private void OnEnable()
        {
            SelectionManager.Register(this);
        }

        private void OnDisable()
        {
            SelectionManager.Unregister(this);
            if (IsSelected)
            {
                Deselect();
            }
        }

        public void Select()
        {
            if (IsSelected) return;

            IsSelected = true;
            if (indicator == null)
            {
                indicator = GetComponentInChildren<SelectionIndicator>(true);
                if (indicator == null)
                {
                    CreateDefaultIndicator();
                }
            }

            if (indicator != null)
            {
                indicator.SetSelected(true);
            }

            OnSelectionChanged?.Invoke(true);
        }

        public void Deselect()
        {
            if (!IsSelected) return;

            IsSelected = false;
            if (indicator != null)
            {
                indicator.SetSelected(false);
            }

            OnSelectionChanged?.Invoke(false);
        }

        public void SetSelected(bool selected)
        {
            if (selected)
                Select();
            else
                Deselect();
        }

        private void CreateDefaultIndicator()
        {
            var indicatorGo = new GameObject("SelectionIndicator_Civ");
            indicatorGo.transform.SetParent(transform, false);
            indicatorGo.transform.localPosition = visualOffset;
            indicator = indicatorGo.AddComponent<SelectionIndicator>();
            indicator.SetSelected(false);
        }

        public Vector3 GetScreenPosition(Camera cam)
        {
            if (cam == null) return Vector3.zero;
            return cam.WorldToScreenPoint(transform.position);
        }
    }
}
