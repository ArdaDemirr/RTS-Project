using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Displays a floating tactical health bar above RTS units and buildings.
    /// Billboards to the active camera, dynamically shifts color based on remaining HP,
    /// and strictly follows visibility rules:
    /// - Visible when selected, OR when damaged (CurrentHp < MaxHp).
    /// - Hidden when unselected and at 100% full HP.
    /// Strictly separated from Fusion networking.
    /// </summary>
    [DisallowMultipleComponent]
    public class UnitHealthBar : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField] private float heightOffset = 0.75f;
        [SerializeField] private float width = 1.15f;
        [SerializeField] private float height = 0.14f;
        [SerializeField] private bool alwaysVisible = false;

        private Unit _unit;
        private Building _building;
        private Selectable _selectable;
        private Camera _cam;

        private GameObject _canvasGo;
        private Canvas _canvas;
        private Image _fillImage;
        private RectTransform _fillRect;
        private Image _bgImage;

        private int _currentHp;
        private int _maxHp;
        private float _targetFill = 1.0f;
        private bool _isInitialized = false;

        private static Sprite _whiteSprite;

        public bool IsVisible
        {
            get
            {
                EnsureInitialized();
                return _canvasGo != null && _canvasGo.activeSelf;
            }
        }
        public Canvas Canvas { get { EnsureInitialized(); return _canvas; } }
        public Image FillImage { get { EnsureInitialized(); return _fillImage; } }
        public float TargetFill => _targetFill;

        private static Sprite GetWhiteSprite()
        {
            if (_whiteSprite == null)
            {
                var tex = Texture2D.whiteTexture;
                _whiteSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                _whiteSprite.name = "HealthBar_WhiteSprite";
            }
            return _whiteSprite;
        }

        public void EnsureInitialized()
        {
            if (_isInitialized && _canvasGo != null && _fillImage != null) return;
            _isInitialized = true;
            if (_canvasGo == null || _fillImage == null)
            {
                var existingCanvas = transform.Find("HealthBar_WorldCanvas");
                if (existingCanvas != null)
                {
                    var fillTransform = existingCanvas.Find("Background/Fill");
                    if (fillTransform != null)
                    {
                        _canvasGo = existingCanvas.gameObject;
                        _canvas = _canvasGo.GetComponent<Canvas>();
                        _fillImage = fillTransform.GetComponent<Image>();
                        _fillRect = fillTransform.GetComponent<RectTransform>();
                        var bgTransform = _canvasGo.transform.Find("Background");
                        if (bgTransform != null)
                        {
                            _bgImage = bgTransform.GetComponent<Image>();
                        }
                    }
                    else
                    {
                        if (Application.isPlaying) Destroy(existingCanvas.gameObject);
                        else DestroyImmediate(existingCanvas.gameObject);
                        _canvasGo = null;
                        BuildHealthBarUI();
                    }
                }
                else
                {
                    BuildHealthBarUI();
                }
            }

            // Ensure sprites are assigned (uGUI Image.Type.Filled requires a non-null sprite)
            var spr = GetWhiteSprite();
            if (_fillImage != null && _fillImage.sprite == null)
            {
                _fillImage.sprite = spr;
            }
            if (_bgImage != null && _bgImage.sprite == null)
            {
                _bgImage.sprite = spr;
            }
            if (_fillRect == null && _fillImage != null)
            {
                _fillRect = _fillImage.GetComponent<RectTransform>();
            }
            if (_fillRect != null)
            {
                _fillRect.anchorMax = Vector2.one;
            }

            if (_unit == null) _unit = GetComponent<Unit>();
            if (_building == null) _building = GetComponent<Building>();
            if (_selectable == null) _selectable = GetComponent<Selectable>() ?? GetComponentInParent<Selectable>() ?? GetComponentInChildren<Selectable>();
            if (_cam == null) _cam = Camera.main;

            if (_selectable != null)
            {
                _selectable.OnSelectionChanged -= HandleSelectionChanged;
                _selectable.OnSelectionChanged += HandleSelectionChanged;
            }

            if (_unit != null)
            {
                _currentHp = _unit.CurrentHp;
                _maxHp = _unit.MaxHp;
                width = 1.15f;
                height = 0.14f;
                heightOffset = 0.75f;
                _unit.OnHpChanged -= HandleHpChanged;
                _unit.OnHpChanged += HandleHpChanged;
                _unit.OnUnitDestroyed -= HandleUnitDestroyed;
                _unit.OnUnitDestroyed += HandleUnitDestroyed;
            }
            else if (_building != null)
            {
                _currentHp = _building.CurrentHp;
                _maxHp = _building.MaxHp;
                width = 3.2f;
                height = 0.26f;
                heightOffset = 1.35f;
                _building.OnHpChanged -= HandleHpChanged;
                _building.OnHpChanged += HandleHpChanged;
                _building.OnBuildingDestroyed -= HandleBuildingDestroyed;
                _building.OnBuildingDestroyed += HandleBuildingDestroyed;
                _building.OnConstructionProgressChanged -= HandleConstructionProgress;
                _building.OnConstructionProgressChanged += HandleConstructionProgress;
            }

            UpdateFillInstant();
            UpdateVisibility();
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Start()
        {
            if (_cam == null) _cam = Camera.main;
            if (_canvasGo != null)
            {
                _canvasGo.transform.localPosition = GetWorldOffset();
            }
            UpdateFillInstant();
            UpdateVisibility();
        }

        private void OnDestroy()
        {
            if (_selectable != null)
            {
                _selectable.OnSelectionChanged -= HandleSelectionChanged;
            }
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

        private void HandleSelectionChanged(bool isSelected)
        {
            UpdateVisibility();
        }

        private void BuildHealthBarUI()
        {
            if (_canvasGo != null) return;

            _canvasGo = new GameObject("HealthBar_WorldCanvas");
            _canvasGo.transform.SetParent(transform, false);
            _canvasGo.transform.localPosition = GetWorldOffset();
            _canvasGo.SetActive(false);

            // Counteract parent scaling so the UI bar maintains consistent world thickness and size
            Vector3 lossy = transform.lossyScale;
            float sx = Mathf.Max(0.001f, lossy.x);
            float sy = Mathf.Max(0.001f, lossy.y);
            float sz = Mathf.Max(0.001f, lossy.z);
            _canvasGo.transform.localScale = new Vector3(1f / sx, 1f / sy, 1f / sz);

            _canvas = _canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 50;
            _canvasGo.AddComponent<CanvasScaler>();

            var rectTransform = _canvas.GetComponent<RectTransform>();
            rectTransform.sizeDelta = new Vector2(width, height);

            var spr = GetWhiteSprite();

            // 1. Dark Background Bar
            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(_canvasGo.transform, false);
            _bgImage = bgGo.AddComponent<Image>();
            _bgImage.sprite = spr;
            _bgImage.color = new Color(0.12f, 0.12f, 0.14f, 0.85f);
            var bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;

            // 2. Health Fill Bar
            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(bgGo.transform, false);
            _fillImage = fillGo.AddComponent<Image>();
            _fillImage.sprite = spr;
            _fillImage.type = Image.Type.Filled;
            _fillImage.fillMethod = Image.FillMethod.Horizontal;
            _fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            _fillImage.color = new Color(0.25f, 0.88f, 0.35f, 0.95f); // RTS green

            _fillRect = fillGo.GetComponent<RectTransform>();
            _fillRect.anchorMin = Vector2.zero;
            _fillRect.anchorMax = Vector2.one;
            _fillRect.sizeDelta = new Vector2(-0.04f, -0.04f); // 2px border inset
        }

        private Vector3 GetWorldOffset()
        {
            float maxLocalY = 0f;
            bool foundBounds = false;

            var colliders = GetComponentsInChildren<Collider>(true);
            foreach (var col in colliders)
            {
                if (col.isTrigger) continue;
                float topY = col.bounds.max.y - transform.position.y;
                if (topY > maxLocalY)
                {
                    maxLocalY = topY;
                    foundBounds = true;
                }
            }

            var renderers = GetComponentsInChildren<Renderer>(true);
            foreach (var rend in renderers)
            {
                if (rend is ParticleSystemRenderer || rend is TrailRenderer || rend is LineRenderer) continue;
                string rendName = rend.gameObject.name;
                if (rendName.Contains("Overhead") || rendName.Contains("Selection") || rendName.Contains("Beam") || rendName.Contains("Ring")) continue;

                float topY = rend.bounds.max.y - transform.position.y;
                if (topY > maxLocalY)
                {
                    maxLocalY = topY;
                    foundBounds = true;
                }
            }

            float effectiveOffset = heightOffset;
            if (_building != null && effectiveOffset < 1.2f) effectiveOffset = 1.35f;
            else if (_unit != null && effectiveOffset < 0.6f) effectiveOffset = 0.75f;

            float worldHeight = foundBounds
                ? (maxLocalY + effectiveOffset)
                : ((_building != null ? 4.5f : 2.0f) + effectiveOffset);

            float scaleY = Mathf.Max(0.001f, transform.lossyScale.y);
            return new Vector3(0f, worldHeight / scaleY, 0f);
        }

        private void LateUpdate()
        {
            if (_canvasGo == null) return;

            UpdateVisibility();

            if (!_canvasGo.activeSelf) return;

            if (_cam == null) _cam = Camera.main;
            if (_cam != null)
            {
                _canvasGo.transform.rotation = _cam.transform.rotation;
            }

            // Smooth fill lerp
            if (_fillImage != null)
            {
                _fillImage.fillAmount = Mathf.Lerp(_fillImage.fillAmount, _targetFill, Time.deltaTime * 18f);
                if (Mathf.Abs(_fillImage.fillAmount - _targetFill) < 0.005f)
                {
                    _fillImage.fillAmount = _targetFill;
                }
            }

            UpdateFillColor();
        }

        private void HandleHpChanged(int currentHp, int maxHp)
        {
            EnsureInitialized();
            _currentHp = currentHp;
            _maxHp = maxHp;

            if (_maxHp > 0)
            {
                _targetFill = Mathf.Clamp01((float)_currentHp / _maxHp);
            }
            else
            {
                _targetFill = 0f;
            }

            if (_fillImage != null)
            {
                _fillImage.fillAmount = _targetFill;
            }
            if (_fillRect != null)
            {
                _fillRect.anchorMax = Vector2.one;
            }

            UpdateFillColor();
            UpdateVisibility();
        }

        public void UpdateFillInstant()
        {
            if (_maxHp > 0)
            {
                _targetFill = Mathf.Clamp01((float)_currentHp / _maxHp);
            }
            else
            {
                _targetFill = 0f;
            }

            if (_fillImage != null)
            {
                _fillImage.fillAmount = _targetFill;
            }
            if (_fillRect != null)
            {
                _fillRect.anchorMax = Vector2.one;
            }

            UpdateFillColor();
        }

        private void UpdateFillColor()
        {
            if (_fillImage == null) return;

            float fill = _targetFill;
            if (fill > 0.55f)
            {
                _fillImage.color = new Color(0.22f, 0.88f, 0.35f, 0.95f); // Healthy Green
            }
            else if (fill > 0.25f)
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

        public void UpdateVisibility()
        {
            if (!_isInitialized) EnsureInitialized();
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
                if (_canvasGo.activeSelf) _canvasGo.SetActive(false);
                return;
            }

            if (_selectable == null)
            {
                _selectable = GetComponent<Selectable>() ?? GetComponentInParent<Selectable>() ?? GetComponentInChildren<Selectable>();
                if (_selectable != null)
                {
                    _selectable.OnSelectionChanged += HandleSelectionChanged;
                }
            }

            if (_unit != null)
            {
                _currentHp = _unit.CurrentHp;
                _maxHp = _unit.MaxHp;
            }
            else if (_building != null)
            {
                _currentHp = _building.CurrentHp;
                _maxHp = _building.MaxHp;
            }

            if (_maxHp > 0)
            {
                _targetFill = Mathf.Clamp01((float)_currentHp / _maxHp);
            }
            else
            {
                _targetFill = 0f;
            }

            bool isSelected = _selectable != null && _selectable.IsSelected;
            bool isDamaged = _maxHp > 0 && _currentHp < _maxHp;

            bool shouldShow = alwaysVisible || isSelected || isDamaged;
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
