using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Interactive MCP Commander 3D viewport and tactical advice window.
    /// Framed with GUI Parts dark bronze aesthetic.
    /// Supports mouse collapse/expand and auto-pops open when an MCP recommendation arrives.
    /// </summary>
    public class McpViewportUI : MonoBehaviour
    {
        [Header("Header & Toggle")]
        [SerializeField] private Button toggleButton;
        [SerializeField] private TextMeshProUGUI headerText;
        [SerializeField] private GameObject contentPanel;

        [Header("Commander Viewport")]
        [SerializeField] private RawImage commanderViewportImage;
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private TextMeshProUGUI adviceMessageText;

        [Header("Action Buttons")]
        [SerializeField] private Button adviceActionButton1;
        [SerializeField] private Button adviceActionButton2;

        private bool _isExpanded = true;

        private void Awake()
        {
            if (toggleButton != null)
            {
                toggleButton.onClick.AddListener(ToggleExpanded);
            }
        }

        public void ToggleExpanded()
        {
            _isExpanded = !_isExpanded;
            if (contentPanel != null) contentPanel.SetActive(_isExpanded);
        }

        public void SetExpanded(bool expanded)
        {
            _isExpanded = expanded;
            if (contentPanel != null) contentPanel.SetActive(_isExpanded);
        }

        /// <summary>
        /// Call when MCP issues an advisory or tactical notification. Auto-opens the panel.
        /// </summary>
        public void PostAdvice(string title, string message)
        {
            if (statusText != null) statusText.text = $"⚡ {title}";
            if (adviceMessageText != null) adviceMessageText.text = message;

            // Auto-pop open
            if (!_isExpanded)
            {
                SetExpanded(true);
            }
        }
    }
}
