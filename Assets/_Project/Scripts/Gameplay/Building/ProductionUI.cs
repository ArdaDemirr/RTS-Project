using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Data;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Renders the Age of Empires style production queue interface when a production building is selected.
    /// Provides train unit buttons, queue progress, and cancel/refund functionality.
    /// </summary>
    public class ProductionUI : MonoBehaviour
    {
        public static ProductionUI Instance { get; private set; }

        [Header("Styling")]
        [SerializeField] private Color panelColor = new Color(0.12f, 0.14f, 0.18f, 0.94f);
        [SerializeField] private Color borderColor = new Color(0.35f, 0.38f, 0.45f, 0.95f);
        [SerializeField] private Color progressBarColor = new Color(0.2f, 0.75f, 1.0f, 0.95f);

        private Texture2D _whiteTexture;
        private GUIStyle _headerStyle;
        private GUIStyle _subHeaderStyle;
        private GUIStyle _buttonStyle;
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
            if (building == null || !building.IsConstructed)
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
            float panelW = 360f;
            float panelH = 195f;
            float panelX = 14f;
            float panelY = screenH - panelH - 14f;

            Rect panelRect = new Rect(panelX, panelY, panelW, panelH);
            PanelRect = panelRect;
            IsVisible = true;

            // Draw Background & Border
            DrawBox(panelRect, panelColor);
            DrawBorder(panelRect, borderColor, 1.5f);

            // Header
            string headerText = $"{building.BuildingName} - Production  <size=11><color=#88cc88>(HP: {building.CurrentHp}/{building.MaxHp})</color></size>";
            GUI.Label(new Rect(panelX + 12f, panelY + 8f, panelW - 90f, 22f), headerText, _headerStyle);

            // Demolish button
            GUI.backgroundColor = new Color(0.9f, 0.25f, 0.25f, 0.95f);
            if (GUI.Button(new Rect(panelX + panelW - 74f, panelY + 6f, 62f, 22f), "💥 Yık"))
            {
                building.Demolish();
            }
            GUI.backgroundColor = Color.white;

            // Trainable Units Buttons
            var trainable = queue.TrainableUnits;
            float btnX = panelX + 12f;
            float btnY = panelY + 34f;
            float btnW = 104f;
            float btnH = 50f;

            for (int i = 0; i < trainable.Count; i++)
            {
                string uId = trainable[i];
                if (!GameDatabase.TryGetUnit(uId, out var def)) continue;

                bool canTrain = queue.CanTrain(uId, out string reason);
                GUI.enabled = canTrain;

                string costText = FormatCost(def.CostBag);
                string label = $"{def.name}\n<size=10>({costText})</size>";

                Rect btnRect = new Rect(btnX + i * (btnW + 8f), btnY, btnW, btnH);
                if (GUI.Button(btnRect, label, _buttonStyle))
                {
                    queue.Enqueue(uId);
                }
            }

            GUI.enabled = true;

            // Production Queue Section
            float queueY = panelY + 92f;
            GUI.Label(new Rect(panelX + 12f, queueY, panelW - 24f, 20f), $"Training Queue ({queue.QueueCount}/{ProductionQueue.MaxQueueItems}):", _subHeaderStyle);

            float slotX = panelX + 12f;
            float slotY = queueY + 22f;
            float slotW = 62f;
            float slotH = 46f;

            for (int i = 0; i < ProductionQueue.MaxQueueItems; i++)
            {
                Rect slotRect = new Rect(slotX + i * (slotW + 6f), slotY, slotW, slotH);
                DrawBox(slotRect, new Color(0.08f, 0.09f, 0.12f, 0.85f));
                DrawBorder(slotRect, new Color(0.25f, 0.28f, 0.35f, 0.8f), 1f);

                if (i < queue.QueueCount)
                {
                    var item = queue.Queue[i];
                    string countStr = item.Count > 1 ? $" <color=#ffdd44>x{item.Count}</color>" : "";

                    // Progress bar for the first (currently training) item
                    if (i == 0)
                    {
                        float progress = item.Progress;
                        Rect progRect = new Rect(slotRect.xMin, slotRect.yMax - 6f, slotRect.width * progress, 6f);
                        DrawBox(progRect, progressBarColor);

                        int remainSec = Mathf.CeilToInt(item.RemainingTime);
                        string itemLabel = $"{item.UnitName}{countStr}\n<size=9>{remainSec}s (x)</size>";
                        if (GUI.Button(slotRect, itemLabel, _queueStyle))
                        {
                            queue.Cancel(i);
                        }
                    }
                    else
                    {
                        string itemLabel = $"{item.UnitName}{countStr}\n<size=9>(x)</size>";
                        if (GUI.Button(slotRect, itemLabel, _queueStyle))
                        {
                            queue.Cancel(i);
                        }
                    }
                }
            }

            // Rally point instruction footer
            GUI.Label(new Rect(panelX + 12f, panelY + panelH - 22f, panelW - 24f, 18f),
                "<color=#88aacc>💡 Sag Tik: Toplanma Noktasi (Rally Point) Belirle</color>", _hintStyle);
        }

        private string FormatCost(ResourceBag bag)
        {
            var parts = new List<string>();
            if (bag.Food > 0) parts.Add($"{bag.Food} Food");
            if (bag.Wood > 0) parts.Add($"{bag.Wood} Wood");
            if (bag.Gold > 0) parts.Add($"{bag.Gold} Gold");
            return parts.Count > 0 ? string.Join(", ", parts) : "Free";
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
                    fontSize = 11,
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

            if (_queueStyle == null)
            {
                _queueStyle = new GUIStyle(GUI.skin.button)
                {
                    richText = true,
                    fontSize = 10,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            if (_hintStyle == null)
            {
                _hintStyle = new GUIStyle(GUI.skin.label)
                {
                    richText = true,
                    fontSize = 10,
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
