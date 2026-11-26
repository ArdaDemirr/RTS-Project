using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Age of Empires style production queue strip located directly above the action grid.
    /// Only pops up when the selected building has active productions in queue.
    /// Hides immediately when production is empty or the building is deselected.
    /// Supports clicking slots to cancel/refund from the queue.
    /// Visual style is 100% identical to GlobalQueueUI and BuildingGarrisonUI.
    /// </summary>
    public class ProductionQueueUI : MonoBehaviour
    {
        public const int MaxSlots = 6;
        const float SlotSize = 62f;
        const float Gap = 12f;
        const float PanelHeight = 80f;
        const float FallbackLeftX = 0f;
        const float FallbackBottomY = 310f;
        const float FallbackWidth = 500f;

        [Header("Slot References (Max 6 Slots)")]
        [SerializeField] private GameObject[] slotContainers = new GameObject[6];
        [SerializeField] private Button[] slotButtons = new Button[6];
        [SerializeField] private Image[] slotIcons = new Image[6];
        [SerializeField] private TextMeshProUGUI[] slotCountTexts = new TextMeshProUGUI[6];
        [SerializeField] private Image[] slotProgressBars = new Image[6];

        [Header("Header Text")]
        [SerializeField] private TextMeshProUGUI queueTitleText;

        private ProductionQueue _boundQueue;
        private static Sprite _whiteSprite;

        private static Sprite GetWhiteSprite()
        {
            if (_whiteSprite != null) return _whiteSprite;
            var tex = new Texture2D(4, 4);
            var px = new Color[16];
            for (int i = 0; i < 16; i++) px[i] = Color.white;
            tex.SetPixels(px);
            tex.Apply();
            _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
            return _whiteSprite;
        }

        private void Awake()
        {
            HideTitleTexts();
            EnsureSlotCapacity();
            for (int i = 0; i < slotButtons.Length; i++)
            {
                int index = i;
                if (slotButtons[i] != null)
                {
                    slotButtons[i].onClick.RemoveAllListeners();
                    slotButtons[i].onClick.AddListener(() => OnSlotClicked(index));
                }
            }
        }

        private void EnsureSlotCapacity()
        {
            if (slotContainers == null) slotContainers = new GameObject[MaxSlots];
            if (slotContainers.Length < MaxSlots) Array.Resize(ref slotContainers, MaxSlots);
            if (slotButtons == null || slotButtons.Length < MaxSlots) Array.Resize(ref slotButtons, MaxSlots);
            if (slotIcons == null || slotIcons.Length < MaxSlots) Array.Resize(ref slotIcons, MaxSlots);
            if (slotCountTexts == null || slotCountTexts.Length < MaxSlots) Array.Resize(ref slotCountTexts, MaxSlots);
            if (slotProgressBars == null || slotProgressBars.Length < MaxSlots) Array.Resize(ref slotProgressBars, MaxSlots);

            GameObject template = null;
            for (int i = 0; i < MaxSlots; i++)
            {
                if (slotContainers[i] != null) { template = slotContainers[i]; break; }
            }
            if (template == null) return;

            for (int i = 0; i < MaxSlots; i++)
            {
                if (slotContainers[i] != null) continue;
                var clone = Instantiate(template, template.transform.parent, false);
                clone.name = $"Slot{i}";
                slotContainers[i] = clone;
                slotButtons[i] = clone.GetComponent<Button>();
                slotIcons[i] = clone.GetComponent<Image>();
                slotCountTexts[i] = clone.GetComponentInChildren<TextMeshProUGUI>(true);
                slotProgressBars[i] = null;

                int captured = i;
                if (slotButtons[i] != null)
                {
                    slotButtons[i].onClick.RemoveAllListeners();
                    slotButtons[i].onClick.AddListener(() => OnSlotClicked(captured));
                }
            }
        }

        private Sprite ResolveMidBackgroundSprite()
        {
            var mb = transform.Find("MidBackground");
            if (mb != null && mb.TryGetComponent<Image>(out var mbImg) && mbImg.sprite != null)
                return mbImg.sprite;

            if (transform.parent != null)
            {
                var ag = transform.parent.Find("ActionGridPanel/MidBackground");
                if (ag != null && ag.TryGetComponent<Image>(out var agImg) && agImg.sprite != null)
                    return agImg.sprite;
            }

            var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] != null && sprites[i].name == "mid_background") return sprites[i];
            }
            return null;
        }

        private void OnEnable()
        {
            HideTitleTexts();
        }

        private void HideTitleTexts()
        {
            if (queueTitleText != null) queueTitleText.gameObject.SetActive(false);
            var qt = transform.Find("QueueTitle");
            if (qt != null) qt.gameObject.SetActive(false);

            // Also search all child text elements for legacy "Üretim Sırası" text and deactivate
            var allTexts = GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int t = 0; t < allTexts.Length; t++)
            {
                var txt = allTexts[t];
                if (txt != null && (txt.name == "QueueTitle" || (txt.text != null && txt.text.Contains("Üretim"))))
                {
                    txt.gameObject.SetActive(false);
                }
            }
            var allLegacyTexts = GetComponentsInChildren<UnityEngine.UI.Text>(true);
            for (int t = 0; t < allLegacyTexts.Length; t++)
            {
                var txt = allLegacyTexts[t];
                if (txt != null && (txt.name == "QueueTitle" || (txt.text != null && txt.text.Contains("Üretim"))))
                {
                    txt.gameObject.SetActive(false);
                }
            }
        }

        private int _lastQueueCount = -1;
        private string _lastFirstItemId = null;

        private void Update()
        {
            if (_boundQueue == null || !_boundQueue.IsTraining)
            {
                if (gameObject.activeSelf) gameObject.SetActive(false);
                _lastQueueCount = -1;
                _lastFirstItemId = null;
                return;
            }

            int count = _boundQueue.Queue.Count;
            string firstId = count > 0 ? _boundQueue.Queue[0].Id : null;
            if (count != _lastQueueCount || firstId != _lastFirstItemId)
            {
                Refresh();
            }

            // Real-time radial pie progress update on active slot 0
            if (slotContainers != null && slotContainers.Length > 0 && slotContainers[0] != null)
            {
                var pieTr = slotContainers[0].transform.Find("RadialPie");
                if (pieTr != null && pieTr.TryGetComponent<Image>(out var pieImg))
                {
                    if (pieImg.sprite == null) pieImg.sprite = GetWhiteSprite();
                    pieImg.fillAmount = _boundQueue.CurrentProgress;
                }
            }
        }

        public void BindQueue(ProductionQueue queue)
        {
            _boundQueue = queue;
            Refresh();
        }

        public void BindSlot(int index, GameObject container, Button btn, Image icon, TextMeshProUGUI count, Image progressBar)
        {
            if (index < 0 || index >= 5) return;
            slotContainers[index] = container;
            slotButtons[index] = btn;
            slotIcons[index] = icon;
            slotCountTexts[index] = count;
            slotProgressBars[index] = progressBar;

            btn.onClick.RemoveAllListeners();
            int capturedIndex = index;
            btn.onClick.AddListener(() => OnSlotClicked(capturedIndex));
        }

        public void Refresh()
        {
            if (_boundQueue == null || !_boundQueue.IsTraining)
            {
                if (gameObject.activeSelf) gameObject.SetActive(false);
                return;
            }

            if (!gameObject.activeSelf) gameObject.SetActive(true);

            HideTitleTexts();

            EnsureSlotCapacity();

            // Mirror ActionGridPanel's exact horizontal bounds & MidBackground X-offsets so left/right edges align with 0px overhang
            float panelLeftX = FallbackLeftX;
            float panelWidth = FallbackWidth;
            float panelBottomY = FallbackBottomY;
            float mbOffsetLeft = 0f;
            float mbOffsetRight = 0f;

            if (transform.parent != null)
            {
                var agTr = transform.parent.Find("ActionGridPanel") as RectTransform;
                if (agTr != null)
                {
                    panelLeftX = agTr.anchoredPosition.x;
                    panelWidth = agTr.sizeDelta.x;
                    float agTop = agTr.anchoredPosition.y + agTr.sizeDelta.y;
                    float agVisualLeftGap = agTr.anchoredPosition.x;

                    var agMbTr = agTr.Find("MidBackground") as RectTransform;
                    if (agMbTr != null)
                    {
                        mbOffsetLeft = agMbTr.offsetMin.x;
                        mbOffsetRight = agMbTr.offsetMax.x;
                        agTop += agMbTr.offsetMax.y;
                        agVisualLeftGap += agMbTr.offsetMin.x;
                    }

                    // Match the left-edge visual margin between ActionGridPanel and the queue bar
                    float verticalGap = Mathf.Clamp(agVisualLeftGap > 2f ? agVisualLeftGap : 10f, 8f, 16f);
                    panelBottomY = agTop + verticalGap;
                }
            }

            if (TryGetComponent<RectTransform>(out var panelRt))
            {
                panelRt.anchorMin = Vector2.zero;
                panelRt.anchorMax = Vector2.zero;
                panelRt.pivot = Vector2.zero;
                panelRt.anchoredPosition = new Vector2(panelLeftX, panelBottomY);
                panelRt.sizeDelta = new Vector2(panelWidth, PanelHeight);
            }

            // Disable plain fallback Image/Outline on root; render exact same MidBackground plate as ActionGridPanel
            if (TryGetComponent<Image>(out var rootBg)) rootBg.enabled = false;
            if (TryGetComponent<Outline>(out var oldOutline)) oldOutline.enabled = false;

            var mbTr = transform.Find("MidBackground");
            Image mbImg = mbTr != null ? mbTr.GetComponent<Image>() : null;
            if (mbImg == null)
            {
                var mbGo = new GameObject("MidBackground", typeof(RectTransform), typeof(Image));
                mbGo.transform.SetParent(transform, false);
                mbGo.transform.SetAsFirstSibling();
                mbImg = mbGo.GetComponent<Image>();
            }
            mbImg.gameObject.SetActive(true);
            mbImg.transform.SetAsFirstSibling();
            var mbRt = mbImg.rectTransform;
            mbRt.anchorMin = Vector2.zero;
            mbRt.anchorMax = Vector2.one;
            mbRt.offsetMin = new Vector2(mbOffsetLeft, 0f);
            mbRt.offsetMax = new Vector2(mbOffsetRight, 0f);
            var midSprite = ResolveMidBackgroundSprite();
            if (midSprite != null)
            {
                mbImg.sprite = midSprite;
                mbImg.type = Image.Type.Sliced;
                mbImg.pixelsPerUnitMultiplier = 2.0f;
                mbImg.color = Color.white;
            }
            else
            {
                mbImg.sprite = null;
                mbImg.type = Image.Type.Simple;
                mbImg.color = TopBarUI.ActionPanelDarkColor;
            }
            mbImg.raycastTarget = true;

            var items = _boundQueue.Queue;
            int total = items.Count;

            float visibleLeft = mbOffsetLeft;
            float visibleWidth = panelWidth + mbOffsetRight - mbOffsetLeft;
            float totalSlotsWidth = MaxSlots * SlotSize + (MaxSlots - 1) * Gap;
            float padX = visibleLeft + (visibleWidth - totalSlotsWidth) * 0.5f;

            for (int i = 0; i < MaxSlots; i++)
            {
                var container = slotContainers[i];
                if (container == null) continue;

                container.SetActive(true);
                var crt = (RectTransform)container.transform;
                crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0f, 0f);
                crt.anchoredPosition = new Vector2(padX + i * (SlotSize + Gap), (PanelHeight - SlotSize) * 0.5f);
                crt.sizeDelta = new Vector2(SlotSize, SlotSize);

                // Slot background image
                Image slotBg = slotIcons[i] != null ? slotIcons[i] : container.GetComponent<Image>();
                if (slotBg != null)
                {
                    slotBg.sprite = null;
                    slotBg.type = Image.Type.Simple;
                }

                if (i < total)
                {
                    var item = items[i];
                    if (slotBg != null) slotBg.color = new Color(0.12f, 0.12f, 0.14f, 0.95f);

                    // 1. Centered Icon
                    var itemTr = container.transform.Find("ItemIcon");
                    Image itemImg;
                    if (itemTr == null)
                    {
                        var icGo = new GameObject("ItemIcon", typeof(RectTransform), typeof(Image));
                        icGo.transform.SetParent(container.transform, false);
                        icGo.transform.SetAsFirstSibling();
                        var rt = (RectTransform)icGo.transform;
                        rt.anchorMin = Vector2.zero;
                        rt.anchorMax = Vector2.one;
                        rt.offsetMin = new Vector2(4f, 4f);
                        rt.offsetMax = new Vector2(-4f, -4f);
                        itemImg = icGo.GetComponent<Image>();
                        itemImg.preserveAspect = true;
                        itemImg.raycastTarget = false;
                    }
                    else
                    {
                        itemImg = itemTr.GetComponent<Image>();
                        var rt = (RectTransform)itemTr;
                        rt.anchorMin = Vector2.zero;
                        rt.anchorMax = Vector2.one;
                        rt.offsetMin = new Vector2(4f, 4f);
                        rt.offsetMax = new Vector2(-4f, -4f);
                    }
                    if (itemImg != null)
                    {
                        var sp = item.IsTech ? UiIconCatalog.GetTech(item.Id) : UiIconCatalog.GetUnit(item.Id);
                        itemImg.sprite = sp;
                        itemImg.color = Color.white;
                        itemImg.enabled = sp != null;
                        itemImg.gameObject.SetActive(sp != null);
                    }

                    // 2. Radial fill pie with valid sprite for smooth 360 wipe
                    var pieTr = container.transform.Find("RadialPie");
                    Image pieImg;
                    if (pieTr == null)
                    {
                        var pieGo = new GameObject("RadialPie", typeof(RectTransform), typeof(Image));
                        pieGo.transform.SetParent(container.transform, false);
                        var prt = (RectTransform)pieGo.transform;
                        prt.anchorMin = Vector2.zero;
                        prt.anchorMax = Vector2.one;
                        prt.offsetMin = prt.offsetMax = Vector2.zero;
                        pieImg = pieGo.GetComponent<Image>();
                        pieImg.sprite = GetWhiteSprite();
                        pieImg.type = Image.Type.Filled;
                        pieImg.fillMethod = Image.FillMethod.Radial360;
                        pieImg.fillOrigin = (int)Image.Origin360.Top;
                        pieImg.fillClockwise = true;
                        pieImg.color = new Color(1f, 0.85f, 0.28f, 0.45f);
                        pieImg.raycastTarget = false;
                    }
                    else
                    {
                        pieImg = pieTr.GetComponent<Image>();
                        if (pieImg.sprite == null) pieImg.sprite = GetWhiteSprite();
                        pieImg.type = Image.Type.Filled;
                        pieImg.fillMethod = Image.FillMethod.Radial360;
                        pieImg.fillOrigin = (int)Image.Origin360.Top;
                        pieImg.fillClockwise = true;
                        pieImg.color = new Color(1f, 0.85f, 0.28f, 0.45f);
                        pieImg.raycastTarget = false;
                    }

                    if (pieImg != null)
                    {
                        pieImg.gameObject.SetActive(i == 0);
                        if (i == 0) pieImg.fillAmount = item.Progress;
                    }

                    // 3. Count badge with dark backing pill for max readability
                    var badgeTr = container.transform.Find("CountBadge");
                    if (badgeTr == null)
                    {
                        var bGo = new GameObject("CountBadge", typeof(RectTransform), typeof(Image));
                        bGo.transform.SetParent(container.transform, false);
                        var brt = (RectTransform)bGo.transform;
                        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1f, 0f);
                        brt.anchoredPosition = new Vector2(-2f, 2f);
                        brt.sizeDelta = new Vector2(22f, 15f);
                        var bImg = bGo.GetComponent<Image>();
                        bImg.sprite = null;
                        bImg.color = new Color(0.05f, 0.05f, 0.07f, 0.92f);
                        bImg.raycastTarget = false;
                        badgeTr = bGo.transform;

                        if (slotCountTexts[i] != null)
                        {
                            slotCountTexts[i].transform.SetParent(badgeTr, false);
                            var sctRt = slotCountTexts[i].rectTransform;
                            sctRt.anchorMin = Vector2.zero;
                            sctRt.anchorMax = Vector2.one;
                            sctRt.offsetMin = sctRt.offsetMax = Vector2.zero;
                            slotCountTexts[i].alignment = TextAlignmentOptions.Center;
                            slotCountTexts[i].fontSize = 11;
                            slotCountTexts[i].fontStyle = FontStyles.Bold;
                            slotCountTexts[i].color = new Color(1f, 0.92f, 0.45f);
                        }
                    }

                    if (badgeTr != null)
                    {
                        badgeTr.gameObject.SetActive(item.Count > 1);
                    }
                    if (slotCountTexts[i] != null)
                    {
                        slotCountTexts[i].text = item.Count > 1 ? $"x{item.Count}" : string.Empty;
                    }

                    // Hide legacy linear progress bar and background
                    var progBg = container.transform.Find("ProgBg");
                    if (progBg != null) progBg.gameObject.SetActive(false);

                    if (slotProgressBars[i] != null)
                    {
                        slotProgressBars[i].gameObject.SetActive(false);
                    }

                    // Hide any rogue text that is not inside CountBadge
                    var allSlotTmps = container.GetComponentsInChildren<TextMeshProUGUI>(true);
                    for (int t = 0; t < allSlotTmps.Length; t++)
                    {
                        if (badgeTr == null || allSlotTmps[t].transform.parent != badgeTr)
                        {
                            allSlotTmps[t].gameObject.SetActive(false);
                        }
                    }
                }
                else
                {
                    // Empty slot frame
                    if (slotBg != null) slotBg.color = new Color(0.10f, 0.10f, 0.12f, 0.50f);

                    var itemTr = container.transform.Find("ItemIcon");
                    if (itemTr != null) itemTr.gameObject.SetActive(false);

                    var pieTr = container.transform.Find("RadialPie");
                    if (pieTr != null) pieTr.gameObject.SetActive(false);

                    var badgeTr = container.transform.Find("CountBadge");
                    if (badgeTr != null) badgeTr.gameObject.SetActive(false);

                    if (slotCountTexts[i] != null)
                    {
                        slotCountTexts[i].text = string.Empty;
                    }

                    var progBg = container.transform.Find("ProgBg");
                    if (progBg != null) progBg.gameObject.SetActive(false);

                    var directCount = container.transform.Find("Count");
                    if (directCount != null) directCount.gameObject.SetActive(false);

                    var allSlotTmps = container.GetComponentsInChildren<TextMeshProUGUI>(true);
                    for (int t = 0; t < allSlotTmps.Length; t++)
                    {
                        allSlotTmps[t].gameObject.SetActive(false);
                    }

                    if (slotProgressBars[i] != null)
                    {
                        slotProgressBars[i].gameObject.SetActive(false);
                    }
                }
            }
        }

        private void OnSlotClicked(int index)
        {
            if (_boundQueue != null && index < _boundQueue.Queue.Count)
            {
                CommandBus.Submit(new CancelQueueCommand { Building = EntityRegistry.IdOf(_boundQueue.GetComponent<Building>()), QueueIndex = index });
                Refresh();
            }
        }
    }
}
