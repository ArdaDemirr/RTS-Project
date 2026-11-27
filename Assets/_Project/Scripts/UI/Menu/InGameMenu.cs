using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.Network.Bootstrap;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Emberfront.UI.Menu
{
    /// <summary>
    /// In-match Esc menu: Devam / Ayarlar / Teslim Ol / Ana Menüye Dön / Oyundan Çık. Added to every match scene at
    /// load time (no scene edit). Single player pauses (timeScale 0) while it is open; online play never pauses.
    /// Esc only opens it when nothing else used that Esc press (build placement, wall drag, mosque targeting, text input).
    /// The top bar's "Menü" button opens it too.
    /// </summary>
    public class InGameMenu : MonoBehaviour
    {
        enum Page { Closed, Main, Settings, ConfirmSurrender, ConfirmLeave }

        static InGameMenu s_instance;
        public static bool IsOpen => s_instance != null && s_instance._page != Page.Closed;

        Canvas _canvas;
        GameObject _root;
        RectTransform _mainCard, _settingsCard, _confirmCard;
        TextMeshProUGUI _confirmTitle, _confirmText;
        Button _confirmYes, _surrenderBtn;
        Page _page = Page.Closed;
        bool _pausedByMenu;
        float _timeScaleBefore = 1f;
        bool _escBusyLastFrame;
        Button _topBarMenuBtn;
        GameObject _mpTopBtn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Install(SceneManager.GetActiveScene());
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) Install(scene);
        }

        static void Install(Scene scene)
        {
            if (MatchLaunch.IsMenuScene(scene) || s_instance != null) return;
            if (FindAnyObjectByType<Terrain>() == null) return;   // match scenes only (same rule as MatchSystemsBootstrap)
            new GameObject("[InGameMenu]").AddComponent<InGameMenu>();   // scene object: dies with the match scene
        }

        void Awake()
        {
            s_instance = this;
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
            if (_pausedByMenu) Time.timeScale = 1f;
        }

        // ------------------------------------------------------------------ input

        void Update()
        {
            HookTopBar();

            var kb = Keyboard.current;
            bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
            var mc = MatchController.Instance;

            // the result screen owns the end of the match
            if (mc != null && mc.IsOver)
            {
                if (_page != Page.Closed) Close();
                _escBusyLastFrame = false;
                return;
            }

            if (esc) OnEscape();
        }

        void OnEscape()
        {
            if (_page == Page.Main) Close();
            else if (_page != Page.Closed) Show(Page.Main);
            else if (!_escBusyLastFrame && !EscBusyNow()) Open();
        }

        void LateUpdate()
        {
            // what was active at the end of this frame: an Esc next frame belongs to it (handlers may run before us)
            _escBusyLastFrame = EscBusyNow();
        }

        static bool EscBusyNow()
        {
            var bpm = BuildingPlacementManager.Instance;
            if (bpm != null && (bpm.IsPlacing || bpm.IsDraggingWall)) return true;
            if (MosqueHealService.IsTargetingActive) return true;
            var es = EventSystem.current;
            var sel = es != null ? es.currentSelectedGameObject : null;
            if (sel != null)
            {
                var tmp = sel.GetComponent<TMP_InputField>();
                if (tmp != null && tmp.isFocused) return true;
                var legacy = sel.GetComponent<InputField>();
                if (legacy != null && legacy.isFocused) return true;
            }
            return false;
        }

        // The HUD's "Menü" button had no action: it now opens this menu. Launched from the main menu, the old
        // "Çok Oyunculu" lobby button is hidden (the lobby lives in the main menu).
        void HookTopBar()
        {
            if (_topBarMenuBtn == null)
            {
                var go = GameObject.Find("MenuBtn");
                var b = go != null ? go.GetComponent<Button>() : null;
                if (b != null)
                {
                    _topBarMenuBtn = b;
                    b.onClick.AddListener(Toggle);
                }
            }
            if (MatchLaunch.FromMenu)
            {
                if (_mpTopBtn == null) _mpTopBtn = GameObject.Find("MultiplayerTopBtn");
                if (_mpTopBtn != null && _mpTopBtn.activeSelf) _mpTopBtn.SetActive(false);
            }
        }

        void Toggle()
        {
            var mc = MatchController.Instance;
            if (mc != null && mc.IsOver) return;
            if (_page == Page.Closed) Open(); else Close();
        }

        // ------------------------------------------------------------------ pages

        void Open()
        {
            if (_root == null) Build();
            if (!GameAuthority.IsOnline && Time.timeScale > 0f)
            {
                _timeScaleBefore = Time.timeScale;
                Time.timeScale = 0f;
                _pausedByMenu = true;
            }
            Show(Page.Main);
        }

        void Close()
        {
            _page = Page.Closed;
            if (_root != null) _root.SetActive(false);
            Unpause();
        }

        void Unpause()
        {
            if (!_pausedByMenu) return;
            _pausedByMenu = false;
            var mc = MatchController.Instance;
            if (mc == null || !mc.IsOver) Time.timeScale = _timeScaleBefore > 0f ? _timeScaleBefore : 1f;
        }

        void Show(Page page)
        {
            _page = page;
            _root.SetActive(true);
            _mainCard.gameObject.SetActive(page == Page.Main);
            _settingsCard.gameObject.SetActive(page == Page.Settings);
            bool confirm = page == Page.ConfirmSurrender || page == Page.ConfirmLeave;
            _confirmCard.gameObject.SetActive(confirm);
            if (page == Page.Main && _surrenderBtn != null) _surrenderBtn.interactable = GameServices.Commands != null;
            if (page == Page.ConfirmSurrender)
            {
                _confirmTitle.text = "TESLİM OL";
                _confirmText.text = "Teslim olursan maçı kaybedersin. Emin misin?";
                MenuUi.SetLabel(_confirmYes, "Teslim Ol");
            }
            else if (page == Page.ConfirmLeave)
            {
                _confirmTitle.text = "ANA MENÜ";
                _confirmText.text = GameAuthority.IsOnline
                    ? "Maçtan ayrılırsan bağlantı kapanır ve rakip maçı kazanır. Emin misin?"
                    : "Maçtan çıkıp ana menüye dönülsün mü? İlerleme kaydedilmez.";
                MenuUi.SetLabel(_confirmYes, "Ayrıl");
            }
        }

        void Build()
        {
            MenuUi.EnsureEventSystem();
            _canvas = MenuUi.CreateCanvas("InGameMenuCanvas", 400, transform);
            _root = MenuUi.FullScreenImage("Dim", _canvas.transform, new Color(0.02f, 0.02f, 0.03f, 0.6f), true).gameObject;

            _mainCard = MenuUi.Card("MenuCard", _root.transform, new Vector2(400f, 440f));
            var header = MenuUi.Header(_mainCard);
            MenuUi.StretchText(header, "Title", "MENÜ", 30f, MenuUi.Gold, TextAlignmentOptions.Center, true);
            float y = 104f;
            const float step = 68f;
            var size = new Vector2(300f, 54f);
            MenuUi.Button(_mainCard, "ResumeBtn", "Devam", new Vector2(0f, y), size, Close); y -= step;
            MenuUi.Button(_mainCard, "SettingsBtn", "Ayarlar", new Vector2(0f, y), size, () => Show(Page.Settings)); y -= step;
            _surrenderBtn = MenuUi.Button(_mainCard, "SurrenderBtn", "Teslim Ol", new Vector2(0f, y), size, () => Show(Page.ConfirmSurrender)); y -= step;
            MenuUi.Button(_mainCard, "MainMenuBtn", "Ana Menüye Dön", new Vector2(0f, y), size, () => Show(Page.ConfirmLeave)); y -= step;
            MenuUi.Button(_mainCard, "QuitBtn", "Oyundan Çık", new Vector2(0f, y), size, MenuUi.Quit);

            _settingsCard = VolumeSettingsPanel.Build(_root.transform, () => Show(Page.Main));

            _confirmCard = MenuUi.Card("ConfirmCard", _root.transform, new Vector2(500f, 260f));
            var ch = MenuUi.Header(_confirmCard);
            _confirmTitle = MenuUi.StretchText(ch, "Title", "", 28f, MenuUi.Gold, TextAlignmentOptions.Center, true);
            _confirmText = MenuUi.Text(_confirmCard, "Body", "", 19f, MenuUi.Parchment, TextAlignmentOptions.Center);
            _confirmText.rectTransform.anchoredPosition = new Vector2(0f, 14f);
            _confirmText.rectTransform.sizeDelta = new Vector2(440f, 80f);
            _confirmText.textWrappingMode = TextWrappingModes.Normal;
            _confirmYes = MenuUi.Button(_confirmCard, "YesBtn", "Evet", new Vector2(-104f, 24f), new Vector2(188f, 50f), OnConfirm, new Vector2(0.5f, 0f));
            MenuUi.Button(_confirmCard, "NoBtn", "Vazgeç", new Vector2(104f, 24f), new Vector2(188f, 50f), () => Show(Page.Main), new Vector2(0.5f, 0f));

            _root.SetActive(false);
        }

        void OnConfirm()
        {
            if (_page == Page.ConfirmSurrender)
            {
                Close();   // unpause first: the result screen takes over and freezes the match itself
                CommandBus.Submit(new SurrenderCommand());   // same path as the top bar's Teslim Ol
            }
            else if (_page == Page.ConfirmLeave)
            {
                _page = Page.Closed;
                _pausedByMenu = false;
                Time.timeScale = 1f;
                MatchLaunch.ReturnToMenu();   // shuts the runner down first, then loads MainMenu
            }
        }
    }
}
