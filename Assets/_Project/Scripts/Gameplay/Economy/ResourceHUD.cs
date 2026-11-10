using Emberfront.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Displays local player resources (Wood, Food, Gold) and Population cap in the RTS HUD.
    /// Provides built-in OnGUI top bar rendering as well as optional uGUI Text binding.
    /// </summary>
    public class ResourceHUD : MonoBehaviour
    {
        [Header("Optional uGUI Bindings")]
        [SerializeField] private Text woodText;
        [SerializeField] private Text foodText;
        [SerializeField] private Text goldText;
        [SerializeField] private Text populationText;

        [Header("OnGUI Styling")]
        [SerializeField] private bool showOnGuiBar = true;
        [SerializeField] private Color barBackgroundColor = new Color(0.12f, 0.14f, 0.18f, 0.88f);
        [SerializeField] private Color barBorderColor = new Color(0.35f, 0.38f, 0.45f, 0.95f);

        public static ResourceHUD Instance { get; private set; }
        public static bool SuppressLegacyOnGui = false;
        public bool ShowOnGuiBar => showOnGuiBar;
        public Rect BarRect => new Rect(14f, 12f, 500f, 36f);

        private PlayerState _player;
        private GUIStyle _hudTextStyle;
        private GUIStyle _hudTitleStyle;
        private Texture2D _bgTexture;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            ProductionUI.EnsureExists();
            TechManager.EnsureExists();
        }

        private void Start()
        {
            _player = PlayerState.Local;
            UpdateUi();
        }

        private void OnEnable()
        {
            PlayerState.OnResourcesChanged += HandleResourcesChanged;
            PlayerState.OnPopulationChanged += HandlePopulationChanged;
            PlayerState.OnAgeChanged += HandleAgeChanged;
        }

        private void OnDisable()
        {
            PlayerState.OnResourcesChanged -= HandleResourcesChanged;
            PlayerState.OnPopulationChanged -= HandlePopulationChanged;
            PlayerState.OnAgeChanged -= HandleAgeChanged;
        }

        private void HandleAgeChanged(PlayerSlot slot, int newAge)
        {
            if (slot == GameAuthority.LocalSlot)
            {
                UpdateUi();
            }
        }

        private void HandleResourcesChanged(PlayerSlot slot, ResourceBag resources)
        {
            if (slot == GameAuthority.LocalSlot)
            {
                UpdateUi();
            }
        }

        private void HandlePopulationChanged(PlayerSlot slot, int pop, int cap)
        {
            if (slot == GameAuthority.LocalSlot)
            {
                UpdateUi();
            }
        }

        private void UpdateUi()
        {
            _player = PlayerState.Local;   // re-read: an online client becomes P2 after the HUD started
            if (_player == null) return;

            if (woodText != null) woodText.text = _player.Resources.Wood.ToString();
            if (foodText != null) foodText.text = _player.Resources.Food.ToString();
            if (goldText != null) goldText.text = _player.Resources.Gold.ToString();
            if (populationText != null) populationText.text = $"{_player.Population}/{_player.PopCap}";
        }

        private void OnGUI()
        {
            if (!showOnGuiBar || SuppressLegacyOnGui) return;
            _player = PlayerState.Local;

            InitStyles();

            float barWidth = 620f;   // 5 slots x 120 px: room for 5-digit stocks
            float barHeight = 36f;
            float startX = 14f;
            float startY = 12f;

            Rect barRect = new Rect(startX, startY, barWidth, barHeight);

            // Draw Bar Background
            Color prevColor = GUI.color;
            GUI.color = barBackgroundColor;
            GUI.DrawTexture(barRect, _bgTexture);

            // Draw Border
            GUI.color = barBorderColor;
            GUI.DrawTexture(new Rect(barRect.xMin, barRect.yMin, barRect.width, 1.5f), _bgTexture);
            GUI.DrawTexture(new Rect(barRect.xMin, barRect.yMax - 1.5f, barRect.width, 1.5f), _bgTexture);
            GUI.DrawTexture(new Rect(barRect.xMin, barRect.yMin, 1.5f, barRect.height), _bgTexture);
            GUI.DrawTexture(new Rect(barRect.xMax - 1.5f, barRect.yMin, 1.5f, barRect.height), _bgTexture);
            GUI.color = prevColor;

            // Draw Icons & Resource Stats
            var res = _player != null ? _player.Resources : new ResourceBag(0, 0, 0);
            int pop = _player != null ? _player.Population : 0;
            int cap = _player != null ? _player.PopCap : 10;
            int age = _player != null ? _player.Age : 1;
            string ageRoman = age == 1 ? "I" : (age == 2 ? "II" : "III");

            float slotWidth = 120f;
            float itemY = startY + 8f;

            // Wood
            GUI.contentColor = new Color(0.4f, 0.9f, 0.4f);
            GUI.Label(new Rect(startX + 10f, itemY, slotWidth, 22f), $"🪵 Wood: {res.Wood}", _hudTextStyle);

            // Food
            GUI.contentColor = new Color(1.0f, 0.85f, 0.3f);
            GUI.Label(new Rect(startX + 10f + slotWidth, itemY, slotWidth, 22f), $"🌾 Food: {res.Food}", _hudTextStyle);

            // Gold
            GUI.contentColor = new Color(1.0f, 0.8f, 0.1f);
            GUI.Label(new Rect(startX + 10f + slotWidth * 2, itemY, slotWidth, 22f), $"🪙 Gold: {res.Gold}", _hudTextStyle);

            // Pop
            GUI.contentColor = pop >= cap ? new Color(1.0f, 0.35f, 0.35f) : new Color(0.85f, 0.9f, 1.0f);
            GUI.Label(new Rect(startX + 10f + slotWidth * 3, itemY, slotWidth, 22f), $"👥 Pop: {pop}/{cap}", _hudTextStyle);

            // Age
            GUI.contentColor = new Color(1.0f, 0.88f, 0.35f);
            GUI.Label(new Rect(startX + 10f + slotWidth * 4, itemY, slotWidth, 22f), $"👑 Age: {ageRoman}", _hudTextStyle);

            GUI.contentColor = Color.white;
        }

        private void InitStyles()
        {
            if (_bgTexture == null)
            {
                _bgTexture = new Texture2D(1, 1);
                _bgTexture.SetPixel(0, 0, Color.white);
                _bgTexture.Apply();
            }

            if (_hudTextStyle == null)
            {
                _hudTextStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                    wordWrap = false   // "Wood: 1097" must never break onto a second line
                };
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_bgTexture != null)
            {
                Destroy(_bgTexture);
            }
        }
    }
}
