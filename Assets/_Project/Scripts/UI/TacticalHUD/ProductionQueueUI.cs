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
    /// </summary>
    public class ProductionQueueUI : MonoBehaviour
    {
        [Header("Slot References (Max 5 Slots)")]
        [SerializeField] private GameObject[] slotContainers = new GameObject[5];
        [SerializeField] private Button[] slotButtons = new Button[5];
        [SerializeField] private Image[] slotIcons = new Image[5];
        [SerializeField] private TextMeshProUGUI[] slotCountTexts = new TextMeshProUGUI[5];
        [SerializeField] private Image[] slotProgressBars = new Image[5];

        [Header("Header Text")]
        [SerializeField] private TextMeshProUGUI queueTitleText;

        private ProductionQueue _boundQueue;

        private void Awake()
        {
            for (int i = 0; i < 5; i++)
            {
                int index = i;
                if (slotButtons[i] != null)
                {
                    slotButtons[i].onClick.AddListener(() => OnSlotClicked(index));
                }
            }
        }

        private void Update()
        {
            if (_boundQueue == null || !_boundQueue.IsTraining)
            {
                if (gameObject.activeSelf) gameObject.SetActive(false);
                return;
            }

            // Update slot 0 radial progress
            if (slotContainers.Length > 0 && slotContainers[0] != null)
            {
                var pieTr = slotContainers[0].transform.Find("RadialPie");
                if (pieTr != null && pieTr.TryGetComponent<Image>(out var pieImg))
                {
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

            // Ensure plain panel background matching GlobalQueueUI
            if (TryGetComponent<Image>(out var panelBg))
            {
                panelBg.sprite = null;
                panelBg.color = new Color(0.07f, 0.07f, 0.08f, 0.94f);
            }

            // Hide old "Üretim Sırası (0/5)" header text per user request
            if (queueTitleText != null)
            {
                queueTitleText.gameObject.SetActive(false);
            }

            var items = _boundQueue.Queue;
            int total = items.Count;

            for (int i = 0; i < 5; i++)
            {
                var container = slotContainers[i];
                if (container == null) continue;

                if (i < total)
                {
                    container.SetActive(true);
                    var item = items[i];

                    // Ensure plain dark slot backing (remove any red/colored button skin)
                    if (slotIcons[i] != null)
                    {
                        slotIcons[i].sprite = null;
                        slotIcons[i].color = new Color(0.12f, 0.12f, 0.14f, 0.95f);
                    }

                    // 1. Icon setup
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
                        rt.offsetMin = new Vector2(4f, 4f);
                        rt.offsetMax = new Vector2(-4f, -4f);
                    }
                    if (itemImg != null)
                    {
                        var sp = item.IsTech ? UiIconCatalog.GetTech(item.Id) : UiIconCatalog.GetUnit(item.Id);
                        itemImg.sprite = sp;
                        itemImg.enabled = sp != null;
                    }

                    // 2. Radial fill pie (dönen tamamlanan kare)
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
                        bImg.color = new Color(0.05f, 0.05f, 0.07f, 0.88f);
                        bImg.raycastTarget = false;
                        badgeTr = bGo.transform;

                        if (slotCountTexts[i] != null)
                        {
                            slotCountTexts[i].transform.SetParent(badgeTr, false);
                            var crt = slotCountTexts[i].rectTransform;
                            crt.anchorMin = Vector2.zero;
                            crt.anchorMax = Vector2.one;
                            crt.offsetMin = crt.offsetMax = Vector2.zero;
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

                    // 4. Hide old linear progress bar
                    if (slotProgressBars[i] != null)
                    {
                        slotProgressBars[i].gameObject.SetActive(false);
                        if (slotProgressBars[i].transform.parent != null && slotProgressBars[i].transform.parent.name == "ProgBg")
                        {
                            slotProgressBars[i].transform.parent.gameObject.SetActive(false);
                        }
                    }
                }
                else
                {
                    container.SetActive(false);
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
