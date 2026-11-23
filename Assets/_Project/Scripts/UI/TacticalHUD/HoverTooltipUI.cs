using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// AoE3 & Windows-style cursor-following hover tooltip card for ActionGrid buttons.
    /// Expanded card (440px width, dynamic >=195px height) with large readable typography (16-21pt)
    /// and large 28x28 inline resource icons.
    /// </summary>
    public class HoverTooltipUI : MonoBehaviour
    {
        public const float CardWidth = 440f;
        public const float MinCardHeight = 195f;
        public const float ResourceIconSize = 24f;

        private static HoverTooltipUI _instance;
        public static HoverTooltipUI Instance => _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        private RectTransform _panelRt;
        private Image _borderImg;
        private Image _bgImg;
        private TextMeshProUGUI _titleText;
        private GameObject _costRowGo;
        private TextMeshProUGUI _costPrefixText;
        private readonly GameObject[] _costChipGos = new GameObject[4];
        private readonly TextMeshProUGUI[] _costChipTexts = new TextMeshProUGUI[4];
        private readonly Image[] _costChipIcons = new Image[4];
        private GameObject _popChipGo;
        private TextMeshProUGUI _popChipText;
        private Image _popChipIcon;
        private TextMeshProUGUI _reqText;
        private TextMeshProUGUI _descText;
        private RectTransform _activeSlotRt;
        private int _builtVersion;
        private const int CurrentBuildVersion = 3; // bump forces rebuild with pop chip support

        public bool IsShowing => _panelRt != null && _panelRt.gameObject.activeSelf;
        public string CurrentTitle => _titleText != null ? _titleText.text : "";
        public string CurrentDescription => _descText != null ? _descText.text : "";
        public string CurrentRequirement => _reqText != null ? _reqText.text : "";

        private bool IsFullyBuilt =>
            _builtVersion == CurrentBuildVersion &&
            _panelRt != null &&
            _titleText != null &&
            _costRowGo != null &&
            _costChipGos[0] != null &&
            _costChipTexts[0] != null &&
            _costChipIcons[0] != null &&
            _reqText != null &&
            _descText != null;

        public static HoverTooltipUI EnsureOnCanvas(Transform canvasTransform, TMP_FontAsset font = null)
        {
            if (_instance != null && _instance.gameObject != null && _instance.transform.parent == canvasTransform)
            {
                _instance.BuildIfNeeded(font);
                return _instance;
            }

            var existing = canvasTransform != null ? canvasTransform.Find("HoverTooltipCard") : null;
            if (existing != null)
            {
                _instance = existing.GetComponent<HoverTooltipUI>() ?? existing.gameObject.AddComponent<HoverTooltipUI>();
                _instance.BuildIfNeeded(font);
                return _instance;
            }

            var go = new GameObject("HoverTooltipCard", typeof(RectTransform));
            if (canvasTransform != null) go.transform.SetParent(canvasTransform, false);
            _instance = go.AddComponent<HoverTooltipUI>();
            _instance.BuildIfNeeded(font);
            _instance.Hide();
            return _instance;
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
                UpdateCursorPosition(_activeSlotRt);
            }
        }

        public void BuildIfNeeded(TMP_FontAsset font = null)
        {
            if (IsFullyBuilt) return;

            var oldInner = transform.Find("InnerBg");
            if (oldInner != null)
            {
                if (Application.isPlaying) Destroy(oldInner.gameObject);
                else DestroyImmediate(oldInner.gameObject);
            }

            _panelRt = GetComponent<RectTransform>();
            if (_panelRt == null) _panelRt = gameObject.AddComponent<RectTransform>();
            _panelRt.anchorMin = _panelRt.anchorMax = new Vector2(0f, 0f);
            _panelRt.pivot = new Vector2(0f, 0f);
            _panelRt.sizeDelta = new Vector2(CardWidth, MinCardHeight);

            // Outer gold/bronze border frame (3px border)
            _borderImg = gameObject.GetComponent<Image>() ?? gameObject.AddComponent<Image>();
            _borderImg.color = new Color(0.68f, 0.55f, 0.30f, 0.98f);
            _borderImg.raycastTarget = false;

            // Inner dark warm brown background
            var innerGo = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(transform, false);
            var innerRt = (RectTransform)innerGo.transform;
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(3f, 3f);
            innerRt.offsetMax = new Vector2(-3f, -3f);
            _bgImg = innerGo.GetComponent<Image>();
            _bgImg.color = new Color(0.14f, 0.10f, 0.07f, 0.97f);
            _bgImg.raycastTarget = false;

            // Vertical layout inside inner background
            var vlg = innerGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(16, 16, 13, 13);
            vlg.spacing = 7f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // 1. Header: TOWN CENTER (Q) — 21pt Bold
            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(innerGo.transform, false);
            _titleText = titleGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _titleText.font = font;
            _titleText.fontSize = 21f;
            _titleText.fontStyle = FontStyles.Bold;
            _titleText.color = new Color(1f, 0.92f, 0.65f, 1f);
            _titleText.raycastTarget = false;

            // 2. Cost Row with large 28x28 inline icons: • Maliyet: 500 [Wood] , 200 [Gold]
            _costRowGo = new GameObject("CostRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            _costRowGo.transform.SetParent(innerGo.transform, false);
            var hlg = _costRowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var prefixGo = new GameObject("Prefix", typeof(RectTransform));
            prefixGo.transform.SetParent(_costRowGo.transform, false);
            _costPrefixText = prefixGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _costPrefixText.font = font;
            _costPrefixText.fontSize = 15f;
            _costPrefixText.fontStyle = FontStyles.Bold;
            _costPrefixText.color = new Color(0.95f, 0.92f, 0.84f, 1f);
            _costPrefixText.text = "• Maliyet: ";
            _costPrefixText.raycastTarget = false;
            _costPrefixText.textWrappingMode = TextWrappingModes.NoWrap;

            ResourceType[] resOrder = { ResourceType.Food, ResourceType.Wood, ResourceType.Gold, ResourceType.Stone };
            for (int i = 0; i < 4; i++)
            {
                var chipGo = new GameObject("Chip_" + resOrder[i], typeof(RectTransform), typeof(HorizontalLayoutGroup));
                chipGo.transform.SetParent(_costRowGo.transform, false);
                var chlg = chipGo.GetComponent<HorizontalLayoutGroup>();
                chlg.spacing = 3f;
                chlg.childAlignment = TextAnchor.MiddleLeft;
                chlg.childControlWidth = true;
                chlg.childControlHeight = true;
                chlg.childForceExpandWidth = false;
                chlg.childForceExpandHeight = false;

                var amtGo = new GameObject("Amt", typeof(RectTransform));
                amtGo.transform.SetParent(chipGo.transform, false);
                var amtTxt = amtGo.AddComponent<TextMeshProUGUI>();
                if (font != null) amtTxt.font = font;
                amtTxt.fontSize = 16.5f;
                amtTxt.fontStyle = FontStyles.Bold;
                amtTxt.raycastTarget = false;
                amtTxt.textWrappingMode = TextWrappingModes.NoWrap;

                var icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                icGo.transform.SetParent(chipGo.transform, false);
                var le = icGo.GetComponent<LayoutElement>();
                le.preferredWidth = ResourceIconSize;
                le.preferredHeight = ResourceIconSize;
                le.minWidth = ResourceIconSize;
                le.minHeight = ResourceIconSize;
                var icImg = icGo.GetComponent<Image>();
                icImg.preserveAspect = true;
                icImg.raycastTarget = false;
                icImg.sprite = UiIconCatalog.GetResource(resOrder[i]);

                _costChipGos[i] = chipGo;
                _costChipTexts[i] = amtTxt;
                _costChipIcons[i] = icImg;
            }

            // 5th chip: Population Cost
            _popChipGo = new GameObject("Chip_Pop", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            _popChipGo.transform.SetParent(_costRowGo.transform, false);
            var pchlg = _popChipGo.GetComponent<HorizontalLayoutGroup>();
            pchlg.spacing = 3f;
            pchlg.childAlignment = TextAnchor.MiddleLeft;
            pchlg.childControlWidth = true;
            pchlg.childControlHeight = true;
            pchlg.childForceExpandWidth = false;
            pchlg.childForceExpandHeight = false;

            var popAmtGo = new GameObject("Amt", typeof(RectTransform));
            popAmtGo.transform.SetParent(_popChipGo.transform, false);
            _popChipText = popAmtGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _popChipText.font = font;
            _popChipText.fontSize = 16.5f;
            _popChipText.fontStyle = FontStyles.Bold;
            _popChipText.raycastTarget = false;
            _popChipText.textWrappingMode = TextWrappingModes.NoWrap;

            var popIcGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            popIcGo.transform.SetParent(_popChipGo.transform, false);
            var popLe = popIcGo.GetComponent<LayoutElement>();
            popLe.preferredWidth = ResourceIconSize;
            popLe.preferredHeight = ResourceIconSize;
            popLe.minWidth = ResourceIconSize;
            popLe.minHeight = ResourceIconSize;
            _popChipIcon = popIcGo.GetComponent<Image>();
            _popChipIcon.preserveAspect = true;
            _popChipIcon.raycastTarget = false;
            _popChipIcon.sprite = UiIconCatalog.GetPopulation();

            // 3. Requirement / Limit / Bonus Line — 16.5pt Bold
            var reqGo = new GameObject("ReqLine", typeof(RectTransform));
            reqGo.transform.SetParent(innerGo.transform, false);
            _reqText = reqGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _reqText.font = font;
            _reqText.fontSize = 16.5f;
            _reqText.fontStyle = FontStyles.Bold;
            _reqText.color = new Color(1f, 0.35f, 0.30f, 1f);
            _reqText.raycastTarget = false;

            // 4. Description / Effect Line — 16pt
            var descGo = new GameObject("DescLine", typeof(RectTransform));
            descGo.transform.SetParent(innerGo.transform, false);
            _descText = descGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _descText.font = font;
            _descText.fontSize = 16f;
            _descText.color = new Color(0.95f, 0.92f, 0.84f, 1f);
            _descText.textWrappingMode = TextWrappingModes.Normal;
            _descText.raycastTarget = false;

            _builtVersion = CurrentBuildVersion;
        }

        public void ShowForSlot(ActionSlotData data, RectTransform slotRt)
        {
            if (data == null)
            {
                Hide();
                return;
            }
            BuildIfNeeded();
            if (!IsFullyBuilt) return;

            MiniTooltipUI.Hide();
            _activeSlotRt = slotRt;

            string hk = !string.IsNullOrEmpty(data.HotkeyText) ? $" ({data.HotkeyText})" : "";
            string upperTitle = !string.IsNullOrEmpty(data.Title)
                ? data.Title.ToUpper(new System.Globalization.CultureInfo("tr-TR"))
                : "";
            _titleText.text = $"{upperTitle}{hk}";

            var have = PlayerState.Local != null ? PlayerState.Local.Resources : new ResourceBag(9999, 9999, 9999, 9999);
            var cost = data.CostBag;
            bool hasAnyCost = !cost.IsZero || data.PopCost > 0;

            if (hasAnyCost)
            {
                _costRowGo.SetActive(true);
                int[] amounts = { cost.Food, cost.Wood, cost.Gold, cost.Stone };
                int[] owned = { have.Food, have.Wood, have.Gold, have.Stone };
                ResourceType[] types = { ResourceType.Food, ResourceType.Wood, ResourceType.Gold, ResourceType.Stone };

                bool first = true;
                for (int i = 0; i < 4; i++)
                {
                    if (amounts[i] > 0)
                    {
                        _costChipGos[i].SetActive(true);
                        if (_costChipIcons[i].sprite == null)
                            _costChipIcons[i].sprite = UiIconCatalog.GetResource(types[i]);
                        bool enough = owned[i] >= amounts[i];
                        string prefix = first ? "" : ", ";
                        first = false;
                        string hex = enough ? "#FFF8E8" : "#FF3830";
                        _costChipTexts[i].text = $"{prefix}<color={hex}>{amounts[i]}</color>";
                    }
                    else
                    {
                        _costChipGos[i].SetActive(false);
                    }
                }

                if (_popChipGo != null)
                {
                    if (data.PopCost > 0)
                    {
                        _popChipGo.SetActive(true);
                        if (_popChipIcon != null && _popChipIcon.sprite == null)
                            _popChipIcon.sprite = UiIconCatalog.GetPopulation();
                        var pState = PlayerState.Local;
                        bool popOk = pState == null || (pState.Population + data.PopCost <= pState.PopCap);
                        string prefix = first ? "" : ", ";
                        string hex = popOk ? "#FFF8E8" : "#FF3830";
                        if (_popChipText != null)
                            _popChipText.text = $"{prefix}<color={hex}>{data.PopCost}</color>";
                    }
                    else
                    {
                        _popChipGo.SetActive(false);
                    }
                }
            }
            else
            {
                _costRowGo.SetActive(false);
            }

            if (!string.IsNullOrEmpty(data.RequirementLine))
            {
                _reqText.gameObject.SetActive(true);
                _reqText.text = data.RequirementLine;
                _reqText.color = data.RequirementUnmet
                    ? new Color(1f, 0.30f, 0.26f, 1f)
                    : new Color(0.68f, 0.96f, 0.68f, 1f);
            }
            else
            {
                _reqText.gameObject.SetActive(false);
                _reqText.text = "";
            }

            string desc = !string.IsNullOrEmpty(data.TooltipDescription) ? data.TooltipDescription : data.Subtitle;
            // The Subtitle of build/train/research slots is the cost text, which the icon cost row already shows: do not repeat it.
            if (hasAnyCost && string.IsNullOrEmpty(data.TooltipDescription) && desc == data.Subtitle) desc = "";
            if (!string.IsNullOrEmpty(desc))
            {
                _descText.gameObject.SetActive(true);
                _descText.text = desc.StartsWith("•") ? desc : $"• {desc}";
            }
            else
            {
                _descText.gameObject.SetActive(false);
                _descText.text = "";
            }

            // Dynamically size card height to comfortably fit multi-line descriptions at 16-21pt
            float contentW = CardWidth - 38f;
            float h = 32f + 30f; // padding + title
            if (hasAnyCost) h += 36f;
            if (_reqText.gameObject.activeSelf) h += 28f;
            if (_descText.gameObject.activeSelf)
            {
                Vector2 pref = _descText.GetPreferredValues(_descText.text, contentW, 0f);
                h += Mathf.Max(28f, pref.y + 8f);
            }
            _panelRt.sizeDelta = new Vector2(CardWidth, Mathf.Max(MinCardHeight, h));

            _panelRt.gameObject.SetActive(true);
            _panelRt.SetAsLastSibling();
            UpdateCursorPosition(slotRt);
        }

        private void UpdateCursorPosition(RectTransform fallbackSlotRt)
        {
            if (_panelRt == null) return;
            var canvasRt = transform.parent as RectTransform;

            if (Mouse.current != null && canvasRt != null)
            {
                Vector2 mouseScreen = Mouse.current.position.ReadValue();
                var canvas = GetComponentInParent<Canvas>();
                Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, mouseScreen, cam, out Vector2 localPt))
                {
                    Vector2 canvasSize = canvasRt.rect.size;
                    Vector2 bottomLeftOrigin = localPt + new Vector2(canvasSize.x * canvasRt.pivot.x, canvasSize.y * canvasRt.pivot.y);

                    Vector2 pos = bottomLeftOrigin + new Vector2(18f, 14f);

                    float maxX = Mathf.Max(8f, canvasSize.x - _panelRt.sizeDelta.x - 8f);
                    float maxY = Mathf.Max(8f, canvasSize.y - _panelRt.sizeDelta.y - 8f);
                    pos.x = Mathf.Clamp(pos.x, 8f, maxX);
                    pos.y = Mathf.Clamp(pos.y, 8f, maxY);

                    _panelRt.anchoredPosition = pos;
                    return;
                }
            }

            if (fallbackSlotRt != null)
            {
                _panelRt.anchoredPosition = new Vector2(18f, 344f);
            }
        }

        public void Hide()
        {
            _activeSlotRt = null;
            if (_panelRt != null && _panelRt.gameObject.activeSelf)
            {
                _panelRt.gameObject.SetActive(false);
            }
        }
    }
}
