using Emberfront.Network.Bootstrap;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Emberfront.UI.Menu
{
    /// <summary>
    /// Main menu (MainMenu.unity, build index 0). The scene holds only a camera and this component; the UI is built
    /// in code like the rest of the HUD. Tek Oyuncu / Oda Kur / Odaya Katıl hand the choice to MatchLaunch, which loads
    /// the match scene and starts the network session there.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        enum Page { Main, Room, Settings }

        RectTransform _mainCard, _roomCard, _settingsCard;
        TextMeshProUGUI _status, _roomTitle, _roomHint;
        TMP_InputField _roomInput;
        Button _roomGo;
        bool _roomHost;
        bool _launching;
        Page _page;
        Sprite _bgSprite, _vignetteSprite;   // fallback procedural sprites if Resources textures missing
        Material _titleMat;

        void OnDestroy()
        {
            if (_titleMat != null) Destroy(_titleMat);
            foreach (var sp in new[] { _bgSprite, _vignetteSprite })
            {
                if (sp == null) continue;
                if (sp.texture != null) Destroy(sp.texture);
                Destroy(sp);
            }
        }

        void Start()
        {
            Time.timeScale = 1f;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            MenuUi.EnsureEventSystem();
            Build();
            Show(Page.Main);

            if (MatchLaunch.TakeError(out var title, out var text))
                SetStatus($"{title}: {text}", true);
        }

        void Build()
        {
            var canvas = MenuUi.CreateCanvas("MainMenuCanvas", 10, transform);
            var root = canvas.transform;

            // background: Thomas Cole - The Course of Empire: Destruction (1836), top-pinned so the statue & shield are never cut off
            var bgTex = Resources.Load<Texture2D>("UI/MainMenuBg");
            if (bgTex != null)
            {
                var bgRt = MenuUi.Rect("Background", root, new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
                MenuUi.Stretch(bgRt);
                bgRt.pivot = new Vector2(0.5f, 1f);
                var raw = bgRt.gameObject.AddComponent<RawImage>();
                raw.texture = bgTex;
                raw.color = Color.white;
                raw.raycastTarget = false;
                var fitter = bgRt.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = bgTex.width / (float)Mathf.Max(1, bgTex.height);
            }
            else
            {
                var bg = MenuUi.FullScreenImage("Background", root, Color.white, false);
                bg.sprite = _bgSprite = MakeGradientSprite();
            }

            // darkened edges/corners vignette over the painting
            var vigTex = Resources.Load<Texture2D>("UI/MenuVignette");
            if (vigTex != null)
            {
                var vigRt = MenuUi.Rect("Vignette", root, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                MenuUi.Stretch(vigRt);
                var rawVig = vigRt.gameObject.AddComponent<RawImage>();
                rawVig.texture = vigTex;
                rawVig.color = Color.white;
                rawVig.raycastTarget = false;
            }
            else
            {
                var vignette = MenuUi.FullScreenImage("Vignette", root, Color.white, false);
                vignette.sprite = _vignetteSprite = MakeVignetteSprite();
            }

            // Left-center open sky pocket (33% from left) so title & menu sit cleanly between the left temple and the mountain/statue
            const float columnAnchorX = 0.33f;

            // title: WAR OF TOYS in our UI crimson red with thick black SDF border + deep drop shadow
            var title = MenuUi.Text(root, "Title", "WAR OF TOYS", 98f, Color.white, TextAlignmentOptions.Center, true);
            title.enableVertexGradient = true;
            title.colorGradient = new VertexGradient(
                new Color(0.86f, 0.19f, 0.16f, 1f), new Color(0.86f, 0.19f, 0.16f, 1f),
                new Color(0.48f, 0.06f, 0.06f, 1f), new Color(0.48f, 0.06f, 0.06f, 1f));
            var trt = title.rectTransform;
            trt.anchorMin = trt.anchorMax = new Vector2(columnAnchorX, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.anchoredPosition = new Vector2(0f, -145f);
            trt.sizeDelta = new Vector2(860f, 132f);
            title.characterSpacing = 7f;
            if (title.fontSharedMaterial != null)
            {
                _titleMat = new Material(title.fontSharedMaterial);
                _titleMat.EnableKeyword("OUTLINE_ON");
                _titleMat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.04f, 0.02f, 0.02f, 1f));
                _titleMat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.24f);
                _titleMat.SetFloat(ShaderUtilities.ID_FaceDilate, 0.08f);
                _titleMat.EnableKeyword("UNDERLAY_ON");
                _titleMat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.88f));
                _titleMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.65f);
                _titleMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.75f);
                _titleMat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.35f);
                _titleMat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.22f);
                title.fontMaterial = _titleMat;
            }

            // main buttons card (directly below WAR OF TOYS in the open sky pocket)
            _mainCard = MenuUi.Card("MainCard", root, new Vector2(440f, 420f), new Vector2(0f, -75f));
            _mainCard.anchorMin = _mainCard.anchorMax = new Vector2(columnAnchorX, 0.5f);
            float y = 152f;
            const float step = 76f;
            var size = new Vector2(340f, 58f);
            MenuUi.Button(_mainCard, "SinglePlayerBtn", "Tek Oyuncu", new Vector2(0f, y), size, OnSinglePlayer, null, 22f); y -= step;
            MenuUi.Button(_mainCard, "HostBtn", "Oda Kur", new Vector2(0f, y), size, () => OpenRoom(true), null, 22f); y -= step;
            MenuUi.Button(_mainCard, "JoinBtn", "Odaya Katıl", new Vector2(0f, y), size, () => OpenRoom(false), null, 22f); y -= step;
            MenuUi.Button(_mainCard, "SettingsBtn", "Ayarlar", new Vector2(0f, y), size, () => Show(Page.Settings), null, 22f); y -= step;
            MenuUi.Button(_mainCard, "QuitBtn", "Çıkış", new Vector2(0f, y), size, MenuUi.Quit, null, 22f);

            // room page (host / join)
            _roomCard = MenuUi.Card("RoomCard", root, new Vector2(560f, 340f), new Vector2(0f, -75f));
            _roomCard.anchorMin = _roomCard.anchorMax = new Vector2(columnAnchorX, 0.5f);
            var header = MenuUi.Header(_roomCard);
            _roomTitle = MenuUi.StretchText(header, "Title", "ODA KUR", 30f, MenuUi.Gold, TextAlignmentOptions.Center, true);
            _roomHint = MenuUi.Text(_roomCard, "Hint", "", 18f, MenuUi.Parchment, TextAlignmentOptions.Center);
            var hrt = _roomHint.rectTransform;
            hrt.anchoredPosition = new Vector2(0f, 62f);
            hrt.sizeDelta = new Vector2(500f, 56f);
            _roomInput = MenuUi.InputField(_roomCard, "RoomInput", new Vector2(0f, 4f), new Vector2(440f, 50f), "Oda adı");
            _roomInput.onSubmit.AddListener(_ => OnRoomGo());
            _roomGo = MenuUi.Button(_roomCard, "GoBtn", "Başlat", new Vector2(-110f, 28f), new Vector2(200f, 52f), OnRoomGo, new Vector2(0.5f, 0f));
            MenuUi.Button(_roomCard, "BackBtn", "Geri", new Vector2(110f, 28f), new Vector2(200f, 52f), () => Show(Page.Main), new Vector2(0.5f, 0f));

            // settings page
            _settingsCard = VolumeSettingsPanel.Build(root, () => Show(Page.Main));
            _settingsCard.anchorMin = _settingsCard.anchorMax = new Vector2(columnAnchorX, 0.5f);
            _settingsCard.anchoredPosition = new Vector2(0f, -75f);

            // status line (connection errors from NetworkBootstrap, "Bağlanılıyor...")
            _status = MenuUi.Text(root, "Status", "", 20f, MenuUi.Parchment, TextAlignmentOptions.Center, true);
            var strt = _status.rectTransform;
            strt.anchorMin = strt.anchorMax = strt.pivot = new Vector2(0.5f, 0f);
            strt.anchoredPosition = new Vector2(0f, 48f);
            strt.sizeDelta = new Vector2(1200f, 60f);
            _status.textWrappingMode = TextWrappingModes.Normal;

        }

        void Update()
        {
            var kb = Keyboard.current;
            bool typing = Emberfront.Gameplay.TextInputFocus.IsTyping;   // read every frame: Esc in a text field only ends the edit
            if (kb != null && kb.escapeKey.wasPressedThisFrame && _page != Page.Main && !_launching && !typing) Show(Page.Main);
        }

        void Show(Page page)
        {
            _page = page;
            _mainCard.gameObject.SetActive(page == Page.Main);
            _roomCard.gameObject.SetActive(page == Page.Room);
            _settingsCard.gameObject.SetActive(page == Page.Settings);
        }

        void OpenRoom(bool host)
        {
            _roomHost = host;
            _roomTitle.text = host ? "ODA KUR" : "ODAYA KATIL";
            _roomHint.text = host
                ? "Bir oda adı yaz ve odayı kur. Rakibin aynı adla katılır."
                : "Ev sahibinin kurduğu odanın adını yaz.";
            MenuUi.SetLabel(_roomGo, host ? "Oda Kur" : "Katıl");
            _roomInput.text = AudioSettingsStore.LoadLastRoom(PlayerPrefsStore.Instance, MatchLaunch.DefaultRoom);
            Show(Page.Room);
            _roomInput.Select();
            _roomInput.ActivateInputField();
        }

        void OnSinglePlayer()
        {
            if (_launching) return;
            _launching = true;
            SetStatus("Harita yükleniyor...", false);
            MatchLaunch.Launch(LaunchMode.SinglePlayer, null);
        }

        void OnRoomGo()
        {
            if (_launching || _page != Page.Room) return;
            string room = MatchLaunch.NormalizeRoom(_roomInput.text);
            AudioSettingsStore.SaveLastRoom(PlayerPrefsStore.Instance, room);
            _launching = true;
            _roomGo.interactable = false;
            SetStatus(_roomHost ? $"Oda kuruluyor: {room}..." : $"Odaya bağlanılıyor: {room}...", false);
            MatchLaunch.Launch(_roomHost ? LaunchMode.Host : LaunchMode.Join, room);
        }

        void SetStatus(string text, bool error)
        {
            if (_status == null) return;
            _status.text = text;
            _status.color = error ? MenuUi.ErrorRed : MenuUi.Parchment;
        }

        static Sprite MakeGradientSprite()
        {
            const int h = 128;
            var tex = new Texture2D(1, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var top = new Color(0.16f, 0.10f, 0.07f, 1f);
            var mid = new Color(0.09f, 0.065f, 0.06f, 1f);
            var bottom = new Color(0.035f, 0.03f, 0.035f, 1f);
            for (int i = 0; i < h; i++)
            {
                float t = i / (float)(h - 1);   // 0 = bottom
                var c = t < 0.55f ? Color.Lerp(bottom, mid, t / 0.55f) : Color.Lerp(mid, top, (t - 0.55f) / 0.45f);
                tex.SetPixel(0, i, c);
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 1, h), new Vector2(0.5f, 0.5f));
        }

        static Sprite MakeVignetteSprite()
        {
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var ember = new Color(1f, 0.52f, 0.18f);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / 0.7071f;
                float dark = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 1f, d)) * 0.7f;
                // a faint ember glow behind the title (smooth falloff, blended under the vignette)
                float gd = Mathf.Sqrt(dx * dx * 0.6f + (dy - 0.26f) * (dy - 0.26f) * 2.2f);
                float glow = Mathf.Pow(Mathf.Clamp01(1f - gd / 0.42f), 2f) * 0.16f;
                // "over" composite: glow first, darkness on top
                float a = dark + glow * (1f - dark);
                var rgb = a > 0.0001f ? ember * (glow * (1f - dark) / a) : Color.black;
                tex.SetPixel(x, y, new Color(rgb.r, rgb.g, rgb.b, a));
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }
    }
}
