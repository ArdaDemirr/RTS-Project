using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Displays a floating tactical health bar above RTS units and buildings.
    /// Billboards to the active camera, dynamically shifts color based on remaining HP,
    /// and smoothly activates upon damage or unit selection.
    /// Strictly separated from Fusion networking.
    /// </summary>
    [DisallowMultipleComponent]
    public class UnitHealthBar : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField] private float heightOffset = 0.4f;
        [SerializeField] private float width = 1.0f;
        [SerializeField] private float height = 0.12f;
        [SerializeField] private bool alwaysVisible = false;

        private Unit _unit;
        private Building _building;
        private Selectable _selectable;
        private Camera _cam;

        private GameObject _canvasGo;
        private Canvas _canvas;
        private Image _fillImage;
        private Image _bgImage;

        private int _currentHp;
        private int _maxHp;
        private float _targetFill = 1.0f;
        private float _lastDamageTime = -10f;
        private const float AutoHideDuration = 5.0f;

        private void Awake()
        {
            _unit = GetComponent<Unit>();
            _building = GetComponent<Building>();
            _selectable = GetComponent<Selectable>();
            _cam = Camera.main;

            if (_unit != null)
            {
                _currentHp = _unit.CurrentHp;
                _maxHp = _unit.MaxHp;
                _unit.OnHpChanged += HandleHpChanged;
                _unit.OnUnitDestroyed += HandleUnitDestroyed;
            }
            else if (_building != null)
            {
                _currentHp = _building.CurrentHp;
                _maxHp = _building.MaxHp;
                width = 2.4f;
                height = 0.22f;
                heightOffset = 0.6f;
                _building.OnHpChanged += HandleHpChanged;
                _building.OnBuildingDestroyed += HandleBuildingDestroyed;
                _building.OnConstructionProgressChanged += HandleConstructionProgress;
            }

            BuildHealthBarUI();
            UpdateVisibility();
        }

        private void Start()
        {
            if (_cam == null) _cam = Camera.main;
            UpdateFillInstant();
            UpdateVisibility();
        }

        private void OnDestroy()
        {
            if (_unit != null)
            {
                _unit.OnHpChanged -= HandleHpChanged;
                _unit.OnUnitDestroyed -= HandleUnitDestroyed;
            }
            if (_building != null)
            {
                _building.OnHpChanged -= HandleHpChanged;
                _building.OnBuildingDestroyed -= HandleBuildingDestroyed;
                _building.OnConstructionProgressChanged -= HandleConstructionProgress;
            }

            if (_canvasGo != null)
            {
                if (Application.isPlaying) Destroy(_canvasGo);
                else DestroyImmediate(_canvasGo);
            }
        }

        private void BuildHealthBarUI()
        {
            if (_canvasGo != null) return;

            _canvasGo = new GameObject("HealthBar_WorldCanvas");
            _canvasGo.transform.SetParent(transform, false);
            _canvasGo.transform.localPosition = GetWorldOffset();

            _canvas = _canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvasGo.AddComponent<CanvasScaler>();

            var rectTransform = _canvas.GetComponent<RectTransform>();
            rectTransform.sizeDelta = new Vector2(width, height);

            // 1. Dark Background Bar
            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(_canvasGo.transform, false);
            _bgImage = bgGo.AddComponent<Image>();
            _bgImage.color = new Color(0.12f, 0.12f, 0.14f, 0.85f);
            var bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;

            // 2. Health Fill Bar
            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(bgGo.transform, false);
            _fillImage = fillGo.AddComponent<Image>();
            _fillImage.type = Image.Type.Filled;
            _fillImage.fillMethod = Image.FillMethod.Horizontal;
            _fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            _fillImage.color = new Color(0.25f, 0.88f, 0.35f, 0.95f); // RTS green

            var fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.sizeDelta = new Vector2(-0.04f, -0.04f); // 2px border inset
        }

        private Vector3 GetWorldOffset()
        {
            var col = GetComponent<Collider>();
            if (col != null)
            {
                return new Vector3(0f, col.bounds.size.y + heightOffset, 0f);
            }
            return new Vector3(0f, 2.0f + heightOffset, 0f);
        }

        private void LateUpdate()
        {
            if (_canvasGo == null) return;

            if (_cam == null) _cam = Camera.main;
            if (_cam != null)
            {
                _canvasGo.transform.rotation = _cam.transform.rotation;
            }

            // Smooth fill lerp
            if (_fillImage != null)
            {
                _fillImage.fillAmount = Mathf.Lerp(_fillImage.fillAmount, _targetFill, Time.deltaTime * 12f);
            }

            UpdateVisibility();
        }

        private void HandleHpChanged(int currentHp, int maxHp)
        {
            _currentHp = currentHp;
            _maxHp = maxHp;
            _lastDamageTime = Time.time;

            if (_maxHp > 0)
            {
                _targetFill = Mathf.Clamp01((float)_currentHp / _maxHp);
            }
            else
            {
                _targetFill = 0f;
            }

            UpdateFillColor();
            UpdateVisibility();
        }

        private void UpdateFillInstant()
        {
            if (_maxHp > 0)
            {
                _targetFill = Mathf.Clamp01((float)_currentHp / _maxHp);
                if (_fillImage != null)
                {
                    _fillImage.fillAmount = _targetFill;
                }
            }
            UpdateFillColor();
        }

        private void UpdateFillColor()
        {
            if (_fillImage == null) return;

            if (_targetFill > 0.55f)
            {
                _fillImage.color = new Color(0.22f, 0.88f, 0.35f, 0.95f); // Healthy Green
            }
            else if (_targetFill > 0.25f)
            {
                _fillImage.color = new Color(1.0f, 0.78f, 0.15f, 0.95f); // Caution Amber
            }
            else
            {
                _fillImage.color = new Color(0.95f, 0.2f, 0.2f, 0.95f); // Critical Red
            }
        }

        private void HandleConstructionProgress(float progress)
        {
            UpdateVisibility();
        }

        private void UpdateVisibility()
        {
            if (_canvasGo == null) return;

            // Never show floating health bar while building is under construction (ConstructionUI handles progress)
            if (_building != null && (!_building.IsConstructed || _building.ConstructionProgress < 1.0f))
            {
                if (_canvasGo.activeSelf) _canvasGo.SetActive(false);
                return;
            }

            bool isDead = (_unit != null && _unit.IsDead) || (_building != null && _building.IsDead);
            if (isDead)
            {
                _canvasGo.SetActive(false);
                return;
            }

            bool isSelected = _selectable != null && _selectable.IsSelected;
            bool isDamaged = _currentHp < _maxHp;
            bool recentlyDamaged = (Time.time - _lastDamageTime) < AutoHideDuration;

            bool shouldShow = alwaysVisible || isSelected || isDamaged || recentlyDamaged;
            if (_canvasGo.activeSelf != shouldShow)
            {
                _canvasGo.SetActive(shouldShow);
            }
        }

        private void HandleUnitDestroyed(Unit unit)
        {
            if (_canvasGo != null)
            {
                _canvasGo.SetActive(false);
            }
        }

        private void HandleBuildingDestroyed(Building building)
        {
            if (_canvasGo != null)
            {
                _canvasGo.SetActive(false);
            }
        }
    }
}
