using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Renders the Age of Empires style production and research interface when a production building is selected.
    /// Provides train unit buttons, research technology/age buttons, queue progress, and cancel/refund functionality.
    /// </summary>
    public class ProductionUI : MonoBehaviour
    {
        public static ProductionUI Instance { get; private set; }
        public static bool SuppressLegacyOnGui = false;

        [Header("Styling")]
        [SerializeField] private Color panelColor = new Color(0.12f, 0.14f, 0.18f, 0.94f);
        [SerializeField] private Color borderColor = new Color(0.35f, 0.38f, 0.45f, 0.95f);
        [SerializeField] private Color progressBarColor = new Color(0.2f, 0.75f, 1.0f, 0.95f);
        [SerializeField] private Color techProgressBarColor = new Color(0.95f, 0.75f, 0.2f, 0.95f);

        private Texture2D _whiteTexture;
        private GUIStyle _headerStyle;
        private GUIStyle _subHeaderStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _techButtonStyle;
        private GUIStyle _queueStyle;
        private GUIStyle _hintStyle;

        public bool IsVisible { get; private set; }
        public Rect PanelRect { get; private set; }

        public static ProductionUI EnsureExists()
        {
            if (Instance != null) return Instance;
            var found = Object.FindAnyObjectByType<ProductionUI>();
            if (found != null)
            {
                Instance = found;
                return found;
            }

            var go = new GameObject("ProductionUI");
            return go.AddComponent<ProductionUI>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnGUI()
        {
            if (SuppressLegacyOnGui)
            {
                IsVisible = false;
                return;
            }

            var selection = SelectionManager.Instance;
            if (selection == null || selection.SelectedCount != 1)
            {
                IsVisible = false;
                return;
            }

            var selected = selection.SelectedUnits[0];
            if (selected == null)
            {
                IsVisible = false;
                return;
            }

            var building = selected.GetComponent<Building>();
            if (building == null)
            {
                IsVisible = false;
                return;
            }

            var queue = building.GetComponent<ProductionQueue>();
            if (queue == null)
            {
                IsVisible = false;
                return;
            }

            InitStyles();

            float screenW = Screen.width;
            float screenH = Screen.height;

            bool hasUnits = queue.TrainableUnits.Count > 0;
            bool hasTechs = queue.ResearchableTechs.Count > 0;

            float panelW = 420f;
            float panelH = (hasUnits && hasTechs) ? 310f : 230f;
            float panelX = 14f;
            float panelY = screenH - panelH - 14f;

            Rect panelRect = new Rect(panelX, panelY, panelW, panelH);
            PanelRect = panelRect;
            IsVisible = true;

            // Draw Background & Border
            DrawBox(panelRect, panelColor);
            DrawBorder(panelRect, borderColor, 1.5f);

            // Under Construction View
            if (!building.IsConstructed)
            {
                int pct = Mathf.RoundToInt(building.ConstructionProgress * 100f);
                string underConstHeader = $"{building.BuildingName} - 🔨 İnşa Ediliyor (%{pct})";
                GUI.Label(new Rect(panelX + 12f, panelY + 10f, panelW - 90f, 22f), underConstHeader, _headerStyle);

                // Demolish button
                GUI.backgroundColor = new Color(0.9f, 0.25f, 0.25f, 0.95f);
                if (GUI.Button(new Rect(panelX + panelW - 74f, panelY + 8f, 62f, 22f), "💥 Yık"))
                {
                    Emberfront.Core.CommandBus.Submit(new Emberfront.Core.DemolishCommand { Building = EntityRegistry.IdOf(building) });
                }
                GUI.backgroundColor = Color.white;

                // Progress Bar
                Rect progRect = new Rect(panelX + 12f, panelY + 38f, panelW - 24f, 18f);
                DrawBox(progRect, new Color(0.08f, 0.1f, 0.14f, 0.9f));
                Rect fillRect = new Rect(progRect.xMin, progRect.yMin, progRect.width * building.ConstructionProgress, progRect.height);
                DrawBox(fillRect, new Color(1.0f, 0.78f, 0.2f, 0.95f));

                GUI.Label(new Rect(panelX + 12f, panelY + 64f, panelW - 24f, 38f),
                    $"<color=#ffdd66>İnşaat Durumu:</color> {building.CurrentHp}/{building.MaxHp} HP\n" +
                    $"<color=#aaaaaa>İşçiler inşaatı tamamladığında buradan birlik ve teknoloji üretebilirsiniz.</color>", _hintStyle);

                // Quick Complete Button (for testing)
                var site = building.Site;
                if (site != null)
                {
                    GUI.backgroundColor = new Color(0.2f, 0.78f, 0.35f, 0.95f);
                    if (GUI.Button(new Rect(panelX + 12f, panelY + 115f, panelW - 24f, 34f), "⚡ Hemen Tamamla (İnşaatı Bitir)"))
                    {
                        site.Complete();
                    }
                    GUI.backgroundColor = Color.white;
                }

                GUI.Label(new Rect(panelX + 12f, panelY + panelH - 24f, panelW - 24f, 18f),
                    "<color=#88aacc>💡 İpucu: İşçi seçip binaya sağ tıklayarak inşaatı hızlandırın</color>", _hintStyle);
                return;
            }

            // Header with Age & HP
            int playerAge = PlayerState.Local != null ? PlayerState.Local.Age : 1;
            string ageRoman = playerAge == 1 ? "I" : (playerAge == 2 ? "II" : "III");
            string headerText = $"{building.BuildingName}  <size=10><color=#ffd700>[Çağ {ageRoman}]</color></size>  <size=11><color=#88cc88>(HP: {building.CurrentHp}/{building.MaxHp})</color></size>";
            GUI.Label(new Rect(panelX + 12f, panelY + 8f, panelW - 90f, 22f), headerText, _headerStyle);

            // Demolish button
            GUI.backgroundColor = new Color(0.9f, 0.25f, 0.25f, 0.95f);
            if (GUI.Button(new Rect(panelX + panelW - 74f, panelY + 6f, 62f, 22f), "💥 Yık"))
            {
                Emberfront.Core.CommandBus.Submit(new Emberfront.Core.DemolishCommand { Building = EntityRegistry.IdOf(building) });
            }
            GUI.backgroundColor = Color.white;

            // Ensure trainable units and techs are loaded
            if (queue.TrainableUnits.Count == 0 && queue.ResearchableTechs.Count == 0)
            {
                queue.ConfigureTrainableUnits();
            }

            float currentY = panelY + 32f;

            // --- 1. TRAINABLE UNITS ROW ---
            if (hasUnits)
            {
                var trainable = queue.TrainableUnits;
                int trainCount = trainable.Count;
                float availableW = panelW - 24f;
                float btnW = trainCount > 0 ? Mathf.Clamp((availableW - (trainCount - 1) * 8f) / trainCount, 80f, 130f) : 104f;
                float btnH = 50f;

                for (int i = 0; i < trainCount; i++)
                {
                    string uId = trainable[i];
                    if (!GameDatabase.TryGetUnit(uId, out var def)) continue;

                    bool canTrain = queue.CanTrain(uId, out string reason);
                    GUI.enabled = canTrain;

                    string costText = FormatCost(def.CostBag, btnW < 130f);
                    string label;
                    if (canTrain)
                    {
                        label = $"<b>⚔ {def.name}</b>\n<size=9><color=#ffea88>{costText}</color></size>";
                    }
                    else
                    {
                        string translatedReason = TranslateReason(reason);
                        label = $"<b>⚔ {def.name}</b>\n<size=8><color=#dddddd>{costText}</color></size>\n<size=8><color=#ff6666>{translatedReason}</color></size>";
                    }

                    Rect btnRect = new Rect(panelX + 12f + i * (btnW + 8f), currentY, btnW, btnH);
                    if (GUI.Button(btnRect, label, _buttonStyle))
                    {
                        Emberfront.Core.CommandBus.Submit(new Emberfront.Core.TrainCommand { Building = EntityRegistry.IdOf(building), UnitDefId = uId, Count = 1 });
                    }
                }

                GUI.enabled = true;
                currentY += btnH + 6f;
            }

            // --- 2. RESEARCHABLE TECHNOLOGIES ROW ---
            if (hasTechs)
            {
                var techs = queue.ResearchableTechs;
                int techCount = techs.Count;
                float availableW = panelW - 24f;
                float btnW = techCount > 0 ? Mathf.Clamp((availableW - (techCount - 1) * 8f) / techCount, 80f, 190f) : 120f;
                float btnH = 50f;

                for (int i = 0; i < techCount; i++)
                {
                    string tId = techs[i];
                    if (!GameDatabase.TryGetTech(tId, out var tDef)) continue;

                    bool isResearched = PlayerState.Local != null && PlayerState.Local.HasTech(tId);
                    bool isQueued = queue.IsTechQueued(tId);
                    bool canResearch = queue.CanResearch(tId, out string reason);

                    Rect btnRect = new Rect(panelX + 12f + i * (btnW + 8f), currentY, btnW, btnH);

                    if (isResearched)
                    {
                        GUI.enabled = false;
                        GUI.Button(btnRect, $"<b>{tDef.name}</b>\n<size=8><color=#88ff88>Araştırıldı</color></size>", _techButtonStyle);
                        GUI.enabled = true;
                    }
                    else if (isQueued)
                    {
                        GUI.enabled = false;
                        GUI.Button(btnRect, $"<b>⏳ {tDef.name}</b>\n<size=8><color=#88ccff>Kuyrukta</color></size>", _techButtonStyle);
                        GUI.enabled = true;
                    }
                    else
                    {
                        GUI.enabled = canResearch;
                        string costText = FormatCost(tDef.CostBag, btnW < 130f);
                        string label;
                        if (canResearch)
                        {
                            label = $"<b>🔬 {tDef.name}</b>\n<size=9><color=#ffea88>{costText}</color></size>";
                        }
                        else
                        {
                            string translatedReason = TranslateReason(reason);
                            label = $"<b>🔬 {tDef.name}</b>\n<size=8><color=#dddddd>{costText}</color></size>\n<size=8><color=#ff6666>{translatedReason}</color></size>";
                        }

                        if (GUI.Button(btnRect, label, _techButtonStyle))
                        {
                            Emberfront.Core.CommandBus.Submit(new Emberfront.Core.ResearchCommand { Building = EntityRegistry.IdOf(building), TechId = tId });
                        }
                        GUI.enabled = true;
                    }
                }

                currentY += btnH + 6f;
            }

            // --- 3. PRODUCTION & RESEARCH QUEUE SLOTS ---
            float queueLabelY = currentY + 2f;
            GUI.Label(new Rect(panelX + 12f, queueLabelY, panelW - 24f, 18f), $"Üretim & Ar-Ge Kuyruğu ({queue.QueueCount}/{ProductionQueue.MaxQueueItems}):", _subHeaderStyle);

            float slotX = panelX + 12f;
            float slotY = queueLabelY + 18f;
            float slotW = 74f;
            float slotH = 44f;

            for (int i = 0; i < ProductionQueue.MaxQueueItems; i++)
            {
                Rect slotRect = new Rect(slotX + i * (slotW + 6f), slotY, slotW, slotH);
                DrawBox(slotRect, new Color(0.08f, 0.09f, 0.12f, 0.85f));
                DrawBorder(slotRect, new Color(0.25f, 0.28f, 0.35f, 0.8f), 1f);

                if (i < queue.QueueCount)
                {
                    var item = queue.Queue[i];
                    string prefix = item.IsTech ? "🔬 " : "";
                    string countStr = (!item.IsTech && item.Count > 1) ? $" <color=#ffdd44>x{item.Count}</color>" : "";

                    // Progress bar for active (first) slot
                    if (i == 0)
                    {
                        float progress = item.Progress;
                        Rect progRect = new Rect(slotRect.xMin, slotRect.yMax - 5f, slotRect.width * progress, 5f);
                        DrawBox(progRect, item.IsTech ? techProgressBarColor : progressBarColor);

                        int remainSec = Mathf.CeilToInt(item.RemainingTime);
                        string itemLabel = $"{prefix}{item.DisplayName}{countStr}\n<size=9>{remainSec}s (x)</size>";
                        if (GUI.Button(slotRect, itemLabel, _queueStyle))
                        {
                            Emberfront.Core.CommandBus.Submit(new Emberfront.Core.CancelQueueCommand { Building = EntityRegistry.IdOf(building), QueueIndex = i });
                        }
                    }
                    else
                    {
                        string itemLabel = $"{prefix}{item.DisplayName}{countStr}\n<size=9>(x)</size>";
                        if (GUI.Button(slotRect, itemLabel, _queueStyle))
                        {
                            Emberfront.Core.CommandBus.Submit(new Emberfront.Core.CancelQueueCommand { Building = EntityRegistry.IdOf(building), QueueIndex = i });
                        }
                    }
                }
            }

            // Footer
            GUI.Label(new Rect(panelX + 12f, panelY + panelH - 20f, panelW - 24f, 18f),
                "<color=#88aacc>💡 Sag Tik: Toplanma Noktasi (Rally Point) | Tık: Kuyruktan Çıkar</color>", _hintStyle);
        }

        private string FormatCost(ResourceBag bag, bool compact = false)
        {
            var parts = new List<string>();
            if (compact)
            {
                if (bag.Food > 0) parts.Add($"{bag.Food}F");
                if (bag.Wood > 0) parts.Add($"{bag.Wood}W");
                if (bag.Gold > 0) parts.Add($"{bag.Gold}G");
                if (bag.Stone > 0) parts.Add($"{bag.Stone}S");
            }
            else
            {
                if (bag.Food > 0) parts.Add($"{bag.Food} Food");
                if (bag.Wood > 0) parts.Add($"{bag.Wood} Wood");
                if (bag.Gold > 0) parts.Add($"{bag.Gold} Gold");
                if (bag.Stone > 0) parts.Add($"{bag.Stone} Stone");
            }
            return parts.Count > 0 ? string.Join(", ", parts) : "Ücretsiz";
        }

        private static string TranslateReason(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return string.Empty;
            if (reason.Contains("under construction")) return "İnşa Ediliyor";
            if (reason.Contains("Requires Age 2")) return "Çağ II Gerekir";
            if (reason.Contains("Requires Age 3")) return "Çağ III Gerekir";
            if (reason.Contains("Requires Age")) return reason.Replace("Requires Age", "Çağ").Trim() + " Gerekir";
            if (reason.Contains("Insufficient resources")) return "Yetersiz Kaynak";
            if (reason.Contains("Population limit")) return "Nüfus Dolu (Ev Yap!)";
            if (reason.Contains("Queue is full")) return "Kuyruk Dolu";
            if (reason.Contains("Already researched")) return "Araştırıldı";
            if (reason.Contains("Requires Barracks") || reason.Contains("barracks")) return "Kışla Gerekir";
            if (reason.Contains("Requires Archery Range")) return "Okçu Alanı Gerekir";
            if (reason.Contains("Requires Stable")) return "Ahır Gerekir";
            if (reason.Contains("Requires")) return reason.Replace("Requires", "").Trim().TrimEnd('.') + " Gerekir";
            return reason;
        }

        private void InitStyles()
        {
            if (_whiteTexture == null)
            {
                _whiteTexture = new Texture2D(1, 1);
                _whiteTexture.SetPixel(0, 0, Color.white);
                _whiteTexture.Apply();
            }

            if (_headerStyle == null)
            {
                _headerStyle = new GUIStyle(GUI.skin.label)
                {
                    richText = true,
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.9f, 0.92f, 0.96f) }
                };
            }

            if (_subHeaderStyle == null)
            {
                _subHeaderStyle = new GUIStyle(GUI.skin.label)
                {
                    richText = true,
                    fontSize = 10,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.8f, 0.85f, 0.92f) }
                };
            }

            if (_buttonStyle == null)
            {
                _buttonStyle = new GUIStyle(GUI.skin.button)
                {
                    richText = true,
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            if (_techButtonStyle == null)
            {
                _techButtonStyle = new GUIStyle(GUI.skin.button)
                {
                    richText = true,
                    fontSize = 10,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            if (_queueStyle == null)
            {
                _queueStyle = new GUIStyle(GUI.skin.button)
                {
                    richText = true,
                    fontSize = 9,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            if (_hintStyle == null)
            {
                _hintStyle = new GUIStyle(GUI.skin.label)
                {
                    richText = true,
                    fontSize = 9,
                    alignment = TextAnchor.MiddleLeft
                };
            }
        }

        private void DrawBox(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _whiteTexture);
            GUI.color = prev;
        }

        private void DrawBorder(Rect rect, Color color, float thickness)
        {
            DrawBox(new Rect(rect.xMin, rect.yMin, rect.width, thickness), color);
            DrawBox(new Rect(rect.xMin, rect.yMax - thickness, rect.width, thickness), color);
            DrawBox(new Rect(rect.xMin, rect.yMin, thickness, rect.height), color);
            DrawBox(new Rect(rect.xMax - thickness, rect.yMin, thickness, rect.height), color);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_whiteTexture != null) Destroy(_whiteTexture);
        }
    }
}
