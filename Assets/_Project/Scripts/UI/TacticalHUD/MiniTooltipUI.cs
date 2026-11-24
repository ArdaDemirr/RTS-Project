using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Compact Windows & AoE3-style cursor-following mini tooltip card.
    /// Used for stat icons (Attack, Range, Interval, Armor, Speed, Vision),
    /// health bar, resource counters, and compact UI elements.
    /// </summary>
    public class MiniTooltipUI : MonoBehaviour
    {
        public const float DefaultCardWidth = 300f;
        public const float MinCardHeight = 52f;
        public const float TitleFontSize = 19f;
        public const float DescriptionFontSize = 15.5f;

        private static MiniTooltipUI _instance;
        public static MiniTooltipUI Instance => _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        private RectTransform _panelRt;
        private Image _borderImg;
        private Image _bgImg;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _descText;
        private int _builtVersion;
        private const int CurrentBuildVersion = 2;

        public bool IsShowing => _panelRt != null && _panelRt.gameObject.activeSelf;
        public string CurrentTitle => _titleText != null ? _titleText.text : "";
        public string CurrentDescription => _descText != null ? _descText.text : "";

        public static MiniTooltipUI EnsureOnCanvas(Transform canvasTransform, TMP_FontAsset font = null)
        {
            if (_instance != null && _instance.gameObject != null && _instance.transform.parent == canvasTransform)
            {
                _instance.BuildIfNeeded(font);
                return _instance;
            }

            var existing = canvasTransform != null ? canvasTransform.Find("MiniTooltipCard") : null;
            if (existing != null)
            {
                _instance = existing.GetComponent<MiniTooltipUI>() ?? existing.gameObject.AddComponent<MiniTooltipUI>();
                _instance.BuildIfNeeded(font);
                return _instance;
            }

            var go = new GameObject("MiniTooltipCard", typeof(RectTransform));
            if (canvasTransform != null) go.transform.SetParent(canvasTransform, false);
            _instance = go.AddComponent<MiniTooltipUI>();
            _instance.BuildIfNeeded(font);
            _instance.HideInternal();
            return _instance;
        }

        public static void Show(string title, string description = null)
        {
            if (string.IsNullOrEmpty(title))
            {
                Hide();
                return;
            }

            if (_instance == null)
            {
                var canvas = Object.FindAnyObjectByType<Canvas>();
                if (canvas != null) EnsureOnCanvas(canvas.transform);
            }

            if (_instance != null)
            {
                _instance.ShowInternal(title, description);
            }
        }

        public static void Hide()
        {
            if (_instance != null)
            {
                _instance.HideInternal();
            }
        }

        private void Awake()
        {
            _instance = this;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            if (IsShowing)
            {
                UpdateCursorPosition();
            }
        }

        public void BuildIfNeeded(TMP_FontAsset font = null)
        {
            if (_builtVersion == CurrentBuildVersion && _panelRt != null && _titleText != null && _descText != null)
                return;

            _panelRt = GetComponent<RectTransform>();
            if (_panelRt == null) _panelRt = gameObject.AddComponent<RectTransform>();
            _panelRt.anchorMin = _panelRt.anchorMax = _panelRt.pivot = new Vector2(0f, 0f);
            _panelRt.sizeDelta = new Vector2(DefaultCardWidth, MinCardHeight);

            // Outer gold/bronze border (2px border)
            _borderImg = gameObject.GetComponent<Image>() ?? gameObject.AddComponent<Image>();
            _borderImg.color = new Color(0.68f, 0.55f, 0.30f, 0.98f);
            _borderImg.raycastTarget = false;

            // Inner dark warm brown background
            var inner = transform.Find("InnerBg");
            GameObject innerGo;
            if (inner != null)
            {
                innerGo = inner.gameObject;
            }
            else
            {
                innerGo = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
                innerGo.transform.SetParent(transform, false);
            }

            var innerRt = (RectTransform)innerGo.transform;
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(2f, 2f);
            innerRt.offsetMax = new Vector2(-2f, -2f);
            _bgImg = innerGo.GetComponent<Image>();
            _bgImg.color = new Color(0.14f, 0.10f, 0.07f, 0.97f);
            _bgImg.raycastTarget = false;

            // Layout inside inner background
            var vlg = innerGo.GetComponent<VerticalLayoutGroup>() ?? innerGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 10, 10);
            vlg.spacing = 6f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var resolvedFont = font != null ? font : HudTypography.DefaultFont;
            // Title Text: 19pt Bold Gold
            var titleTrans = innerGo.transform.Find("Title");
            GameObject titleGo = titleTrans != null ? titleTrans.gameObject : new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(innerGo.transform, false);
            _titleText = titleGo.GetComponent<TextMeshProUGUI>() ?? titleGo.AddComponent<TextMeshProUGUI>();
            if (resolvedFont != null) _titleText.font = resolvedFont;
            _titleText.extraPadding = true;
            _titleText.fontSize = TitleFontSize;
            _titleText.fontStyle = FontStyles.Bold;
            _titleText.color = new Color(1f, 0.92f, 0.65f, 1f);
            _titleText.raycastTarget = false;
            _titleText.textWrappingMode = TextWrappingModes.Normal;

            // Description Text: 15.5pt Normal Warm White
            var descTrans = innerGo.transform.Find("Desc");
            GameObject descGo = descTrans != null ? descTrans.gameObject : new GameObject("Desc", typeof(RectTransform));
            descGo.transform.SetParent(innerGo.transform, false);
            _descText = descGo.GetComponent<TextMeshProUGUI>() ?? descGo.AddComponent<TextMeshProUGUI>();
            if (resolvedFont != null) _descText.font = resolvedFont;
            _descText.extraPadding = true;
            _descText.fontSize = DescriptionFontSize;
            _descText.color = new Color(0.95f, 0.92f, 0.86f, 1f);
            _descText.raycastTarget = false;
            _descText.textWrappingMode = TextWrappingModes.Normal;

            _builtVersion = CurrentBuildVersion;
        }

        public void ShowInternal(string title, string description)
        {
            BuildIfNeeded();
            if (_panelRt == null || _titleText == null || _descText == null) return;

            // If big action tooltip is open, close it so they don't fight
            if (HoverTooltipUI.Instance != null && HoverTooltipUI.Instance.IsShowing)
            {
                HoverTooltipUI.Instance.Hide();
            }

            _titleText.text = title ?? "";

            bool hasDesc = !string.IsNullOrEmpty(description);
            _descText.gameObject.SetActive(hasDesc);
            _descText.text = hasDesc ? description : "";

            // Dynamic sizing
            float paddingX = 32f;
            float paddingY = 24f;
            float maxW = 340f;
            float minW = 240f;

            Vector2 titlePref = _titleText.GetPreferredValues(_titleText.text, maxW - paddingX, 0f);
            float contentW = titlePref.x;
            if (hasDesc)
            {
                Vector2 descMaxPref = _descText.GetPreferredValues(_descText.text, maxW - paddingX, 0f);
                contentW = Mathf.Max(contentW, descMaxPref.x);
            }
            float targetW = Mathf.Clamp(contentW + paddingX + 10f, minW, maxW);

            float totalH = paddingY + titlePref.y;
            if (hasDesc)
            {
                Vector2 descPref = _descText.GetPreferredValues(_descText.text, targetW - paddingX, 0f);
                totalH += 6f + descPref.y + 4f;
            }

            _panelRt.sizeDelta = new Vector2(targetW, Mathf.Max(MinCardHeight, totalH));

            _panelRt.gameObject.SetActive(true);
            _panelRt.SetAsLastSibling();
            UpdateCursorPosition();
        }

        public void HideInternal()
        {
            if (_panelRt != null && _panelRt.gameObject.activeSelf)
            {
                _panelRt.gameObject.SetActive(false);
            }
        }

        private void UpdateCursorPosition()
        {
            if (_panelRt == null) return;
            var canvasRt = transform.parent as RectTransform;

            Vector2 mouseScreen = Mouse.current != null ? Mouse.current.position.ReadValue() : (Vector2)Input.mousePosition;
            var canvas = GetComponentInParent<Canvas>();

            if (canvasRt != null)
            {
                Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, mouseScreen, cam, out Vector2 localPt))
                {
                    Vector2 canvasSize = canvasRt.rect.size;
                    Vector2 origin = localPt + new Vector2(canvasSize.x * canvasRt.pivot.x, canvasSize.y * canvasRt.pivot.y);

                    Vector2 cardSize = _panelRt.sizeDelta;
                    Vector2 pos = origin + new Vector2(16f, 14f);

                    // Flip horizontally if extending beyond right border
                    if (pos.x + cardSize.x > canvasSize.x - 8f)
                    {
                        pos.x = origin.x - cardSize.x - 12f;
                    }

                    // Flip vertically if extending beyond top border
                    if (pos.y + cardSize.y > canvasSize.y - 8f)
                    {
                        pos.y = origin.y - cardSize.y - 12f;
                    }

                    float maxX = Mathf.Max(8f, canvasSize.x - cardSize.x - 8f);
                    float maxY = Mathf.Max(8f, canvasSize.y - cardSize.y - 8f);
                    pos.x = Mathf.Clamp(pos.x, 8f, maxX);
                    pos.y = Mathf.Clamp(pos.y, 8f, maxY);

                    _panelRt.anchoredPosition = pos;
                }
            }
        }
    }

    /// <summary>
    /// Attach to any UI element to show the cursor-following MiniTooltip on pointer hover.
    /// </summary>
    public class StatHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string Title;
        public string Description;

        private bool _isHovered;

        public void SetContent(string title, string description)
        {
            Title = title;
            Description = description;
            if (_isHovered)
            {
                MiniTooltipUI.Show(Title, Description);
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            if (!string.IsNullOrEmpty(Title))
            {
                MiniTooltipUI.Show(Title, Description);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            MiniTooltipUI.Hide();
        }

        private void OnDisable()
        {
            if (_isHovered)
            {
                _isHovered = false;
                MiniTooltipUI.Hide();
            }
        }
    }
}
