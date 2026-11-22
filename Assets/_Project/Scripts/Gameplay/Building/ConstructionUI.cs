using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Displays a World-Space billboard progress bar and status panel above an under-construction building.
    /// Shows building name, build percentage, active worker count, and current scaling HP.
    /// Billboards to continuously face the RTS camera.
    /// Procedurally built at runtime with zero external prefab dependencies.
    /// </summary>
    [DisallowMultipleComponent]
    public class ConstructionUI : MonoBehaviour
    {
        [Header("Tuning")]
        [SerializeField] private float heightOffset = 3.5f;
        [SerializeField] private float canvasScale = 0.024f;

        private Camera _mainCamera;
        private Canvas _canvas;
        private Image _fillBarImage;
        private Text _titleText;
        private Text _statusText;
        private string _buildingName = "Bina";

        private void Awake()
        {
            _mainCamera = Camera.main;
            BuildWorldSpaceCanvas();
        }

        private void LateUpdate()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera == null) return;
            }

            // Billboard towards camera
            transform.rotation = _mainCamera.transform.rotation;
        }

        public void Initialize(string buildingName, float buildingHeight)
        {
            _buildingName = buildingName;
            heightOffset = Mathf.Max(3.0f, buildingHeight + 1.2f);
            transform.localPosition = new Vector3(0f, heightOffset, 0f);

            if (_titleText != null)
            {
                _titleText.text = $"{_buildingName} (%0)";
            }
            if (_statusText != null)
            {
                _statusText.text = "İşçi bekleniyor...";
            }
            if (_fillBarImage != null)
            {
                _fillBarImage.fillAmount = 0f;
            }
        }

        public void UpdateProgress(float progress, int activeWorkers, int currentHp, int maxHp)
        {
            float pct = Mathf.Clamp01(progress);

            if (_fillBarImage != null)
            {
                _fillBarImage.fillAmount = pct;
            }

            if (_titleText != null)
            {
                int displayPct = Mathf.RoundToInt(pct * 100f);
                _titleText.text = $"{_buildingName} (%{displayPct})";
            }

            if (_statusText != null)
            {
                if (activeWorkers <= 0)
                {
                    _statusText.text = $"İşçi bekleniyor... | {currentHp}/{maxHp} Can";
                }
                else
                {
                    string workerStr = activeWorkers == 1 ? "1 İşçi" : $"{activeWorkers} İşçi";
                    _statusText.text = $"🔨 {workerStr} | {currentHp}/{maxHp} Can";
                }
            }
        }

        public void SetVisible(bool visible)
        {
            if (_canvas != null)
            {
                _canvas.enabled = visible;
            }
            gameObject.SetActive(visible);
        }

        private void BuildWorldSpaceCanvas()
        {
            _canvas = gameObject.GetComponent<Canvas>();
            if (_canvas == null)
            {
                _canvas = gameObject.AddComponent<Canvas>();
            }
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.worldCamera = _mainCamera;

            var scaler = gameObject.GetComponent<CanvasScaler>();
            if (scaler == null)
            {
                scaler = gameObject.AddComponent<CanvasScaler>();
            }
            scaler.dynamicPixelsPerUnit = 10;

            transform.localScale = Vector3.one * canvasScale;
            transform.localPosition = new Vector3(0f, heightOffset, 0f);

            var rectTransform = GetComponent<RectTransform>();
            rectTransform.sizeDelta = new Vector2(240f, 72f);

            // 1. Outer Border Panel (Gold/Bronze frame)
            var borderGo = new GameObject("Panel_Border");
            borderGo.transform.SetParent(transform, false);
            var borderRect = borderGo.AddComponent<RectTransform>();
            borderRect.anchorMin = Vector2.zero;
            borderRect.anchorMax = Vector2.one;
            borderRect.sizeDelta = Vector2.zero;

            var borderImage = borderGo.AddComponent<Image>();
            borderImage.color = new Color(0.78f, 0.62f, 0.28f, 0.95f);

            // 2. Inner Background Panel
            var bgGo = new GameObject("Panel_Background");
            bgGo.transform.SetParent(borderGo.transform, false);
            var bgRect = bgGo.AddComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = new Vector2(2f, 2f);
            bgRect.offsetMax = new Vector2(-2f, -2f);

            var bgImage = bgGo.AddComponent<Image>();
            bgImage.color = new Color(0.05f, 0.07f, 0.10f, 0.95f);

            // 3. Title Text
            var titleGo = new GameObject("Text_Title");
            titleGo.transform.SetParent(bgGo.transform, false);
            var titleRect = titleGo.AddComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 0.58f);
            titleRect.anchorMax = new Vector2(1f, 0.96f);
            titleRect.offsetMin = new Vector2(6f, 0f);
            titleRect.offsetMax = new Vector2(-6f, 0f);

            _titleText = titleGo.AddComponent<Text>();
            _titleText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            _titleText.fontSize = 17;
            _titleText.fontStyle = FontStyle.Bold;
            _titleText.alignment = TextAnchor.MiddleCenter;
            _titleText.color = new Color(1f, 0.94f, 0.65f, 1f);
            _titleText.text = $"{_buildingName} (%0)";

            var titleOutline = titleGo.AddComponent<Outline>();
            titleOutline.effectColor = new Color(0f, 0f, 0f, 0.95f);
            titleOutline.effectDistance = new Vector2(1.2f, -1.2f);

            // 4. Progress Bar Frame & Fill
            var barBgGo = new GameObject("Bar_Background");
            barBgGo.transform.SetParent(bgGo.transform, false);
            var barBgRect = barBgGo.AddComponent<RectTransform>();
            barBgRect.anchorMin = new Vector2(0.04f, 0.35f);
            barBgRect.anchorMax = new Vector2(0.96f, 0.55f);
            barBgRect.offsetMin = Vector2.zero;
            barBgRect.offsetMax = Vector2.zero;

            var barBgImage = barBgGo.AddComponent<Image>();
            barBgImage.color = new Color(0.12f, 0.14f, 0.18f, 1f);

            var fillGo = new GameObject("Bar_Fill");
            fillGo.transform.SetParent(barBgGo.transform, false);
            var fillRect = fillGo.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.sizeDelta = Vector2.zero;

            _fillBarImage = fillGo.AddComponent<Image>();
            _fillBarImage.color = new Color(1.0f, 0.78f, 0.20f, 1f); // RTS Amber / Gold
            _fillBarImage.type = Image.Type.Filled;
            _fillBarImage.fillMethod = Image.FillMethod.Horizontal;
            _fillBarImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            _fillBarImage.fillAmount = 0f;

            // 5. Status Text (Workers + HP)
            var statusGo = new GameObject("Text_Status");
            statusGo.transform.SetParent(bgGo.transform, false);
            var statusRect = statusGo.AddComponent<RectTransform>();
            statusRect.anchorMin = new Vector2(0f, 0.05f);
            statusRect.anchorMax = new Vector2(1f, 0.33f);
            statusRect.offsetMin = new Vector2(6f, 0f);
            statusRect.offsetMax = new Vector2(-6f, 0f);

            _statusText = statusGo.AddComponent<Text>();
            _statusText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            _statusText.fontSize = 13;
            _statusText.fontStyle = FontStyle.Bold;
            _statusText.alignment = TextAnchor.MiddleCenter;
            _statusText.color = new Color(0.92f, 0.96f, 1.0f, 1f);
            _statusText.text = "İşçi bekleniyor...";

            var statusOutline = statusGo.AddComponent<Outline>();
            statusOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            statusOutline.effectDistance = new Vector2(1f, -1f);
        }
    }
}
