using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Displays medieval banners hanging down from the TopBar for Idle Villagers and Control Groups (4..9).
    /// Uses name_bar.png rotated 90 degrees with the triangular tip pointing downwards.
    /// Leftmost banner: Idle Villager (always visible).
    /// Next banners (4..9): Dynamically packed and visible whenever units are assigned to that group.
    /// Single-click: Selects group / cycles next idle worker and centers camera.
    /// Double-click: Centers camera on group / selects all idle workers.
    /// </summary>
    public class TopBarBannersUI : MonoBehaviour
    {
        public const float BannerWidth = 62f;
        public const float BannerHeight = 128f;
        public const float BannerStride = 68f;

        [Header("Assets")]
        [SerializeField] private Sprite nameBarSprite;
        [SerializeField] private TMP_FontAsset fontAsset;

        private GameObject _workerBannerGo;
        private Image _workerBannerBg;
        private TextMeshProUGUI _workerCountText;

        private readonly GameObject[] _groupBannerGos = new GameObject[6]; // Index 0..5 -> Groups 4..9
        private readonly Image[] _groupBannerBgs = new Image[6];
        private readonly TextMeshProUGUI[] _groupCountTexts = new TextMeshProUGUI[6];

        private readonly float[] _lastClickTimes = new float[7];
        private int _lastIdleCount = -1;
        private readonly int[] _lastGroupCounts = new int[6] { -1, -1, -1, -1, -1, -1 };
        private readonly bool[] _lastGroupSelected = new bool[6];

        public GameObject WorkerBanner
        {
            get
            {
                EnsureBanners();
                return _workerBannerGo;
            }
        }

        public GameObject GetGroupBanner(int groupNum)
        {
            EnsureBanners();
            return (groupNum >= 4 && groupNum <= 9) ? _groupBannerGos[groupNum - 4] : null;
        }

        private SelectionManager _cachedSelMgr;
        private SelectionManager GetSelectionManager()
        {
            if (_cachedSelMgr == null)
            {
                _cachedSelMgr = SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
            }
            return _cachedSelMgr;
        }

        public void Initialize(Sprite bannerSprite, TMP_FontAsset font)
        {
            if (bannerSprite != null) nameBarSprite = bannerSprite;
            if (font != null) fontAsset = font;
            EnsureBanners();
            ApplySpritesAndFonts();
        }

        private static Sprite _fallbackSprite;

        private static Sprite FallbackBannerSprite()
        {
            if (_fallbackSprite != null) return _fallbackSprite;
            const int w = 16, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var gold = new Color(0.78f, 0.62f, 0.25f, 1f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool edge = x < 1 || y < 1 || x >= w - 1 || y >= h - 1;
                    float t = y / (float)(h - 1);
                    tex.SetPixel(x, y, edge ? gold : Color.Lerp(new Color(0.22f, 0.12f, 0.08f, 1f), new Color(0.10f, 0.06f, 0.04f, 1f), 1f - t));
                }
            tex.Apply();
            _fallbackSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return _fallbackSprite;
        }

        private float _lastRefreshTime;
        private const float RefreshInterval = 0.15f;

        private void Awake()
        {
            if (nameBarSprite == null)
            {
                // Build-safe: Resources/RuntimeAssetCatalog references Gui_parts/name_bar.png (AssetDatabase is editor only).
                var assetCatalog = Emberfront.Gameplay.RuntimeAssetCatalog.Instance;
                if (assetCatalog != null) nameBarSprite = assetCatalog.nameBarSprite;
            }
            EnsureBanners();
            ApplySpritesAndFonts();
        }

        public void ApplySpritesAndFonts()
        {
            // Without a sprite the Image tints as a flat WHITE rect: if the catalog is missing, fall back to a generated
            // dark banner with a gold border.
            if (nameBarSprite == null) nameBarSprite = FallbackBannerSprite();
            if (nameBarSprite != null)
            {
                if (_workerBannerBg != null)
                {
                    _workerBannerBg.sprite = nameBarSprite;
                    _workerBannerBg.type = Image.Type.Simple;
                    _workerBannerBg.raycastTarget = true;
                }
                for (int i = 0; i < 6; i++)
                {
                    if (_groupBannerBgs[i] != null)
                    {
                        _groupBannerBgs[i].sprite = nameBarSprite;
                        _groupBannerBgs[i].type = Image.Type.Simple;
                        _groupBannerBgs[i].raycastTarget = true;
                    }
                }
            }

            if (fontAsset != null)
            {
                var allTexts = GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int i = 0; i < allTexts.Length; i++)
                {
                    allTexts[i].font = fontAsset;
                }
            }
        }

        private void OnEnable()
        {
            var selMgr = GetSelectionManager();
            if (selMgr != null)
            {
                selMgr.OnControlGroupsChanged += RefreshAll;
                selMgr.OnIdleWorkersChanged += RefreshAll;
            }
            RefreshAll();
        }

        private void OnDisable()
        {
            var selMgr = GetSelectionManager();
            if (selMgr != null)
            {
                selMgr.OnControlGroupsChanged -= RefreshAll;
                selMgr.OnIdleWorkersChanged -= RefreshAll;
            }
        }

        private void Start()
        {
            EnsureBanners();
            RefreshAll();
        }

        private void Update()
        {
            if (Time.unscaledTime - _lastRefreshTime >= RefreshInterval)
            {
                _lastRefreshTime = Time.unscaledTime;
                RefreshAll();
            }
        }

        public void EnsureBanners()
        {
            if (_workerBannerGo == null)
            {
                var existingWorker = transform.Find("Slot_Worker");
                if (existingWorker != null)
                {
                    _workerBannerGo = existingWorker.gameObject;
                    var bg = _workerBannerGo.transform.Find("BannerBg");
                    if (bg != null) _workerBannerBg = bg.GetComponent<Image>();
                    var cnt = _workerBannerGo.transform.Find("Content/CountText");
                    if (cnt != null) _workerCountText = cnt.GetComponent<TextMeshProUGUI>();
                    var sub = _workerBannerGo.transform.Find("Content/SubText")?.GetComponent<TextMeshProUGUI>();
                    if (sub != null) sub.text = "Boşta [0]";
                }
                else
                {
                    var rt = GetComponent<RectTransform>();
                    if (rt == null) rt = gameObject.AddComponent<RectTransform>();

                    _workerBannerGo = CreateBannerSlot(0, "Slot_Worker", out _workerBannerBg, out var workerContent);
                    CreateBannerText(workerContent, "LabelText", "İŞÇİ", 13f, FontStyles.Bold, new Vector2(0f, -20f), new Color(1f, 0.90f, 0.42f));
                    _workerCountText = CreateBannerText(workerContent, "CountText", "0", 26f, FontStyles.Bold, new Vector2(0f, -52f), Color.white);
                    CreateBannerText(workerContent, "SubText", "Boşta [0]", 12.5f, FontStyles.Bold, new Vector2(0f, -86f), new Color(0.94f, 0.92f, 0.88f));
                }
            }

            for (int i = 0; i < 6; i++)
            {
                if (_groupBannerGos[i] == null)
                {
                    int groupNum = 4 + i;
                    var gTr = transform.Find($"Slot_Group{groupNum}");
                    if (gTr != null)
                    {
                        _groupBannerGos[i] = gTr.gameObject;
                        var gBg = gTr.Find("BannerBg");
                        if (gBg != null) _groupBannerBgs[i] = gBg.GetComponent<Image>();
                        var gCnt = gTr.Find("Content/CountText");
                        if (gCnt != null) _groupCountTexts[i] = gCnt.GetComponent<TextMeshProUGUI>();
                    }
                    else
                    {
                        _groupBannerGos[i] = CreateBannerSlot(i + 1, $"Slot_Group{groupNum}", out _groupBannerBgs[i], out var gContent);
                        CreateBannerText(gContent, "GroupLabel", "GRUP", 12.5f, FontStyles.Bold, new Vector2(0f, -20f), new Color(0.96f, 0.86f, 0.48f));
                        CreateBannerText(gContent, "NumText", groupNum.ToString(), 26f, FontStyles.Bold, new Vector2(0f, -52f), Color.white);
                        _groupCountTexts[i] = CreateBannerText(gContent, "CountText", "(0)", 14f, FontStyles.Bold, new Vector2(0f, -86f), new Color(1f, 0.90f, 0.42f));
                        _groupBannerGos[i].SetActive(false); // Initially hidden until units are assigned
                    }
                }
            }

            ApplyBannerDimensionsAndTypography();
            WireBannerButtons();
        }

        public void ApplyBannerDimensionsAndTypography()
        {
            // Hang flush directly beneath the 60px TopBar bottom border (never overlapping TopBar)
            if (transform is RectTransform containerRt)
            {
                containerRt.anchorMin = new Vector2(0f, 1f);
                containerRt.anchorMax = new Vector2(0f, 1f);
                containerRt.pivot = new Vector2(0f, 1f);
                containerRt.anchoredPosition = new Vector2(containerRt.anchoredPosition.x, -TopBarUI.ExpandedBarHeight);
            }

            if (_workerBannerGo != null)
            {
                ResizeBannerSlot(_workerBannerGo, 0);
                StyleBannerLabel(_workerBannerGo.transform.Find("Content/LabelText"), 13f, FontStyles.Bold, new Vector2(0f, -20f), new Color(1f, 0.90f, 0.42f), 24f);
                StyleBannerLabel(_workerBannerGo.transform.Find("Content/CountText"), 26f, FontStyles.Bold, new Vector2(0f, -52f), null, 34f);
                StyleBannerLabel(_workerBannerGo.transform.Find("Content/SubText"), 12.5f, FontStyles.Bold, new Vector2(0f, -86f), new Color(0.94f, 0.92f, 0.88f), 24f);
            }

            for (int i = 0; i < 6; i++)
            {
                var go = _groupBannerGos[i];
                if (go == null) continue;
                ResizeBannerSlot(go, i + 1);
                StyleBannerLabel(go.transform.Find("Content/GroupLabel"), 12.5f, FontStyles.Bold, new Vector2(0f, -20f), new Color(0.96f, 0.86f, 0.48f), 24f);
                StyleBannerLabel(go.transform.Find("Content/NumText"), 26f, FontStyles.Bold, new Vector2(0f, -52f), Color.white, 34f);
                StyleBannerLabel(go.transform.Find("Content/CountText"), 14f, FontStyles.Bold, new Vector2(0f, -86f), new Color(1f, 0.90f, 0.42f), 24f);
            }
        }

        private static void ResizeBannerSlot(GameObject slotGo, int defaultSlotIndex)
        {
            if (slotGo == null) return;
            var sRt = slotGo.transform as RectTransform;
            if (sRt != null)
            {
                sRt.sizeDelta = new Vector2(BannerWidth, BannerHeight);
                if (defaultSlotIndex == 0)
                {
                    sRt.anchoredPosition = new Vector2(0f, 0f);
                }
            }

            var bgRt = slotGo.transform.Find("BannerBg") as RectTransform;
            if (bgRt != null)
            {
                bgRt.sizeDelta = new Vector2(BannerHeight, BannerWidth);
                bgRt.anchoredPosition = Vector2.zero;
                bgRt.localEulerAngles = new Vector3(0f, 0f, -90f);
            }
        }

        private static void StyleBannerLabel(Transform labelTr, float fontSize, FontStyles style, Vector2 anchoredPos, Color? color, float height)
        {
            if (labelTr == null) return;
            var rt = labelTr as RectTransform;
            if (rt != null)
            {
                rt.sizeDelta = new Vector2(BannerWidth - 4f, height);
                rt.anchoredPosition = anchoredPos;
            }

            var tmp = labelTr.GetComponent<TextMeshProUGUI>();
            if (tmp != null)
            {
                tmp.fontSize = fontSize;
                tmp.fontStyle = style;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Overflow;
                if (color.HasValue) tmp.color = color.Value;
            }
        }

        private void WireBannerButtons()
        {
            if (_workerBannerGo != null)
            {
                var wBtn = _workerBannerGo.GetComponent<Button>();
                if (wBtn == null) wBtn = _workerBannerGo.AddComponent<Button>();
                wBtn.onClick.RemoveAllListeners();
                wBtn.onClick.AddListener(OnWorkerBannerClicked);
                if (_workerBannerBg != null)
                {
                    _workerBannerBg.raycastTarget = true;
                    wBtn.targetGraphic = _workerBannerBg;
                }
            }

            for (int i = 0; i < 6; i++)
            {
                int groupNum = 4 + i;
                int capturedIndex = i;
                int capturedGroup = groupNum;
                if (_groupBannerGos[i] != null)
                {
                    var gBtn = _groupBannerGos[i].GetComponent<Button>();
                    if (gBtn == null) gBtn = _groupBannerGos[i].AddComponent<Button>();
                    gBtn.onClick.RemoveAllListeners();
                    gBtn.onClick.AddListener(() => OnGroupBannerClicked(capturedIndex, capturedGroup));

                    if (_groupBannerBgs[i] != null)
                    {
                        _groupBannerBgs[i].raycastTarget = true;
                        gBtn.targetGraphic = _groupBannerBgs[i];
                    }

                    var ptr = _groupBannerGos[i].GetComponent<BannerSlotPointerHandler>();
                    if (ptr == null) ptr = _groupBannerGos[i].AddComponent<BannerSlotPointerHandler>();
                    ptr.OnLeftClick = () => OnGroupBannerClicked(capturedIndex, capturedGroup);
                    ptr.OnRightClick = () => OnGroupBannerRightClicked(capturedGroup);
                }
            }
        }

        private GameObject CreateBannerSlot(int slotIndex, string name, out Image bgImage, out Transform contentTr)
        {
            var slotGo = new GameObject(name, typeof(RectTransform), typeof(Button));
            slotGo.transform.SetParent(transform, false);

            var sRt = (RectTransform)slotGo.transform;
            sRt.anchorMin = new Vector2(0f, 1f);
            sRt.anchorMax = new Vector2(0f, 1f);
            sRt.pivot = new Vector2(0f, 1f);
            sRt.sizeDelta = new Vector2(BannerWidth, BannerHeight);
            sRt.anchoredPosition = new Vector2(slotIndex * BannerStride, 0f);

            // Banner Background: name_bar.png rotated 90 degrees (-90 around Z) so pointed triangular notch points down
            var bgGo = new GameObject("BannerBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(slotGo.transform, false);

            var bgRt = (RectTransform)bgGo.transform;
            bgRt.anchorMin = new Vector2(0.5f, 0.5f);
            bgRt.anchorMax = new Vector2(0.5f, 0.5f);
            bgRt.pivot = new Vector2(0.5f, 0.5f);
            bgRt.sizeDelta = new Vector2(BannerHeight, BannerWidth);
            bgRt.anchoredPosition = Vector2.zero; // Perfectly centered inside slotGo
            bgRt.localEulerAngles = new Vector3(0f, 0f, -90f);

            bgImage = bgGo.GetComponent<Image>();
            if (nameBarSprite != null)
            {
                bgImage.sprite = nameBarSprite;
                bgImage.type = Image.Type.Simple;
            }
            bgImage.color = new Color(0.85f, 0.85f, 0.85f, 0.95f);
            bgImage.raycastTarget = true;

            var btn = slotGo.GetComponent<Button>();
            btn.targetGraphic = bgImage;

            // Content container: unrotated so labels/numbers are perfectly upright
            var cGo = new GameObject("Content", typeof(RectTransform));
            cGo.transform.SetParent(slotGo.transform, false);
            var cRt = (RectTransform)cGo.transform;
            cRt.anchorMin = Vector2.zero;
            cRt.anchorMax = Vector2.one;
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;
            cRt.localEulerAngles = Vector3.zero;

            contentTr = cGo.transform;
            return slotGo;
        }

        private TextMeshProUGUI CreateBannerText(Transform parent, string name, string text, float fontSize, FontStyles style, Vector2 anchoredPos, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(BannerWidth - 4f, 26f);
            rt.anchoredPosition = anchoredPos;

            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (fontAsset != null) tmp.font = fontAsset;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.text = text;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        public void RefreshAll()
        {
            EnsureBanners();

            var selMgr = GetSelectionManager();
            if (selMgr == null) return;

            // 1. Idle Worker Banner (Always Slot 0 at x = 0)
            int idleCount = selMgr.GetIdleWorkerCount();
            if (idleCount != _lastIdleCount)
            {
                _lastIdleCount = idleCount;
                if (_workerCountText != null)
                {
                    _workerCountText.text = idleCount.ToString();
                    _workerCountText.color = idleCount > 0 ? new Color(1f, 0.9f, 0.35f) : new Color(0.6f, 0.6f, 0.6f);
                }
                if (_workerBannerBg != null)
                {
                    _workerBannerBg.color = idleCount > 0 ? new Color(1f, 1f, 1f, 1f) : new Color(0.65f, 0.65f, 0.65f, 0.75f);
                }
            }

            // 2. Control Groups 4..9: Pack active groups consecutively to the right of Slot 0
            int activeSlot = 1;
            for (int i = 0; i < 6; i++)
            {
                int groupNum = 4 + i;
                int count = selMgr.GetControlGroupCount(groupNum);

                if (count > 0)
                {
                    if (_groupBannerGos[i] != null)
                    {
                        if (!_groupBannerGos[i].activeSelf)
                        {
                            _groupBannerGos[i].SetActive(true);
                        }

                        // Align consecutively to the right of idle worker
                        var sRt = (RectTransform)_groupBannerGos[i].transform;
                        Vector2 targetPos = new Vector2(activeSlot * BannerStride, 0f);
                        if (sRt.anchoredPosition != targetPos)
                        {
                            sRt.anchoredPosition = targetPos;
                        }
                        activeSlot++;
                    }

                    if (count != _lastGroupCounts[i])
                    {
                        _lastGroupCounts[i] = count;
                        if (_groupCountTexts[i] != null)
                        {
                            _groupCountTexts[i].text = $"({count})";
                        }
                    }

                    // Highlight if currently selected
                    bool isSelected = IsGroupCurrentlySelected(selMgr, groupNum);
                    if (isSelected != _lastGroupSelected[i])
                    {
                        _lastGroupSelected[i] = isSelected;
                        if (_groupBannerBgs[i] != null)
                        {
                            _groupBannerBgs[i].color = isSelected ? new Color(1f, 0.92f, 0.45f, 1f) : new Color(0.85f, 0.85f, 0.85f, 0.95f);
                        }
                    }
                }
                else
                {
                    _lastGroupCounts[i] = 0;
                    _lastGroupSelected[i] = false;
                    if (_groupBannerGos[i] != null && _groupBannerGos[i].activeSelf)
                    {
                        _groupBannerGos[i].SetActive(false);
                    }
                }
            }
        }

        private bool IsGroupCurrentlySelected(SelectionManager selMgr, int groupNum)
        {
            var groupUnits = selMgr.GetControlGroup(groupNum);
            if (groupUnits.Count == 0 || selMgr.SelectedCount != groupUnits.Count) return false;

            var selUnits = selMgr.SelectedUnits;
            for (int i = 0; i < groupUnits.Count; i++)
            {
                var target = groupUnits[i];
                bool found = false;
                for (int j = 0; j < selUnits.Count; j++)
                {
                    if (selUnits[j] == target)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found) return false;
            }
            return true;
        }

        private void OnWorkerBannerClicked()
        {
            var selMgr = GetSelectionManager();
            if (selMgr == null) return;

            float now = Time.unscaledTime;
            if (now - _lastClickTimes[0] < 0.35f)
            {
                selMgr.SelectAllIdleWorkers();
            }
            else
            {
                selMgr.SelectNextIdleWorker();
            }
            _lastClickTimes[0] = now;
        }

        private void OnGroupBannerClicked(int slotIndex, int groupNum)
        {
            var selMgr = GetSelectionManager();
            if (selMgr == null) return;

            float now = Time.unscaledTime;
            bool isAlreadySelected = selMgr.IsGroupCurrentlySelected(groupNum);
            if (isAlreadySelected || (now - _lastClickTimes[slotIndex + 1] < 0.50f))
            {
                selMgr.FocusCameraOnGroup(groupNum);
            }
            else
            {
                selMgr.SelectControlGroup(groupNum);
            }
            _lastClickTimes[slotIndex + 1] = now;
        }

        private void OnGroupBannerRightClicked(int groupNum)
        {
            var selMgr = GetSelectionManager();
            if (selMgr == null) return;
            selMgr.ClearControlGroup(groupNum);
        }
    }

    public class BannerSlotPointerHandler : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
    {
        public System.Action OnLeftClick;
        public System.Action OnRightClick;

        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Left)
            {
                OnLeftClick?.Invoke();
            }
            else if (eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Right)
            {
                OnRightClick?.Invoke();
            }
        }
    }
}
