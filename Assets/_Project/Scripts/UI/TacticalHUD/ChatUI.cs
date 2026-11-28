using System;
using System.Collections.Generic;
using Emberfront.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Tactical Chat and Notification log.
    /// Framed on the left side of the screen.
    /// Fades out when inactive, pops open when a message arrives, an event occurs, or player presses Enter.
    /// </summary>
    public class ChatUI : MonoBehaviour
    {
        [Header("Components")]
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private TextMeshProUGUI logText;
        [SerializeField] private TMP_InputField inputField;
        [SerializeField] private ScrollRect scrollRect;

        [Header("Settings")]
        [SerializeField] private float autoFadeDelay = 5.0f;
        [SerializeField] private float fadeSpeed = 2.0f;
        [SerializeField] private int maxMessages = 25;

        private readonly List<string> _messages = new List<string>();
        private float _lastMessageTime = -100f;
        private bool _isTyping = false;

        private void Awake()
        {
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (inputField != null)
            {
                inputField.onSelect.AddListener(_ => _isTyping = true);
                inputField.onDeselect.AddListener(_ => _isTyping = false);
                inputField.onSubmit.AddListener(OnMessageSubmitted);
            }

            if (logText != null)
            {
                logText.text = string.Empty;
            }

            EnsureChatLayoutAndStyle();

            // Hidden by default; visible only when action/message occurs or Enter is pressed
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.blocksRaycasts = false;
                canvasGroup.interactable = false;
            }
        }

        public const float ChatPanelTopY = -196f;   // 8px cleanly below TopBar (60) + TopBarBanners (128) = 188
        public const float ChatPanelWidth = 450f;
        public const float ChatPanelHeight = 240f;

        private void EnsureChatLayoutAndStyle()
        {
            if (transform is RectTransform rt)
            {
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(12f, ChatPanelTopY);
                rt.sizeDelta = new Vector2(ChatPanelWidth, ChatPanelHeight);
            }

            // More opaque dark backing for crisp readability
            var midBg = transform.Find("MidBackground")?.GetComponent<Image>();
            if (midBg != null)
            {
                midBg.color = new Color(0.11f, 0.10f, 0.12f, 0.94f);
            }
            var rootImg = GetComponent<Image>();
            if (rootImg != null)
            {
                rootImg.color = new Color(0.11f, 0.10f, 0.12f, 0.94f);
            }

            // Crisp header
            var headerTr = transform.Find("Header");
            if (headerTr != null)
            {
                var hrt = headerTr as RectTransform;
                if (hrt != null)
                {
                    hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0f, 1f);
                    hrt.anchoredPosition = new Vector2(16f, -10f);
                    hrt.sizeDelta = new Vector2(ChatPanelWidth - 32f, 26f);
                }
                var hTmp = headerTr.GetComponent<TextMeshProUGUI>();
                if (hTmp != null)
                {
                    HudTypography.ApplyToText(hTmp);
                    hTmp.fontSize = 15.5f;
                    hTmp.fontStyle = FontStyles.Bold;
                    hTmp.color = new Color(1f, 0.90f, 0.42f, 1f);
                }
            }

            // Log area & readable log text
            var logArea = transform.Find("LogArea") as RectTransform;
            if (logArea != null)
            {
                logArea.anchorMin = Vector2.zero;
                logArea.anchorMax = Vector2.one;
                logArea.offsetMin = new Vector2(16f, 52f);
                logArea.offsetMax = new Vector2(-16f, -40f);
            }
            if (logText != null)
            {
                HudTypography.ApplyToText(logText);
                logText.fontSize = 15f;
                logText.color = new Color(0.96f, 0.95f, 0.92f, 1f);
                logText.textWrappingMode = TextWrappingModes.Normal;
                var lrt = logText.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = Vector2.zero;
                lrt.offsetMax = Vector2.zero;
            }

            // Input field stretched cleanly across bottom
            if (inputField != null)
            {
                var irt = inputField.transform as RectTransform;
                if (irt != null)
                {
                    irt.anchorMin = new Vector2(0.5f, 0f);
                    irt.anchorMax = new Vector2(0.5f, 0f);
                    irt.pivot = new Vector2(0.5f, 0f);
                    irt.anchoredPosition = new Vector2(0f, 12f);
                    irt.sizeDelta = new Vector2(ChatPanelWidth - 30f, 34f);
                }
                var inImg = inputField.GetComponent<Image>();
                if (inImg != null)
                {
                    inImg.color = new Color(0.08f, 0.08f, 0.10f, 0.95f);
                }
                if (inputField.textComponent is TextMeshProUGUI inTxt)
                {
                    HudTypography.ApplyToText(inTxt);
                    inTxt.fontSize = 14.5f;
                    inTxt.color = Color.white;
                    var trt = inTxt.rectTransform;
                    trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                    trt.offsetMin = new Vector2(10f, 2f); trt.offsetMax = new Vector2(-10f, -2f);
                }
                if (inputField.placeholder is TextMeshProUGUI phTxt)
                {
                    HudTypography.ApplyToText(phTxt);
                    phTxt.fontSize = 14.5f;
                    phTxt.color = new Color(0.76f, 0.74f, 0.70f, 0.95f);
                    var prt = phTxt.rectTransform;
                    prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one;
                    prt.offsetMin = new Vector2(10f, 2f); prt.offsetMax = new Vector2(-10f, -2f);
                }
            }
        }

        private void OnEnable() => ChatBus.MessageReceived += OnChatMessage;
        private void OnDisable() => ChatBus.MessageReceived -= OnChatMessage;

        private void OnChatMessage(PlayerSlot from, string text)
        {
            bool mine = from == GameAuthority.LocalSlot;
            AddMessage(from == PlayerSlot.P2 ? "Oyuncu 2" : "Oyuncu 1", text, mine ? "#55ff55" : "#ff6655");
        }

        private void Update()
        {
            // Enter key focuses chat and reveals it
            if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame)
            {
                if (!_isTyping && !Emberfront.UI.AiCommander.AiCommanderPanel.InputFocused && !Emberfront.Gameplay.TextInputFocus.IsTyping && inputField != null)
                {
                    ShowChat();
                    inputField.ActivateInputField();
                }
            }

            // Auto-fade when idle
            if (!_isTyping)
            {
                if (Time.time - _lastMessageTime > autoFadeDelay)
                {
                    if (canvasGroup != null && canvasGroup.alpha > 0f)
                    {
                        canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, 0f, Time.deltaTime * fadeSpeed);
                        if (canvasGroup.alpha <= 0.01f)
                        {
                            canvasGroup.alpha = 0f;
                            canvasGroup.blocksRaycasts = false;
                            canvasGroup.interactable = false;
                        }
                    }
                }
            }
            else
            {
                ShowChat();
            }
        }

        public void AddMessage(string sender, string message, string colorHex = "#ffffff")
        {
            string timeStr = DateTime.Now.ToString("HH:mm");
            string entry = $"<color=#888888>[{timeStr}]</color> <color={colorHex}><b>{sender}:</b> {message}</color>";

            _messages.Add(entry);
            if (_messages.Count > maxMessages) _messages.RemoveAt(0);

            if (logText != null)
            {
                logText.text = string.Join("\n", _messages);
            }

            ShowChat();
        }

        public void ShowChat()
        {
            _lastMessageTime = Time.time;
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1.0f;
                canvasGroup.blocksRaycasts = true;
                canvasGroup.interactable = true;
            }
        }

        private void OnMessageSubmitted(string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                ChatBus.Send(text);
                inputField.text = "";
            }
            _isTyping = false;
            _lastMessageTime = Time.time;
        }
    }
}
