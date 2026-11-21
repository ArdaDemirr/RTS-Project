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

            // Update slot 0 progress bar
            if (slotProgressBars.Length > 0 && slotProgressBars[0] != null)
            {
                slotProgressBars[0].fillAmount = _boundQueue.CurrentProgress;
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

            var items = _boundQueue.Queue;
            int total = items.Count;

            if (queueTitleText != null)
            {
                queueTitleText.text = $"Üretim Sırası ({total}/5)";
            }

            for (int i = 0; i < 5; i++)
            {
                var container = slotContainers[i];
                if (container == null) continue;

                if (i < total)
                {
                    container.SetActive(true);
                    var item = items[i];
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
                        rt.offsetMin = new Vector2(4f, 10f);
                        rt.offsetMax = new Vector2(-4f, -2f);
                        itemImg = icGo.GetComponent<Image>();
                        itemImg.preserveAspect = true;
                        itemImg.raycastTarget = false;
                    }
                    else
                    {
                        itemImg = itemTr.GetComponent<Image>();
                    }
                    if (itemImg != null)
                    {
                        var sp = item.IsTech ? UiIconCatalog.GetTech(item.Id) : UiIconCatalog.GetUnit(item.Id);
                        itemImg.sprite = sp;
                        itemImg.enabled = sp != null;
                    }
                    if (slotCountTexts[i] != null)
                    {
                        slotCountTexts[i].text = item.Count > 1 ? $"x{item.Count}" : (item.IsTech ? UiNames.TechName(item.Id, item.DisplayName) : UiNames.UnitName(item.Id, item.DisplayName));
                    }
                    if (slotProgressBars[i] != null)
                    {
                        slotProgressBars[i].gameObject.SetActive(i == 0);
                        if (i == 0) slotProgressBars[i].fillAmount = item.Progress;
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
