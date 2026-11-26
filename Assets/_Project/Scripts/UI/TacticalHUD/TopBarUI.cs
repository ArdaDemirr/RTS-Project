using System;
using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// TopBar across the entire top edge of the screen (expanded downward to 60px for high readability).
    /// Displays: (active workers) [Resource Icon]: amount for Food, Wood, Gold, Stone,
    /// [Population Icon]: pop/cap, Age icon in center, game timer, and menu options.
    /// Leaves WorkerCountersUI below the top bar untouched.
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

        // read-only handles for WorkerCountersUI (badges are placed below the bar)
        public TextMeshProUGUI FoodText => foodText;
        public TextMeshProUGUI WoodText => woodText;
        public TextMeshProUGUI GoldText => goldText;
        public TextMeshProUGUI StoneText => stoneText;
        public TextMeshProUGUI PopulationText => populationText;

        private readonly TextMeshProUGUI[] _workerCountLabels = new TextMeshProUGUI[4];
        private readonly Image[] _resourceIconImages = new Image[4];
        private Image _popIconImage;
        private Image _ageIconImage;
        private bool _iconsBuilt;
        private float _nextWorkerPoll;
        private readonly int[] _cachedWorkerCounts = new int[4];

        public Image AgeIconImage => _ageIconImage;
        public Image GetResourceIconImage(int index) => (index >= 0 && index < 4) ? _resourceIconImages[index] : null;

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
        private Button _multiplayerTopBtn;

        private GameObject _lobbyDropdown;
        private GameObject _lobbyOfflineGroup;
        private GameObject _lobbyOnlineGroup;
        private TMP_InputField _lobbyRoomInput;
        private TextMeshProUGUI _lobbyOnlineInfoTxt;
        private TextMeshProUGUI _lobbyStatusTxt;
        private bool _lobbyOpen;
        private bool? _lastLobbyInSession;

        private Sprite ResolveTopBarButtonSprite()
        {
            var menuBtnTr = transform.Find("MenuBtn");
            var menuImg = menuBtnTr != null ? menuBtnTr.GetComponent<Image>() : null;
            if (menuImg != null && menuImg.sprite != null) return menuImg.sprite;

            var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] != null && sprites[i].name == "button2") return sprites[i];
            }
            return null;
        }

        private static void StyleTopBarButton(Button btn, Image img, TextMeshProUGUI txt, Sprite sprite, Color normalTint, Color highlightTint, Color pressedTint)
        {
            if (img != null)
            {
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
            }

            if (btn != null)
            {
                if (img != null) btn.targetGraphic = img;
                var cb = btn.colors;
                cb.normalColor = normalTint;
                cb.highlightedColor = highlightTint;
                cb.pressedColor = pressedTint;
                cb.selectedColor = normalTint;
                btn.colors = cb;
            }

            if (txt != null)
            {
                if (HudTypography.DefaultFont != null) txt.font = HudTypography.DefaultFont;
                txt.fontSize = 14.5f;
                txt.fontStyle = FontStyles.Bold;
                txt.alignment = TextAlignmentOptions.Center;
                txt.color = new Color(1f, 0.96f, 0.88f, 1f);
                txt.outlineWidth = 0.2f;
                txt.outlineColor = new Color32(0, 0, 0, 220);
                txt.extraPadding = true;
                txt.textWrappingMode = TextWrappingModes.NoWrap;
                txt.raycastTarget = false;
            }
        }

        private void LayoutRightBarControls()
        {
            const float btnH = 44f;
            const float gap = 10f;
            const float rightPad = 12f;

            const float menuW = 104f;
            const float surrenderW = 124f;
            const float mpW = 148f;
            const float timerW = 86f;

            float menuX = -rightPad;
            float surrenderX = menuX - menuW - gap;
            float mpX = surrenderX - surrenderW - gap;
            float timerX = mpX - mpW - 14f;

            Sprite btnSprite = ResolveTopBarButtonSprite();
            Color normalCrimson = new Color(1.06f, 0.96f, 0.92f, 1f);
            Color hiCrimson = new Color(1.26f, 1.14f, 1.08f, 1f);
            Color pressCrimson = new Color(0.78f, 0.70f, 0.68f, 1f);

            // 1. Menü (rightmost)
            var menuTr = transform.Find("MenuBtn");
            if (menuTr != null)
            {
                var mrt = (RectTransform)menuTr;
                mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(1f, 0.5f);
                mrt.anchoredPosition = new Vector2(menuX, 0f);
                mrt.sizeDelta = new Vector2(menuW, btnH);
                var mTxt = menuTr.GetComponentInChildren<TextMeshProUGUI>(true);
                if (mTxt != null)
                {
                    var mtrt = mTxt.rectTransform;
                    mtrt.anchorMin = Vector2.zero; mtrt.anchorMax = Vector2.one;
                    mtrt.offsetMin = new Vector2(6f, 2f); mtrt.offsetMax = new Vector2(-6f, -2f);
                }
                StyleTopBarButton(menuTr.GetComponent<Button>(), menuTr.GetComponent<Image>(), mTxt, btnSprite, normalCrimson, hiCrimson, pressCrimson);
            }

            // 2. Teslim Ol (left of Menü, same UI crimson plate)
            if (_surrenderBtn != null)
            {
                var srt = (RectTransform)_surrenderBtn.transform;
                srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1f, 0.5f);
                srt.anchoredPosition = new Vector2(surrenderX, 0f);
                srt.sizeDelta = new Vector2(surrenderW, btnH);
                StyleTopBarButton(_surrenderBtn, _surrenderBtn.GetComponent<Image>(), _surrenderTxt, btnSprite,
                    new Color(1.12f, 0.88f, 0.86f, 1f), new Color(1.32f, 1.02f, 0.98f, 1f), new Color(0.82f, 0.64f, 0.62f, 1f));
            }

            // 3. Çok Oyunculu (left of Teslim Ol)
            if (_multiplayerTopBtn != null)
            {
                var mprt = (RectTransform)_multiplayerTopBtn.transform;
                mprt.anchorMin = mprt.anchorMax = mprt.pivot = new Vector2(1f, 0.5f);
                mprt.anchoredPosition = new Vector2(mpX, 0f);
                mprt.sizeDelta = new Vector2(mpW, btnH);
                var mpTxt = _multiplayerTopBtn.GetComponentInChildren<TextMeshProUGUI>(true);
                StyleTopBarButton(_multiplayerTopBtn, _multiplayerTopBtn.GetComponent<Image>(), mpTxt, btnSprite, normalCrimson, hiCrimson, pressCrimson);
            }

            // 4. Oynama Süresi (left of Çok Oyunculu)
            if (timerText != null)
            {
                var trt = timerText.rectTransform;
                trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(1f, 0.5f);
                trt.anchoredPosition = new Vector2(timerX, 0f);
                trt.sizeDelta = new Vector2(timerW, 40f);
                timerText.alignment = TextAlignmentOptions.MidlineRight;
                timerText.fontSize = 18f;
                timerText.fontStyle = FontStyles.Bold;
                timerText.outlineWidth = 0.2f;
                timerText.outlineColor = new Color32(0, 0, 0, 220);
                timerText.textWrappingMode = TextWrappingModes.NoWrap;
            }
        }

        private void BuildMultiplayerTopButton()
        {
            if (_multiplayerTopBtn != null) return;
            var existing = transform.Find("MultiplayerTopBtn");
            if (existing != null)
            {
                _multiplayerTopBtn = existing.GetComponent<Button>();
                LayoutRightBarControls();
                return;
            }

            var go = new GameObject("MultiplayerTopBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);

            _multiplayerTopBtn = go.GetComponent<Button>();
            _multiplayerTopBtn.onClick.AddListener(ToggleMultiplayerDropdown);

            var tgo = new GameObject("Txt", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 2f); trt.offsetMax = new Vector2(-8f, -2f);
            var txt = tgo.AddComponent<TextMeshProUGUI>();
            txt.text = "Çok Oyunculu";

            LobbyToggleBus.TopBarButtonHosted = true;
            LobbyToggleBus.NativePanelHosted = true;
            LayoutRightBarControls();
            BuildMultiplayerDropdown();
        }

        private void ToggleMultiplayerDropdown()
        {
            if (_lobbyDropdown == null) BuildMultiplayerDropdown();
            _lobbyOpen = !_lobbyOpen;
            if (_lobbyDropdown != null) _lobbyDropdown.SetActive(_lobbyOpen);
            LobbyToggleBus.RequestToggle();
        }

        private void BuildMultiplayerDropdown()
        {
            if (_lobbyDropdown != null || _multiplayerTopBtn == null) return;

            Sprite btnSprite = ResolveTopBarButtonSprite();
            TMP_FontAsset font = HudTypography.DefaultFont != null ? HudTypography.DefaultFont : (timerText != null ? timerText.font : null);
            Color normalCrimson = new Color(1.06f, 0.96f, 0.92f, 1f);
            Color hiCrimson = new Color(1.26f, 1.14f, 1.08f, 1f);
            Color pressCrimson = new Color(0.78f, 0.70f, 0.68f, 1f);

            // Root panel anchored directly underneath the "Çok Oyunculu" button
            _lobbyDropdown = new GameObject("MultiplayerLobbyDropdown", typeof(RectTransform), typeof(Image), typeof(Outline));
            _lobbyDropdown.transform.SetParent(_multiplayerTopBtn.transform, false);
            var prt = (RectTransform)_lobbyDropdown.transform;
            prt.anchorMin = new Vector2(0.5f, 0f);
            prt.anchorMax = new Vector2(0.5f, 0f);
            prt.pivot = new Vector2(0.5f, 1f);
            prt.anchoredPosition = new Vector2(0f, -10f);
            prt.sizeDelta = new Vector2(320f, 276f);

            var pImg = _lobbyDropdown.GetComponent<Image>();
            pImg.color = new Color(ActionPanelDarkColor.r, ActionPanelDarkColor.g, ActionPanelDarkColor.b, 0.97f);
            pImg.raycastTarget = true;

            var outline = _lobbyDropdown.GetComponent<Outline>();
            outline.effectColor = new Color(0.45f, 0.36f, 0.22f, 0.95f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            // Header bar
            var header = new GameObject("Header", typeof(RectTransform), typeof(Image));
            header.transform.SetParent(_lobbyDropdown.transform, false);
            var hrt = (RectTransform)header.transform;
            hrt.anchorMin = new Vector2(0f, 1f); hrt.anchorMax = new Vector2(1f, 1f);
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.anchoredPosition = Vector2.zero;
            hrt.sizeDelta = new Vector2(0f, 36f);
            header.GetComponent<Image>().color = new Color(0.13f, 0.11f, 0.10f, 0.98f);

            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(header.transform, false);
            var trt = (RectTransform)titleGo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(12f, 0f); trt.offsetMax = new Vector2(-36f, 0f);
            var titleTxt = titleGo.AddComponent<TextMeshProUGUI>();
            if (font != null) titleTxt.font = font;
            titleTxt.text = "Çok Oyunculu Lobi";
            titleTxt.fontSize = 15f;
            titleTxt.fontStyle = FontStyles.Bold;
            titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
            titleTxt.color = new Color(0.96f, 0.84f, 0.48f, 1f);
            titleTxt.raycastTarget = false;

            // Close "X" button
            var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(header.transform, false);
            var crt = (RectTransform)closeGo.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 0.5f);
            crt.anchoredPosition = new Vector2(-6f, 0f);
            crt.sizeDelta = new Vector2(26f, 26f);
            var cTxtGo = new GameObject("Txt", typeof(RectTransform));
            cTxtGo.transform.SetParent(closeGo.transform, false);
            var ctrt = (RectTransform)cTxtGo.transform;
            ctrt.anchorMin = Vector2.zero; ctrt.anchorMax = Vector2.one; ctrt.offsetMin = ctrt.offsetMax = Vector2.zero;
            var cTxt = cTxtGo.AddComponent<TextMeshProUGUI>();
            cTxt.text = "X";
            StyleTopBarButton(closeGo.GetComponent<Button>(), closeGo.GetComponent<Image>(), cTxt, btnSprite, normalCrimson, hiCrimson, pressCrimson);
            cTxt.fontSize = 12f;
            closeGo.GetComponent<Button>().onClick.AddListener(() => { _lobbyOpen = false; _lobbyDropdown.SetActive(false); });

            // Offline group (Room Input + Host + Join)
            _lobbyOfflineGroup = new GameObject("OfflineGroup", typeof(RectTransform));
            _lobbyOfflineGroup.transform.SetParent(_lobbyDropdown.transform, false);
            var offrt = (RectTransform)_lobbyOfflineGroup.transform;
            offrt.anchorMin = new Vector2(0f, 0f); offrt.anchorMax = new Vector2(1f, 1f);
            offrt.offsetMin = new Vector2(14f, 52f); offrt.offsetMax = new Vector2(-14f, -44f);

            var lblGo = new GameObject("RoomLabel", typeof(RectTransform));
            lblGo.transform.SetParent(_lobbyOfflineGroup.transform, false);
            var lrt = (RectTransform)lblGo.transform;
            lrt.anchorMin = new Vector2(0f, 1f); lrt.anchorMax = new Vector2(1f, 1f); lrt.pivot = new Vector2(0.5f, 1f);
            lrt.anchoredPosition = new Vector2(0f, 0f); lrt.sizeDelta = new Vector2(0f, 22f);
            var lblTxt = lblGo.AddComponent<TextMeshProUGUI>();
            if (font != null) lblTxt.font = font;
            lblTxt.text = "Oda / Oturum Adı:";
            lblTxt.fontSize = 13f;
            lblTxt.color = new Color(0.86f, 0.84f, 0.78f, 1f);
            lblTxt.alignment = TextAlignmentOptions.MidlineLeft;
            lblTxt.raycastTarget = false;

            // Input field
            var inGo = new GameObject("RoomInput", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            inGo.transform.SetParent(_lobbyOfflineGroup.transform, false);
            var irt = (RectTransform)inGo.transform;
            irt.anchorMin = new Vector2(0f, 1f); irt.anchorMax = new Vector2(1f, 1f); irt.pivot = new Vector2(0.5f, 1f);
            irt.anchoredPosition = new Vector2(0f, -24f); irt.sizeDelta = new Vector2(0f, 34f);
            var inImg = inGo.GetComponent<Image>();
            inImg.color = new Color(0.14f, 0.13f, 0.15f, 1f);

            var vpGo = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            vpGo.transform.SetParent(inGo.transform, false);
            var vprt = (RectTransform)vpGo.transform;
            vprt.anchorMin = Vector2.zero; vprt.anchorMax = Vector2.one;
            vprt.offsetMin = new Vector2(8f, 4f); vprt.offsetMax = new Vector2(-8f, -4f);

            var inTxtGo = new GameObject("Text", typeof(RectTransform));
            inTxtGo.transform.SetParent(vpGo.transform, false);
            var itrt = (RectTransform)inTxtGo.transform;
            itrt.anchorMin = Vector2.zero; itrt.anchorMax = Vector2.one; itrt.offsetMin = itrt.offsetMax = Vector2.zero;
            var inTxt = inTxtGo.AddComponent<TextMeshProUGUI>();
            if (font != null) inTxt.font = font;
            inTxt.fontSize = 14f;
            inTxt.color = Color.white;
            inTxt.alignment = TextAlignmentOptions.MidlineLeft;

            _lobbyRoomInput = inGo.GetComponent<TMP_InputField>();
            _lobbyRoomInput.textViewport = vprt;
            _lobbyRoomInput.textComponent = inTxt;
            _lobbyRoomInput.characterLimit = 30;
            _lobbyRoomInput.text = LobbyToggleBus.SessionName;

            // Host Button
            CreateLobbyActionButton(_lobbyOfflineGroup.transform, "HostBtn", "Maçı Kur (Oyuncu 1)", -68f, btnSprite, normalCrimson, hiCrimson, pressCrimson,
                () => LobbyToggleBus.RequestHost(_lobbyRoomInput != null ? _lobbyRoomInput.text : LobbyToggleBus.SessionName));

            // Join Button
            CreateLobbyActionButton(_lobbyOfflineGroup.transform, "JoinBtn", "Maça Katıl (Oyuncu 2)", -118f, btnSprite, normalCrimson, hiCrimson, pressCrimson,
                () => LobbyToggleBus.RequestJoin(_lobbyRoomInput != null ? _lobbyRoomInput.text : LobbyToggleBus.SessionName));

            // Online group (Session info + Leave button)
            _lobbyOnlineGroup = new GameObject("OnlineGroup", typeof(RectTransform));
            _lobbyOnlineGroup.transform.SetParent(_lobbyDropdown.transform, false);
            var onrt = (RectTransform)_lobbyOnlineGroup.transform;
            onrt.anchorMin = new Vector2(0f, 0f); onrt.anchorMax = new Vector2(1f, 1f);
            onrt.offsetMin = new Vector2(14f, 52f); onrt.offsetMax = new Vector2(-14f, -44f);

            var infoGo = new GameObject("OnlineInfo", typeof(RectTransform));
            infoGo.transform.SetParent(_lobbyOnlineGroup.transform, false);
            var inr = (RectTransform)infoGo.transform;
            inr.anchorMin = new Vector2(0f, 1f); inr.anchorMax = new Vector2(1f, 1f); inr.pivot = new Vector2(0.5f, 1f);
            inr.anchoredPosition = new Vector2(0f, -4f); inr.sizeDelta = new Vector2(0f, 84f);
            _lobbyOnlineInfoTxt = infoGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _lobbyOnlineInfoTxt.font = font;
            _lobbyOnlineInfoTxt.fontSize = 14f;
            _lobbyOnlineInfoTxt.color = new Color(0.95f, 0.93f, 0.88f, 1f);
            _lobbyOnlineInfoTxt.alignment = TextAlignmentOptions.TopLeft;
            _lobbyOnlineInfoTxt.raycastTarget = false;

            CreateLobbyActionButton(_lobbyOnlineGroup.transform, "LeaveBtn", "Bağlantıyı Kes / Ayrıl", -100f, btnSprite,
                new Color(1.12f, 0.84f, 0.82f, 1f), new Color(1.30f, 0.98f, 0.96f, 1f), new Color(0.80f, 0.60f, 0.58f, 1f),
                LobbyToggleBus.RequestLeave);

            // Status footer box
            var statusBg = new GameObject("StatusBox", typeof(RectTransform), typeof(Image));
            statusBg.transform.SetParent(_lobbyDropdown.transform, false);
            var sbrt = (RectTransform)statusBg.transform;
            sbrt.anchorMin = new Vector2(0f, 0f); sbrt.anchorMax = new Vector2(1f, 0f); sbrt.pivot = new Vector2(0.5f, 0f);
            sbrt.anchoredPosition = new Vector2(0f, 10f); sbrt.sizeDelta = new Vector2(-28f, 36f);
            statusBg.GetComponent<Image>().color = new Color(0.05f, 0.05f, 0.06f, 0.95f);

            var stGo = new GameObject("StatusTxt", typeof(RectTransform));
            stGo.transform.SetParent(statusBg.transform, false);
            var strt = (RectTransform)stGo.transform;
            strt.anchorMin = Vector2.zero; strt.anchorMax = Vector2.one;
            strt.offsetMin = new Vector2(8f, 2f); strt.offsetMax = new Vector2(-8f, -2f);
            _lobbyStatusTxt = stGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _lobbyStatusTxt.font = font;
            _lobbyStatusTxt.fontSize = 12.5f;
            _lobbyStatusTxt.color = new Color(0.85f, 0.82f, 0.72f, 1f);
            _lobbyStatusTxt.alignment = TextAlignmentOptions.MidlineLeft;
            _lobbyStatusTxt.textWrappingMode = TextWrappingModes.Normal;
            _lobbyStatusTxt.raycastTarget = false;

            _lobbyDropdown.SetActive(false);
        }

        private void CreateLobbyActionButton(Transform parent, string name, string label, float yPos, Sprite sprite, Color normal, Color hi, Color press, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, yPos);
            rt.sizeDelta = new Vector2(0f, 42f);

            var tgo = new GameObject("Txt", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 2f); trt.offsetMax = new Vector2(-8f, -2f);
            var txt = tgo.AddComponent<TextMeshProUGUI>();
            txt.text = label;

            var btn = go.GetComponent<Button>();
            StyleTopBarButton(btn, go.GetComponent<Image>(), txt, sprite, normal, hi, press);
            btn.onClick.AddListener(onClick);
        }

        private void UpdateMultiplayerDropdown()
        {
            bool inSession = LobbyToggleBus.IsConnected || LobbyToggleBus.IsConnecting;
            if (_lastLobbyInSession != inSession)
            {
                _lastLobbyInSession = inSession;
                if (inSession && _lobbyOpen)
                {
                    _lobbyOpen = false;
                    if (_lobbyDropdown != null) _lobbyDropdown.SetActive(false);
                }
            }

            if (_lobbyDropdown == null || !_lobbyDropdown.activeSelf) return;

            if (_lobbyOfflineGroup != null && _lobbyOfflineGroup.activeSelf == inSession)
                _lobbyOfflineGroup.SetActive(!inSession);
            if (_lobbyOnlineGroup != null && _lobbyOnlineGroup.activeSelf != inSession)
                _lobbyOnlineGroup.SetActive(inSession);

            if (inSession && _lobbyOnlineInfoTxt != null)
            {
                string role = GameAuthority.IsAuthority ? "Ev Sahibi" : "Katılımcı";
                _lobbyOnlineInfoTxt.text = $"Oda: <b>{LobbyToggleBus.CurrentSessionName}</b>\nRol: <b>{role}</b>\nOyuncu: <b>{GameAuthority.LocalSlot}</b>";
            }

            if (_lobbyStatusTxt != null)
            {
                _lobbyStatusTxt.text = $"Durum: {LobbyToggleBus.StatusMessage}";
            }
        }

        private void BuildSurrenderButton()
        {
            var go = new GameObject("SurrenderBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);
            _surrenderBtn = go.GetComponent<Button>();
            _surrenderBtn.onClick.AddListener(OnSurrenderClicked);

            var tgo = new GameObject("Txt", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f, 2f); trt.offsetMax = new Vector2(-6f, -2f);
            _surrenderTxt = tgo.AddComponent<TextMeshProUGUI>();
            if (timerText != null && timerText.font != null) _surrenderTxt.font = timerText.font;
            _surrenderTxt.text = "Teslim Ol";

            LayoutRightBarControls();
        }

        private void OnSurrenderClicked()
        {
            if (Time.unscaledTime < _surrenderArmedUntil)
            {
                _surrenderArmedUntil = 0f;
                CommandBus.Submit(new SurrenderCommand());
            }
            else _surrenderArmedUntil = Time.unscaledTime + 3f;
        }

        private void UpdateSurrenderButton()
        {
            if (_surrenderBtn == null) BuildSurrenderButton();
            if (_multiplayerTopBtn == null) BuildMultiplayerTopButton();
            if (transform.parent != null && transform.parent.GetComponent<MatchResultOverlayUI>() == null)
            {
                transform.parent.gameObject.AddComponent<MatchResultOverlayUI>();
            }
            var m = MatchController.Instance;
            bool over = m != null && m.IsOver;
            if (_surrenderBtn.gameObject.activeSelf == over) _surrenderBtn.gameObject.SetActive(!over);
            if (!over) _surrenderTxt.text = Time.unscaledTime < _surrenderArmedUntil ? "Emin misin?" : "Teslim Ol";
        }

        private void Update()
        {
            UpdateSurrenderButton();
            UpdateMultiplayerDropdown();
            RefreshIfStale();
            PollWorkerCountsIfNeeded();

            _matchTimer += Time.deltaTime;
            var mc = MatchController.Instance;
            if (mc != null)
            {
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
            _iconsBuilt = false;
            UpdateAll();
        }

        public void BindReferences(
            TextMeshProUGUI food, TextMeshProUGUI wood, TextMeshProUGUI gold, TextMeshProUGUI stone,
            TextMeshProUGUI pop, TextMeshProUGUI age, TextMeshProUGUI timer)
        {
            stoneText = stone;
            BindReferences(food, wood, gold, pop, age, timer);
        }

        public const float ResourceSlotStep = 156f;
        public const float ExpandedBarHeight = 60f;
        public static readonly Color ActionPanelDarkColor = new Color(0.082f, 0.078f, 0.086f, 1.0f);

        private static Texture2D _topCapTex;

        private void OnGUI()
        {
            // Unity Editor fractional DPI scaling (e.g. Canvas.pixelRect=839.75 vs Screen=840) can clip
            // ScreenSpaceOverlay 1-2 physical pixels below the top of the viewport. Seal the top 4px seam.
            if (Event.current.type != EventType.Repaint) return;
            if (_topCapTex == null)
            {
                _topCapTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _topCapTex.SetPixel(0, 0, ActionPanelDarkColor);
                _topCapTex.Apply();
            }
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, 4f), _topCapTex);
        }

        /// <summary>
        /// TASKS 7.19: Anchors TopBar flush to the very top edge (zero gap, full width, preserved 60px height)
        /// and replaces the two-tone sliced strip with the uniform dark panel look of ActionGrid.
        /// </summary>
        public void EnsureUnifiedDarkTopBar()
        {
            var topBarRt = transform as RectTransform;
            if (topBarRt != null)
            {
                topBarRt.anchorMin = new Vector2(0f, 1f);
                topBarRt.anchorMax = new Vector2(1f, 1f);
                topBarRt.pivot = new Vector2(0.5f, 1f);
                topBarRt.anchoredPosition = Vector2.zero;
                topBarRt.sizeDelta = new Vector2(0f, ExpandedBarHeight);
            }

            var bgTr = transform.Find("MidBackground");
            Image bgImg = bgTr != null ? bgTr.GetComponent<Image>() : null;
            if (bgImg == null)
            {
                var bgGo = new GameObject("MidBackground", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(transform, false);
                bgGo.transform.SetAsFirstSibling();
                bgImg = bgGo.GetComponent<Image>();
            }
            var bgRt = bgImg.rectTransform;
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.pivot = new Vector2(0.5f, 0.5f);
            bgRt.offsetMin = new Vector2(-4f, 0f);
            bgRt.offsetMax = new Vector2(4f, 6f);
            bgImg.sprite = null;
            bgImg.type = Image.Type.Simple;
            bgImg.color = ActionPanelDarkColor;
            bgImg.raycastTarget = true;

            var borderTr = transform.Find("TopBarBottomBorder");
            if (borderTr == null)
            {
                var bGo = new GameObject("TopBarBottomBorder", typeof(RectTransform), typeof(Image));
                bGo.transform.SetParent(transform, false);
                var bRt = bGo.GetComponent<RectTransform>();
                bRt.anchorMin = new Vector2(0f, 0f);
                bRt.anchorMax = new Vector2(1f, 0f);
                bRt.pivot = new Vector2(0.5f, 0f);
                bRt.anchoredPosition = Vector2.zero;
                bRt.sizeDelta = new Vector2(0f, 2f);
                var bImg = bGo.GetComponent<Image>();
                bImg.color = new Color(0.28f, 0.24f, 0.18f, 0.92f);
                bImg.raycastTarget = false;
            }
        }

        /// <summary>
        /// Expands the TopBar downward to 60px, ensures StoneText exists, and builds the large readable
        /// inline worker count + 30x30 resource icon + amount layout: (workers) [Icon]: amount
        /// plus the center Age icon.
        /// </summary>
        public void EnsureStoneText()
        {
            EnsureUnifiedDarkTopBar();

            if (goldText == null) return;
            var parent = goldText.transform.parent;
            if (stoneText == null)
            {
                var go = Instantiate(goldText.gameObject, parent, false);
                go.name = "StoneText";
                stoneText = go.GetComponent<TextMeshProUGUI>();
            }

            if (_iconsBuilt && _resourceIconImages[0] != null) return;
            _iconsBuilt = true;

            var parentRt = parent as RectTransform;
            if (parentRt != null)
            {
                parentRt.sizeDelta = new Vector2(Mathf.Max(parentRt.sizeDelta.x, 790f), 46f);
            }

            var font = foodText != null ? foodText.font : goldText.font;
            var resTexts = new[] { foodText, woodText, goldText, stoneText };
            var resTypes = new[] { ResourceType.Food, ResourceType.Wood, ResourceType.Gold, ResourceType.Stone };
            string[] names = { "Food", "Wood", "Gold", "Stone" };

            for (int i = 0; i < 4; i++)
            {
                if (resTexts[i] == null || resTexts[i].transform.parent != parent) continue;
                float slotX = i * ResourceSlotStep;

                // 1. Worker count "(N)" on the left (16.5pt bold)
                var wTr = parent.Find(names[i] + "WorkerCount");
                TextMeshProUGUI wTxt;
                if (wTr == null)
                {
                    var wGo = new GameObject(names[i] + "WorkerCount", typeof(RectTransform));
                    wGo.transform.SetParent(parent, false);
                    wTxt = wGo.AddComponent<TextMeshProUGUI>();
                }
                else
                {
                    wTxt = wTr.GetComponent<TextMeshProUGUI>() ?? wTr.gameObject.AddComponent<TextMeshProUGUI>();
                }
                var wrt = wTxt.rectTransform;
                wrt.anchorMin = wrt.anchorMax = wrt.pivot = new Vector2(0f, 0.5f);
                wrt.anchoredPosition = new Vector2(slotX, 0f);
                wrt.sizeDelta = new Vector2(38f, 40f);
                if (font != null) wTxt.font = font;
                wTxt.fontSize = 16.5f;
                wTxt.fontStyle = FontStyles.Bold;
                wTxt.alignment = TextAlignmentOptions.MidlineRight;
                wTxt.color = new Color(0.98f, 0.96f, 0.85f, 1f);
                wTxt.outlineWidth = 0.2f;
                wTxt.outlineColor = new Color32(0, 0, 0, 220);
                wTxt.raycastTarget = false;
                wTxt.textWrappingMode = TextWrappingModes.NoWrap;
                _workerCountLabels[i] = wTxt;

                // 2. Resource Icon [Img] (30x30)
                var icTr = parent.Find(names[i] + "Icon");
                Image icImg;
                if (icTr == null)
                {
                    var icGo = new GameObject(names[i] + "Icon", typeof(RectTransform), typeof(Image));
                    icGo.transform.SetParent(parent, false);
                    icImg = icGo.GetComponent<Image>();
                }
                else
                {
                    icImg = icTr.GetComponent<Image>() ?? icTr.gameObject.AddComponent<Image>();
                }
                var icRt = icImg.rectTransform;
                icRt.anchorMin = icRt.anchorMax = icRt.pivot = new Vector2(0f, 0.5f);
                icRt.anchoredPosition = new Vector2(slotX + 42f, 0f);
                icRt.sizeDelta = new Vector2(30f, 30f);
                icImg.preserveAspect = true;
                icImg.raycastTarget = true;
                icImg.sprite = UiIconCatalog.GetResource(resTypes[i]);
                icImg.color = Color.white;
                _resourceIconImages[i] = icImg;

                var resTrigger = icImg.GetComponent<StatHoverTrigger>() ?? icImg.gameObject.AddComponent<StatHoverTrigger>();
                string resTitle = resTypes[i] switch
                {
                    ResourceType.Wood => "Odun",
                    ResourceType.Food => "Yiyecek",
                    ResourceType.Gold => "Altın",
                    ResourceType.Stone => "Taş",
                    _ => resTypes[i].ToString()
                };
                string resDesc = resTypes[i] switch
                {
                    ResourceType.Wood => "Bina inşası ve menzilli birimlerin eğitimi için gerekli kaynak stoku. Parantez içi çalışan işçi sayısıdır.",
                    ResourceType.Food => "İşçi, asker eğitimi ve çağ atlamak için gerekli kaynak stoku. Parantez içi çalışan işçi sayısıdır.",
                    ResourceType.Gold => "Gelişmiş teknolojiler ve askeri birlikler için altın madeni stoku. Parantez içi madenci sayısıdır.",
                    ResourceType.Stone => "Kule, sur ve savunma yapıları için taş stoku. Parantez içi taş toplayan işçi sayısıdır.",
                    _ => "Mevcut kaynak stoku."
                };
                resTrigger.SetContent(resTitle, resDesc);

                // 3. Resource Amount ": 200" (17.5pt bold)
                var rt = resTexts[i].rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(slotX + 75f, 0f);
                rt.sizeDelta = new Vector2(78f, 40f);
                resTexts[i].alignment = TextAlignmentOptions.MidlineLeft;
                resTexts[i].fontSize = 17.5f;
                resTexts[i].fontStyle = FontStyles.Bold;
                resTexts[i].outlineWidth = 0.2f;
                resTexts[i].outlineColor = new Color32(0, 0, 0, 220);
                resTexts[i].textWrappingMode = TextWrappingModes.NoWrap;
            }

            // 4. Population Icon (30x30) + ": 15/50" (17.5pt bold)
            if (populationText != null && populationText.transform.parent == parent)
            {
                float popSlotX = 4 * ResourceSlotStep + 6f;
                var pIcTr = parent.Find("PopIcon");
                if (pIcTr == null)
                {
                    var pIcGo = new GameObject("PopIcon", typeof(RectTransform), typeof(Image));
                    pIcGo.transform.SetParent(parent, false);
                    _popIconImage = pIcGo.GetComponent<Image>();
                }
                else
                {
                    _popIconImage = pIcTr.GetComponent<Image>() ?? pIcTr.gameObject.AddComponent<Image>();
                }
                var pIcRt = _popIconImage.rectTransform;
                pIcRt.anchorMin = pIcRt.anchorMax = pIcRt.pivot = new Vector2(0f, 0.5f);
                pIcRt.anchoredPosition = new Vector2(popSlotX, 0f);
                pIcRt.sizeDelta = new Vector2(30f, 30f);
                _popIconImage.preserveAspect = true;
                _popIconImage.raycastTarget = true;
                _popIconImage.sprite = UiIconCatalog.GetPopulation();
                _popIconImage.color = Color.white;
                var popTrigger = _popIconImage.GetComponent<StatHoverTrigger>() ?? _popIconImage.gameObject.AddComponent<StatHoverTrigger>();
                popTrigger.SetContent("Nüfus Kapasitesi", "Mevcut nüfus ve medeniyetin desteklediği toplam sınır. Ev veya Şehir Merkezi yaparak artırılabilir.");

                var prt = populationText.rectTransform;
                prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0f, 0.5f);
                prt.anchoredPosition = new Vector2(popSlotX + 34f, 0f);
                prt.sizeDelta = new Vector2(115f, 40f);
                populationText.alignment = TextAlignmentOptions.MidlineLeft;
                populationText.fontSize = 17.5f;
                populationText.fontStyle = FontStyles.Bold;
                populationText.outlineWidth = 0.2f;
                populationText.outlineColor = new Color32(0, 0, 0, 220);
                populationText.textWrappingMode = TextWrappingModes.NoWrap;
            }

            if (timerText != null)
            {
                timerText.fontSize = 17f;
                timerText.outlineWidth = 0.2f;
                timerText.outlineColor = new Color32(0, 0, 0, 220);
            }

            // 5. Center Age Icon (50x42)
            if (ageText != null)
            {
                var ageParent = ageText.transform.parent;
                var aIcTr = ageParent.Find("AgeIcon");
                if (aIcTr == null)
                {
                    var aIcGo = new GameObject("AgeIcon", typeof(RectTransform), typeof(Image));
                    aIcGo.transform.SetParent(ageParent, false);
                    _ageIconImage = aIcGo.GetComponent<Image>();
                }
                else
                {
                    _ageIconImage = aIcTr.GetComponent<Image>() ?? aIcTr.gameObject.AddComponent<Image>();
                }
                var aIcRt = _ageIconImage.rectTransform;
                aIcRt.anchorMin = aIcRt.anchorMax = aIcRt.pivot = new Vector2(0.5f, 0.5f);
                aIcRt.anchoredPosition = Vector2.zero;
                aIcRt.sizeDelta = new Vector2(52f, 44f);
                _ageIconImage.preserveAspect = true;
                _ageIconImage.raycastTarget = true;
                var ageTrigger = _ageIconImage.GetComponent<StatHoverTrigger>() ?? _ageIconImage.gameObject.AddComponent<StatHoverTrigger>();
                ageTrigger.SetContent("Medeniyet Çağı", "Mevcut teknolojik çağ seviyeniz. Şehir Merkezinden bir sonraki çağa geçiş araştırması yapabilirsiniz.");
            }
        }

        private void PollWorkerCountsIfNeeded()
        {
            if (Time.unscaledTime < _nextWorkerPoll) return;
            _nextWorkerPoll = Time.unscaledTime + 0.25f;

            var wc = GetComponentInChildren<WorkerCountersUI>();
            int f = 0, w = 0, g = 0, s = 0;
            if (wc != null)
            {
                f = wc.GetCount(WorkerJob.Food);
                w = wc.GetCount(WorkerJob.Wood);
                g = wc.GetCount(WorkerJob.Gold);
                s = wc.GetCount(WorkerJob.Stone);
            }
            else
            {
                TallyLiveWorkers(out f, out w, out g, out s);
            }

            if (f != _cachedWorkerCounts[0] || w != _cachedWorkerCounts[1] ||
                g != _cachedWorkerCounts[2] || s != _cachedWorkerCounts[3])
            {
                _cachedWorkerCounts[0] = f;
                _cachedWorkerCounts[1] = w;
                _cachedWorkerCounts[2] = g;
                _cachedWorkerCounts[3] = s;
                UpdateWorkerCountLabels();
            }
        }

        private static void TallyLiveWorkers(out int food, out int wood, out int gold, out int stone)
        {
            food = wood = gold = stone = 0;
            var slot = GameAuthority.LocalSlot;
            var all = Unit.Active;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (u == null || u.IsDead || u.Role != UnitRole.Worker || u.Owner != slot) continue;
                var g = u.GetComponent<Gatherer>();
                WorkerJob job;
                if (g != null && g.enabled)
                {
                    var b = u.GetComponent<WorkerBuilder>();
                    bool busy = b != null && (b.IsActivelyBuilding || b.IsActivelyRepairing || b.State != WorkerBuildState.Idle);
                    var node = g.TargetNode;
                    job = WorkerCounts.FromGatherer(g.State, node != null, node != null ? node.ResourceType : ResourceType.Wood, g.CarriedType, busy);
                }
                else
                {
                    var anim = u.Animator;
                    job = anim != null ? WorkerCounts.FromReplicated(anim.ActivityCode, anim.RemoteSpeed) : WorkerJob.Idle;
                }
                switch (job)
                {
                    case WorkerJob.Food: food++; break;
                    case WorkerJob.Wood: wood++; break;
                    case WorkerJob.Gold: gold++; break;
                    case WorkerJob.Stone: stone++; break;
                }
            }
        }

        private void UpdateWorkerCountLabels()
        {
            for (int i = 0; i < 4; i++)
            {
                if (_workerCountLabels[i] != null)
                {
                    _workerCountLabels[i].text = $"({_cachedWorkerCounts[i]})";
                }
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

            UpdateWorkerCountLabels();

            if (_resourceIconImages[0] != null && _resourceIconImages[0].sprite == null)
            {
                _resourceIconImages[0].sprite = UiIconCatalog.GetResource(ResourceType.Food);
                _resourceIconImages[1].sprite = UiIconCatalog.GetResource(ResourceType.Wood);
                _resourceIconImages[2].sprite = UiIconCatalog.GetResource(ResourceType.Gold);
                _resourceIconImages[3].sprite = UiIconCatalog.GetResource(ResourceType.Stone);
            }
            if (_popIconImage != null && _popIconImage.sprite == null)
            {
                _popIconImage.sprite = UiIconCatalog.GetPopulation();
            }

            if (foodText != null) foodText.text = $"<color=#88ff88>: {p.Resources.Food}</color>";
            if (woodText != null) woodText.text = $"<color=#e5aa66>: {p.Resources.Wood}</color>";
            if (goldText != null) goldText.text = $"<color=#ffdd44>: {p.Resources.Gold}</color>";
            if (stoneText != null) stoneText.text = $"<color=#c8c8d2>: {p.Resources.Stone}</color>";
            if (populationText != null) populationText.text = $"<color=#66ccff>: {p.Population}/{p.PopCap}</color>";

            var ageSprite = UiIconCatalog.GetAge(p.Age);
            if (_ageIconImage != null && ageSprite != null)
            {
                _ageIconImage.gameObject.SetActive(true);
                _ageIconImage.sprite = ageSprite;
                if (ageText != null) ageText.text = "";
            }
            else if (ageText != null)
            {
                if (_ageIconImage != null) _ageIconImage.gameObject.SetActive(false);
                string roman = UiNames.AgeName(p.Age);
                ageText.text = roman;
            }
        }
    }
}
