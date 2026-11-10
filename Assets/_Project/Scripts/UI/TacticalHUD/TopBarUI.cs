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
        [SerializeField] private TextMeshProUGUI populationText;
        [SerializeField] private TextMeshProUGUI ageText;
        [SerializeField] private TextMeshProUGUI timerText;

        [Header("Buttons")]
        [SerializeField] private Button menuButton;
        [SerializeField] private Button multiplayerButton;

        private float _matchTimer = 0f;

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

        private void Update()
        {
            _matchTimer += Time.deltaTime;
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

        public void UpdateAll()
        {
            var p = PlayerState.Local;
            if (p == null) return;

            if (foodText != null) foodText.text = $"<color=#88ff88>Gıda:</color> {p.Resources.Food}";
            if (woodText != null) woodText.text = $"<color=#e5aa66>Odun:</color> {p.Resources.Wood}";
            if (goldText != null) goldText.text = $"<color=#ffdd44>Altın:</color> {p.Resources.Gold}";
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
