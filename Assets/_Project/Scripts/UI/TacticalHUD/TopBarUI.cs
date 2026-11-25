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

        private void BuildMultiplayerTopButton()
        {
            if (_multiplayerTopBtn != null) return;
            var existing = transform.Find("MultiplayerTopBtn");
            if (existing != null)
            {
                _multiplayerTopBtn = existing.GetComponent<Button>();
                return;
            }

            var go = new GameObject("MultiplayerTopBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
            // Docked right to the left of [AI: K] (which sits at -440, width 96 -> left edge -536)
            rt.anchoredPosition = new Vector2(-544f, 0f);
            rt.sizeDelta = new Vector2(132f, 34f);

            var img = go.GetComponent<Image>();
            var menuBtnTr = transform.Find("MenuBtn");
            var menuImg = menuBtnTr != null ? menuBtnTr.GetComponent<Image>() : null;
            if (menuImg != null && menuImg.sprite != null)
            {
                img.sprite = menuImg.sprite;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1.6f;
                img.color = Color.white;
            }
            else
            {
                img.color = new Color(0.24f, 0.22f, 0.20f, 0.96f);
            }

            _multiplayerTopBtn = go.GetComponent<Button>();
            _multiplayerTopBtn.targetGraphic = img;
            var cb = _multiplayerTopBtn.colors;
            cb.normalColor = new Color(1.10f, 1.02f, 0.96f, 1f);
            cb.highlightedColor = new Color(1.30f, 1.20f, 1.12f, 1f);
            cb.pressedColor = new Color(0.80f, 0.74f, 0.70f, 1f);
            _multiplayerTopBtn.colors = cb;
            _multiplayerTopBtn.onClick.AddListener(LobbyToggleBus.RequestToggle);

            var tgo = new GameObject("Txt", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 2f); trt.offsetMax = new Vector2(-8f, -2f);
            var txt = tgo.AddComponent<TextMeshProUGUI>();
            txt.font = HudTypography.DefaultFont != null ? HudTypography.DefaultFont : (timerText != null ? timerText.font : null);
            txt.fontSize = 13.5f;
            txt.fontStyle = FontStyles.Bold;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = new Color(1f, 0.96f, 0.88f, 1f);
            txt.extraPadding = true;
            txt.raycastTarget = false;
            txt.text = "Çok Oyunculu";

            LobbyToggleBus.TopBarButtonHosted = true;
        }

        private void BuildSurrenderButton()
        {
            var go = new GameObject("SurrenderBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-320f, 0f);
            rt.sizeDelta = new Vector2(114f, 36f);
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
            _surrenderTxt.fontSize = 14f;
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
                CommandBus.Submit(new SurrenderCommand());
            }
            else _surrenderArmedUntil = Time.unscaledTime + 3f;
        }

        private void UpdateSurrenderButton()
        {
            if (_surrenderBtn == null) BuildSurrenderButton();
            if (_multiplayerTopBtn == null) BuildMultiplayerTopButton();
            var m = MatchController.Instance;
            bool over = m != null && m.IsOver;
            if (_surrenderBtn.gameObject.activeSelf == over) _surrenderBtn.gameObject.SetActive(!over);
            if (!over) _surrenderTxt.text = Time.unscaledTime < _surrenderArmedUntil ? "Emin misin?" : "Teslim Ol";
        }

        private void Update()
        {
            UpdateSurrenderButton();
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
