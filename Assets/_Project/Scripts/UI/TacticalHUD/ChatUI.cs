using System;
using System.Collections.Generic;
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

            // Hidden by default; visible only when action/message occurs or Enter is pressed
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.blocksRaycasts = false;
                canvasGroup.interactable = false;
            }
        }

        private void Update()
        {
            // Enter key focuses chat and reveals it
            if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame)
            {
                if (!_isTyping && inputField != null)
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
                AddMessage("Oyuncu 1", text.Trim(), "#55ff55");
                inputField.text = "";
            }
            _isTyping = false;
            _lastMessageTime = Time.time;
        }
    }
}
