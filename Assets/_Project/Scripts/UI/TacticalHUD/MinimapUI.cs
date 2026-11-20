using System;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Circular RTS radar minimap framed with GUI Parts big_roundframe.
    /// Employs a dedicated top-down orthographic camera rendering to a RenderTexture with full Fog of War.
    /// Supports:
    /// - Left-click/drag: camera panning
    /// - Right-click: destination movement orders for selected units
    /// - Tactical unit blips: friendly (green), selected (bright white), enemies (red), buildings (cyan/gold)
    /// - Tactical path lines: draws current position -> destination for moving selected units
    /// </summary>
    [ExecuteAlways]
    public class MinimapUI : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        [Header("Minimap Setup")]
        [SerializeField] private RawImage mapDisplay;
        [SerializeField] private RectTransform viewFrustumRect;
        [SerializeField] private Vector2 mapMin = new Vector2(0f, 0f);
        [SerializeField] private Vector2 mapMax = new Vector2(384f, 384f);
        [Tooltip("Play mode: seconds between minimap camera renders (it is disabled in between). Fog refreshes every 0.25 s; blips/paths stay per-frame UI.")]
        [SerializeField] private float renderInterval = 0.25f;

        [Header("Player & Entity Colors")]
        [SerializeField] private Color p1Color = new Color(0.18f, 0.58f, 1.0f, 1.0f); // Toy Soldier Blue (P1)
        [SerializeField] private Color p2Color = new Color(0.95f, 0.22f, 0.22f, 1.0f); // Toy Soldier Red (P2)
        [SerializeField] private Color selectedColor = Color.white; // Gleaming white for all selected entities
        [SerializeField] private Color goldColor = new Color(1.0f, 0.88f, 0.15f, 1.0f); // Yellow for Gold nodes
        [SerializeField] private Color stoneColor = new Color(0.72f, 0.72f, 0.78f, 1.0f); // Light grey for Stone nodes
        [SerializeField] private Color woodColor = new Color(0.12f, 0.45f, 0.15f, 1.0f); // Dark Green for Trees
        [SerializeField] private Color animalColor = new Color(0.45f, 0.26f, 0.12f, 1.0f); // Dark Brown for Animal Herds
        [SerializeField] private Color berryColor = new Color(0.85f, 0.35f, 0.20f, 1.0f); // Warm Red-Orange for Berry Bushes

        public Color P1Color { get => p1Color; set => p1Color = value; }
        public Color P2Color { get => p2Color; set => p2Color = value; }
        public Color SelectedColor { get => selectedColor; set => selectedColor = value; }
        public Color GoldColor { get => goldColor; set => goldColor = value; }
        public Color WoodColor { get => woodColor; set => woodColor = value; }
        public Color AnimalColor { get => animalColor; set => animalColor = value; }
        public Color BerryColor { get => berryColor; set => berryColor = value; }

        public Color GetPlayerColor(PlayerSlot slot)
        {
            switch (slot)
            {
                case PlayerSlot.P1: return p1Color;
                case PlayerSlot.P2: return p2Color;
                default: return new Color(0.75f, 0.75f, 0.75f, 1f);
            }
        }

        // What the radar shows: ground terrain, fog overlay (on Ground), units, buildings, resources; room and table on Default are culled
        static readonly string[] MinimapLayers = { "Ground", "Unit", "Building", "ResourceNode", "MinimapOnly" };
        private float _nextRenderTime;

        public static MinimapUI Instance { get; private set; }

        private Camera _minimapCamera;
        private RenderTexture _minimapTexture;
        private RectTransform _rectTransform;

        private RectTransform _pathsContainer;
        private RectTransform _blipsContainer;
        private RectTransform _pingsContainer;

        private readonly List<Image> _blipPool = new List<Image>();
        private int _activeBlipCount = 0;

        private readonly List<Image> _linePool = new List<Image>();
        private int _activeLineCount = 0;
        private Image _destinationMarker;

        public class PingItem
        {
            public GameObject Root;
            public RectTransform RootRect;
            public Image CenterDot;
            public Image[] Rings = new Image[3];
            public Vector3 WorldPos;
            public float StartTime;
            public float Duration = 2.2f;
            public bool IsActive;
        }

        private readonly List<PingItem> _pingPool = new List<PingItem>();
        private readonly List<PingItem> _activePings = new List<PingItem>();

        public IReadOnlyList<PingItem> ActivePings => _activePings;

        private static Sprite _ringSprite;
        private static Sprite _dotSprite;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            _rectTransform = GetComponent<RectTransform>();
            EnsureMinimapCamera();
            EnsureMinimapContainers();
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
            EnsureMinimapCamera();
            EnsureMinimapContainers();
            TacticalAlertService.OnAlertTriggered += HandleTacticalAlert;
        }

        private void OnDisable()
        {
            TacticalAlertService.OnAlertTriggered -= HandleTacticalAlert;
        }

        private void HandleTacticalAlert(Vector3 worldPos, AlertType type)
        {
            TriggerAttackPing(worldPos);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _blipPool.Clear();
            _linePool.Clear();
            _pingPool.Clear();
            _activePings.Clear();
            if (_minimapTexture != null)
            {
                // unbind first: releasing a render texture that is still a camera's active target logs an error on scene reload
                if (_minimapCamera != null && _minimapCamera.targetTexture == _minimapTexture) _minimapCamera.targetTexture = null;
                if (mapDisplay != null && mapDisplay.texture == _minimapTexture) mapDisplay.texture = null;
                _minimapTexture.Release();
                DestroyImmediate(_minimapTexture);
            }
            if (_minimapCamera != null && Application.isPlaying)
            {
                DestroyImmediate(_minimapCamera.gameObject);
            }
        }

        private float _nextBlipUpdateTime;

        private void Update()
        {
            if (_minimapCamera == null)
            {
                EnsureMinimapCamera();
            }

            UpdateFrustumIndicator();

            if (Application.isPlaying)
            {
                UpdateRenderSchedule();
                EnsureMinimapContainers();

                if (Time.unscaledTime >= _nextBlipUpdateTime)
                {
                    _nextBlipUpdateTime = Time.unscaledTime + 0.04f; // 25 Hz minimap refresh
                    UpdateBlips();
                    UpdatePathLines();
                }
            }

            UpdatePings();
        }

        // Perf (childroom profiling: every-frame minimap render cost ~5 ms GPU): the camera is enabled for exactly one
        // frame per renderInterval; the render texture keeps the last image in between.
        private void UpdateRenderSchedule()
        {
            if (_minimapCamera == null) return;
            if (Time.unscaledTime >= _nextRenderTime)
            {
                _nextRenderTime = Time.unscaledTime + Mathf.Max(0.02f, renderInterval);
                _minimapCamera.enabled = true;    // renders at the end of this frame
            }
            else if (_minimapCamera.enabled)
            {
                _minimapCamera.enabled = false;
            }
        }

        public void EnsureMinimapCamera()
        {
            var camGo = GameObject.Find("Minimap_Camera");
            if (camGo == null)
            {
                camGo = new GameObject("Minimap_Camera");
            }

            _minimapCamera = camGo.GetComponent<Camera>();
            if (_minimapCamera == null)
            {
                _minimapCamera = camGo.AddComponent<Camera>();
            }

            float centerX = (mapMin.x + mapMax.x) * 0.5f;
            float centerZ = (mapMin.y + mapMax.y) * 0.5f;
            float sizeX = mapMax.x - mapMin.x;
            float sizeZ = mapMax.y - mapMin.y;

            camGo.transform.position = new Vector3(centerX, 250f, centerZ);
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            _minimapCamera.orthographic = true;
            // Inscribe the 384x384 square map inside the circular radar:
            // Radius from center to diagonal corner = sqrt(sizeX^2 + sizeZ^2) * 0.5f = ~271.5f.
            float fitOrthoSize = Mathf.Sqrt(sizeX * sizeX + sizeZ * sizeZ) * 0.5f;
            _minimapCamera.orthographicSize = Mathf.Ceil(fitOrthoSize);
            _minimapCamera.nearClipPlane = 1f;
            _minimapCamera.farClipPlane = 500f;
            _minimapCamera.clearFlags = CameraClearFlags.SolidColor;
            _minimapCamera.backgroundColor = new Color(0.02f, 0.03f, 0.04f, 1f);

            // Terrain, fog overlay (Default), table border, units, buildings, resources; no projectiles/ghosts/UI/water
            int mask = LayerMask.GetMask(MinimapLayers);
            _minimapCamera.cullingMask = mask != 0 ? mask : -1;
            DisableUrpShadows(_minimapCamera);

            // 512x512 Render Texture
            if (_minimapTexture == null)
            {
                _minimapTexture = new RenderTexture(512, 512, 16, RenderTextureFormat.ARGB32);
                _minimapTexture.name = "RT_Minimap";
            }

            _minimapCamera.targetTexture = _minimapTexture;

            if (mapDisplay != null)
            {
                mapDisplay.texture = _minimapTexture;
            }
        }

        // UI has no URP assembly reference (same reflection approach as McpViewportUI): shadows are invisible at radar scale
        private static void DisableUrpShadows(Camera cam)
        {
            var urpDataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (urpDataType == null) return;
            var data = cam.GetComponent(urpDataType);
            if (data == null) data = cam.gameObject.AddComponent(urpDataType);
            var prop = urpDataType.GetProperty("renderShadows");
            if (prop != null && prop.CanWrite) prop.SetValue(data, false, null);
        }

        private Camera _mainCam;
        private bool _containersInitialized;

        public void EnsureMinimapContainers()
        {
            if (_containersInitialized && _pathsContainer != null && _blipsContainer != null && _pingsContainer != null) return;
            Transform maskTrans = mapDisplay != null ? mapDisplay.transform.parent : transform;
            if (_pathsContainer == null && maskTrans != null)
            {
                var p = maskTrans.Find("PathsContainer");
                if (p == null)
                {
                    var go = new GameObject("PathsContainer", typeof(RectTransform), typeof(Canvas));
                    go.transform.SetParent(maskTrans, false);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = mapDisplay != null ? mapDisplay.rectTransform.sizeDelta : new Vector2(350, 350);
                    rt.anchoredPosition = Vector2.zero;
                    _pathsContainer = rt;
                }
                else
                {
                    _pathsContainer = p.GetComponent<RectTransform>();
                    if (_pathsContainer.GetComponent<Canvas>() == null) _pathsContainer.gameObject.AddComponent<Canvas>();
                }
            }

            if (_blipsContainer == null && maskTrans != null)
            {
                var b = maskTrans.Find("BlipsContainer");
                if (b == null)
                {
                    var go = new GameObject("BlipsContainer", typeof(RectTransform), typeof(Canvas));
                    go.transform.SetParent(maskTrans, false);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = mapDisplay != null ? mapDisplay.rectTransform.sizeDelta : new Vector2(350, 350);
                    rt.anchoredPosition = Vector2.zero;
                    _blipsContainer = rt;
                }
                else
                {
                    _blipsContainer = b.GetComponent<RectTransform>();
                    if (_blipsContainer.GetComponent<Canvas>() == null) _blipsContainer.gameObject.AddComponent<Canvas>();
                }
            }

            if (_pingsContainer == null && maskTrans != null)
            {
                var p = maskTrans.Find("PingsContainer");
                if (p == null)
                {
                    var go = new GameObject("PingsContainer", typeof(RectTransform), typeof(Canvas));
                    go.transform.SetParent(maskTrans, false);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = mapDisplay != null ? mapDisplay.rectTransform.sizeDelta : new Vector2(350, 350);
                    rt.anchoredPosition = Vector2.zero;
                    _pingsContainer = rt;
                }
                else
                {
                    _pingsContainer = p.GetComponent<RectTransform>();
                    if (_pingsContainer.GetComponent<Canvas>() == null) _pingsContainer.gameObject.AddComponent<Canvas>();
                }
            }

            if (mapDisplay != null) mapDisplay.transform.SetAsFirstSibling();
            if (_pathsContainer != null) _pathsContainer.SetSiblingIndex(1);
            if (_blipsContainer != null) _blipsContainer.SetSiblingIndex(2);
            if (_pingsContainer != null) _pingsContainer.SetSiblingIndex(3);
            if (viewFrustumRect != null) viewFrustumRect.SetAsLastSibling();
            _containersInitialized = true;
        }

        private void GetWorldBounds(out float worldMinX, out float worldMaxX, out float worldMinZ, out float worldMaxZ)
        {
            float centerX = (mapMin.x + mapMax.x) * 0.5f;
            float centerZ = (mapMin.y + mapMax.y) * 0.5f;
            float camRadius = _minimapCamera != null ? _minimapCamera.orthographicSize : (Mathf.Max(mapMax.x - mapMin.x, mapMax.y - mapMin.y) * 0.7071f);
            worldMinX = centerX - camRadius;
            worldMaxX = centerX + camRadius;
            worldMinZ = centerZ - camRadius;
            worldMaxZ = centerZ + camRadius;
        }

        public Vector2 WorldToMinimapLocal(Vector3 worldPos)
        {
            if (mapDisplay == null) return Vector2.zero;
            GetWorldBounds(out float worldMinX, out float worldMaxX, out float worldMinZ, out float worldMaxZ);
            float normX = Mathf.InverseLerp(worldMinX, worldMaxX, worldPos.x);
            float normY = Mathf.InverseLerp(worldMinZ, worldMaxZ, worldPos.z);
            Rect rect = mapDisplay.rectTransform.rect;
            float localX = Mathf.Lerp(rect.xMin, rect.xMax, normX);
            float localY = Mathf.Lerp(rect.yMin, rect.yMax, normY);
            return new Vector2(localX, localY);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                PanCameraToMinimapPoint(eventData);
            }
            else if (eventData.button == PointerEventData.InputButton.Right)
            {
                IssueDestinationOrderFromMinimap(eventData);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                PanCameraToMinimapPoint(eventData);
            }
            else if (eventData.button == PointerEventData.InputButton.Right)
            {
                IssueDestinationOrderFromMinimap(eventData);
            }
        }

        private void PanCameraToMinimapPoint(PointerEventData eventData)
        {
            if (mapDisplay == null) return;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                mapDisplay.rectTransform,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPoint);

            Rect rect = mapDisplay.rectTransform.rect;
            float normX = Mathf.Clamp01((localPoint.x - rect.xMin) / rect.width);
            float normY = Mathf.Clamp01((localPoint.y - rect.yMin) / rect.height);

            GetWorldBounds(out float worldMinX, out float worldMaxX, out float worldMinZ, out float worldMaxZ);
            float worldX = Mathf.Lerp(worldMinX, worldMaxX, normX);
            float worldZ = Mathf.Lerp(worldMinZ, worldMaxZ, normY);

            worldX = Mathf.Clamp(worldX, 35f, 349f);
            worldZ = Mathf.Clamp(worldZ, 18f, 336f);

            var camCtrl = FindAnyObjectByType<RTSCameraController>();
            if (camCtrl != null)
            {
                camCtrl.SetPositionInstant(new Vector3(worldX, camCtrl.transform.position.y, worldZ));
            }
        }

        private void IssueDestinationOrderFromMinimap(PointerEventData eventData)
        {
            if (mapDisplay == null) return;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                mapDisplay.rectTransform,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPoint);

            Rect rect = mapDisplay.rectTransform.rect;
            float normX = Mathf.Clamp01((localPoint.x - rect.xMin) / rect.width);
            float normY = Mathf.Clamp01((localPoint.y - rect.yMin) / rect.height);

            GetWorldBounds(out float worldMinX, out float worldMaxX, out float worldMinZ, out float worldMaxZ);
            float worldX = Mathf.Lerp(worldMinX, worldMaxX, normX);
            float worldZ = Mathf.Lerp(worldMinZ, worldMaxZ, normY);

            worldX = Mathf.Clamp(worldX, 35f, 349f);
            worldZ = Mathf.Clamp(worldZ, 18f, 336f);
            Vector3 destination = new Vector3(worldX, 0f, worldZ);

            if (SelectionManager.Instance != null && SelectionManager.Instance.SelectedCount > 0)
            {
                SelectionManager.Instance.IssueMoveOrderTo(destination);
            }
        }

        private void UpdateFrustumIndicator()
        {
            if (viewFrustumRect == null || mapDisplay == null) return;

            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

            Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
            Ray centerRay = _mainCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 groundFocalPoint = _mainCam.transform.position;
            if (groundPlane.Raycast(centerRay, out float hitDist))
            {
                groundFocalPoint = centerRay.GetPoint(hitDist);
            }

            GetWorldBounds(out float worldMinX, out float worldMaxX, out float worldMinZ, out float worldMaxZ);
            float normX = Mathf.InverseLerp(worldMinX, worldMaxX, groundFocalPoint.x);
            float normY = Mathf.InverseLerp(worldMinZ, worldMaxZ, groundFocalPoint.z);

            Rect rect = mapDisplay.rectTransform.rect;
            float localX = Mathf.Lerp(rect.xMin, rect.xMax, normX);
            float localY = Mathf.Lerp(rect.yMin, rect.yMax, normY);

            Vector2 targetPos = new Vector2(localX, localY);
            float maxRadius = rect.width * 0.44f;
            if (targetPos.magnitude > maxRadius)
            {
                targetPos = targetPos.normalized * maxRadius;
            }
            viewFrustumRect.anchoredPosition = targetPos;

            Ray blRay = _mainCam.ViewportPointToRay(new Vector3(0.15f, 0.15f, 0f));
            Ray trRay = _mainCam.ViewportPointToRay(new Vector3(0.85f, 0.85f, 0f));
            if (groundPlane.Raycast(blRay, out float blDist) && groundPlane.Raycast(trRay, out float trDist))
            {
                Vector3 blPt = blRay.GetPoint(blDist);
                Vector3 trPt = trRay.GetPoint(trDist);

                float spanX = Mathf.Abs(trPt.x - blPt.x);
                float spanZ = Mathf.Abs(trPt.z - blPt.z);
                float viewSpan = (worldMaxX - worldMinX);

                float boxW = Mathf.Clamp((spanX / viewSpan) * rect.width, 22f, 70f);
                float boxH = Mathf.Clamp((spanZ / viewSpan) * rect.height, 16f, 50f);
                viewFrustumRect.sizeDelta = new Vector2(boxW, boxH);
            }
        }

        // ── Blips: Resources, Buildings, Units & Animals ──────────────────

        private Image GetBlip()
        {
            while (_activeBlipCount < _blipPool.Count && _blipPool[_activeBlipCount] == null)
            {
                _blipPool.RemoveAt(_activeBlipCount);
            }

            if (_activeBlipCount < _blipPool.Count)
            {
                var img = _blipPool[_activeBlipCount++];
                if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                return img;
            }

            if (_blipsContainer == null) EnsureMinimapContainers();

            var go = new GameObject($"Blip_{_blipPool.Count}", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_blipsContainer, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var imgComp = go.GetComponent<Image>();
            imgComp.raycastTarget = false;
            _blipPool.Add(imgComp);
            _activeBlipCount++;
            return imgComp;
        }

        private void BeginBlipUpdate()
        {
            _activeBlipCount = 0;
        }

        private void EndBlipUpdate()
        {
            for (int i = _activeBlipCount; i < _blipPool.Count; i++)
            {
                if (_blipPool[i] != null && _blipPool[i].gameObject.activeSelf)
                {
                    _blipPool[i].gameObject.SetActive(false);
                }
            }
        }

        // ── Remembered enemy buildings (per-player fog memory, local only) ─────────────
        // An enemy building seen once stays on the minimap as a greyed last-known blip while it sits in
        // Explored fog. It is forgotten only when its footprint is currently Visible and it no longer exists.
        public struct BuildingMemory
        {
            public Vector3 Position;
            public Vector2 HalfExtents;
            public PlayerSlot Owner;
            public bool IsTownCenter;
        }

        // reference-identity keys: stays valid after Unity destroys the building (no instance-id API needed)
        private sealed class RefComparer : IEqualityComparer<Building>
        {
            public bool Equals(Building a, Building b) => ReferenceEquals(a, b);
            public int GetHashCode(Building b) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(b);
        }

        private readonly Dictionary<Building, BuildingMemory> _rememberedBuildings = new Dictionary<Building, BuildingMemory>(new RefComparer());
        private readonly HashSet<Building> _aliveBuildingIds = new HashSet<Building>(new RefComparer());
        private readonly List<Building> _forgetBuffer = new List<Building>();
        private static readonly Color RememberedTint = new Color(0.55f, 0.55f, 0.55f, 1f);

        public int RememberedBuildingCount => _rememberedBuildings.Count;

        private void RememberBuilding(Building b)
        {
            _rememberedBuildings[b] = new BuildingMemory
            {
                Position = b.transform.position,
                HalfExtents = VisibilityService.FootprintHalfExtents(b),
                Owner = b.Owner,
                IsTownCenter = string.Equals(b.CanonicalBuildingId, "town_center", StringComparison.OrdinalIgnoreCase)
            };
        }

        private void DrawRememberedBuildings(FogGrid fogGrid)
        {
            if (_rememberedBuildings.Count == 0 || fogGrid == null) return;

            _forgetBuffer.Clear();
            foreach (var kv in _rememberedBuildings)
            {
                var m = kv.Value;
                bool alive = _aliveBuildingIds.Contains(kv.Key);
                bool inSight = fogGrid.AnyCellAtLeast(m.Position, m.HalfExtents.x, m.HalfExtents.y, FogCell.Visible);
                if (inSight)
                {
                    // alive + visible: the normal loop already drew it; dead + visible: seen destroyed -> forget
                    if (!alive) _forgetBuffer.Add(kv.Key);
                    continue;
                }

                var blip = GetBlip();
                blip.rectTransform.anchoredPosition = WorldToMinimapLocal(m.Position);
                var c = Color.Lerp(GetPlayerColor(m.Owner), RememberedTint, 0.6f);
                c.a = 0.75f;
                blip.color = c;
                blip.rectTransform.sizeDelta = m.IsTownCenter ? new Vector2(11f, 11f) : new Vector2(8.5f, 8.5f);
            }
            for (int i = 0; i < _forgetBuffer.Count; i++) _rememberedBuildings.Remove(_forgetBuffer[i]);
        }

        private void UpdateBlips()
        {
            BeginBlipUpdate();
            _aliveBuildingIds.Clear();

            var localSlot = GameAuthority.LocalSlot;
            var selMgr = SelectionManager.Instance;
            var visService = VisibilityService.Instance;
            var fogGrid = visService != null ? visService.GridOf(localSlot) : null;
            bool hasSelection = selMgr == null || selMgr.SelectedCount > 0;

            // 1. Draw Resource Nodes (Trees = dark green, Gold = yellow, Stone = light grey, Carcass = dark brown, Berries = warm red)
            var nodes = ResourceNode.AllNodes;
            if (nodes != null)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    var node = nodes[i];
                    if (node == null || node.IsDepleted || node.CurrentAmount <= 0) continue;

                    Vector3 pos = node.transform.position;
                    bool isVisible = fogGrid == null || fogGrid.Get(pos) >= FogCell.Explored;
                    if (!isVisible) continue;

                    bool isSelected = hasSelection && (node.TryGetComponent<Selectable>(out var nSel) && nSel.IsSelected);

                    var blip = GetBlip();
                    blip.rectTransform.anchoredPosition = WorldToMinimapLocal(pos);

                    if (isSelected)
                    {
                        blip.color = selectedColor;
                        blip.rectTransform.sizeDelta = new Vector2(9f, 9f);
                        if (blip.transform.GetSiblingIndex() < _activeBlipCount - 1) blip.transform.SetAsLastSibling();
                    }
                    else if (node.ResourceType == ResourceType.Gold)
                    {
                        blip.color = goldColor;
                        blip.rectTransform.sizeDelta = new Vector2(6.5f, 6.5f);
                    }
                    else if (node.ResourceType == ResourceType.Stone)
                    {
                        blip.color = stoneColor;
                        blip.rectTransform.sizeDelta = new Vector2(6.5f, 6.5f);
                    }
                    else if (node.ResourceType == ResourceType.Wood)
                    {
                        blip.color = woodColor;
                        blip.rectTransform.sizeDelta = new Vector2(5.0f, 5.0f);
                    }
                    else if (node.NodeDefId == "food_carcass" || node.GetComponent<AnimalAI>() != null)
                    {
                        blip.color = animalColor;
                        blip.rectTransform.sizeDelta = new Vector2(6f, 6f);
                    }
                    else
                    {
                        blip.color = berryColor;
                        blip.rectTransform.sizeDelta = new Vector2(5.5f, 5.5f);
                    }
                }
            }

            // 2. Draw Buildings (Friendly = player color, Enemy = their player color, Selected = white)
            var buildings = Building.Active;
            if (buildings != null)
            {
                for (int i = 0; i < buildings.Count; i++)
                {
                    var b = buildings[i];
                    if (b == null || b.IsDead) continue;
                    _aliveBuildingIds.Add(b);

                    bool isFriendly = b.Owner == localSlot;
                    bool isVisible = isFriendly || visService == null || visService.IsBuildingVisibleTo(localSlot, b);
                    if (!isVisible) continue;
                    if (!isFriendly && fogGrid != null && (b.Owner == PlayerSlot.P1 || b.Owner == PlayerSlot.P2)) RememberBuilding(b);

                    bool isSelected = hasSelection && (b.TryGetComponent<Selectable>(out var bSel) && bSel.IsSelected);

                    var blip = GetBlip();
                    blip.rectTransform.anchoredPosition = WorldToMinimapLocal(b.transform.position);

                    bool isTownCenter = string.Equals(b.CanonicalBuildingId, "town_center", StringComparison.OrdinalIgnoreCase);
                    if (isSelected)
                    {
                        blip.color = selectedColor;
                        blip.rectTransform.sizeDelta = isTownCenter ? new Vector2(13f, 13f) : new Vector2(11f, 11f);
                        if (blip.transform.GetSiblingIndex() < _activeBlipCount - 1) blip.transform.SetAsLastSibling();
                    }
                    else
                    {
                        blip.color = GetPlayerColor(b.Owner);
                        blip.rectTransform.sizeDelta = isTownCenter ? new Vector2(11f, 11f) : new Vector2(8.5f, 8.5f);
                    }
                }
            }

            DrawRememberedBuildings(fogGrid);

            // 3. Draw Units (Animals = dark brown, Friendly = player color, Enemy = their player color, Selected = white)
            var units = Unit.Active;
            if (units != null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    var u = units[i];
                    if (u == null || u.IsDead) continue;

                    bool isAnimal = u.Role == UnitRole.Animal || u.GetComponent<AnimalAI>() != null;
                    bool isFriendly = !isAnimal && u.Owner == localSlot;
                    bool isVisible = isFriendly || visService == null || visService.IsVisibleTo(localSlot, u.transform.position);
                    if (!isVisible) continue;

                    bool isSelected = hasSelection && ((u.Selectable != null && u.Selectable.IsSelected) ||
                                      (u.TryGetComponent<Selectable>(out var sComp) && sComp.IsSelected));

                    var blip = GetBlip();
                    blip.rectTransform.anchoredPosition = WorldToMinimapLocal(u.transform.position);

                    if (isSelected)
                    {
                        blip.color = selectedColor;
                        blip.rectTransform.sizeDelta = new Vector2(9.5f, 9.5f);
                        if (blip.transform.GetSiblingIndex() < _activeBlipCount - 1) blip.transform.SetAsLastSibling();
                    }
                    else if (isAnimal)
                    {
                        blip.color = animalColor;
                        blip.rectTransform.sizeDelta = new Vector2(6.5f, 6.5f);
                    }
                    else
                    {
                        blip.color = GetPlayerColor(u.Owner);
                        blip.rectTransform.sizeDelta = new Vector2(7f, 7f);
                    }
                }
            }

            EndBlipUpdate();
        }

        // ── Movement Path Lines: Current Pos -> Destination ────────────────

        private Image GetLine()
        {
            while (_activeLineCount < _linePool.Count && _linePool[_activeLineCount] == null)
            {
                _linePool.RemoveAt(_activeLineCount);
            }

            if (_activeLineCount < _linePool.Count)
            {
                var img = _linePool[_activeLineCount++];
                if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                return img;
            }

            if (_pathsContainer == null) EnsureMinimapContainers();

            var go = new GameObject($"PathLine_{_linePool.Count}", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_pathsContainer, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var imgComp = go.GetComponent<Image>();
            imgComp.raycastTarget = false;
            _linePool.Add(imgComp);
            _activeLineCount++;
            return imgComp;
        }

        private void ResetLines()
        {
            for (int i = 0; i < _linePool.Count; i++)
            {
                _linePool[i].gameObject.SetActive(false);
            }
            _activeLineCount = 0;
            if (_destinationMarker != null) _destinationMarker.gameObject.SetActive(false);
        }

        private void UpdatePathLines()
        {
            ResetLines();

            var selMgr = SelectionManager.Instance;
            var selectedList = selMgr != null ? selMgr.SelectedUnits : null;
            if (selectedList == null || selectedList.Count == 0) return;

            Vector3? lastDest = null;

            for (int i = 0; i < selectedList.Count; i++)
            {
                var sel = selectedList[i];
                if (sel == null) continue;
                var u = sel.GetComponent<Unit>();
                if (u == null || u.IsDead || u.Owner != GameAuthority.LocalSlot) continue;

                var mov = u.Movement;
                if (mov != null)
                {
                    Vector3 startWorld = u.transform.position;
                    Vector3 endWorld = mov.Destination;
                    float distToDest = Vector3.Distance(startWorld, endWorld);

                    bool hasActivePath = (distToDest > 1.2f) && (mov.IsMoving || (mov.Agent != null && (mov.Agent.hasPath || mov.Agent.pathPending)));
                    if (hasActivePath)
                    {
                        lastDest = endWorld;

                        Vector2 localA = WorldToMinimapLocal(startWorld);
                        Vector2 localB = WorldToMinimapLocal(endWorld);

                        Vector2 diff = localB - localA;
                        float dist = diff.magnitude;
                        if (dist > 3f)
                        {
                            var lineImg = GetLine();
                            var rt = lineImg.rectTransform;
                            rt.sizeDelta = new Vector2(dist, 2.5f);
                            rt.anchoredPosition = localA + diff * 0.5f;
                            float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
                            rt.localRotation = Quaternion.Euler(0f, 0f, angle);
                            lineImg.color = new Color(0.35f, 1.0f, 0.5f, 0.88f); // tactical neon green
                        }
                    }
                }
            }

            // Draw destination waypoint pin at the target
            if (lastDest.HasValue)
            {
                if (_destinationMarker == null)
                {
                    if (_pathsContainer == null) EnsureMinimapContainers();
                    var markerGo = new GameObject("DestMarker", typeof(RectTransform), typeof(Image));
                    markerGo.transform.SetParent(_pathsContainer, false);
                    var rt = markerGo.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = new Vector2(9f, 9f);
                    rt.localRotation = Quaternion.Euler(0f, 0f, 45f); // diamond shape
                    _destinationMarker = markerGo.GetComponent<Image>();
                    _destinationMarker.raycastTarget = false;
                }

                _destinationMarker.gameObject.SetActive(true);
                _destinationMarker.rectTransform.anchoredPosition = WorldToMinimapLocal(lastDest.Value);
                _destinationMarker.color = new Color(1.0f, 0.95f, 0.35f, 0.95f); // bright yellow diamond
                _destinationMarker.transform.SetAsLastSibling();
            }
        }

        // ── Tactical Under Attack Pings (Expanding Radar Shockwaves) ──────

        /// <summary>
        /// Triggers an expanding tactical red shockwave ripple ping on the minimap at the given world coordinate.
        /// </summary>
        public void TriggerAttackPing(Vector3 worldPos)
        {
            EnsureMinimapContainers();

            // 1. Proximity check: If an ongoing ping is already close (within 18m), refresh its ripple
            for (int i = 0; i < _activePings.Count; i++)
            {
                var existing = _activePings[i];
                if (existing != null && existing.IsActive && Vector3.Distance(existing.WorldPos, worldPos) < 18f)
                {
                    existing.StartTime = Application.isPlaying ? Time.time : 0f;
                    existing.WorldPos = worldPos;
                    UpdatePingVisual(existing, 0f);
                    return;
                }
            }

            // 2. Allocate or reuse from pool
            var ping = GetPingFromPool();
            ping.WorldPos = worldPos;
            ping.StartTime = Application.isPlaying ? Time.time : 0f;
            ping.Duration = 2.2f;
            ping.IsActive = true;
            ping.Root.SetActive(true);
            _activePings.Add(ping);

            UpdatePingVisual(ping, 0f);
        }

        public void UpdatePings()
        {
            if (_activePings.Count == 0) return;

            float now = Application.isPlaying ? Time.time : 0f;
            for (int i = _activePings.Count - 1; i >= 0; i--)
            {
                var p = _activePings[i];
                if (p == null || !p.IsActive)
                {
                    _activePings.RemoveAt(i);
                    continue;
                }

                float elapsed = now - p.StartTime;
                if (elapsed >= p.Duration)
                {
                    p.IsActive = false;
                    if (p.Root != null) p.Root.SetActive(false);
                    _activePings.RemoveAt(i);
                }
                else
                {
                    UpdatePingVisual(p, elapsed);
                }
            }
        }

        private void UpdatePingVisual(PingItem p, float elapsed)
        {
            if (p == null || p.RootRect == null) return;

            Vector2 minimapLocal = WorldToMinimapLocal(p.WorldPos);
            p.RootRect.anchoredPosition = minimapLocal;

            // Epicenter core dot
            if (p.CenterDot != null)
            {
                float dotAlpha = Mathf.Lerp(0.4f, 1.0f, Mathf.PingPong(elapsed * 9f, 1f));
                p.CenterDot.color = new Color(1.0f, 0.2f, 0.2f, dotAlpha);
            }

            // 3 Concentric shockwave ripple rings
            for (int w = 0; w < p.Rings.Length; w++)
            {
                var ring = p.Rings[w];
                if (ring == null) continue;

                float waveStart = w * 0.38f;
                float waveElapsed = elapsed - waveStart;
                if (waveElapsed >= 0f && waveElapsed <= 0.85f)
                {
                    float t = waveElapsed / 0.85f;
                    float radius = Mathf.Lerp(6f, 44f, Mathf.Sqrt(t));
                    ring.rectTransform.sizeDelta = new Vector2(radius * 2f, radius * 2f);
                    float alpha = Mathf.Clamp01(1f - t);
                    ring.color = new Color(1.0f, 0.15f, 0.15f, alpha * 0.9f);
                    if (!ring.gameObject.activeSelf) ring.gameObject.SetActive(true);
                }
                else
                {
                    if (ring.gameObject.activeSelf) ring.gameObject.SetActive(false);
                }
            }
        }

        private PingItem GetPingFromPool()
        {
            for (int i = 0; i < _pingPool.Count; i++)
            {
                if (!_pingPool[i].IsActive && _pingPool[i].Root != null)
                {
                    return _pingPool[i];
                }
            }

            if (_pingsContainer == null) EnsureMinimapContainers();

            var pingGo = new GameObject($"Ping_{_pingPool.Count}", typeof(RectTransform));
            pingGo.transform.SetParent(_pingsContainer, false);
            var rootRt = pingGo.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.5f, 0.5f);
            rootRt.anchorMax = new Vector2(0.5f, 0.5f);
            rootRt.pivot = new Vector2(0.5f, 0.5f);
            rootRt.sizeDelta = new Vector2(50f, 50f);

            // Center dot
            var dotGo = new GameObject("CenterDot", typeof(RectTransform), typeof(Image));
            dotGo.transform.SetParent(pingGo.transform, false);
            var dotRt = dotGo.GetComponent<RectTransform>();
            dotRt.anchorMin = new Vector2(0.5f, 0.5f);
            dotRt.anchorMax = new Vector2(0.5f, 0.5f);
            dotRt.pivot = new Vector2(0.5f, 0.5f);
            dotRt.sizeDelta = new Vector2(7f, 7f);
            var dotImg = dotGo.GetComponent<Image>();
            dotImg.sprite = GetOrCreateDotSprite();
            dotImg.raycastTarget = false;
            dotImg.color = new Color(1f, 0.2f, 0.2f, 1f);

            // 3 Concentric rings
            var rings = new Image[3];
            var ringSprite = GetOrCreateRingSprite();
            for (int w = 0; w < 3; w++)
            {
                var ringGo = new GameObject($"Ring_{w}", typeof(RectTransform), typeof(Image));
                ringGo.transform.SetParent(pingGo.transform, false);
                var rRt = ringGo.GetComponent<RectTransform>();
                rRt.anchorMin = new Vector2(0.5f, 0.5f);
                rRt.anchorMax = new Vector2(0.5f, 0.5f);
                rRt.pivot = new Vector2(0.5f, 0.5f);
                rRt.sizeDelta = new Vector2(10f, 10f);
                var rImg = ringGo.GetComponent<Image>();
                rImg.sprite = ringSprite;
                rImg.raycastTarget = false;
                rImg.color = new Color(1f, 0.15f, 0.15f, 0f);
                rings[w] = rImg;
            }

            var item = new PingItem
            {
                Root = pingGo,
                RootRect = rootRt,
                CenterDot = dotImg,
                Rings = rings,
                IsActive = false
            };
            _pingPool.Add(item);
            return item;
        }

        private static Sprite GetOrCreateRingSprite()
        {
            if (_ringSprite != null) return _ringSprite;

            int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "MinimapPingRing";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            float center = (size - 1) * 0.5f;
            float outerRadius = center - 1f;
            float innerRadius = outerRadius * 0.70f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                    float alpha = 0f;
                    if (dist >= innerRadius - 1.5f && dist <= outerRadius + 1.5f)
                    {
                        float aInner = Mathf.Clamp01((dist - innerRadius) / 1.5f);
                        float aOuter = Mathf.Clamp01((outerRadius - dist) / 1.5f);
                        alpha = Mathf.Min(aInner, aOuter);
                    }
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _ringSprite;
        }

        private static Sprite GetOrCreateDotSprite()
        {
            if (_dotSprite != null) return _dotSprite;

            int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "MinimapPingDot";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            float center = (size - 1) * 0.5f;
            float radius = center - 1f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                    float alpha = Mathf.Clamp01((radius - dist) / 1.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            _dotSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _dotSprite;
        }
    }
}
