using System;
using System.Collections.Generic;
using System.Linq;
using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Displays selected entity details (Unit, Building, Animal, or Resource Node),
    /// or Age of Empires 3 style Multi-Selection unit summary when multiple units are selected.
    /// Uses GUI Parts name banner, health bar frame/fill, stats grid, and live state/backpack carrying tracker.
    /// Hides automatically when nothing is selected.
    /// </summary>
    public class UnitInfoUI : MonoBehaviour
    {
        [Header("Banner & Title")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI subTitleText;
        [SerializeField] private TextMeshProUGUI ownerText;

        [Header("Health Bar")]
        [SerializeField] private GameObject healthBarGroup;
        [SerializeField] private Image healthBarFill;
        [SerializeField] private TextMeshProUGUI healthBarText;

        [Header("Dynamic Stats & State")]
        [SerializeField] private TextMeshProUGUI stateText;
        [SerializeField] private TextMeshProUGUI carriedResourceText;
        [SerializeField] private TextMeshProUGUI statsText1;
        [SerializeField] private TextMeshProUGUI statsText2;

        [Header("Multi-Selection (AoE3 Style)")]
        [SerializeField] private Sprite cardBackgroundSprite;

        private GameObject _multiSelectionRoot;
        private readonly List<GameObject> _multiCardInstances = new List<GameObject>();
        private bool _isMultiSelected = false;

        private Selectable _currentTarget;

        private SelectionManager GetSelectionManager()
        {
            return SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
        }

        private void Update()
        {
            RefreshDynamicValues();
        }

        public void BindTarget(Selectable target)
        {
            _currentTarget = target;
            var selMgr = GetSelectionManager();
            int selCount = selMgr != null ? selMgr.SelectedCount : (_currentTarget != null ? 1 : 0);

            if (_currentTarget == null && selCount == 0)
            {
                if (gameObject.activeSelf) gameObject.SetActive(false);
                return;
            }

            if (!gameObject.activeSelf) gameObject.SetActive(true);
            RefreshAll();
        }

        public void ClearTarget()
        {
            _currentTarget = null;
            _isMultiSelected = false;
            if (_multiSelectionRoot != null) _multiSelectionRoot.SetActive(false);
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        public void RefreshAll()
        {
            var selMgr = GetSelectionManager();
            int selCount = selMgr != null ? selMgr.SelectedCount : (_currentTarget != null ? 1 : 0);

            if (selCount > 1 && selMgr != null)
            {
                PopulateMultiSelection(selMgr.SelectedUnits);
                return;
            }

            // Single entity selected:
            if (_isMultiSelected)
            {
                _isMultiSelected = false;
                if (_multiSelectionRoot != null) _multiSelectionRoot.SetActive(false);
                if (carriedResourceText != null) carriedResourceText.gameObject.SetActive(true);
                if (statsText1 != null) statsText1.gameObject.SetActive(true);
                if (statsText2 != null) statsText2.gameObject.SetActive(true);
            }

            if (_currentTarget == null)
            {
                if (selMgr != null && selMgr.SelectedCount > 0)
                {
                    _currentTarget = selMgr.SelectedUnits[0];
                }
                else
                {
                    ClearTarget();
                    return;
                }
            }

            var unit = _currentTarget.GetComponent<Unit>();
            var building = _currentTarget.GetComponent<Building>();
            var node = _currentTarget.GetComponent<ResourceNode>();
            var animalAi = _currentTarget.GetComponent<AnimalAI>();

            if (unit != null)
            {
                PopulateUnit(unit, animalAi);
            }
            else if (building != null)
            {
                PopulateBuilding(building);
            }
            else if (node != null)
            {
                PopulateResourceNode(node);
            }
            else
            {
                ClearTarget();
            }
        }

        private void PopulateUnit(Unit unit, AnimalAI animalAi)
        {
            string unitName = UiNames.UnitTitle(unit);
            if (titleText != null) titleText.text = unitName;

            string roleStr = unit.Role switch
            {
                UnitRole.Worker => "İşçi",
                UnitRole.Melee => "Piyade",
                UnitRole.Ranged => "Okçu",
                UnitRole.Cavalry => "Süvari",
                UnitRole.Animal => "Doğal Hayvan",
                _ => unit.Role.ToString()
            };
            if (subTitleText != null) subTitleText.text = $"Sınıf: {roleStr}";

            if (ownerText != null)
            {
                ownerText.text = OwnerLabel(unit.Owner);
            }

            if (healthBarGroup != null) healthBarGroup.SetActive(true);
            UpdateHpBar(unit.CurrentHp, unit.MaxHp);

            RefreshDynamicValues();
        }

        // Own vs enemy relative to the local player (online client is P2), not hard-coded P1.
        private static string FormationLabel(MilitaryFormation f) => f switch
        {
            MilitaryFormation.Line => "Çizgi",
            MilitaryFormation.Box => "Kutu",
            MilitaryFormation.Circle => "Daire",
            MilitaryFormation.HollowSquare => "Boş Kare",
            MilitaryFormation.Flank => "Kanat",
            MilitaryFormation.Staggered => "Dağınık",
            _ => f.ToString()
        };

        private static string ResourceLabel(ResourceType t) => t switch
        {
            ResourceType.Wood => "Odun",
            ResourceType.Food => "Yiyecek",
            ResourceType.Gold => "Altın",
            _ => t.ToString()
        };

        private static string OwnerLabel(PlayerSlot owner)
        {
            if (owner == PlayerSlot.None) return "<color=#aaaaaa>Doğal</color>";
            if (owner == GameAuthority.LocalSlot)
                return owner == PlayerSlot.P2 ? "<color=#55ff55>Oyuncu 2</color>" : "<color=#55ff55>Oyuncu 1</color>";
            return "<color=#ff5555>Düşman</color>";
        }

        private void PopulateBuilding(Building building)
        {
            if (titleText != null) titleText.text = UiNames.BuildingTitle(building);
            if (subTitleText != null) subTitleText.text = building.IsConstructed ? "Bina (Tamamlandı)" : "İnşaat Sahası";
            if (ownerText != null)
            {
                ownerText.text = OwnerLabel(building.Owner);
            }

            if (healthBarGroup != null) healthBarGroup.SetActive(true);
            UpdateHpBar(building.CurrentHp, building.MaxHp);

            RefreshDynamicValues();
        }

        private void PopulateResourceNode(ResourceNode node)
        {
            string resName = node.ResourceType switch
            {
                ResourceType.Wood => "Ağaç (Odun Kaynağı)",
                ResourceType.Food => "Gıda Kaynağı",
                ResourceType.Gold => "Altın Madeni",
                _ => $"{node.ResourceType} Kaynağı"
            };

            if (titleText != null) titleText.text = resName;
            if (subTitleText != null) subTitleText.text = "Doğal Kaynak";
            if (ownerText != null) ownerText.text = "<color=#aaaaaa>Tarafsız Bölge</color>";

            // Resource nodes show resource amount instead of HP bar
            if (healthBarGroup != null) healthBarGroup.SetActive(true);
            float fill = node.MaxAmount > 0 ? (float)node.CurrentAmount / node.MaxAmount : 0f;
            if (healthBarFill != null)
            {
                healthBarFill.fillAmount = fill;
                healthBarFill.color = new Color(1f, 0.85f, 0.25f); // Resource Gold
            }
            if (healthBarText != null)
            {
                healthBarText.text = $"Kalan: {node.CurrentAmount} / {node.MaxAmount}";
            }

            if (stateText != null) stateText.text = $"Çalışan İşçiler: <color=#ffdd44>{node.ActiveWorkerCount} / {node.MaxWorkers}</color>";
            if (carriedResourceText != null) carriedResourceText.text = "Verim: 1.0x";
            if (statsText1 != null) statsText1.text = "";
            if (statsText2 != null) statsText2.text = "";
        }

        private class MultiUnitGroup
        {
            public string UnitId;
            public string DisplayName;
            public UnitRole Role;
            public int Count;
            public int CurrentHp;
            public int MaxHp;
        }

        private void EnsureMultiSelectionRoot()
        {
            if (_multiSelectionRoot != null) return;

            var existing = transform.Find("MultiSelectionContainer");
            if (existing != null)
            {
                _multiSelectionRoot = existing.gameObject;
                return;
            }

            _multiSelectionRoot = new GameObject("MultiSelectionContainer", typeof(RectTransform));
            _multiSelectionRoot.transform.SetParent(transform, false);
            var rt = (RectTransform)_multiSelectionRoot.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            // Sits in lower panel area below state text
            rt.offsetMin = new Vector2(24f, 16f);
            rt.offsetMax = new Vector2(-24f, -145f);
        }

        private void PopulateMultiSelection(IReadOnlyList<Selectable> selectedList)
        {
            _isMultiSelected = true;
            EnsureMultiSelectionRoot();
            if (_multiSelectionRoot != null) _multiSelectionRoot.SetActive(true);

            // Hide single-unit specific texts
            if (carriedResourceText != null) carriedResourceText.gameObject.SetActive(false);
            if (statsText1 != null) statsText1.gameObject.SetActive(false);
            if (statsText2 != null) statsText2.gameObject.SetActive(false);

            var groups = new Dictionary<string, MultiUnitGroup>(StringComparer.OrdinalIgnoreCase);
            int totalCurrentHp = 0;
            int totalMaxHp = 0;
            int totalAliveCount = 0;
            int workerHarvesting = 0;
            int workerBuilding = 0;
            int workerIdle = 0;
            PlayerSlot groupOwner = PlayerSlot.None;

            for (int i = 0; i < selectedList.Count; i++)
            {
                var sel = selectedList[i];
                if (sel == null) continue;
                var u = sel.GetComponent<Unit>();
                if (u == null || u.IsDead) continue;

                totalAliveCount++;
                totalCurrentHp += u.CurrentHp;
                totalMaxHp += u.MaxHp;
                if (groupOwner == PlayerSlot.None) groupOwner = u.Owner;

                string uid = string.IsNullOrEmpty(u.UnitId) ? "unit" : u.UnitId;
                if (!groups.TryGetValue(uid, out var grp))
                {
                    grp = new MultiUnitGroup
                    {
                        UnitId = uid,
                        DisplayName = UiNames.UnitTitle(u),
                        Role = u.Role,
                        Count = 0,
                        CurrentHp = 0,
                        MaxHp = 0
                    };
                    groups[uid] = grp;
                }

                grp.Count++;
                grp.CurrentHp += u.CurrentHp;
                grp.MaxHp += u.MaxHp;

                if (u.Role == UnitRole.Worker)
                {
                    var g = u.GetComponent<Gatherer>();
                    var b = u.GetComponent<WorkerBuilder>();
                    if (g != null && (g.State == GatherState.Harvesting || g.State == GatherState.MovingToNode)) workerHarvesting++;
                    else if (b != null && (b.IsActivelyBuilding || b.IsActivelyRepairing)) workerBuilding++;
                    else workerIdle++;
                }
            }

            if (totalAliveCount == 0)
            {
                ClearTarget();
                return;
            }

            // Banner Title & Subtitle (AoE3 style)
            if (groups.Count == 1)
            {
                MultiUnitGroup singleGroup = null;
                foreach (var g in groups.Values) { singleGroup = g; break; }
                if (titleText != null) titleText.text = $"{singleGroup.DisplayName} ({totalAliveCount})";
                if (subTitleText != null) subTitleText.text = $"{totalAliveCount}x {singleGroup.DisplayName}";
            }
            else
            {
                if (titleText != null) titleText.text = $"Seçili Birlikler ({totalAliveCount})";
                if (subTitleText != null) subTitleText.text = $"{groups.Count} Farklı Sınıf ({totalAliveCount} Asker)";
            }

            if (ownerText != null)
            {
                ownerText.text = OwnerLabel(groupOwner);
            }

            // Health Bar: group total HP with red bar
            if (healthBarGroup != null) healthBarGroup.SetActive(true);
            UpdateHpBar(totalCurrentHp, totalMaxHp);

            // State Text
            if (stateText != null)
            {
                stateText.gameObject.SetActive(true);
                if (workerHarvesting > 0 || workerBuilding > 0 || workerIdle > 0)
                {
                    stateText.text = $"Durum: <color=#88ff88>{workerHarvesting} Topluyor</color>   |   <color=#ffdd44>{workerBuilding} İnşa Ediyor</color>   |   <color=#cccccc>{workerIdle} Boşta</color>";
                }
                else
                {
                    stateText.text = $"Durum: <color=#55ff55>{totalAliveCount} Birim Teyakkuzda</color>";
                }
            }

            // Render Group Badges / Cards
            RenderGroupCards(groups);
        }

        private void RenderGroupCards(Dictionary<string, MultiUnitGroup> groups)
        {
            if (_multiSelectionRoot == null) return;

            // Clear previous card instances
            for (int i = 0; i < _multiCardInstances.Count; i++)
            {
                if (_multiCardInstances[i] != null) Destroy(_multiCardInstances[i]);
            }
            _multiCardInstances.Clear();

            var font = (titleText != null && titleText.font != null) ? titleText.font : null;
            var sprite = cardBackgroundSprite;
            if (sprite == null)
            {
#if UNITY_EDITOR
                sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/UI/Gui_parts/button2.png");
#endif
            }

            int idx = 0;
            const float cardW = 104f;
            const float cardH = 68f;
            const float spacingX = 8f;
            const float spacingY = 6f;

            foreach (var kvp in groups)
            {
                var group = kvp.Value;
                int row = idx / 4;
                int col = idx % 4;

                var cardGo = new GameObject($"Card_{group.UnitId}", typeof(RectTransform), typeof(Image), typeof(Button));
                cardGo.transform.SetParent(_multiSelectionRoot.transform, false);
                _multiCardInstances.Add(cardGo);

                var rt = (RectTransform)cardGo.transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.sizeDelta = new Vector2(cardW, cardH);
                rt.anchoredPosition = new Vector2(col * (cardW + spacingX), -row * (cardH + spacingY));

                var img = cardGo.GetComponent<Image>();
                if (sprite != null)
                {
                    img.sprite = sprite;
                    img.type = Image.Type.Sliced;
                }
                img.color = new Color(0.95f, 0.95f, 0.95f, 0.95f);

                var btn = cardGo.GetComponent<Button>();
                btn.targetGraphic = img;

                string capturedId = group.UnitId;
                btn.onClick.AddListener(() =>
                {
                    var selMgr = GetSelectionManager();
                    if (selMgr != null)
                    {
                        selMgr.FilterSelectionToType(capturedId);
                    }
                });

                // Unit Name Text (Top)
                var nameGo = new GameObject("NameText", typeof(RectTransform));
                nameGo.transform.SetParent(cardGo.transform, false);
                var nameRt = (RectTransform)nameGo.transform;
                nameRt.anchorMin = new Vector2(0f, 0.5f);
                nameRt.anchorMax = new Vector2(1f, 1f);
                nameRt.offsetMin = new Vector2(6f, 0f);
                nameRt.offsetMax = new Vector2(-6f, -4f);
                var nameTxt = nameGo.AddComponent<TextMeshProUGUI>();
                if (font != null) nameTxt.font = font;
                nameTxt.fontSize = 11;
                nameTxt.fontStyle = FontStyles.Bold;
                nameTxt.color = Color.white;
                nameTxt.alignment = TextAlignmentOptions.TopLeft;
                nameTxt.text = group.DisplayName;
                nameTxt.enableAutoSizing = true;
                nameTxt.fontSizeMin = 9;
                nameTxt.fontSizeMax = 12;
                nameTxt.raycastTarget = false;

                // Count Badge Text (Center-Right: bold yellow x5)
                var countGo = new GameObject("CountText", typeof(RectTransform));
                countGo.transform.SetParent(cardGo.transform, false);
                var countRt = (RectTransform)countGo.transform;
                countRt.anchorMin = new Vector2(0.3f, 0.25f);
                countRt.anchorMax = new Vector2(1f, 0.75f);
                countRt.offsetMin = Vector2.zero;
                countRt.offsetMax = new Vector2(-8f, 0f);
                var countTxt = countGo.AddComponent<TextMeshProUGUI>();
                if (font != null) countTxt.font = font;
                countTxt.fontSize = 15;
                countTxt.fontStyle = FontStyles.Bold;
                countTxt.color = new Color(1f, 0.88f, 0.25f);
                countTxt.alignment = TextAlignmentOptions.MidlineRight;
                countTxt.text = $"x{group.Count}";
                countTxt.raycastTarget = false;

                // HP Bar line (Mini red hp bar at bottom)
                var miniHpBg = new GameObject("MiniHpBg", typeof(RectTransform), typeof(Image));
                miniHpBg.transform.SetParent(cardGo.transform, false);
                var hpBgRt = (RectTransform)miniHpBg.transform;
                hpBgRt.anchorMin = new Vector2(0f, 0f);
                hpBgRt.anchorMax = new Vector2(1f, 0f);
                hpBgRt.pivot = new Vector2(0.5f, 0f);
                hpBgRt.anchoredPosition = new Vector2(0f, 5f);
                hpBgRt.sizeDelta = new Vector2(-12f, 5f);
                var hpBgImg = miniHpBg.GetComponent<Image>();
                hpBgImg.color = new Color(0.1f, 0.1f, 0.1f, 0.9f);
                hpBgImg.raycastTarget = false;

                var miniHpFill = new GameObject("MiniHpFill", typeof(RectTransform), typeof(Image));
                miniHpFill.transform.SetParent(miniHpBg.transform, false);
                var hpFillRt = (RectTransform)miniHpFill.transform;
                hpFillRt.anchorMin = Vector2.zero;
                hpFillRt.anchorMax = Vector2.one;
                hpFillRt.offsetMin = Vector2.zero;
                hpFillRt.offsetMax = Vector2.zero;
                var hpFillImg = miniHpFill.GetComponent<Image>();
                hpFillImg.type = Image.Type.Filled;
                hpFillImg.fillMethod = Image.FillMethod.Horizontal;
                hpFillImg.fillAmount = group.MaxHp > 0 ? Mathf.Clamp01((float)group.CurrentHp / group.MaxHp) : 1f;
                hpFillImg.color = new Color(0.85f, 0.18f, 0.18f); // Red
                hpFillImg.raycastTarget = false;

                idx++;
            }
        }

        private void RefreshDynamicValues()
        {
            var selMgr = GetSelectionManager();
            if (selMgr != null && selMgr.SelectedCount > 1)
            {
                if (!_isMultiSelected)
                {
                    RefreshAll();
                    return;
                }
                RefreshMultiDynamicValues(selMgr.SelectedUnits);
                return;
            }

            if (_isMultiSelected)
            {
                RefreshAll();
                return;
            }

            if (_currentTarget == null) return;

            var unit = _currentTarget.GetComponent<Unit>();
            var building = _currentTarget.GetComponent<Building>();
            var node = _currentTarget.GetComponent<ResourceNode>();
            var animalAi = _currentTarget.GetComponent<AnimalAI>();

            if (unit != null)
            {
                UpdateHpBar(unit.CurrentHp, unit.MaxHp);

                if (unit.Role == UnitRole.Worker)
                {
                    var gatherer = unit.GetComponent<Gatherer>();
                    var builder = unit.GetComponent<WorkerBuilder>();

                    if (gatherer != null && gatherer.IsCarrying)
                    {
                        if (carriedResourceText != null)
                            carriedResourceText.text = $"Taşınan: <color=#ffdd44>{gatherer.CarriedAmount}/{gatherer.MaxCarryCapacity} {ResourceLabel(gatherer.CarriedType)}</color>";
                    }
                    else
                    {
                        if (carriedResourceText != null) carriedResourceText.text = "";
                    }

                    if (stateText != null)
                    {
                        if (gatherer != null && (gatherer.State == GatherState.Harvesting || gatherer.State == GatherState.MovingToNode))
                            stateText.text = "Durum: <color=#88ff88>Kaynak Topluyor</color>";
                        else if (builder != null && builder.IsActivelyBuilding)
                            stateText.text = "Durum: <color=#ffdd44>İnşa Ediyor</color>";
                        else if (builder != null && builder.IsActivelyRepairing)
                            stateText.text = "Durum: <color=#55ddff>Tamir Ediyor</color>";
                        else
                            stateText.text = "Durum: <color=#cccccc>Boşta</color>";
                    }

                    if (statsText1 != null) statsText1.text = $"Hız: {unit.MoveSpeed:F1}   |   Avcılık: {unit.AttackDamage}";
                    if (statsText2 != null) statsText2.text = $"Zırh: {unit.Armor}";
                }
                else if (unit.Role == UnitRole.Animal || animalAi != null)
                {
                    int meat = animalAi != null ? animalAi.MeatAmount : 150;
                    if (stateText != null) stateText.text = $"Avlanabilir Et: {meat}";
                    if (carriedResourceText != null) carriedResourceText.text = $"Durum: {(animalAi != null && animalAi.IsCarcass ? "Karkas" : "Canlı")}";
                    if (statsText1 != null) statsText1.text = $"Hız: {unit.MoveSpeed:F1}";
                    if (statsText2 != null) statsText2.text = "";
                }
                else
                {
                    // Military unit
                    if (stateText != null) stateText.text = "Durum: <color=#55ff55>Teyakkuzda</color>";
                    if (carriedResourceText != null) carriedResourceText.text = "";
                    if (statsText1 != null) statsText1.text = $"Saldırı: {unit.AttackDamage}   |   Menzil: {unit.AttackRange:F1}m";
                    if (statsText2 != null)
                    {
                        var sm = GetSelectionManager();
                        string form = sm != null ? FormationLabel(sm.CurrentFormation) : "Çizgi";
                        statsText2.text = $"Hız: {unit.MoveSpeed:F1}   |   Zırh: {unit.Armor}   |   Formasyon: {form}";
                    }
                }
            }
            else if (building != null)
            {
                UpdateHpBar(building.CurrentHp, building.MaxHp);

                if (!building.IsConstructed)
                {
                    int pct = Mathf.RoundToInt(building.ConstructionProgress * 100f);
                    if (stateText != null) stateText.text = $"İnşa Ediliyor: %{pct}";
                    if (carriedResourceText != null) carriedResourceText.text = "İşçi ile sağ tıklayarak inşa edin";
                }
                else
                {
                    var queue = building.GetComponent<ProductionQueue>();
                    if (queue != null && queue.IsTraining)
                    {
                        int qPct = Mathf.RoundToInt(queue.CurrentProgress * 100f);
                        if (stateText != null) stateText.text = $"Üretim: {(queue.CurrentItem.IsTech ? UiNames.TechName(queue.CurrentItem.Id, queue.CurrentItem.DisplayName) : UiNames.UnitName(queue.CurrentItem.Id, queue.CurrentItem.DisplayName))} (%{qPct})";
                        if (carriedResourceText != null) carriedResourceText.text = $"Kuyrukta: {queue.QueueCount} birim";
                    }
                    else
                    {
                        if (stateText != null) stateText.text = "✓ Tamamlandı (%100)";
                        if (carriedResourceText != null) carriedResourceText.text = "Üretim Kuyruğu Boş";
                    }
                }

                if (statsText1 != null) statsText1.text = "Zırh: 5";
                if (statsText2 != null) statsText2.text = "";
            }
            else if (node != null)
            {
                float fill = node.MaxAmount > 0 ? (float)node.CurrentAmount / node.MaxAmount : 0f;
                if (healthBarFill != null) healthBarFill.fillAmount = fill;
                if (healthBarText != null) healthBarText.text = $"Kalan: {node.CurrentAmount} / {node.MaxAmount}";
                if (stateText != null) stateText.text = $"Çalışan İşçiler: {node.ActiveWorkerCount} / {node.MaxWorkers}";
            }
        }

        private void RefreshMultiDynamicValues(IReadOnlyList<Selectable> selectedList)
        {
            int totalCurrentHp = 0;
            int totalMaxHp = 0;
            int aliveCount = 0;

            for (int i = 0; i < selectedList.Count; i++)
            {
                var sel = selectedList[i];
                if (sel == null) continue;
                var u = sel.GetComponent<Unit>();
                if (u != null && !u.IsDead)
                {
                    aliveCount++;
                    totalCurrentHp += u.CurrentHp;
                    totalMaxHp += u.MaxHp;
                }
            }

            if (aliveCount == 0)
            {
                ClearTarget();
                return;
            }

            UpdateHpBar(totalCurrentHp, totalMaxHp);
        }

        private void UpdateHpBar(int current, int max)
        {
            if (max <= 0) return;
            float fill = Mathf.Clamp01((float)current / max);
            if (healthBarFill != null)
            {
                healthBarFill.fillAmount = fill;
                // Pure white tint preserves the authentic crimson red texture of Hp_line.png
                healthBarFill.color = Color.white;
            }
            if (healthBarText != null)
            {
                healthBarText.text = $"{current} / {max}";
            }
        }
    }
}
