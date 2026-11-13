using System;
using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Displays selected entity details (Unit, Building, Animal, or Resource Node).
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

        private Selectable _currentTarget;

        private void Update()
        {
            if (_currentTarget != null)
            {
                RefreshDynamicValues();
            }
        }

        public void BindTarget(Selectable target)
        {
            _currentTarget = target;
            if (_currentTarget == null)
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
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        public void RefreshAll()
        {
            if (_currentTarget == null)
            {
                ClearTarget();
                return;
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

        private void RefreshDynamicValues()
        {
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
                        var selMgr = SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
                        string form = selMgr != null ? FormationLabel(selMgr.CurrentFormation) : "Çizgi";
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

        private void UpdateHpBar(int current, int max)
        {
            if (max <= 0) return;
            float fill = Mathf.Clamp01((float)current / max);
            if (healthBarFill != null)
            {
                healthBarFill.fillAmount = fill;
                if (fill > 0.5f) healthBarFill.color = new Color(0.22f, 0.88f, 0.35f);
                else if (fill > 0.25f) healthBarFill.color = new Color(1f, 0.78f, 0.15f);
                else healthBarFill.color = new Color(0.95f, 0.2f, 0.2f);
            }
            if (healthBarText != null)
            {
                healthBarText.text = $"{current} / {max}";
            }
        }
    }
}
