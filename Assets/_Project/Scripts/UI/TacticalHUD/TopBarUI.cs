using System;
using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// TopBar across the entire top edge of the screen.
    /// Displays resources (Food, Wood, Gold, Stone), Population cap, Age indicator, game timer, and menu options.
    /// </summary>
    public class TopBarUI : MonoBehaviour
    {
        [Header("Resource Text References")]
        [SerializeField] private TextMeshProUGUI foodText;
        [SerializeField] private TextMeshProUGUI woodText;
        [SerializeField] private TextMeshProUGUI goldText;
        [SerializeField] private TextMeshProUGUI stoneText;
        [SerializeField] private TextMeshProUGUI populationText;
        [SerializeField] private TextMeshProUGUI ageText;
        [SerializeField] private TextMeshProUGUI timerText;

        [Header("Buttons")]
        [SerializeField] private Button menuButton;
        [SerializeField] private Button multiplayerButton;

        private float _matchTimer = 0f;

        // read-only handles for WorkerCountersUI (badges are placed next to these texts)
        public TextMeshProUGUI FoodText => foodText;
        public TextMeshProUGUI WoodText => woodText;
        public TextMeshProUGUI GoldText => goldText;
        public TextMeshProUGUI StoneText => stoneText;
        public TextMeshProUGUI PopulationText => populationText;

        private void OnEnable()
        {
            PlayerState.OnResourcesChanged += HandleResourcesChanged;
            PlayerState.OnPopulationChanged += HandlePopulationChanged;
            PlayerState.OnAgeChanged += HandleAgeChanged;
            UpdateAll();
        }

        private void OnDisable()
        {
            PlayerState.OnResourcesChanged -= HandleResourcesChanged;
            PlayerState.OnPopulationChanged -= HandlePopulationChanged;
            PlayerState.OnAgeChanged -= HandleAgeChanged;
        }

        private Button _surrenderBtn;
        private TextMeshProUGUI _surrenderTxt;
        private float _surrenderArmedUntil;

        private void BuildSurrenderButton()
        {
            var go = new GameObject("SurrenderBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-320f, 0f);   // left of timer (-125) and menu button
            rt.sizeDelta = new Vector2(110f, 32f);
            var img = go.GetComponent<Image>();
            img.color = new Color(0.6f, 0.15f, 0.15f, 0.95f);
            _surrenderBtn = go.GetComponent<Button>();
            _surrenderBtn.targetGraphic = img;
            _surrenderBtn.onClick.AddListener(OnSurrenderClicked);

            var tgo = new GameObject("Txt", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = trt.offsetMax = Vector2.zero;
            _surrenderTxt = tgo.AddComponent<TextMeshProUGUI>();
            if (timerText != null && timerText.font != null) _surrenderTxt.font = timerText.font;
            _surrenderTxt.fontSize = 13;
            _surrenderTxt.fontStyle = FontStyles.Bold;
            _surrenderTxt.alignment = TextAlignmentOptions.Center;
            _surrenderTxt.color = Color.white;
            _surrenderTxt.raycastTarget = false;
            _surrenderTxt.text = "Teslim Ol";
        }

        private void OnSurrenderClicked()
        {
            if (Time.unscaledTime < _surrenderArmedUntil)
            {
                _surrenderArmedUntil = 0f;
                CommandBus.Submit(new SurrenderCommand());   // command path: host executes
            }
            else _surrenderArmedUntil = Time.unscaledTime + 3f;
        }

        private void UpdateSurrenderButton()
        {
            if (_surrenderBtn == null) BuildSurrenderButton();
            var m = MatchController.Instance;
            bool over = m != null && m.IsOver;
            if (_surrenderBtn.gameObject.activeSelf == over) _surrenderBtn.gameObject.SetActive(!over);
            if (!over) _surrenderTxt.text = Time.unscaledTime < _surrenderArmedUntil ? "Emin misin?" : "Teslim Ol";
        }

        private void Update()
        {
            UpdateSurrenderButton();
            RefreshIfStale();
            _matchTimer += Time.deltaTime;
            var mc = MatchController.Instance;
            if (mc != null)
            {
                // online client: the host's clock; host/offline: the match's own clock (same start as the host's replicated value)
                bool client = GameAuthority.IsOnline && !GameAuthority.IsAuthority;
                if (client) { if (mc.NetworkElapsed >= 0f) _matchTimer = mc.NetworkElapsed; }
                else _matchTimer = mc.Elapsed;
            }
            if (timerText != null)
            {
                int minutes = Mathf.FloorToInt(_matchTimer / 60f);
                int seconds = Mathf.FloorToInt(_matchTimer % 60f);
                timerText.text = $"{minutes:00}:{seconds:00}";
            }
        }

        public void BindReferences(
            TextMeshProUGUI food, TextMeshProUGUI wood, TextMeshProUGUI gold,
            TextMeshProUGUI pop, TextMeshProUGUI age, TextMeshProUGUI timer)
        {
            foodText = food;
            woodText = wood;
            goldText = gold;
            populationText = pop;
            ageText = age;
            timerText = timer;
            UpdateAll();
        }

        public void BindReferences(
            TextMeshProUGUI food, TextMeshProUGUI wood, TextMeshProUGUI gold, TextMeshProUGUI stone,
            TextMeshProUGUI pop, TextMeshProUGUI age, TextMeshProUGUI timer)
        {
            stoneText = stone;
            BindReferences(food, wood, gold, pop, age, timer);
        }

        // Slot step of the resource row (Food, Wood, Gold, Stone, then Population).
        public const float ResourceSlotStep = 100f;

        /// <summary>
        /// The scene's baked top bar predates stone: clone the gold text as "StoneText" and re-space the
        /// row (food, wood, gold, stone, population) so it fits left of the age indicator. No scene edit.
        /// </summary>
        public void EnsureStoneText()
        {
            if (stoneText != null || goldText == null) return;
            var go = Instantiate(goldText.gameObject, goldText.transform.parent, false);
            go.name = "StoneText";
            stoneText = go.GetComponent<TextMeshProUGUI>();
            var parent = goldText.transform.parent;
            var row = new[] { foodText, woodText, goldText, stoneText, populationText };
            for (int i = 0; i < row.Length; i++)
            {
                if (row[i] == null || row[i].transform.parent != parent) continue;
                var rt = (RectTransform)row[i].transform;
                rt.anchoredPosition = new Vector2(i * ResourceSlotStep, rt.anchoredPosition.y);
                if (row[i] != populationText) rt.sizeDelta = new Vector2(ResourceSlotStep - 2f, rt.sizeDelta.y);
            }
        }

        private void HandleResourcesChanged(PlayerSlot slot, ResourceBag resources)
        {
            if (slot == GameAuthority.LocalSlot) UpdateAll();
        }

        private void HandlePopulationChanged(PlayerSlot slot, int pop, int cap)
        {
            if (slot == GameAuthority.LocalSlot) UpdateAll();
        }

        private void HandleAgeChanged(PlayerSlot slot, int newAge)
        {
            if (slot == GameAuthority.LocalSlot) UpdateAll();
        }

        // LocalSlot changes after connecting (P1 -> P2) and replicated state may arrive without
        // a local event, so poll the local player's values and refresh on any difference.
        private PlayerState _shownState;
        private ResourceBag _shownRes;
        private int _shownPop = -1, _shownCap = -1, _shownAge = -1;

        private void RefreshIfStale()
        {
            var p = PlayerState.Local;
            if (p == null) return;
            var r = p.Resources;
            if (p == _shownState && r.Equals(_shownRes) && p.Population == _shownPop
                && p.PopCap == _shownCap && p.Age == _shownAge) return;
            UpdateAll();
        }

        public void UpdateAll()
        {
            var p = PlayerState.Local;
            if (p == null) return;
            EnsureStoneText();
            _shownState = p; _shownRes = p.Resources;
            _shownPop = p.Population; _shownCap = p.PopCap; _shownAge = p.Age;

            if (foodText != null) foodText.text = $"<color=#88ff88>Gıda:</color> {p.Resources.Food}";
            if (woodText != null) woodText.text = $"<color=#e5aa66>Odun:</color> {p.Resources.Wood}";
            if (goldText != null) goldText.text = $"<color=#ffdd44>Altın:</color> {p.Resources.Gold}";
            if (stoneText != null) stoneText.text = $"<color=#c8c8d2>Taş:</color> {p.Resources.Stone}";
            if (populationText != null) populationText.text = $"<color=#66ccff>Nüfus:</color> {p.Population}/{p.PopCap}";
            if (ageText != null)
            {
                string roman = p.Age switch
                {
                    1 => "Çağ I",
                    2 => "Çağ II",
                    3 => "Çağ III",
                    4 => "Çağ IV",
                    _ => $"Çağ {p.Age}"
                };
                ageText.text = roman;
            }
        }
    }
}
