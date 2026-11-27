using System;
using System.Collections;
using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Selectable = Emberfront.Gameplay.Selectable;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Emberfront minimap: a rounded-square medallion in the HUD language (charcoal plate, gold rim, brass rivets,
    /// "N" compass badge) showing a top-down picture of the playfield captured once (and refreshed rarely) by an
    /// orthographic camera, with the local player's fog of war, team-coloured outlined icons, the main camera's real
    /// view trapezoid and pulsing alert rings.
    /// - Left-click/drag: camera panning
    /// - Right-click: move order for the selected units
    /// Styling is applied at runtime (play mode) on top of the HUDBuilder hierarchy, so scenes/prefabs are untouched.
    /// All look-and-feel values are serialized below.
    /// </summary>
    [ExecuteAlways]
    public class MinimapUI : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        [Header("Minimap Setup")]
        [SerializeField] private RawImage mapDisplay;
        [SerializeField] private RectTransform viewFrustumRect;
        [Tooltip("Fallback world window when neither the fog grid nor a Terrain is available.")]
        [SerializeField] private Vector2 mapMin = new Vector2(0f, 0f);
        [SerializeField] private Vector2 mapMax = new Vector2(384f, 384f);
        [Tooltip("Camera pan target clamp (world XZ) when clicking the minimap.")]
        [SerializeField] private Vector2 panClampMin = new Vector2(35f, 18f);
        [SerializeField] private Vector2 panClampMax = new Vector2(349f, 336f);

        [Header("Map Picture")]
        [SerializeField] private int captureResolution = 1024;
        [Tooltip("Seconds after start before the playfield picture is taken (map objects must exist).")]
        [SerializeField] private float captureDelay = 0.6f;
        [Tooltip("Re-take the picture every N seconds so felled forests disappear (0 = never).")]
        [SerializeField] private float recaptureInterval = 90f;
        [Tooltip("Multiplied over the captured picture: warm toy-table grade.")]
        [SerializeField] private Color terrainTint = new Color(1.0f, 0.94f, 0.84f, 1f);
        [Tooltip("Shown when the picture could not be captured.")]
        [SerializeField] private Color fallbackFill = new Color(0.30f, 0.37f, 0.22f, 1f);
        [SerializeField] private Color captureBackground = new Color(0.07f, 0.065f, 0.06f, 1f);

        [Header("Fog Of War")]
        [SerializeField] private float fogRefreshInterval = 0.25f;
        [SerializeField] private Color fogUnexplored = new Color(0.075f, 0.065f, 0.055f, 0.97f);
        [SerializeField] private Color fogExplored = new Color(0.17f, 0.155f, 0.14f, 0.58f);
        [SerializeField] private Color fogVisible = new Color(0f, 0f, 0f, 0f);

        [Header("Frame")]
        [Tooltip("Map inset from the panel edge (sits just under the frame's inner lip).")]
        [SerializeField] private float mapInset = 12f;
        [SerializeField] private Color backingColor = new Color(0.06f, 0.055f, 0.05f, 1f);
        [SerializeField] private Color vignetteColor = new Color(0.06f, 0.035f, 0.02f, 0.8f);
        [SerializeField] private Color compassGold = new Color(0.95f, 0.80f, 0.45f, 1f);
        [SerializeField] private bool showCompass = true;

        [Header("Icons")]
        [SerializeField] private float iconRefreshInterval = 0.1f;
        [SerializeField] private float unitIconSize = 8f;
        [SerializeField] private float selectedUnitIconSize = 10f;
        [SerializeField] private float buildingIconSize = 10f;
        [SerializeField] private float wallIconSize = 5f;
        [SerializeField] private float townCenterIconSize = 16f;
        [SerializeField] private float wonderIconSize = 17f;
        [SerializeField] private float mineIconSize = 7f;
        [SerializeField] private float treeIconSize = 4f;
        [SerializeField] private float forageIconSize = 5f;
        [Tooltip("Tree icons are redundant once the picture shows the forests (and there are thousands).")]
        [SerializeField] private bool drawWoodWhenMapCaptured = false;

        [Header("Player & Entity Colors")]
        [SerializeField] private Color p1Color = new Color(0.18f, 0.65f, 1.0f, 1.0f); // Toy Soldier Blue (P1), = HudFrameArt.P1Color
        [SerializeField] private Color p2Color = new Color(1.0f, 0.22f, 0.22f, 1.0f); // Toy Soldier Red (P2), = HudFrameArt.P2Color
        [SerializeField] private Color selectedColor = Color.white;
        [SerializeField] private Color goldColor = new Color(1.0f, 0.84f, 0.25f, 1.0f);
        [SerializeField] private Color stoneColor = new Color(0.78f, 0.78f, 0.82f, 1.0f);
        [SerializeField] private Color woodColor = new Color(0.10f, 0.32f, 0.12f, 0.7f);
        [SerializeField] private Color animalColor = new Color(0.62f, 0.42f, 0.24f, 1.0f);
        [SerializeField] private Color berryColor = new Color(0.85f, 0.35f, 0.25f, 1.0f);

        [Header("Camera View & Paths")]
        [SerializeField] private Color frustumLineColor = new Color(1.0f, 0.93f, 0.70f, 0.95f);
        [SerializeField] private float frustumLineWidth = 1.6f;
        [SerializeField] private Color pathLineColor = new Color(1.0f, 0.90f, 0.60f, 0.75f);
        [SerializeField] private Color destinationColor = new Color(1.0f, 0.82f, 0.35f, 1f);

        [Header("Alert Pings")]
        [SerializeField] private Color attackPingColor = new Color(1.0f, 0.22f, 0.16f, 1f);
        [SerializeField] private Color workerPingColor = new Color(1.0f, 0.66f, 0.18f, 1f);
        [SerializeField] private float pingMaxRadius = 30f;

        public Color P1Color { get => p1Color; set => p1Color = value; }
        public Color P2Color { get => p2Color; set => p2Color = value; }
        public Color SelectedColor { get => selectedColor; set => selectedColor = value; }
        public Color GoldColor { get => goldColor; set => goldColor = value; }
        public Color StoneColor { get => stoneColor; set => stoneColor = value; }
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

        // The picture shows ground (terrain + table top), trees/rocks/mines and minimap-only decor. Units and buildings
        // are UI icons; the room/table on Default and the fog quad (hidden during capture) never reach the picture.
        static readonly string[] MinimapLayers = { "Ground", "ResourceNode", "MinimapOnly" };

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
            public Color Tint = new Color(1f, 0.22f, 0.16f, 1f);
        }

        private readonly List<PingItem> _pingPool = new List<PingItem>();
        private readonly List<PingItem> _activePings = new List<PingItem>();

        public IReadOnlyList<PingItem> ActivePings => _activePings;

        private static Sprite _ringSprite;

        // world window shown by the map (square)
        private Vector2 _worldMin;
        private float _worldSide = 384f;
        private float _groundY;
        private Vector2 _cameraFitMin;
        private float _cameraFitSide = -1f;

        // play-mode styling / layers
        private bool _styled;
        private RawImage _fogImage;
        private Texture2D _fogTexture;
        private Color32[] _fogPixels;
        private byte[] _fogLast;
        private bool _fogForceFull;
        private Image _vignette;
        private MinimapFrustumGraphic _frustum;

        // capture state
        private bool _capturing;
        private bool _terrainCaptured;
        private float _nextCaptureTime = -1f;
        private readonly List<Renderer> _captureRenderers = new List<Renderer>();
        private readonly List<bool> _captureStates = new List<bool>();
        private readonly List<Renderer> _rendererScratch = new List<Renderer>();
        // resource meshes live on Default (with the room props): moved onto a minimap layer for the capture frame only
        private readonly List<GameObject> _captureLayerObjects = new List<GameObject>();
        private readonly List<int> _captureLayerStates = new List<int>();
        private static readonly WaitForEndOfFrame EndOfFrame = new WaitForEndOfFrame();

        private float _nextBlipUpdateTime;
        private float _nextFogUpdateTime;
        private Camera _mainCam;
        private bool _containersInitialized;

        /// <summary>True once the playfield picture has been captured (otherwise the flat fallback fill shows).</summary>
        public bool HasTerrainPicture => _terrainCaptured;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            _rectTransform = GetComponent<RectTransform>();
            ResolveWorldBounds();
            EnsureMinimapCamera();
            EnsureMinimapContainers();
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
            EnsureMinimapCamera();
            EnsureMinimapContainers();
            TacticalAlertService.OnAlertTriggered += HandleTacticalAlert;
            if (Application.isPlaying) _nextCaptureTime = Time.unscaledTime + Mathf.Max(0f, captureDelay);
        }

        private void OnDisable()
        {
            TacticalAlertService.OnAlertTriggered -= HandleTacticalAlert;
            // a capture cut short must never leave fogged resources force-shown
            if (_capturing) EndCapture(false);
        }

        private void HandleTacticalAlert(Vector3 worldPos, AlertType type)
        {
            TriggerPing(worldPos, type == AlertType.Worker ? workerPingColor : attackPingColor);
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
            if (_fogTexture != null)
            {
                if (_fogImage != null) _fogImage.texture = null;
                DestroyImmediate(_fogTexture);
            }
            if (_minimapCamera != null && Application.isPlaying)
            {
                DestroyImmediate(_minimapCamera.gameObject);
            }
        }

        private void Update()
        {
            if (_minimapCamera == null)
            {
                EnsureMinimapCamera();
            }

            if (Application.isPlaying)
            {
                if (!_styled) ApplyMedallionStyle();
                EnsureMinimapContainers();

                float now = Time.unscaledTime;
                if (!_capturing && _nextCaptureTime >= 0f && now >= _nextCaptureTime)
                {
                    StartCoroutine(CaptureTerrainRoutine());
                }
                else if (_terrainCaptured && _minimapTexture != null && !_minimapTexture.IsCreated() && !_capturing)
                {
                    _terrainCaptured = false;   // render texture lost (device reset): show fallback and re-take
                    ShowFallbackFill();
                    _nextCaptureTime = now;
                }

                if (now >= _nextFogUpdateTime)
                {
                    _nextFogUpdateTime = now + Mathf.Max(0.05f, fogRefreshInterval);
                    UpdateFogOverlay();
                }

                if (now >= _nextBlipUpdateTime)
                {
                    _nextBlipUpdateTime = now + Mathf.Max(0.02f, iconRefreshInterval);
                    ResolveWorldBounds();
                    if (!Mathf.Approximately(_cameraFitSide, _worldSide) || _cameraFitMin != _worldMin)
                    {
                        EnsureMinimapCamera();          // fog grid appeared after Awake: re-fit and re-take the picture
                        if (!_capturing) _nextCaptureTime = now;
                    }
                    UpdateBlips();
                    UpdatePathLines();
                }

                UpdateFrustumIndicator();
            }

            UpdatePings();
        }

        // ── World window ───────────────────────────────────────────────

        private void ResolveWorldBounds()
        {
            Vector2 origin, size;
            var vis = VisibilityService.Instance;
            FogGrid grid = null;
            if (vis != null)
            {
                grid = vis.GridOf(GameAuthority.LocalSlot);
                if (grid == null) grid = vis.GridOf(PlayerSlot.P1);
            }
            var terrain = Terrain.activeTerrain;
            _groundY = terrain != null ? terrain.transform.position.y : 0f;

            if (grid != null)
            {
                origin = grid.Origin;
                size = new Vector2(grid.Width * grid.CellSize, grid.Height * grid.CellSize);
            }
            else if (terrain != null && terrain.terrainData != null)
            {
                origin = new Vector2(terrain.transform.position.x, terrain.transform.position.z);
                size = new Vector2(terrain.terrainData.size.x, terrain.terrainData.size.z);
            }
            else
            {
                origin = mapMin;
                size = mapMax - mapMin;
            }
            MinimapMath.SquareBounds(origin, size, out _worldMin, out _worldSide);
        }

        // ── Picture camera ────────────────────────────────────────────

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

            if (_cameraFitSide < 0f && _worldSide <= 0f) ResolveWorldBounds();
            float half = _worldSide * 0.5f;
            camGo.transform.position = new Vector3(_worldMin.x + half, _groundY + 250f, _worldMin.y + half);
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _cameraFitMin = _worldMin;
            _cameraFitSide = _worldSide;

            _minimapCamera.orthographic = true;
            _minimapCamera.orthographicSize = half;   // square window fills the square medallion
            _minimapCamera.aspect = 1f;
            _minimapCamera.nearClipPlane = 1f;
            _minimapCamera.farClipPlane = 500f;
            _minimapCamera.clearFlags = CameraClearFlags.SolidColor;
            _minimapCamera.backgroundColor = captureBackground;

            int mask = LayerMask.GetMask(MinimapLayers);
            _minimapCamera.cullingMask = mask != 0 ? mask : -1;
            DisableUrpShadows(_minimapCamera);

            int res = Mathf.Clamp(captureResolution, 128, 2048);
            if (_minimapTexture != null && _minimapTexture.width != res)
            {
                if (_minimapCamera.targetTexture == _minimapTexture) _minimapCamera.targetTexture = null;
                if (mapDisplay != null && mapDisplay.texture == _minimapTexture) mapDisplay.texture = null;
                _minimapTexture.Release();
                DestroyImmediate(_minimapTexture);
                _minimapTexture = null;
                _terrainCaptured = false;
            }
            if (_minimapTexture == null)
            {
                _minimapTexture = new RenderTexture(res, res, 24, RenderTextureFormat.ARGB32)
                {
                    name = "RT_Minimap",
                    useMipMap = true,
                    autoGenerateMips = true,
                    filterMode = FilterMode.Trilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            _minimapCamera.targetTexture = _minimapTexture;

            if (Application.isPlaying)
            {
                // play mode: the camera renders only during a capture
                if (!_capturing) _minimapCamera.enabled = false;
                if (mapDisplay != null && !_terrainCaptured) ShowFallbackFill();
            }
            else if (mapDisplay != null)
            {
                mapDisplay.texture = _minimapTexture;   // edit mode preview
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

        /// <summary>Re-take the playfield picture on the next frame (e.g. after big map changes).</summary>
        public void RequestTerrainCapture()
        {
            if (Application.isPlaying) _nextCaptureTime = Time.unscaledTime;
        }

        private IEnumerator CaptureTerrainRoutine()
        {
            _capturing = true;
            _nextCaptureTime = -1f;
            bool ok = false;
            try
            {
                if (_minimapCamera == null) EnsureMinimapCamera();
                ok = _minimapCamera != null && _minimapTexture != null && mapDisplay != null;
                if (ok)
                {
                    if (!_minimapTexture.IsCreated()) _minimapTexture.Create();
                    BeginCapture();
                    _minimapCamera.enabled = true;   // renders this frame into the render texture
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Minimap] picture capture failed: {e.Message}");
                ok = false;
            }

            if (ok) yield return EndOfFrame;
            EndCapture(ok);
        }

        // Fog hides trees/mines outside explored cells via forceRenderingOff; the picture is fog-agnostic, so those
        // renderers are shown for the one capture frame and restored right after. The ground fog quad is hidden.
        private void BeginCapture()
        {
            _captureRenderers.Clear();
            _captureStates.Clear();
            _captureLayerObjects.Clear();
            _captureLayerStates.Clear();
            int cullMask = _minimapCamera != null ? _minimapCamera.cullingMask : 0;
            int captureLayer = LayerMask.NameToLayer("MinimapOnly");
            if (captureLayer < 0) captureLayer = LayerMask.NameToLayer("ResourceNode");
            if (captureLayer >= 0 && ((1 << captureLayer) & cullMask) == 0) captureLayer = -1;

            var nodes = ResourceNode.AllNodes;
            if (nodes != null)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    var n = nodes[i];
                    if (n == null) continue;
                    n.GetComponentsInChildren(true, _rendererScratch);
                    for (int r = 0; r < _rendererScratch.Count; r++)
                    {
                        var rend = _rendererScratch[r];
                        if (rend == null) continue;
                        var rgo = rend.gameObject;
                        if (captureLayer >= 0 && rgo.activeInHierarchy && ((1 << rgo.layer) & cullMask) == 0)
                        {
                            _captureLayerObjects.Add(rgo);
                            _captureLayerStates.Add(rgo.layer);
                            rgo.layer = captureLayer;
                        }
                        if (!rend.forceRenderingOff) continue;
                        _captureRenderers.Add(rend);
                        _captureStates.Add(true);
                        rend.forceRenderingOff = false;
                    }
                }
                _rendererScratch.Clear();
            }

            var vis = VisibilityService.Instance;
            if (vis != null)
            {
                var fogQuad = vis.transform.Find("FogOverlay");
                if (fogQuad != null && fogQuad.TryGetComponent<Renderer>(out var fogR) && !fogR.forceRenderingOff)
                {
                    _captureRenderers.Add(fogR);
                    _captureStates.Add(false);
                    fogR.forceRenderingOff = true;
                }
            }
        }

        private void EndCapture(bool rendered)
        {
            for (int i = 0; i < _captureRenderers.Count; i++)
            {
                var r = _captureRenderers[i];
                if (r != null) r.forceRenderingOff = _captureStates[i];
            }
            _captureRenderers.Clear();
            _captureStates.Clear();
            for (int i = 0; i < _captureLayerObjects.Count; i++)
            {
                var go = _captureLayerObjects[i];
                if (go != null) go.layer = _captureLayerStates[i];
            }
            _captureLayerObjects.Clear();
            _captureLayerStates.Clear();

            if (_minimapCamera != null) _minimapCamera.enabled = false;
            _capturing = false;

            _terrainCaptured = rendered && _minimapTexture != null && _minimapTexture.IsCreated();
            if (mapDisplay != null)
            {
                if (_terrainCaptured)
                {
                    mapDisplay.texture = _minimapTexture;
                    mapDisplay.color = terrainTint;
                    mapDisplay.uvRect = new Rect(0f, 0f, 1f, 1f);
                }
                else ShowFallbackFill();
            }
            if (Application.isPlaying && recaptureInterval > 0f) _nextCaptureTime = Time.unscaledTime + recaptureInterval;
        }

        private void ShowFallbackFill()
        {
            if (mapDisplay == null) return;
            mapDisplay.texture = null;
            mapDisplay.color = fallbackFill;
        }

        // ── Medallion styling (play mode, once) ────────────────────────

        private void ApplyMedallionStyle()
        {
            _styled = true;
            // the scene still serializes the pre-redesign palette: team colours follow the HUD's single source, and
            // tree dots (only drawn without a picture) stay translucent
            p1Color = HudFrameArt.P1Color;
            p2Color = HudFrameArt.P2Color;
            if (woodColor.a > 0.95f) woodColor.a = 0.7f;
            if (mapDisplay == null) return;
            if (_rectTransform == null) _rectTransform = GetComponent<RectTransform>();
            if (_rectTransform == null) return;

            Vector2 panel = _rectTransform.rect.size;
            float side = Mathf.Min(panel.x, panel.y);
            if (side <= 1f) side = 350f;
            float inner = Mathf.Max(32f, side - 2f * mapInset);
            var innerSize = new Vector2(inner, inner);

            Transform maskT = mapDisplay.transform.parent;

            // backing plate behind everything (also the click surface)
            var backing = transform.Find("BlackBackingDisc");
            if (backing != null && backing.TryGetComponent<Image>(out var backingImg))
            {
                backingImg.sprite = MinimapArt.MaskShape();
                backingImg.type = Image.Type.Sliced;
                backingImg.color = backingColor;
            }

            // rounded-square map window
            if (maskT != null && maskT != transform)
            {
                if (maskT.TryGetComponent<Image>(out var maskImg))
                {
                    maskImg.sprite = MinimapArt.MaskShape();
                    maskImg.type = Image.Type.Sliced;
                }
                if (maskT is RectTransform maskRt) { maskRt.sizeDelta = innerSize; maskRt.anchoredPosition = Vector2.zero; }
            }
            var mapRt = mapDisplay.rectTransform;
            mapRt.sizeDelta = innerSize;
            mapRt.anchoredPosition = Vector2.zero;
            mapDisplay.raycastTarget = false;
            if (!_terrainCaptured) ShowFallbackFill();

            Transform layerParent = maskT != null ? maskT : transform;

            // fog layer (RawImage over the map, positioned on the fog grid's world rect)
            _fogImage = CreateLayer<RawImage>(layerParent, "FogLayer", innerSize);
            _fogImage.enabled = false;

            // inner shadow / vignette
            _vignette = CreateLayer<Image>(layerParent, "Vignette", innerSize);
            _vignette.sprite = MinimapArt.InnerShadow();
            _vignette.type = Image.Type.Sliced;
            _vignette.color = vignetteColor;

            // camera view trapezoid replaces the old flat box
            _frustum = CreateLayer<MinimapFrustumGraphic>(layerParent, "ViewTrapezoid", innerSize);
            _frustum.color = frustumLineColor;
            _frustum.LineWidth = frustumLineWidth;
            if (viewFrustumRect != null) viewFrustumRect.gameObject.SetActive(false);

            ResizeContainer(_pathsContainer, innerSize);
            ResizeContainer(_blipsContainer, innerSize);
            ResizeContainer(_pingsContainer, innerSize);

            // frame on top
            Image frameImg = null;
            var frameT = transform.Find("RoundFrame");
            if (frameT != null) frameT.TryGetComponent(out frameImg);
            if (frameImg == null) frameImg = CreateLayer<Image>(transform, "RoundFrame", new Vector2(side, side));
            frameImg.sprite = MinimapArt.Frame();
            frameImg.type = Image.Type.Sliced;
            frameImg.color = Color.white;
            frameImg.raycastTarget = false;
            frameImg.rectTransform.sizeDelta = new Vector2(side, side);
            frameImg.rectTransform.anchoredPosition = Vector2.zero;
            frameImg.transform.SetAsLastSibling();

            if (showCompass) BuildCompass(side);
            SortLayers();
        }

        private T CreateLayer<T>(Transform parent, string name, Vector2 size) where T : Graphic
        {
            var existing = parent.Find(name);
            GameObject go = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform));
            if (existing == null) go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = size;
            rt.localRotation = Quaternion.identity;
            if (!go.TryGetComponent<T>(out var g)) g = go.AddComponent<T>();
            g.raycastTarget = false;
            return g;
        }

        private static void ResizeContainer(RectTransform rt, Vector2 size)
        {
            if (rt == null) return;
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
        }

        private void BuildCompass(float side)
        {
            float half = side * 0.5f;
            const float band = 8.5f;   // centre of the frame's plate band

            // "N" badge: Arda's plate + bronze slot rim
            var badge = CreateLayer<Image>(transform, "CompassN", new Vector2(30f, 24f));
            badge.sprite = HudFrameArt.Plate();
            badge.type = Image.Type.Sliced;
            badge.color = new Color(0.13f, 0.115f, 0.10f, 1f);
            badge.rectTransform.anchoredPosition = new Vector2(0f, half - band);

            var rim = CreateLayer<Image>(badge.transform, "Rim", new Vector2(30f, 24f));
            rim.sprite = HudFrameArt.SlotFrame();
            rim.type = Image.Type.Sliced;
            rim.color = Color.white;

            var textT = badge.transform.Find("Label");
            TextMeshProUGUI tmp;
            if (textT == null)
            {
                var tgo = new GameObject("Label", typeof(RectTransform));
                tgo.transform.SetParent(badge.transform, false);
                tmp = tgo.AddComponent<TextMeshProUGUI>();
            }
            else tmp = textT.GetComponent<TextMeshProUGUI>();
            if (tmp != null)
            {
                var trt = tmp.rectTransform;
                trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
                HudTypography.ApplyToText(tmp);
                tmp.text = "N";
                tmp.fontSize = 14f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = compassGold;
                tmp.raycastTarget = false;
            }

            // gold studs on the other cardinal points
            var tickColor = new Color(compassGold.r * 0.9f, compassGold.g * 0.9f, compassGold.b * 0.9f, 1f);
            PlaceTick("CompassE", new Vector2(half - band, 0f), tickColor);
            PlaceTick("CompassS", new Vector2(0f, -half + band), tickColor);
            PlaceTick("CompassW", new Vector2(-half + band, 0f), tickColor);
        }

        private void PlaceTick(string name, Vector2 pos, Color c)
        {
            var tick = CreateLayer<Image>(transform, name, new Vector2(9f, 9f));
            tick.sprite = MinimapArt.Diamond();
            tick.color = c;
            tick.rectTransform.anchoredPosition = pos;
        }

        // ── Containers & layer order ──────────────────────────────────

        public void EnsureMinimapContainers()
        {
            if (_containersInitialized && _pathsContainer != null && _blipsContainer != null && _pingsContainer != null) return;
            Transform maskTrans = mapDisplay != null ? mapDisplay.transform.parent : transform;
            if (maskTrans == null) return;
            Vector2 size = mapDisplay != null ? mapDisplay.rectTransform.sizeDelta : new Vector2(350, 350);

            if (_pathsContainer == null) _pathsContainer = FindOrCreateContainer(maskTrans, "PathsContainer", size);
            if (_blipsContainer == null) _blipsContainer = FindOrCreateContainer(maskTrans, "BlipsContainer", size);
            if (_pingsContainer == null) _pingsContainer = FindOrCreateContainer(maskTrans, "PingsContainer", size);

            SortLayers();
            _containersInitialized = true;
        }

        private static RectTransform FindOrCreateContainer(Transform parent, string name, Vector2 size)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
                go.transform.SetParent(parent, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = size;
                rt.anchoredPosition = Vector2.zero;
                return rt;
            }
            var existing = t.GetComponent<RectTransform>();
            if (existing.GetComponent<Canvas>() == null) existing.gameObject.AddComponent<Canvas>();
            return existing;
        }

        // map -> fog -> vignette -> paths -> icons -> camera view -> pings (old frustum box stays last when present)
        private void SortLayers()
        {
            int i = 0;
            if (mapDisplay != null) mapDisplay.transform.SetSiblingIndex(i++);
            if (_fogImage != null) _fogImage.transform.SetSiblingIndex(i++);
            if (_vignette != null) _vignette.transform.SetSiblingIndex(i++);
            if (_pathsContainer != null) _pathsContainer.SetSiblingIndex(i++);
            if (_blipsContainer != null) _blipsContainer.SetSiblingIndex(i++);
            if (_frustum != null) _frustum.transform.SetSiblingIndex(i++);
            if (_pingsContainer != null) _pingsContainer.SetSiblingIndex(i++);
            if (viewFrustumRect != null) viewFrustumRect.SetAsLastSibling();
        }

        // ── Mapping ───────────────────────────────────────────────────

        public Vector2 WorldToMinimapLocal(Vector3 worldPos)
        {
            if (mapDisplay == null) return Vector2.zero;
            return MinimapMath.WorldToLocal(worldPos, _worldMin, _worldSide, mapDisplay.rectTransform.rect);
        }

        private bool TryMinimapPointToWorld(PointerEventData eventData, out Vector3 world)
        {
            world = default;
            if (mapDisplay == null) return false;
            var rt = mapDisplay.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return false;
            world = MinimapMath.LocalToWorld(local, rt.rect, _worldMin, _worldSide, _groundY);
            world.x = Mathf.Clamp(world.x, panClampMin.x, panClampMax.x);
            world.z = Mathf.Clamp(world.z, panClampMin.y, panClampMax.y);
            return true;
        }

        // ── Interaction ───────────────────────────────────────────────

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

        private RTSCameraController _camCtrl;

        private void PanCameraToMinimapPoint(PointerEventData eventData)
        {
            if (!TryMinimapPointToWorld(eventData, out var world)) return;
            if (_camCtrl == null) _camCtrl = FindAnyObjectByType<RTSCameraController>();
            if (_camCtrl != null)
            {
                _camCtrl.SetPositionInstant(new Vector3(world.x, _camCtrl.transform.position.y, world.z));
            }
        }

        private void IssueDestinationOrderFromMinimap(PointerEventData eventData)
        {
            if (!TryMinimapPointToWorld(eventData, out var world)) return;
            Vector3 destination = new Vector3(world.x, 0f, world.z);

            if (SelectionManager.Instance != null && SelectionManager.Instance.SelectedCount > 0)
            {
                SelectionManager.Instance.IssueMoveOrderTo(destination);
            }
        }

        // ── Camera view trapezoid ─────────────────────────────────────

        private static readonly Vector3[] ViewportCorners =
        {
            new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(1f, 1f, 0f), new Vector3(0f, 1f, 0f)
        };
        private readonly Vector2[] _trapezoid = new Vector2[4];

        private void UpdateFrustumIndicator()
        {
            if (_frustum == null || mapDisplay == null) return;
            if (_mainCam == null || !_mainCam.isActiveAndEnabled) _mainCam = Camera.main;
            if (_mainCam == null) { _frustum.ClearCorners(); return; }

            Rect rect = mapDisplay.rectTransform.rect;
            float maxDist = _worldSide * 1.5f;
            for (int i = 0; i < 4; i++)
            {
                Ray ray = _mainCam.ViewportPointToRay(ViewportCorners[i]);
                Vector3 g = MinimapMath.ProjectToGround(ray, _groundY, maxDist);
                _trapezoid[i] = MinimapMath.WorldToLocal(g, _worldMin, _worldSide, rect, false);   // mask clips the overflow
            }
            _frustum.SetCorners(_trapezoid[0], _trapezoid[1], _trapezoid[2], _trapezoid[3]);
        }

        // ── Fog overlay ───────────────────────────────────────────────

        private void UpdateFogOverlay()
        {
            if (_fogImage == null || mapDisplay == null) return;
            var vis = VisibilityService.Instance;
            var grid = vis != null ? vis.GridOf(GameAuthority.LocalSlot) : null;
            if (grid == null)
            {
                if (_fogImage.enabled) _fogImage.enabled = false;
                return;
            }

            int w = grid.Width, h = grid.Height;
            if (_fogTexture == null || _fogTexture.width != w || _fogTexture.height != h)
            {
                if (_fogTexture != null) Destroy(_fogTexture);
                _fogTexture = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    name = "MinimapFog",
                    filterMode = FilterMode.Bilinear,   // soft fog edges
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave
                };
                _fogPixels = new Color32[w * h];
                _fogLast = new byte[w * h];
                _fogForceFull = true;
                _fogImage.texture = _fogTexture;
            }

            bool changed = MinimapMath.FillFogPixels(grid.Raw, _fogPixels, _fogLast, fogUnexplored, fogExplored, fogVisible, _fogForceFull);
            if (changed)
            {
                _fogTexture.SetPixels32(_fogPixels);
                _fogTexture.Apply(false);
            }
            _fogForceFull = false;

            // place the fog image over the grid's world rect
            Rect rect = mapDisplay.rectTransform.rect;
            Vector3 a = new Vector3(grid.Origin.x, 0f, grid.Origin.y);
            Vector3 b = new Vector3(grid.Origin.x + w * grid.CellSize, 0f, grid.Origin.y + h * grid.CellSize);
            Vector2 la = MinimapMath.WorldToLocal(a, _worldMin, _worldSide, rect, false);
            Vector2 lb = MinimapMath.WorldToLocal(b, _worldMin, _worldSide, rect, false);
            var frt = _fogImage.rectTransform;
            Vector2 centre = (la + lb) * 0.5f, size = lb - la;
            if ((frt.anchoredPosition - centre).sqrMagnitude > 0.01f) frt.anchoredPosition = centre;
            if ((frt.sizeDelta - size).sqrMagnitude > 0.01f) frt.sizeDelta = size;
            _fogImage.color = Color.white;
            if (!_fogImage.enabled) _fogImage.enabled = true;
        }

        // ── Blips: Resources, Buildings, Units & Animals ──────────────────

        private enum BuildingIcon : byte { Normal, TownCenter, Wonder, Wall }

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

        private Image PlaceBlip(Vector3 world, Sprite sprite, Color color, float size)
        {
            var blip = GetBlip();
            blip.sprite = sprite;
            blip.color = color;
            var rt = blip.rectTransform;
            Vector2 pos = WorldToMinimapLocal(world);
            if ((rt.anchoredPosition - pos).sqrMagnitude > 0.0025f) rt.anchoredPosition = pos;
            var sz = new Vector2(size, size);
            if (rt.sizeDelta != sz) rt.sizeDelta = sz;
            return blip;
        }

        private void BringToFront(Image blip)
        {
            if (blip.transform.GetSiblingIndex() < _activeBlipCount - 1) blip.transform.SetAsLastSibling();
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

        // Building kind is cached per instance: CanonicalBuildingId lower-cases a string on every call
        private readonly Dictionary<Building, BuildingIcon> _iconKindCache = new Dictionary<Building, BuildingIcon>(new RefComparer());

        private BuildingIcon IconKindOf(Building b)
        {
            if (_iconKindCache.TryGetValue(b, out var kind)) return kind;
            string id = b.CanonicalBuildingId;
            if (string.Equals(id, "town_center", StringComparison.OrdinalIgnoreCase)) kind = BuildingIcon.TownCenter;
            else if (string.Equals(id, "wonder", StringComparison.OrdinalIgnoreCase)) kind = BuildingIcon.Wonder;
            else if (string.Equals(id, "wall", StringComparison.OrdinalIgnoreCase)) kind = BuildingIcon.Wall;
            else kind = BuildingIcon.Normal;
            _iconKindCache[b] = kind;
            return kind;
        }

        private static Sprite SpriteFor(BuildingIcon kind)
        {
            switch (kind)
            {
                case BuildingIcon.TownCenter: return MinimapArt.Keep();
                case BuildingIcon.Wonder: return MinimapArt.Wonder();
                default: return MinimapArt.Square();
            }
        }

        private float SizeFor(BuildingIcon kind)
        {
            switch (kind)
            {
                case BuildingIcon.TownCenter: return townCenterIconSize;
                case BuildingIcon.Wonder: return wonderIconSize;
                case BuildingIcon.Wall: return wallIconSize;
                default: return buildingIconSize;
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

        private void RememberBuilding(Building b, BuildingIcon kind)
        {
            _rememberedBuildings[b] = new BuildingMemory
            {
                Position = b.transform.position,
                HalfExtents = VisibilityService.FootprintHalfExtents(b),
                Owner = b.Owner,
                IsTownCenter = kind == BuildingIcon.TownCenter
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

                var c = Color.Lerp(GetPlayerColor(m.Owner), RememberedTint, 0.6f);
                c.a = 0.75f;
                var kind = m.IsTownCenter ? BuildingIcon.TownCenter : BuildingIcon.Normal;
                PlaceBlip(m.Position, SpriteFor(kind), c, SizeFor(kind) * 0.9f);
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
            bool skipWood = _terrainCaptured && !drawWoodWhenMapCaptured;

            // 1. Resources (subtle): gold/stone gems, trees as soft dots, berries/carcasses small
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
                    var type = node.ResourceType;
                    if (!isSelected && skipWood && type == ResourceType.Wood) continue;

                    if (isSelected) BringToFront(PlaceBlip(pos, MinimapArt.Diamond(), selectedColor, mineIconSize + 2f));
                    else if (type == ResourceType.Gold) PlaceBlip(pos, MinimapArt.Diamond(), goldColor, mineIconSize);
                    else if (type == ResourceType.Stone) PlaceBlip(pos, MinimapArt.Diamond(), stoneColor, mineIconSize);
                    else if (type == ResourceType.Wood) PlaceBlip(pos, MinimapArt.SoftDot(), woodColor, treeIconSize);
                    else if (node.NodeDefId == "food_carcass" || node.TryGetComponent<AnimalAI>(out _))
                        PlaceBlip(pos, MinimapArt.Dot(), animalColor, forageIconSize + 0.5f);
                    else PlaceBlip(pos, MinimapArt.Dot(), berryColor, forageIconSize);
                }
            }

            // 2. Buildings: own always, enemy while visible (then remembered greyed); team colour, white when selected
            var buildings = Building.Active;
            if (buildings != null)
            {
                if (_iconKindCache.Count > 2 * buildings.Count + 64) _iconKindCache.Clear();
                for (int i = 0; i < buildings.Count; i++)
                {
                    var b = buildings[i];
                    if (b == null || b.IsDead) continue;
                    _aliveBuildingIds.Add(b);

                    bool isFriendly = b.Owner == localSlot;
                    bool isVisible = isFriendly || visService == null || visService.IsBuildingVisibleTo(localSlot, b);
                    if (!isVisible) continue;

                    var kind = IconKindOf(b);
                    if (!isFriendly && fogGrid != null && (b.Owner == PlayerSlot.P1 || b.Owner == PlayerSlot.P2)) RememberBuilding(b, kind);

                    bool isSelected = hasSelection && (b.TryGetComponent<Selectable>(out var bSel) && bSel.IsSelected);
                    var blip = PlaceBlip(b.transform.position, SpriteFor(kind), isSelected ? selectedColor : GetPlayerColor(b.Owner), SizeFor(kind) + (isSelected ? 2f : 0f));
                    if (isSelected) BringToFront(blip);
                }
            }

            DrawRememberedBuildings(fogGrid);

            // 3. Units: own always, enemy/animals only while visible; outlined round dots
            var units = Unit.Active;
            if (units != null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    var u = units[i];
                    if (u == null || u.IsDead) continue;

                    bool isAnimal = u.Role == UnitRole.Animal || u.TryGetComponent<AnimalAI>(out _);
                    bool isFriendly = !isAnimal && u.Owner == localSlot;
                    bool isVisible = isFriendly || visService == null || visService.IsVisibleTo(localSlot, u.transform.position);
                    if (!isVisible) continue;

                    bool isSelected = hasSelection && ((u.Selectable != null && u.Selectable.IsSelected) ||
                                      (u.TryGetComponent<Selectable>(out var sComp) && sComp.IsSelected));

                    if (isSelected) BringToFront(PlaceBlip(u.transform.position, MinimapArt.Dot(), selectedColor, selectedUnitIconSize));
                    else if (isAnimal) PlaceBlip(u.transform.position, MinimapArt.Dot(), animalColor, forageIconSize + 0.5f);
                    else PlaceBlip(u.transform.position, MinimapArt.Dot(), GetPlayerColor(u.Owner), unitIconSize);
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

        private readonly List<Image> _waypointMarkerPool = new List<Image>();
        private int _activeWaypointMarkerCount;
        /// <summary>
        /// Groups units sharing a queued route: point count + first/last point (0.1 m grid). A value tuple, so building
        /// the key every frame for every selected unit allocates nothing (it used to concatenate a string).
        /// </summary>
        public static (int count, int lastX, int lastZ, int firstX, int firstZ) RouteGroupKey(List<Vector3> pts)
        {
            var last = pts[pts.Count - 1];
            return (pts.Count, Mathf.RoundToInt(last.x * 10f), Mathf.RoundToInt(last.z * 10f),
                    Mathf.RoundToInt(pts[0].x * 10f), Mathf.RoundToInt(pts[0].z * 10f));
        }

        private readonly Dictionary<(int count, int lastX, int lastZ, int firstX, int firstZ), (Vector3 sum, int n, List<Vector3> pts)> _minimapRouteGroups =
            new Dictionary<(int, int, int, int, int), (Vector3, int, List<Vector3>)>();

        private Image GetWaypointMarker()
        {
            if (_pathsContainer == null) EnsureMinimapContainers();
            if (_activeWaypointMarkerCount < _waypointMarkerPool.Count)
            {
                var existing = _waypointMarkerPool[_activeWaypointMarkerCount++];
                if (existing != null)
                {
                    existing.gameObject.SetActive(true);
                    return existing;
                }
            }

            var go = new GameObject("WaypointDot", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_pathsContainer, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var img = go.GetComponent<Image>();
            img.sprite = MinimapArt.Diamond();
            img.raycastTarget = false;
            _waypointMarkerPool.Add(img);
            _activeWaypointMarkerCount = _waypointMarkerPool.Count;
            return img;
        }

        private void DrawMinimapSegment(Vector3 worldA, Vector3 worldB, Color col, float thickness = 1.6f)
        {
            Vector2 localA = WorldToMinimapLocal(worldA);
            Vector2 localB = WorldToMinimapLocal(worldB);
            Vector2 diff = localB - localA;
            float dist = diff.magnitude;
            if (dist <= 2f) return;

            var lineImg = GetLine();
            var rt = lineImg.rectTransform;
            rt.sizeDelta = new Vector2(dist, thickness);
            rt.anchoredPosition = localA + diff * 0.5f;
            float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
            rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            lineImg.color = col;
        }

        private void ResetLines()
        {
            for (int i = 0; i < _linePool.Count; i++)
            {
                if (_linePool[i] != null && _linePool[i].gameObject.activeSelf) _linePool[i].gameObject.SetActive(false);
            }
            _activeLineCount = 0;
            for (int i = 0; i < _waypointMarkerPool.Count; i++)
            {
                if (_waypointMarkerPool[i] != null && _waypointMarkerPool[i].gameObject.activeSelf) _waypointMarkerPool[i].gameObject.SetActive(false);
            }
            _activeWaypointMarkerCount = 0;
            if (_destinationMarker != null) _destinationMarker.gameObject.SetActive(false);
        }

        private void UpdatePathLines()
        {
            ResetLines();

            var selMgr = SelectionManager.Instance;
            var selectedList = selMgr != null ? selMgr.SelectedUnits : null;
            if (selectedList == null || selectedList.Count == 0) return;

            var routeBook = selMgr.Routes;
            _minimapRouteGroups.Clear();
            Vector3? lastDest = null;

            for (int i = 0; i < selectedList.Count; i++)
            {
                var sel = selectedList[i];
                if (sel == null) continue;
                if (!sel.TryGetComponent<Unit>(out var u) || u.IsDead || u.Owner != GameAuthority.LocalSlot) continue;

                // 1. Queued Shift+Right-Click multi-waypoint route: group shared routes & draw all legs + dots
                var queuedRoute = routeBook != null ? routeBook.Get(sel) : null;
                if (queuedRoute != null && queuedRoute.Queued && queuedRoute.Points.Count > 0)
                {
                    var pts = queuedRoute.Points;
                    var key = RouteGroupKey(pts);
                    if (_minimapRouteGroups.TryGetValue(key, out var grp))
                        _minimapRouteGroups[key] = (grp.sum + u.transform.position, grp.n + 1, grp.pts);
                    else
                        _minimapRouteGroups[key] = (u.transform.position, 1, pts);
                    continue;
                }

                // 2. Standard single-leg move order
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
                        DrawMinimapSegment(startWorld, endWorld, pathLineColor, 1.5f);
                    }
                }
            }

            // Render multi-waypoint routes (lines + diamond dot at every waypoint)
            Color queuedLineCol = new Color(0.32f, 1.0f, 0.56f, 0.92f);
            Color intermediateDotCol = new Color(0.35f, 1.0f, 0.58f, 1.0f);
            foreach (var grp in _minimapRouteGroups.Values)
            {
                Vector3 from = grp.sum / grp.n;
                for (int p = 0; p < grp.pts.Count; p++)
                {
                    Vector3 to = grp.pts[p];
                    DrawMinimapSegment(from, to, queuedLineCol, 1.8f);

                    bool isFinal = p == grp.pts.Count - 1;
                    var dot = GetWaypointMarker();
                    var drt = dot.rectTransform;
                    drt.anchoredPosition = WorldToMinimapLocal(to);
                    drt.sizeDelta = isFinal ? new Vector2(9.5f, 9.5f) : new Vector2(7f, 7f);
                    dot.color = isFinal ? destinationColor : intermediateDotCol;
                    dot.transform.SetAsLastSibling();

                    from = to;
                }
            }

            // Standard single-order destination waypoint gem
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
                    _destinationMarker = markerGo.GetComponent<Image>();
                    _destinationMarker.sprite = MinimapArt.Diamond();
                    _destinationMarker.raycastTarget = false;
                }

                _destinationMarker.gameObject.SetActive(true);
                _destinationMarker.rectTransform.anchoredPosition = WorldToMinimapLocal(lastDest.Value);
                _destinationMarker.color = destinationColor;
                _destinationMarker.transform.SetAsLastSibling();
            }
        }

        // ── Alert Pings (pulsing rings) ─────────────────────────────────

        /// <summary>Expanding red rings on the minimap at the given world position (attack alert).</summary>
        public void TriggerAttackPing(Vector3 worldPos)
        {
            TriggerPing(worldPos, attackPingColor);
        }

        /// <summary>Expanding rings in the given colour; a ping near an active one refreshes it instead.</summary>
        public void TriggerPing(Vector3 worldPos, Color tint)
        {
            EnsureMinimapContainers();

            for (int i = 0; i < _activePings.Count; i++)
            {
                var existing = _activePings[i];
                if (existing != null && existing.IsActive && Vector3.Distance(existing.WorldPos, worldPos) < 18f)
                {
                    existing.StartTime = Application.isPlaying ? Time.time : 0f;
                    existing.WorldPos = worldPos;
                    existing.Tint = tint;
                    UpdatePingVisual(existing, 0f);
                    return;
                }
            }

            var ping = GetPingFromPool();
            ping.WorldPos = worldPos;
            ping.StartTime = Application.isPlaying ? Time.time : 0f;
            ping.Duration = 3f;
            ping.Tint = tint;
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

        private const float PingWavePeriod = 0.9f;
        private const float PingWaveGap = 0.3f;

        private void UpdatePingVisual(PingItem p, float elapsed)
        {
            if (p == null || p.RootRect == null) return;

            p.RootRect.anchoredPosition = WorldToMinimapLocal(p.WorldPos);
            Color tint = p.Tint;

            if (p.CenterDot != null)
            {
                var c = tint;
                c.a = Mathf.Lerp(0.45f, 1.0f, Mathf.PingPong(elapsed * 6f, 1f));
                p.CenterDot.color = c;
            }

            for (int w = 0; w < p.Rings.Length; w++)
            {
                var ring = p.Rings[w];
                if (ring == null) continue;

                // staggered waves keep pulsing for the whole ping (they used to stop after 1.6 s of 2.2 s)
                float waveElapsed = elapsed - w * PingWaveGap;
                if (waveElapsed >= 0f && elapsed < p.Duration)
                {
                    float t = (waveElapsed % PingWavePeriod) / PingWavePeriod;
                    float radius = Mathf.Lerp(4f, pingMaxRadius, Mathf.Sqrt(t));
                    ring.rectTransform.sizeDelta = new Vector2(radius * 2f, radius * 2f);
                    var c = tint;
                    c.a = Mathf.Clamp01(1f - t) * 0.9f * Mathf.Clamp01((p.Duration - elapsed) / 0.6f);
                    ring.color = c;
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

            // centre gem with dark outline
            var dotGo = new GameObject("CenterDot", typeof(RectTransform), typeof(Image));
            dotGo.transform.SetParent(pingGo.transform, false);
            var dotRt = dotGo.GetComponent<RectTransform>();
            dotRt.anchorMin = new Vector2(0.5f, 0.5f);
            dotRt.anchorMax = new Vector2(0.5f, 0.5f);
            dotRt.pivot = new Vector2(0.5f, 0.5f);
            dotRt.sizeDelta = new Vector2(9f, 9f);
            var dotImg = dotGo.GetComponent<Image>();
            dotImg.sprite = MinimapArt.Diamond();
            dotImg.raycastTarget = false;
            dotImg.color = attackPingColor;

            var rings = new Image[3];
            var ringSprite = GetOrCreateRingSprite();
            for (int w = 0; w < 3; w++)
            {
                var ringGo = new GameObject($"Ring_{w}", typeof(RectTransform), typeof(Image));
                ringGo.transform.SetParent(pingGo.transform, false);
                ringGo.transform.SetAsFirstSibling();   // rings under the centre gem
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
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.name = "MinimapPingRing";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            float center = (size - 1) * 0.5f;
            float outerRadius = center - 1f;
            float innerRadius = outerRadius * 0.80f;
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
            tex.Apply(true);
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _ringSprite;
        }
    }
}
