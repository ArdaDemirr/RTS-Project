using System;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Master coordinator for the tactical RTS HUD.
    /// Governs contextual visibility:
    /// - TopBar & Minimap: Always active.
    /// - ActionGrid: Visible when a unit or building is selected (hidden for resource nodes and empty selection).
    /// - ProductionQueue: Only pops up directly above the action grid when the selected building has active training in queue.
    /// - UnitInfo: Visible when any unit, building, or resource node is selected.
    /// - MCP Viewport & Chat: Contextual / interactive.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)]
    public class TacticalHUDController : MonoBehaviour
    {
        public static TacticalHUDController Instance { get; private set; }

        [Header("Sub-Panels")]
        [SerializeField] private TopBarUI topBar;
        [SerializeField] private ActionGridUI actionGrid;
        [SerializeField] private ProductionQueueUI productionQueue;
        [SerializeField] private UnitInfoUI unitInfo;
        [SerializeField] private MinimapUI minimap;
        [SerializeField] private McpViewportUI mcpViewport;
        [SerializeField] private ChatUI chat;
        [SerializeField] private TopBarBannersUI topBarBanners;

        public TopBarUI TopBar => topBar;
        public ActionGridUI ActionGrid => actionGrid;
        public ProductionQueueUI ProductionQueue => productionQueue;
        public UnitInfoUI UnitInfo => unitInfo;
        public MinimapUI Minimap => minimap;
        public McpViewportUI McpViewport => mcpViewport;
        public ChatUI Chat => chat;
        public TopBarBannersUI TopBarBanners => topBarBanners;

        private Selectable _lastSelectedPrimary;
        private int _lastSelectedCount = -1;
        private string _lastActiveSubGroup = null;
        private ProductionQueue _lastWatchedQueue;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            ApplySuppression(true);

            // Ensure TopBar & Minimap are always visible
            if (topBar != null) topBar.gameObject.SetActive(true);
            if (minimap != null) minimap.gameObject.SetActive(true);
            EnsureTopBarBanners();
            EnsureWonderCountdown();
            HudTypography.ApplyToCanvas(GetComponentInParent<Canvas>());
        }

        private void EnsureWonderCountdown()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            TMPro.TMP_FontAsset font = null;
            if (topBar != null)
            {
                var tmp = topBar.GetComponentInChildren<TMPro.TextMeshProUGUI>();
                if (tmp != null) font = tmp.font;
            }
            WonderCountdownUI.Create(canvas.transform, font); // reuses an existing instance
        }

        private void EnsureTopBarBanners()
        {
            if (topBarBanners == null)
            {
                topBarBanners = GetComponentInChildren<TopBarBannersUI>(true);
            }
            if (topBarBanners == null)
            {
                var bannersGo = new GameObject("TopBarBanners", typeof(RectTransform));
                bannersGo.transform.SetParent(transform, false);
                var rt = bannersGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(230f, -TopBarUI.ExpandedBarHeight);
                rt.sizeDelta = new Vector2(400f, 110f);

                topBarBanners = bannersGo.AddComponent<TopBarBannersUI>();

                // Build-safe: Resources/RuntimeAssetCatalog references Gui_parts/name_bar.png (AssetDatabase is editor only).
                var assetCatalog = Emberfront.Gameplay.RuntimeAssetCatalog.Instance;
                Sprite nameBarSprite = assetCatalog != null ? assetCatalog.nameBarSprite : null;

                TMPro.TMP_FontAsset font = null;
                if (topBar != null)
                {
                    var tmp = topBar.GetComponentInChildren<TMPro.TextMeshProUGUI>();
                    if (tmp != null) font = tmp.font;
                }

                topBarBanners.Initialize(nameBarSprite, font);
            }
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
            ApplySuppression(true);

            var selMgr = GetSelectionManager();
            if (selMgr != null)
            {
                selMgr.OnActiveSubGroupChanged += RefreshHUD;
            }
        }

        private void OnDisable()
        {
            if (Instance == this) ApplySuppression(false);

            var selMgr = GetSelectionManager();
            if (selMgr != null)
            {
                selMgr.OnActiveSubGroupChanged -= RefreshHUD;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                ApplySuppression(false);
            }
        }

        private static void ApplySuppression(bool suppress)
        {
            SelectionManager.SuppressLegacyOnGui = suppress;
            BuildingPlacementManager.SuppressLegacyOnGui = suppress;
            ProductionUI.SuppressLegacyOnGui = suppress;
            ResourceHUD.SuppressLegacyOnGui = suppress;
            MatchController.SuppressLegacyOnGui = suppress;
        }

        private void Start()
        {
            RefreshHUD();
            HudTypography.ApplyToCanvas(GetComponentInParent<Canvas>());
        }

        private SelectionManager GetSelectionManager()
        {
            return SelectionManager.Instance != null ? SelectionManager.Instance : UnityEngine.Object.FindAnyObjectByType<SelectionManager>();
        }

        private void Update()
        {
            var selMgr = GetSelectionManager();
            int currentCount = selMgr != null ? selMgr.SelectedCount : 0;
            Selectable active = (selMgr != null && currentCount > 0) ? (selMgr.ActiveSelectedUnit ?? selMgr.SelectedUnits[0]) : null;
            string activeSubGroup = selMgr != null ? selMgr.ActiveUnitTypeId : null;

            // Check if selection changed (active unit, count of selected units, or active sub-group) or if watched queue status changed
            bool selectionChanged = active != _lastSelectedPrimary || currentCount != _lastSelectedCount || activeSubGroup != _lastActiveSubGroup;
            bool queueStatusChanged = false;

            if (active != null)
            {
                var queue = active.GetComponent<ProductionQueue>();
                if (queue != _lastWatchedQueue)
                {
                    _lastWatchedQueue = queue;
                    queueStatusChanged = true;
                }
                else if (queue != null)
                {
                    bool isTraining = queue.IsTraining;
                    if (productionQueue != null && productionQueue.gameObject.activeSelf != isTraining)
                    {
                        queueStatusChanged = true;
                    }
                }
            }
            else
            {
                if (_lastWatchedQueue != null)
                {
                    _lastWatchedQueue = null;
                    queueStatusChanged = true;
                }
            }

            if (selectionChanged || queueStatusChanged)
            {
                _lastSelectedPrimary = active;
                _lastSelectedCount = currentCount;
                _lastActiveSubGroup = activeSubGroup;
                RefreshHUD();
            }
        }

        public void RefreshHUD()
        {
            var selMgr = GetSelectionManager();
            int currentCount = selMgr != null ? selMgr.SelectedCount : 0;
            Selectable active = (selMgr != null && currentCount > 0) ? (selMgr.ActiveSelectedUnit ?? selMgr.SelectedUnits[0]) : null;

            if (active == null)
            {
                // Nothing selected: Hide ActionGrid, Info, and ProductionQueue
                if (actionGrid != null) actionGrid.gameObject.SetActive(false);
                if (productionQueue != null) productionQueue.gameObject.SetActive(false);
                if (unitInfo != null) unitInfo.ClearTarget();
                return;
            }

            var resNode = active.GetComponent<ResourceNode>();
            var building = active.GetComponent<Building>();
            var unit = active.GetComponent<Unit>();
            var queue = building != null ? building.GetComponent<ProductionQueue>() : null;

            // Determine if the selected target has available actions for the local player
            bool showActions = true;
            if (resNode != null)
            {
                showActions = false;
            }
            else if (unit != null)
            {
                bool isAnimal = unit.Role == UnitRole.Animal || unit.GetComponent<AnimalAI>() != null;
                bool isFriendly = unit.Owner == GameAuthority.LocalSlot;
                if (isAnimal || !isFriendly)
                {
                    showActions = false;
                }
            }
            else if (building != null)
            {
                bool isFriendly = building.Owner == GameAuthority.LocalSlot;
                if (!isFriendly)
                {
                    showActions = false;
                }
            }

            // 1. Info Panel: Always show if anything is selected
            if (unitInfo != null)
            {
                var rt = unitInfo.GetComponent<RectTransform>();
                if (rt != null)
                {
                    // If target has no actions (Resource Node, Animal, Enemy unit/building), dock Info flush to bottom-left (0, 0).
                    // If target has actions (Worker, Military, Friendly Building), place Info flush next to Action Grid (512, 0).
                    rt.anchoredPosition = showActions ? new Vector2(512, 0) : Vector2.zero;
                }
                unitInfo.BindTarget(active);
            }

            // 2. Action Grid: Show only if target has actions for local player
            if (actionGrid != null)
            {
                actionGrid.gameObject.SetActive(showActions);
                if (showActions)
                {
                    actionGrid.Refresh();
                }
            }

            // 3. Production Queue: ONLY show if building is selected AND queue is actively training!
            if (productionQueue != null)
            {
                bool showQueue = building != null && queue != null && queue.IsTraining && showActions;
                productionQueue.gameObject.SetActive(showQueue);
                if (showQueue)
                {
                    productionQueue.BindQueue(queue);
                }
            }
        }

        public void BindAll(TopBarUI tb, ActionGridUI ag, ProductionQueueUI pq, UnitInfoUI ui, MinimapUI mm, McpViewportUI mcp, ChatUI ch, TopBarBannersUI banners = null)
        {
            topBar = tb;
            actionGrid = ag;
            productionQueue = pq;
            unitInfo = ui;
            minimap = mm;
            mcpViewport = mcp;
            chat = ch;
            topBarBanners = banners;
        }
    }
}
