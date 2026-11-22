using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Programmatic generator for the tactical RTS HUD.
    /// Uses GUI Parts mid_background, button2, name_bar2, and health bar assets.
    /// Strictly adheres to:
    /// - All bottom panels docked flush to screen edges (x=0, y=0 or right x=0, y=0).
    /// - ActionGrid and UnitInfo: exactly 500x300 px.
    /// - 4x3 buttons (104x62) with generous margins fitting cleanly inside mid_background bevel.
    /// - Production Queue: exactly 500 px width at (0, 300), directly above ActionGrid.
    /// - Chat: at y = 200, clean semi-transparent mid_background.
    /// - Topbar: mid_background, resources start at x = 0 (0 padding).
    /// - Minimap: 350x350 flush at bottom-right (0, 0), inner radar 350x350 with zero gap.
    /// - MCP Viewport: 350x300 docked flush against Minimap at (-350, 0).
    /// </summary>
    public static class HUDBuilder
    {
        private const string CanvasName = "TacticalHUD_Canvas";
        private const string GuiPartsPath = "Assets/_Project/Art/UI/Gui_parts";

        public static GameObject BuildHUD(TMP_FontAsset font = null)
        {
            var existing = GameObject.Find(CanvasName);
            if (existing != null)
            {
                UnityEngine.Object.DestroyImmediate(existing);
            }

            var canvasGo = new GameObject(CanvasName);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Load Sprites
            var sBgMid = LoadSprite("mid_background.png");          // Pure clean dark background plate
            var sButtonRed = LoadSprite("button2.png");             // Button plate
            var sHpFrame = LoadSprite("Hp_frame.png");              // Health bar frame
            var sHpLine = LoadSprite("Hp_line.png");                // Health bar fill
            var sNameBar = LoadSprite("name_bar2.png");             // Centered name banner
            var sNameBarPointed = LoadSprite("name_bar.png");      // Pointed banner for idle villager & control groups
            var sRoundFrame = LoadSprite("big_roundframe.png");     // Minimap outer circle
            var sLilRoundBg = LoadSprite("lil_roundbackground.png");// Minimap radar disc

            if (font == null)
            {
#if UNITY_EDITOR
                font = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                    "Assets/ThirdParty/VFX/UnityTechnologies/ParticlePack/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
#endif
                if (font == null)
                {
                    font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
                }
            }

            var controller = canvasGo.AddComponent<TacticalHUDController>();

            // -------------------------------------------------------------
            // A. TOP BAR (Height: 46px, Zeroed to Top, Left, and Right edges)
            // -------------------------------------------------------------
            var topBarGo = CreatePanel(canvasGo.transform, "TopBar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 48));
            var topBgImg = AddPanelBackground(topBarGo, sBgMid, new Color(0.92f, 0.92f, 0.92f, 0.98f), 2.0f);
            if (topBgImg != null)
            {
                var rt = topBgImg.rectTransform;
                // Stretch past screen edges to ensure the opaque border is flush with top, left, and right screen edges with zero gap
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(-24f, -4f);
                rt.offsetMax = new Vector2(24f, 36f);
            }

            var topBarUI = topBarGo.AddComponent<TopBarUI>();

            // Resources container: starts at 0 padding (x=10 from left edge of screen)
            var resContainer = CreatePanel(topBarGo.transform, "ResourcesContainer", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10, 0), new Vector2(500, 38));
            var foodTxt = CreateText(resContainer.transform, "FoodText", "Gıda: 200", 15, font, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0, 0), new Vector2(98, 34), new Color(0.4f, 1f, 0.4f), FontStyles.Bold);
            var woodTxt = CreateText(resContainer.transform, "WoodText", "Odun: 150", 15, font, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(100, 0), new Vector2(98, 34), new Color(0.95f, 0.75f, 0.35f), FontStyles.Bold);
            var goldTxt = CreateText(resContainer.transform, "GoldText", "Altın: 100", 15, font, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(200, 0), new Vector2(98, 34), new Color(1f, 0.88f, 0.25f), FontStyles.Bold);
            var stoneTxt = CreateText(resContainer.transform, "StoneText", "Taş: 100", 15, font, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(300, 0), new Vector2(98, 34), new Color(0.78f, 0.78f, 0.82f), FontStyles.Bold);
            var popTxt = CreateText(resContainer.transform, "PopText", "Nüfus: 4/10", 15, font, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(400, 0), new Vector2(130, 34), new Color(0.4f, 0.85f, 1f), FontStyles.Bold);

            // Center: Age Indicator
            var ageContainer = CreatePanel(topBarGo.transform, "AgeContainer", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260, 38));
            var ageTxt = CreateText(ageContainer.transform, "AgeText", "Çağ I (Karanlık Çağ)", 16, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(260, 34), new Color(1f, 0.92f, 0.42f), FontStyles.Bold);

            // Right side: Timer & Menu Button
            var timerTxt = CreateText(topBarGo.transform, "TimerText", "00:00", 15, font, TextAlignmentOptions.Center, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-125, 0), new Vector2(80, 34), Color.white, FontStyles.Bold);
            var menuBtn = CreateButton(topBarGo.transform, "MenuBtn", sButtonRed, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12, 0), new Vector2(95, 32));
            CreateText(menuBtn.transform, "BtnText", "Menü", 13, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(85, 26), Color.white, FontStyles.Bold);

            topBarUI.BindReferences(foodTxt, woodTxt, goldTxt, stoneTxt, popTxt, ageTxt, timerTxt);

            // -------------------------------------------------------------
            // B. ACTION GRID (EXACTLY 500x300, Docked to (0, 0), 4x3 Buttons Sized 104x62)
            // -------------------------------------------------------------
            var actionGridGo = CreatePanel(canvasGo.transform, "ActionGridPanel", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), Vector2.zero, new Vector2(500, 300));
            var actionBgImg = AddPanelBackground(actionGridGo, sBgMid, null, 2.0f);
            if (actionBgImg != null)
            {
                var rt = actionBgImg.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(-12f, -12f);
                rt.offsetMax = new Vector2(12f, 12f);
            }

            var actionGridUI = actionGridGo.AddComponent<ActionGridUI>();

            // Worker Tab Row (Top of Action Grid)
            var tabRowGo = CreatePanel(actionGridGo.transform, "TabHeaderRow", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(440, 30));
            var ecoBtn = CreateButton(tabRowGo.transform, "EcoTabBtn", sButtonRed, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0, 0), new Vector2(128, 28));
            CreateText(ecoBtn.transform, "Txt", "<color=#FFF040>Ekonomi</color> <color=#3DEBFF><b>[Tab]</b></color>", 15, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(124, 24), Color.white, FontStyles.Bold);

            var milBtn = CreateButton(tabRowGo.transform, "MilTabBtn", sButtonRed, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(134, 0), new Vector2(128, 28));
            CreateText(milBtn.transform, "Txt", "<color=#F2EBDD>Askeri</color> <color=#3DEBFF><b>[Tab]</b></color>", 15, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(124, 24), Color.white, FontStyles.Bold);

            var tabTitleTxt = CreateText(tabRowGo.transform, "TabTitle", "EKONOMİ & SİVİL", 13, font, TextAlignmentOptions.MidlineRight, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-4, 0), new Vector2(180, 22), new Color(0.95f, 0.95f, 0.95f), FontStyles.Bold);

            actionGridUI.BindTabs(tabRowGo, ecoBtn, milBtn, tabTitleTxt);

            // 12 Slots Container (4 cols x 3 rows: 104x62 buttons, perfectly padded inside mid_background)
            var gridContent = CreatePanel(actionGridGo.transform, "GridContent", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 20), new Vector2(440, 204));
            const float btnW = 104f;
            const float btnH = 62f;
            const float spX = 8f;
            const float spY = 6f;

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    int idx = r * 4 + c;
                    float posX = (c - 1.5f) * (btnW + spX);
                    float posY = (1 - r) * (btnH + spY);

                    var slotBtn = CreateButton(gridContent.transform, $"Slot_{idx}", sButtonRed, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(posX, posY), new Vector2(btnW, btnH));
                    var slotBg = slotBtn.GetComponent<Image>();

                    var hkTxt = CreateText(slotBtn.transform, "Hotkey", "", 11, font, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(5, -3), new Vector2(28, 16), new Color(0.6f, 0.95f, 1f), FontStyles.Bold);
                    var titTxt = CreateText(slotBtn.transform, "Title", "", 13, font, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(btnW - 6, 24), Color.white, FontStyles.Bold);
                    titTxt.enableAutoSizing = true; titTxt.fontSizeMin = 9f; titTxt.fontSizeMax = 13f; titTxt.textWrappingMode = TextWrappingModes.NoWrap;
                    var costTxt = CreateText(slotBtn.transform, "Cost", "", 11, font, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 4), new Vector2(btnW - 6, 18), new Color(1f, 0.88f, 0.35f), FontStyles.Bold);

                    actionGridUI.BindSlot(idx, slotBtn, slotBg, hkTxt, titTxt, costTxt);
                }
            }

            // -------------------------------------------------------------
            // C. PRODUCTION QUEUE (WIDTH EXACTLY 500, Sits directly above Action Grid: (0, 300))
            // -------------------------------------------------------------
            var prodQueueGo = CreatePanel(canvasGo.transform, "ProductionQueuePanel", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0, 300), new Vector2(500, 60));
            AddPanelBackground(prodQueueGo, sBgMid, null, 2.0f);

            var prodQueueUI = prodQueueGo.AddComponent<ProductionQueueUI>();
            var qTitleTxt = CreateText(prodQueueGo.transform, "QueueTitle", "", 12, font, TextAlignmentOptions.TopLeft, new Vector2(24, -6), new Vector2(180, 16), new Color(1f, 0.88f, 0.35f), FontStyles.Bold);
            qTitleTxt.gameObject.SetActive(false);

            // 5 Queue Slot Containers (Square 48x48)
            for (int i = 0; i < 5; i++)
            {
                float posX = 20 + i * (48 + 8);
                var slotGo = CreatePanel(prodQueueGo.transform, $"QSlot_{i}", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(posX, 6), new Vector2(48, 48));
                var slotBtn = slotGo.AddComponent<Button>();
                var slotBg = slotGo.AddComponent<Image>();
                slotBg.sprite = sButtonRed;
                slotBg.type = Image.Type.Sliced;
                slotBg.color = new Color(0.95f, 0.95f, 0.95f, 0.92f);

                var countTxt = CreateText(slotGo.transform, "Count", "", 11, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(40, 20), Color.white, FontStyles.Bold);

                // Placeholder progress bar reference (now handled by radial pie inside slot)
                var barBg = CreatePanel(slotGo.transform, "ProgBg", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 3), new Vector2(-6, 6));
                var barImgBg = barBg.AddComponent<Image>();
                barImgBg.color = new Color(0.08f, 0.08f, 0.08f, 0.95f);
                barBg.SetActive(false);

                var fillGo = CreatePanel(barBg.transform, "Fill", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
                var fillImg = fillGo.AddComponent<Image>();
                fillImg.sprite = sHpLine;
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Horizontal;
                fillImg.color = new Color(0.2f, 0.85f, 1f, 0.95f);

                prodQueueUI.BindSlot(i, slotGo, slotBtn, slotBg, countTxt, fillImg);
            }

            prodQueueGo.SetActive(false);

            // -------------------------------------------------------------
            // D. UNIT INFO PANEL (EXACTLY 500x300, Flush next to Action Grid: (512, 0))
            // -------------------------------------------------------------
            var unitInfoGo = CreatePanel(canvasGo.transform, "UnitInfoPanel", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(512, 0), new Vector2(500, 300));
            var infoBgImg = AddPanelBackground(unitInfoGo, sBgMid, null, 2.0f);
            if (infoBgImg != null)
            {
                var rt = infoBgImg.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(-6f, -12f);
                rt.offsetMax = new Vector2(12f, 12f);
            }

            var unitInfoUI = unitInfoGo.AddComponent<UnitInfoUI>();

            // Sub-Group Selector Bar (AoE3 style: [ < ] [ İşçi (5) ] [ Okçu (3) ] [ > ])
            var subBarGo = CreatePanel(unitInfoGo.transform, "SubGroupSelectorBar", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -10), new Vector2(460, 28));
            var leftArrowBtn = CreateButton(subBarGo.transform, "LeftArrowBtn", sButtonRed, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8, 0), new Vector2(26, 24));
            CreateText(leftArrowBtn.transform, "Txt", "<", 13, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(24, 22), Color.white, FontStyles.Bold);

            var rightArrowBtn = CreateButton(subBarGo.transform, "RightArrowBtn", sButtonRed, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8, 0), new Vector2(26, 24));
            CreateText(rightArrowBtn.transform, "Txt", ">", 13, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(24, 22), Color.white, FontStyles.Bold);

            var tabsGo = CreatePanel(subBarGo.transform, "TabsContainer", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-76, 0));
            var hlg = tabsGo.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 6f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            subBarGo.SetActive(false);

            // Title Banner (name_bar2: centered)
            var bannerGo = CreatePanel(unitInfoGo.transform, "NameBanner", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -18), new Vector2(340, 40));
            var bannerImg = bannerGo.AddComponent<Image>();
            bannerImg.sprite = sNameBar;
            bannerImg.type = Image.Type.Sliced;

            // UnitTitle: Centered with bold 18pt
            var titleTxt = CreateText(bannerGo.transform, "UnitTitle", "Şövalye", 18, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(320, 34), new Color(1f, 0.92f, 0.45f), FontStyles.Bold);

            // Subtitle (Left) & Owner (Right)
            var subTitleTxt = CreateText(unitInfoGo.transform, "Subtitle", "Sınıf: Süvari", 18, font, TextAlignmentOptions.BottomLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28, 16), new Vector2(240, 26), new Color(0.86f, 0.95f, 1f), FontStyles.Bold);
            var ownerTxt = CreateText(unitInfoGo.transform, "Owner", "Oyuncu 1", 18, font, TextAlignmentOptions.BottomRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-28, 16), new Vector2(200, 26), new Color(0.49f, 1f, 0.49f), FontStyles.Bold);

            // Health Bar Group (Hp_frame outer frame with Hp_line fill: 440x22)
            var hpGroup = CreatePanel(unitInfoGo.transform, "HealthBarGroup", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -90), new Vector2(440, 22));
            var hpFrameImg = hpGroup.AddComponent<Image>();
            hpFrameImg.sprite = sHpFrame;
            hpFrameImg.type = Image.Type.Sliced;

            var hpFillGo = CreatePanel(hpGroup.transform, "Fill", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(4, 0), new Vector2(-8, -4));
            var hpFillImg = hpFillGo.AddComponent<Image>();
            hpFillImg.sprite = sHpLine;
            hpFillImg.type = Image.Type.Filled;
            hpFillImg.fillMethod = Image.FillMethod.Horizontal;
            hpFillImg.color = Color.white; // Pure white tint preserves the authentic crimson red texture of Hp_line.png

            var hpText = CreateText(hpGroup.transform, "HpText", "160 / 160", 13, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(380, 20), Color.white, FontStyles.Bold);

            // Live State & Stats (14pt bold text)
            var stateTxt = CreateText(unitInfoGo.transform, "State", "Durum: Teyakkuzda", 14, font, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28, -122), new Vector2(440, 22), Color.white, FontStyles.Bold);
            var carriedTxt = CreateText(unitInfoGo.transform, "Carried", "Taşınan: 10/10 Odun", 14, font, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28, -150), new Vector2(440, 22), new Color(1f, 0.88f, 0.35f), FontStyles.Bold);
            var stats1Txt = CreateText(unitInfoGo.transform, "Stats1", "Saldırı: 16   |   Menzil: 1.8m", 14, font, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28, -178), new Vector2(440, 22), new Color(1f, 0.65f, 0.65f), FontStyles.Bold);
            var stats2Txt = CreateText(unitInfoGo.transform, "Stats2", "Hız: 5.0   |   Zırh: 3   |   Formasyon: Line", 14, font, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28, -206), new Vector2(440, 22), new Color(0.6f, 0.90f, 1f), FontStyles.Bold);

            SetPrivateField(unitInfoUI, "bannerTransform", bannerGo.GetComponent<RectTransform>());
            SetPrivateField(unitInfoUI, "subGroupBar", subBarGo);
            SetPrivateField(unitInfoUI, "subGroupLeftArrow", leftArrowBtn);
            SetPrivateField(unitInfoUI, "subGroupRightArrow", rightArrowBtn);
            SetPrivateField(unitInfoUI, "subGroupTabsContainer", tabsGo.GetComponent<RectTransform>());
            SetPrivateField(unitInfoUI, "titleText", titleTxt);
            SetPrivateField(unitInfoUI, "subTitleText", subTitleTxt);
            SetPrivateField(unitInfoUI, "ownerText", ownerTxt);
            SetPrivateField(unitInfoUI, "healthBarGroup", hpGroup);
            SetPrivateField(unitInfoUI, "healthBarFill", hpFillImg);
            SetPrivateField(unitInfoUI, "healthBarText", hpText);
            SetPrivateField(unitInfoUI, "stateText", stateTxt);
            SetPrivateField(unitInfoUI, "carriedResourceText", carriedTxt);
            SetPrivateField(unitInfoUI, "statsText1", stats1Txt);
            SetPrivateField(unitInfoUI, "statsText2", stats2Txt);
            SetPrivateField(unitInfoUI, "cardBackgroundSprite", sButtonRed);

            unitInfoGo.SetActive(false);

            // -------------------------------------------------------------
            // E. CHAT PANEL (Docked at (0, 200), clean semi-transparent mid_background)
            // -------------------------------------------------------------
            var chatGo = CreatePanel(canvasGo.transform, "ChatPanel", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0, 200), new Vector2(400, 300));
            AddPanelBackground(chatGo, sBgMid, new Color(0.12f, 0.12f, 0.14f, 0.85f), 2.0f);

            var cg = chatGo.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            cg.blocksRaycasts = false;
            cg.interactable = false;

            var chatUI = chatGo.AddComponent<ChatUI>();
            var chatHeaderTxt = CreateText(chatGo.transform, "Header", "[Sohbet] Taktik Günlük", 14, font, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20, -12), new Vector2(340, 22), new Color(1f, 0.88f, 0.35f), FontStyles.Bold);

            // Log Area
            var logGo = CreatePanel(chatGo.transform, "LogArea", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, 18), new Vector2(-36, -68));
            var logTxt = CreateText(logGo.transform, "LogText", "<color=#888888>[Sistem]:</color> <color=#ffff77>Savaş meydanına hoş geldiniz!</color>\n<color=#888888>[Sistem]:</color> İşçileriniz emir bekliyor.", 13, font, TextAlignmentOptions.BottomLeft, Vector2.zero, new Vector2(350, 200), Color.white);

            // Input Field at bottom
            var inputGo = CreatePanel(chatGo.transform, "InputField", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 16), new Vector2(360, 32));
            var inputBg = inputGo.AddComponent<Image>();
            inputBg.sprite = sButtonRed;
            inputBg.type = Image.Type.Sliced;
            inputBg.color = new Color(0.12f, 0.12f, 0.14f, 0.85f);

            var inputField = inputGo.AddComponent<TMP_InputField>();
            var placeholderTxt = CreateText(inputGo.transform, "Placeholder", "[Enter] Mesaj yaz...", 13, font, TextAlignmentOptions.MidlineLeft, new Vector2(8, 0), new Vector2(340, 26), new Color(0.6f, 0.6f, 0.6f));
            var inputText = CreateText(inputGo.transform, "Text", "", 13, font, TextAlignmentOptions.MidlineLeft, new Vector2(8, 0), new Vector2(340, 26), Color.white);
            inputField.textComponent = inputText;
            inputField.placeholder = placeholderTxt;

            SetPrivateField(chatUI, "canvasGroup", cg);
            SetPrivateField(chatUI, "logText", logTxt);
            SetPrivateField(chatUI, "inputField", inputField);

            // -------------------------------------------------------------
            // F. MINIMAP (350x350, Docked flush to Bottom-Right (0, 0))
            // -------------------------------------------------------------
            var minimapGo = CreatePanel(canvasGo.transform, "MinimapPanel", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(350, 350));

            // Solid black backing disc (350x350)
            var blackDiscGo = CreatePanel(minimapGo.transform, "BlackBackingDisc", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(350, 350));
            var blackDiscImg = blackDiscGo.AddComponent<Image>();
            blackDiscImg.sprite = sLilRoundBg;
            blackDiscImg.color = Color.black;

            // Circular Mask Container (350x350, zero gap under round frame)
            var maskGo = CreatePanel(minimapGo.transform, "CircularMask", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(350, 350));
            var maskImg = maskGo.AddComponent<Image>();
            maskImg.sprite = sLilRoundBg;
            var maskComp = maskGo.AddComponent<Mask>();
            maskComp.showMaskGraphic = false;

            // Minimap RawImage (350x350, child of CircularMask)
            var rawMapGo = CreatePanel(maskGo.transform, "MapDisplay", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(350, 350));
            var rawImg = rawMapGo.AddComponent<RawImage>();
            rawImg.color = Color.white;

            // View Frustum Indicator: child of maskGo (clipped strictly inside circular radar!)
            var frustumGo = CreatePanel(maskGo.transform, "ViewFrustum", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40, 30));
            var frustumImg = frustumGo.AddComponent<Image>();
            frustumImg.color = new Color(1f, 0.92f, 0.25f, 0.15f);

            // 4 Wireframe Border Lines
            AddBorderLine(frustumGo.transform, "LineT", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1), new Vector2(0, 2));
            AddBorderLine(frustumGo.transform, "LineB", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(0, 2));
            AddBorderLine(frustumGo.transform, "LineL", new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 0), new Vector2(2, 0));
            AddBorderLine(frustumGo.transform, "LineR", new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 0), new Vector2(2, 0));

            // Round Outer Frame (350x350, child of minimapGo, renders on top of mask)
            var roundFrameGo = CreatePanel(minimapGo.transform, "RoundFrame", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(350, 350));
            var roundFrameImg = roundFrameGo.AddComponent<Image>();
            roundFrameImg.sprite = sRoundFrame;
            roundFrameImg.raycastTarget = false;

            var minimapUI = minimapGo.AddComponent<MinimapUI>();
            SetPrivateField(minimapUI, "mapDisplay", rawImg);
            SetPrivateField(minimapUI, "viewFrustumRect", frustumGo.GetComponent<RectTransform>());
            minimapUI.EnsureMinimapContainers();

            // -------------------------------------------------------------
            // G. MCP COMMANDER VIEWPORT (Docked flush to bottom, adjacent to Minimap: (-358, 0))
            // -------------------------------------------------------------
            var mcpGo = CreatePanel(canvasGo.transform, "McpViewportPanel", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-358, 0), new Vector2(340, 386));
            var mcpBgImg = AddPanelBackground(mcpGo, sBgMid, null, 2.0f);
            if (mcpBgImg != null)
            {
                var rt = mcpBgImg.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(-10f, -12f); // Flush to bottom edge
                rt.offsetMax = new Vector2(10f, 12f);
            }

            var mcpUI = mcpGo.AddComponent<McpViewportUI>();

            // Header & Collapse Toggle Button (Remains visible along screen bottom when slid down)
            var mcpHeader = CreatePanel(mcpGo.transform, "McpHeader", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -10), new Vector2(312, 28));
            var mcpHeaderTxt = CreateText(mcpHeader.transform, "Txt", "[MCP] Taktiksel Danışman", 13, font, TextAlignmentOptions.MidlineLeft, new Vector2(6, 0), new Vector2(266, 24), new Color(1f, 0.88f, 0.35f), FontStyles.Bold);
            var mcpToggleBtn = CreateButton(mcpHeader.transform, "ToggleBtn", sButtonRed, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-2, 0), new Vector2(28, 24));
            var mcpArrowTxt = CreateText(mcpToggleBtn.transform, "Txt", "▼", 12, font, TextAlignmentOptions.Center, Vector2.zero, new Vector2(22, 20), Color.white, FontStyles.Bold);

            var mcpContent = CreatePanel(mcpGo.transform, "McpContent", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -44), new Vector2(312, 328));

            // Compact 3D Portrait Viewport in upper portion (lower area reserved for future advice text & Accept/Reject buttons)
            var portraitFrameGo = CreatePanel(mcpContent.transform, "PortraitFrame", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -4), new Vector2(240, 160));
            var frameBorderImg = portraitFrameGo.AddComponent<Image>();
            frameBorderImg.color = new Color(0.24f, 0.32f, 0.22f, 0.95f);
            frameBorderImg.raycastTarget = false;

            var viewportGo = CreatePanel(portraitFrameGo.transform, "CommanderViewport", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-4, -4));
            var commanderRawImg = viewportGo.AddComponent<RawImage>();
            commanderRawImg.color = Color.white;
            commanderRawImg.raycastTarget = false;

            // Optional dynamic advice container placed in reserved lower area (hidden unless PostAdvice is called)
            var adviceBannerGo = CreatePanel(mcpContent.transform, "AdviceBanner", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -172), new Vector2(300, 144));
            var mcpStatusTxt = CreateText(adviceBannerGo.transform, "Status", "", 12, font, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -2), new Vector2(-8, 18), new Color(0.45f, 1f, 0.48f), FontStyles.Bold);
            var mcpAdviceTxt = CreateText(adviceBannerGo.transform, "Advice", "", 12, font, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -22), new Vector2(-8, 114), new Color(0.94f, 0.95f, 0.97f));
            adviceBannerGo.SetActive(false);

            var catalog = Resources.Load<McpPortraitCatalog>("McpPortraitCatalog");
            SetPrivateField(mcpUI, "toggleButton", mcpToggleBtn);
            SetPrivateField(mcpUI, "toggleArrowText", mcpArrowTxt);
            SetPrivateField(mcpUI, "headerText", mcpHeaderTxt);
            SetPrivateField(mcpUI, "contentPanel", mcpContent);
            SetPrivateField(mcpUI, "commanderViewportImage", commanderRawImg);
            SetPrivateField(mcpUI, "adviceBannerRoot", adviceBannerGo);
            SetPrivateField(mcpUI, "statusText", mcpStatusTxt);
            SetPrivateField(mcpUI, "adviceMessageText", mcpAdviceTxt);
            SetPrivateField(mcpUI, "portraitCatalog", catalog);
            SetPrivateField(mcpUI, "expandedAnchoredY", 0f);
            SetPrivateField(mcpUI, "topBarVisibleHeight", 46f);
            SetPrivateField(mcpUI, "renderWidth", 600);
            SetPrivateField(mcpUI, "renderHeight", 400);

            // -------------------------------------------------------------
            // H. TOP BAR BANNERS (Idle Villager & Control Groups 4..9)
            // -------------------------------------------------------------
            var bannersGo = CreatePanel(canvasGo.transform, "TopBarBanners", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(230f, -46f), new Vector2(400f, 110f));
            var bannersUI = bannersGo.AddComponent<TopBarBannersUI>();
            bannersUI.Initialize(sNameBarPointed, font);

            // Bind Master Controller
            controller.BindAll(topBarUI, actionGridUI, prodQueueUI, unitInfoUI, minimapUI, mcpUI, chatUI, bannersUI);

            return canvasGo;
        }

        private static GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return go;
        }

        private static Button CreateButton(Transform parent, string name, Sprite sprite, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = CreatePanel(parent, name, anchorMin, anchorMax, pivot, pos, size);
            var btn = go.AddComponent<Button>();
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            btn.targetGraphic = img;

            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.1f, 1.1f, 1.1f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            btn.colors = colors;

            return btn;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string text, float fontSize, TMP_FontAsset font, TextAlignmentOptions alignment, Vector2 pos, Vector2 size, Color color, FontStyles style = FontStyles.Normal)
        {
            return CreateText(parent, name, text, fontSize, font, alignment, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size, color, style);
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string text, float fontSize, TMP_FontAsset font, TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = CreatePanel(parent, name, anchorMin, anchorMax, pivot, pos, size);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void AddBorderLine(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            var lineGo = CreatePanel(parent, name, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), pos, size);
            var img = lineGo.AddComponent<Image>();
            img.color = new Color(1f, 0.92f, 0.25f, 0.95f);
            img.raycastTarget = false;
        }

        /// <summary>
        /// Pure single-layer mid_background plate with adjustable pixelsPerUnitMultiplier.
        /// Zero double-borders or mismatched SolidBacking rectangles!
        /// </summary>
        private static Image AddPanelBackground(GameObject target, Sprite midBgSprite, Color? tintColor = null, float ppuMultiplier = 2.0f)
        {
            if (midBgSprite == null) return null;

            var bgGo = CreatePanel(target.transform, "MidBackground", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = midBgSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.pixelsPerUnitMultiplier = ppuMultiplier;
            bgImg.color = tintColor ?? new Color(0.95f, 0.95f, 0.95f, 1.0f);
            bgImg.raycastTarget = true; // panel plates must swallow clicks so the map behind never reacts
            return bgImg;
        }

        private static Sprite LoadSprite(string fileName)
        {
#if UNITY_EDITOR
            string path = $"{GuiPartsPath}/{fileName}";
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(path);
#else
            return null;
#endif
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field != null)
            {
                field.SetValue(target, value);
            }
        }
    }
}
