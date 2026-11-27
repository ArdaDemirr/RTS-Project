using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Styled uGUI Victory / Defeat / Draw overlay matching Emberfront's dark medieval HUD palette
    /// (ActionPanelDarkColor + warm bronze/gold border + button2 crimson buttons + EmberfrontUI_Roboto SDF).
    /// Replaces MatchController's legacy OnGUI result box.
    /// </summary>
    public class MatchResultOverlayUI : MonoBehaviour
    {
        private GameObject _overlayRoot;
        private TextMeshProUGUI _headlineTxt;
        private Image _accentLine;
        private TextMeshProUGUI _reasonTxt;
        private TextMeshProUGUI _statsTxt;
        private Button _replayBtn;
        private Button _quitBtn;
        private Button _menuBtn;
        private bool _shown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHostFlag()
        {
            MatchController.NativeResultUiHosted = false;
        }

        private void OnEnable()
        {
            MatchController.NativeResultUiHosted = true;
        }

        private void OnDisable()
        {
            MatchController.NativeResultUiHosted = false;
        }

        private void Update()
        {
            var mc = MatchController.Instance;
            bool over = mc != null && mc.IsOver;

            if (over && !_shown)
            {
                ShowResult(mc);
            }
            else if (!over && _shown)
            {
                _shown = false;
                if (_overlayRoot != null) _overlayRoot.SetActive(false);
            }
        }

        private void ShowResult(MatchController mc)
        {
            if (_overlayRoot == null) BuildOverlay();
            _shown = true;

            var local = mc.LocalAtEnd;
            bool isDraw = mc.Winner == PlayerSlot.None;
            bool isVictory = !isDraw && mc.Winner == local;

            string headline = isDraw ? "BERABERE" : isVictory ? "ZAFER" : "YENİLGİ";
            Color accent = isVictory
                ? new Color(1f, 0.85f, 0.34f, 1f)
                : isDraw
                    ? new Color(0.88f, 0.90f, 0.94f, 1f)
                    : new Color(0.92f, 0.30f, 0.28f, 1f);

            _headlineTxt.text = headline;
            _headlineTxt.color = accent;
            if (_accentLine != null) _accentLine.color = accent;

            int me = (int)local;
            int them = 1 - me;
            string reason = mc.EndReason == "opponent_left" ? (isVictory ? "Rakip oyundan ayrıldı" : "Oyundan ayrıldın")
                : mc.EndReason == "surrender" ? (isVictory ? "Rakip teslim oldu" : "Teslim oldun")
                : mc.EndReason == "wonder" ? (isVictory ? "Harikan ayakta kaldı" : "Düşman Harikası ayakta kaldı")
                : mc.EndReason == "town_center_destroyed" ? (isVictory ? "Düşman Ana Bina yıkıldı" : "Ana Binan yıkıldı")
                : "Maç sona erdi";

            _reasonTxt.text = reason;

            int mins = Mathf.FloorToInt(mc.Stats.DurationSeconds / 60f);
            int secs = Mathf.FloorToInt(mc.Stats.DurationSeconds % 60f);
            _statsTxt.text =
                $"<color=#C9B896>Süre:</color>  <b>{mins:00}:{secs:00}</b>\n" +
                $"<color=#C9B896>Üretilen Birim:</color>  <b>{mc.Stats.UnitsProduced[me]}</b>  <color=#8C857A>(düşman {mc.Stats.UnitsProduced[them]})</color>\n" +
                $"<color=#C9B896>Kaybedilen Birim:</color>  <b>{mc.Stats.UnitsLost[me]}</b>  <color=#8C857A>(düşman {mc.Stats.UnitsLost[them]})</color>\n" +
                $"<color=#C9B896>Toplanan Kaynak:</color>  <b>{mc.Stats.ResourcesGathered[me]}</b>";

            bool canReplay = !GameAuthority.IsOnline;
            if (_replayBtn != null)
            {
                // offline: Tekrar Oyna | Ana Menü | Çık ; online: Ana Menü | Çık
                _replayBtn.gameObject.SetActive(canReplay);
                var size = new Vector2(canReplay ? 132f : 174f, 46f);
                ((RectTransform)_replayBtn.transform).sizeDelta = size;
                ((RectTransform)_menuBtn.transform).sizeDelta = size;
                ((RectTransform)_quitBtn.transform).sizeDelta = size;
                ((RectTransform)_replayBtn.transform).anchoredPosition = new Vector2(-142f, 26f);
                ((RectTransform)_menuBtn.transform).anchoredPosition = canReplay ? new Vector2(0f, 26f) : new Vector2(-96f, 26f);
                ((RectTransform)_quitBtn.transform).anchoredPosition = canReplay ? new Vector2(142f, 26f) : new Vector2(96f, 26f);
            }

            _overlayRoot.transform.SetAsLastSibling();
            _overlayRoot.SetActive(true);
        }

        private void BuildOverlay()
        {
            TMP_FontAsset font = HudTypography.DefaultFont;
            Sprite btnSprite = ResolveButtonSprite();

            // Full-screen dim backdrop
            _overlayRoot = new GameObject("MatchResultOverlay", typeof(RectTransform), typeof(Image));
            _overlayRoot.transform.SetParent(transform, false);
            var rootRt = (RectTransform)_overlayRoot.transform;
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            var dimImg = _overlayRoot.GetComponent<Image>();
            dimImg.color = new Color(0.02f, 0.02f, 0.03f, 0.64f);
            dimImg.raycastTarget = true;

            // Main centered dark medieval card
            var card = new GameObject("ResultCard", typeof(RectTransform), typeof(Image), typeof(Outline));
            card.transform.SetParent(_overlayRoot.transform, false);
            var crt = (RectTransform)card.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = new Vector2(460f, 340f);
            card.GetComponent<Image>().color = new Color(TopBarUI.ActionPanelDarkColor.r, TopBarUI.ActionPanelDarkColor.g, TopBarUI.ActionPanelDarkColor.b, 0.98f);
            var outline = card.GetComponent<Outline>();
            outline.effectColor = new Color(0.52f, 0.41f, 0.24f, 0.98f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Top header plate
            var header = new GameObject("Header", typeof(RectTransform), typeof(Image));
            header.transform.SetParent(card.transform, false);
            var hrt = (RectTransform)header.transform;
            hrt.anchorMin = new Vector2(0f, 1f); hrt.anchorMax = new Vector2(1f, 1f); hrt.pivot = new Vector2(0.5f, 1f);
            hrt.anchoredPosition = Vector2.zero; hrt.sizeDelta = new Vector2(0f, 76f);
            header.GetComponent<Image>().color = new Color(0.12f, 0.105f, 0.10f, 0.98f);

            // Headline ("ZAFER" / "YENİLGİ")
            var hlGo = new GameObject("Headline", typeof(RectTransform));
            hlGo.transform.SetParent(header.transform, false);
            var hlrt = (RectTransform)hlGo.transform;
            hlrt.anchorMin = Vector2.zero; hlrt.anchorMax = Vector2.one;
            hlrt.offsetMin = new Vector2(16f, 6f); hlrt.offsetMax = new Vector2(-16f, -6f);
            _headlineTxt = hlGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _headlineTxt.font = font;
            _headlineTxt.fontSize = 36f;
            _headlineTxt.fontStyle = FontStyles.Bold;
            _headlineTxt.alignment = TextAlignmentOptions.Center;
            _headlineTxt.outlineWidth = 0.25f;
            _headlineTxt.outlineColor = new Color32(0, 0, 0, 235);
            _headlineTxt.raycastTarget = false;

            // Colored accent rule under header
            var lineGo = new GameObject("AccentLine", typeof(RectTransform), typeof(Image));
            lineGo.transform.SetParent(card.transform, false);
            var lrt = (RectTransform)lineGo.transform;
            lrt.anchorMin = new Vector2(0f, 1f); lrt.anchorMax = new Vector2(1f, 1f); lrt.pivot = new Vector2(0.5f, 1f);
            lrt.anchoredPosition = new Vector2(0f, -76f); lrt.sizeDelta = new Vector2(-28f, 2f);
            _accentLine = lineGo.GetComponent<Image>();
            _accentLine.raycastTarget = false;

            // Reason subtitle
            var rsnGo = new GameObject("Reason", typeof(RectTransform));
            rsnGo.transform.SetParent(card.transform, false);
            var rrt = (RectTransform)rsnGo.transform;
            rrt.anchorMin = new Vector2(0f, 1f); rrt.anchorMax = new Vector2(1f, 1f); rrt.pivot = new Vector2(0.5f, 1f);
            rrt.anchoredPosition = new Vector2(0f, -88f); rrt.sizeDelta = new Vector2(-36f, 28f);
            _reasonTxt = rsnGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _reasonTxt.font = font;
            _reasonTxt.fontSize = 16f;
            _reasonTxt.fontStyle = FontStyles.Bold;
            _reasonTxt.color = new Color(0.95f, 0.92f, 0.84f, 1f);
            _reasonTxt.alignment = TextAlignmentOptions.Center;
            _reasonTxt.raycastTarget = false;

            // Recessed stats box
            var statsBox = new GameObject("StatsBox", typeof(RectTransform), typeof(Image));
            statsBox.transform.SetParent(card.transform, false);
            var sbrt = (RectTransform)statsBox.transform;
            sbrt.anchorMin = new Vector2(0f, 1f); sbrt.anchorMax = new Vector2(1f, 1f); sbrt.pivot = new Vector2(0.5f, 1f);
            sbrt.anchoredPosition = new Vector2(0f, -124f); sbrt.sizeDelta = new Vector2(-44f, 118f);
            statsBox.GetComponent<Image>().color = new Color(0.055f, 0.052f, 0.06f, 0.95f);

            var stGo = new GameObject("StatsTxt", typeof(RectTransform));
            stGo.transform.SetParent(statsBox.transform, false);
            var strt = (RectTransform)stGo.transform;
            strt.anchorMin = Vector2.zero; strt.anchorMax = Vector2.one;
            strt.offsetMin = new Vector2(16f, 10f); strt.offsetMax = new Vector2(-16f, -10f);
            _statsTxt = stGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _statsTxt.font = font;
            _statsTxt.fontSize = 15f;
            _statsTxt.lineSpacing = 8f;
            _statsTxt.color = new Color(0.95f, 0.94f, 0.90f, 1f);
            _statsTxt.alignment = TextAlignmentOptions.Center;
            _statsTxt.raycastTarget = false;

            // Buttons ("Tekrar Oyna" & "Çık") using our crimson button2 style
            _replayBtn = CreateResultButton(card.transform, "ReplayBtn", "Tekrar Oyna", new Vector2(-96f, 26f), btnSprite, font, OnReplayClicked);
            _quitBtn = CreateResultButton(card.transform, "QuitBtn", "Çık", new Vector2(96f, 26f), btnSprite, font, OnQuitClicked);
            _menuBtn = CreateResultButton(card.transform, "MainMenuBtn", "Ana Menü", new Vector2(0f, 26f), btnSprite, font, OnMainMenuClicked);

            _overlayRoot.SetActive(false);
        }

        private static Button CreateResultButton(Transform parent, string name, string label, Vector2 pos, Sprite sprite, TMP_FontAsset font, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(174f, 46f);

            var img = go.GetComponent<Image>();
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 2.2f;
                img.color = Color.white;
            }
            else
            {
                img.color = new Color(0.55f, 0.14f, 0.14f, 0.96f);
            }

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            var cb = btn.colors;
            cb.normalColor = new Color(1.06f, 0.96f, 0.92f, 1f);
            cb.highlightedColor = new Color(1.26f, 1.14f, 1.08f, 1f);
            cb.pressedColor = new Color(0.78f, 0.70f, 0.68f, 1f);
            cb.selectedColor = cb.normalColor;
            btn.colors = cb;
            btn.onClick.AddListener(onClick);

            var tgo = new GameObject("Txt", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 2f); trt.offsetMax = new Vector2(-8f, -2f);
            var txt = tgo.AddComponent<TextMeshProUGUI>();
            if (font != null) txt.font = font;
            txt.text = label;
            txt.fontSize = 15.5f;
            txt.fontStyle = FontStyles.Bold;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = new Color(1f, 0.96f, 0.88f, 1f);
            txt.outlineWidth = 0.2f;
            txt.outlineColor = new Color32(0, 0, 0, 220);
            txt.raycastTarget = false;

            return btn;
        }

        private static Sprite ResolveButtonSprite()
        {
            var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] != null && sprites[i].name == "button2") return sprites[i];
            }
            return null;
        }

        private static void OnReplayClicked()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        // shuts the network runner down first (if any), then opens the MainMenu scene
        private static void OnMainMenuClicked()
        {
            Time.timeScale = 1f;
            Emberfront.Network.Bootstrap.NetworkBootstrap.ReturnToMainMenu();
        }

        private static void OnQuitClicked()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
