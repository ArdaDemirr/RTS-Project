using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Emberfront.UI.TacticalHUD
{
    /// <summary>
    /// Controls the [MCP] Taktiksel Danışman collapsible drawer and renders
    /// a live 3D studio portrait bust (Warcraft III / Dota 2 / Doom style)
    /// with phoneme mouth switching and a talking-animation foundation.
    /// </summary>
    public class McpViewportUI : MonoBehaviour
    {
        [Header("Header & Slide Drawer")]
        [SerializeField] private Button toggleButton;
        [SerializeField] private TextMeshProUGUI toggleArrowText;
        [SerializeField] private TextMeshProUGUI headerText;
        [SerializeField] private GameObject contentPanel;
        [SerializeField] private float expandedAnchoredY = 0f;
        [SerializeField] private float topBarVisibleHeight = 46f;
        [SerializeField] private float slideDuration = 0.24f;

        [Header("Commander Viewport & Text")]
        [SerializeField] private RawImage commanderViewportImage;
        [SerializeField] private GameObject adviceBannerRoot;
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private TextMeshProUGUI adviceMessageText;

        [Header("Portrait Assets")]
        [SerializeField] private McpPortraitCatalog portraitCatalog;
        [SerializeField] private int renderWidth = 600;
        [SerializeField] private int renderHeight = 400;
        [SerializeField] private float portraitFov = 26f;

        [Header("Action Buttons")]
        [SerializeField] private Button adviceActionButton1;
        [SerializeField] private Button adviceActionButton2;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly Vector3 StudioOrigin = new Vector3(-9500f, -5000f, -9500f);
        // Dedicated layer (ProjectSettings/TagManager): the portrait camera culls only the stage, no other camera needs it
        private const string StageLayerName = "PortraitStage";

        private RectTransform _panelRect;
        private bool _isExpanded = true;
        private float _slideProgress = 1f;
        private float _collapsedAnchoredY;
        private bool _drawerMetricsInitialized;

        // 3D Studio Rig runtime objects
        private GameObject _studioRoot;
        private Camera _portraitCamera;
        private RenderTexture _portraitRT;
        private GameObject _unitInstance;
        private Animator _unitAnimator;
        private Transform _headBone;
        private Renderer _mouthRenderer;
        private Material _mouthRuntimeMat;
        private Material _backdropMat;

        // Mouth / talk animation state
        private readonly Dictionary<string, Texture2D> _mouthByName = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Texture2D> _speechPool = new List<Texture2D>();
        private Texture2D _idleMouthTexture;
        private bool _isTalking;
        private float _talkTimerRemaining;
        private float _nextVisemeSwitchTime;
        private int _lastVisemeIndex = -1;
        private float _talkPhase;

        // Fog isolation state during RenderPipelineManager callback
        private bool _savedFogState;
        private bool _fogOverridden;

        public bool IsExpanded => _isExpanded;
        public bool IsTalking => _isTalking;
        public RenderTexture PortraitRenderTexture => _portraitRT;
        public bool ExternalPortraitRequested { get; set; }

        private void Awake()
        {
            _panelRect = GetComponent<RectTransform>();

            if (toggleButton != null)
            {
                toggleButton.onClick.AddListener(ToggleExpanded);
                if (toggleArrowText == null)
                {
                    toggleArrowText = toggleButton.GetComponentInChildren<TextMeshProUGUI>(true);
                }
            }

            if (portraitCatalog == null)
            {
                portraitCatalog = Resources.Load<McpPortraitCatalog>("McpPortraitCatalog");
            }

            InitializeDrawerMetrics();
            ClearDefaultPlaceholderTexts();
            ApplyArrowGlyph();
            BuildPortraitStudio();
            // TASKS 7.22: Unified into AiCommanderPanel — hide legacy bottom drawer visuals while keeping 3D studio alive
            HideLegacyDrawerVisuals();
        }

        public void HideLegacyDrawerVisuals()
        {
            if (_hideGroup == null) _hideGroup = GetComponent<CanvasGroup>();
            if (_hideGroup == null) _hideGroup = gameObject.AddComponent<CanvasGroup>();
            _hideGroup.alpha = 0f;
            _hideGroup.blocksRaycasts = false;
            _hideGroup.interactable = false;
            _isExpanded = false;
            _slideProgress = 0f;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;

            if (_portraitCamera != null)
            {
                _portraitCamera.enabled = _isExpanded || _slideProgress > 0.01f;
            }
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;

            if (_portraitCamera != null)
            {
                _portraitCamera.enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (toggleButton != null)
            {
                toggleButton.onClick.RemoveListener(ToggleExpanded);
            }

            if (commanderViewportImage != null)
            {
                commanderViewportImage.texture = null;
            }

            if (_portraitCamera != null)
            {
                _portraitCamera.targetTexture = null;
            }

            if (_portraitRT != null)
            {
                _portraitRT.Release();
                Destroy(_portraitRT);
                _portraitRT = null;
            }

            if (_mouthRuntimeMat != null)
            {
                Destroy(_mouthRuntimeMat);
                _mouthRuntimeMat = null;
            }

            if (_backdropMat != null)
            {
                Destroy(_backdropMat);
                _backdropMat = null;
            }

            if (_studioRoot != null)
            {
                Destroy(_studioRoot);
                _studioRoot = null;
            }
        }

        private CanvasGroup _hideGroup;

        // The legacy bottom drawer is permanently hidden (7.22 unified into AiCommanderPanel); keep CanvasGroup hidden.
        private void UpdateHiddenWhenMatchOver()
        {
            if (_hideGroup == null) _hideGroup = GetComponent<CanvasGroup>();
            if (_hideGroup == null) _hideGroup = gameObject.AddComponent<CanvasGroup>();
            _hideGroup.alpha = 0f;
            _hideGroup.blocksRaycasts = false;
            _hideGroup.interactable = false;
        }

        private void Update()
        {
            UpdateHiddenWhenMatchOver();
            // LocalSlot can change after the portrait spawned (online client becomes P2): respawn with the right team material
            // After a disconnect GameAuthority resets to P1/offline: keep the online team colour instead of flipping to blue.
            if (_unitPrefab != null && _unitInstance != null && Emberfront.Core.GameAuthority.LocalSlot != _spawnedSlot
                && (Emberfront.Core.GameAuthority.IsOnline || !_spawnedOnline))
                SpawnUnitVisual(_unitPrefab);
            UpdateSlideDrawer();
            UpdateTalkState();
            UpdatePortraitCameraSchedule();
        }

        private float _nextPortraitRenderTime;

        private void UpdatePortraitCameraSchedule()
        {
            if (_portraitCamera == null) return;
            var m = Emberfront.Gameplay.MatchController.Instance;
            bool over = m != null && m.IsOver;
            bool localVisible = _isExpanded && contentPanel != null && contentPanel.activeInHierarchy && _slideProgress >= 0.05f;
            if (over || (!localVisible && !ExternalPortraitRequested))
            {
                if (_portraitCamera.enabled) _portraitCamera.enabled = false;
                return;
            }

            float interval = _isTalking ? 0.033f : 0.066f;
            if (Time.unscaledTime >= _nextPortraitRenderTime)
            {
                _nextPortraitRenderTime = Time.unscaledTime + interval;
                _portraitCamera.enabled = true;
            }
            else if (_portraitCamera.enabled)
            {
                _portraitCamera.enabled = false;
            }
        }

        private void LateUpdate()
        {
            UpdateProceduralHeadMotion();
        }

        public void ToggleExpanded()
        {
            SetExpanded(!_isExpanded);
        }

        public void SetExpanded(bool expanded)
        {
            if (_isExpanded == expanded && _drawerMetricsInitialized)
            {
                return;
            }

            _isExpanded = expanded;
            InitializeDrawerMetrics();
            ApplyArrowGlyph();

            if (_isExpanded)
            {
                if (contentPanel != null) contentPanel.SetActive(true);
                _nextPortraitRenderTime = 0f;
            }
            else
            {
                if (_portraitCamera != null) _portraitCamera.enabled = false;
            }
        }

        /// <summary>
        /// Immediately snaps the drawer expanded/collapsed without waiting for animation.
        /// </summary>
        public void SetExpandedImmediate(bool expanded)
        {
            _isExpanded = expanded;
            InitializeDrawerMetrics();
            _slideProgress = expanded ? 1f : 0f;
            ApplySlidePosition(_slideProgress);
            ApplyArrowGlyph();

            if (contentPanel != null) contentPanel.SetActive(expanded);
            if (!expanded && _portraitCamera != null) _portraitCamera.enabled = false;
            else _nextPortraitRenderTime = 0f;
        }

        /// <summary>
        /// Displays an advisor message across the lower portrait subtitle strip and triggers speaking animation.
        /// </summary>
        public void PostAdvice(string title, string message)
        {
            bool hasTitle = !string.IsNullOrWhiteSpace(title);
            bool hasMsg = !string.IsNullOrWhiteSpace(message);

            if (adviceBannerRoot != null)
            {
                adviceBannerRoot.SetActive(hasTitle || hasMsg);
            }

            if (statusText != null)
            {
                statusText.text = hasTitle ? title : string.Empty;
                statusText.gameObject.SetActive(hasTitle);
            }

            if (adviceMessageText != null)
            {
                adviceMessageText.text = hasMsg ? message : string.Empty;
                adviceMessageText.gameObject.SetActive(hasMsg);
            }

            if (!_isExpanded)
            {
                SetExpanded(true);
            }

            PlayTalkBurst(TalkDurationFor(message));
        }

        /// <summary>Talking time that follows the subtitle length (about 22 chars per second, 1.6 to 7 s).</summary>
        public static float TalkDurationFor(string message)
        {
            int len = string.IsNullOrWhiteSpace(message) ? 0 : message.Trim().Length;
            return Mathf.Clamp(0.8f + len * 0.045f, 1.6f, 7f);
        }

        /// <summary>
        /// Shows a short status line (e.g. "thinking") on the portrait strip without opening the drawer and without talking.
        /// </summary>
        public void ShowStatus(string title, string message)
        {
            if (adviceBannerRoot != null) adviceBannerRoot.SetActive(true);
            if (statusText != null)
            {
                statusText.text = title ?? string.Empty;
                statusText.gameObject.SetActive(!string.IsNullOrEmpty(title));
            }
            if (adviceMessageText != null)
            {
                adviceMessageText.text = message ?? string.Empty;
                adviceMessageText.gameObject.SetActive(!string.IsNullOrEmpty(message));
            }
        }

        /// <summary>
        /// Clears any visible advisor text underneath/across the portrait.
        /// </summary>
        public void ClearAdvice()
        {
            ClearDefaultPlaceholderTexts();
        }

        /// <summary>
        /// Starts or stops continuous phoneme mouth + head talking animation (e.g. synced with future voiceover).
        /// </summary>
        public void SetTalking(bool talking, float autoStopDuration = -1f)
        {
            _isTalking = talking;
            _talkTimerRemaining = talking && autoStopDuration > 0f ? autoStopDuration : -1f;

            if (!talking)
            {
                SetMouthTexture(_idleMouthTexture);
                _lastVisemeIndex = -1;
            }
            else
            {
                _nextVisemeSwitchTime = 0f;
                _talkPhase = 0f;
                if (_speechPool.Count > 0)
                {
                    SetMouthTexture(_speechPool[0]);
                }
            }
        }

        /// <summary>
        /// Plays a timed talking burst across the speech viseme set, returning smoothly to idle smile afterward.
        /// </summary>
        public void PlayTalkBurst(float duration = 2.2f)
        {
            SetTalking(true, Mathf.Max(0.25f, duration));
        }

        /// <summary>
        /// Sets the static idle/reactive mouth expression (e.g. "SMILE", "GRIN", "SNARL") and remembers it as the idle pose.
        /// </summary>
        public void SetExpression(string mouthShapeName)
        {
            if (string.IsNullOrWhiteSpace(mouthShapeName)) return;
            if (_mouthByName.TryGetValue(mouthShapeName.Trim(), out Texture2D tex) && tex != null)
            {
                _idleMouthTexture = tex;
                if (!_isTalking)
                {
                    SetMouthTexture(tex);
                }
            }
        }

        /// <summary>
        /// Swaps the rendered 3D portrait unit/commander prefab dynamically at runtime.
        /// </summary>
        public void SetCommanderPrefab(GameObject unitPrefab)
        {
            if (unitPrefab == null) return;
            EnsureStudioRoot();
            SpawnUnitVisual(unitPrefab);
        }

        private void InitializeDrawerMetrics()
        {
            if (_panelRect == null) return;

            float height = _panelRect.rect.height;
            if (height <= 1f) height = _panelRect.sizeDelta.y;
            if (height <= 1f) height = 252f;

            if (!_drawerMetricsInitialized)
            {
                expandedAnchoredY = _panelRect.anchoredPosition.y;
                _drawerMetricsInitialized = true;
            }

            _collapsedAnchoredY = -(height - topBarVisibleHeight);
        }

        private void UpdateSlideDrawer()
        {
            if (_panelRect == null) return;

            float target = _isExpanded ? 1f : 0f;
            if (Mathf.Approximately(_slideProgress, target))
            {
                if (!_isExpanded)
                {
                    if (contentPanel != null && contentPanel.activeSelf) contentPanel.SetActive(false);
                    if (_portraitCamera != null && _portraitCamera.enabled) _portraitCamera.enabled = false;
                }
                return;
            }

            float speed = slideDuration > 0.01f ? 1f / slideDuration : 10f;
            _slideProgress = Mathf.MoveTowards(_slideProgress, target, Time.unscaledDeltaTime * speed);
            ApplySlidePosition(_slideProgress);

            if (!_isExpanded && _slideProgress <= 0.001f)
            {
                _slideProgress = 0f;
                ApplySlidePosition(0f);
                if (contentPanel != null) contentPanel.SetActive(false);
                if (_portraitCamera != null) _portraitCamera.enabled = false;
            }
        }

        private void ApplySlidePosition(float linearT)
        {
            if (_panelRect == null) return;
            float eased = linearT * linearT * (3f - 2f * linearT);
            Vector2 pos = _panelRect.anchoredPosition;
            pos.y = Mathf.Lerp(_collapsedAnchoredY, expandedAnchoredY, eased);
            _panelRect.anchoredPosition = pos;
        }

        private void ApplyArrowGlyph()
        {
            if (toggleArrowText != null)
            {
                toggleArrowText.text = _isExpanded ? "▼" : "▲";
            }
        }

        private void ClearDefaultPlaceholderTexts()
        {
            if (adviceBannerRoot != null)
            {
                adviceBannerRoot.SetActive(false);
            }

            if (statusText != null)
            {
                statusText.text = string.Empty;
                statusText.gameObject.SetActive(false);
            }

            if (adviceMessageText != null)
            {
                adviceMessageText.text = string.Empty;
                adviceMessageText.gameObject.SetActive(false);
            }
        }

        private void BuildPortraitStudio()
        {
            if (commanderViewportImage == null)
            {
                Transform vpChild = transform.Find("McpContent/PortraitFrame/CommanderViewport");
                if (vpChild != null) commanderViewportImage = vpChild.GetComponent<RawImage>();
            }

            if (commanderViewportImage == null) return;

            EnsureRenderTexture();
            EnsureStudioRoot();
            CacheMouthTextures();

            if (portraitCatalog != null && portraitCatalog.defaultUnitPrefab != null)
            {
                SpawnUnitVisual(portraitCatalog.defaultUnitPrefab);
            }
        }

        private void EnsureRenderTexture()
        {
            int w = Mathf.Max(256, renderWidth);
            int h = Mathf.Max(160, renderHeight);

            if (_portraitRT == null || _portraitRT.width != w || _portraitRT.height != h)
            {
                if (_portraitRT != null)
                {
                    _portraitRT.Release();
                    Destroy(_portraitRT);
                }

                _portraitRT = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
                {
                    name = "MCP_CommanderPortrait_RT",
                    // DX11 forbids MSAA (antiAliasing > 1) combined with autoGenerateMips=true.
                    // Using antiAliasing=1 + Trilinear mipmaps eliminates downscale pixelation cleanly on DX11.
                    antiAliasing = 1,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 4,
                    useMipMap = true,
                    autoGenerateMips = true
                };
                _portraitRT.Create();
            }

            commanderViewportImage.texture = _portraitRT;
            commanderViewportImage.color = Color.white;
        }

        private void EnsureStudioRoot()
        {
            if (_studioRoot != null) return;

            _studioRoot = new GameObject("MCP_PortraitStudio_Rig");
            _studioRoot.transform.position = StudioOrigin;

            // Straight frontal portrait camera centered directly in front of the unit
            var camGo = new GameObject("PortraitCamera");
            camGo.transform.SetParent(_studioRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0.00f, 1.56f, 1.56f);
            camGo.transform.LookAt(_studioRoot.transform.position + new Vector3(0.00f, 1.535f, 0.00f), Vector3.up);

            _portraitCamera = camGo.AddComponent<Camera>();
            _portraitCamera.clearFlags = CameraClearFlags.SolidColor;
            _portraitCamera.backgroundColor = new Color(0.038f, 0.056f, 0.042f, 1f);
            _portraitCamera.fieldOfView = portraitFov;
            _portraitCamera.nearClipPlane = 0.25f;
            _portraitCamera.farClipPlane = 8f;
            _portraitCamera.allowHDR = false;   // no post-processing on this camera, so HDR only cost bandwidth
            _portraitCamera.allowMSAA = true;
            _portraitCamera.depth = -20f;
            _portraitCamera.targetTexture = _portraitRT;
            _portraitCamera.enabled = _isExpanded;

            ConfigurePortraitCameraUrp(_portraitCamera);

            // Matte dark tactical backdrop quad
            var backdropGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            backdropGo.name = "StudioBackdrop";
            DestroyImmediateSafe(backdropGo.GetComponent<Collider>());
            backdropGo.transform.SetParent(_studioRoot.transform, false);
            backdropGo.transform.localPosition = new Vector3(0.00f, 1.52f, -1.75f);
            backdropGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            backdropGo.transform.localScale = new Vector3(5.2f, 3.6f, 1f);
            // Build fix: the primitive's default material uses a non-URP shader (magenta in the player).
            // Resources/ShaderRefs/URP_Lit.mat exists so the URP Lit shader is always included in builds.
            var backdropRenderer = backdropGo.GetComponent<Renderer>();
            Material backdropMat = null;
            var urpLitRef = Emberfront.Gameplay.RuntimeShaders.RefMaterial("ShaderRefs/URP_Lit");
            if (urpLitRef != null) backdropMat = new Material(urpLitRef) { name = "StudioBackdrop_Mat" };
            else backdropMat = new Material(Emberfront.Gameplay.RuntimeShaders.Lit) { name = "StudioBackdrop_Mat" };
            if (backdropMat != null) backdropRenderer.sharedMaterial = backdropMat;
            else backdropMat = backdropRenderer.material;
            _backdropMat = backdropMat;
            if (backdropMat != null)
            {
                backdropMat.color = new Color(0.038f, 0.062f, 0.045f, 1f);
                if (backdropMat.HasProperty("_Smoothness")) backdropMat.SetFloat("_Smoothness", 0.04f);
                if (backdropMat.HasProperty("_Metallic")) backdropMat.SetFloat("_Metallic", 0f);
            }

            // Balanced frontal 3-point + dual rim studio lighting
            CreateStudioLight("KeyLight", new Vector3(-1.35f, 2.40f, 1.75f), new Color(1.0f, 0.96f, 0.90f), 2.55f, 8.0f);
            CreateStudioLight("FillLight", new Vector3(1.55f, 1.55f, 1.65f), new Color(0.72f, 0.88f, 1.0f), 2.0f, 8.0f);
            CreateStudioLight("RimLightLeft", new Vector3(-0.95f, 2.15f, -0.95f), new Color(0.48f, 1.0f, 0.56f), 2.4f, 2.6f);
            CreateStudioLight("RimLightRight", new Vector3(0.95f, 2.15f, -0.95f), new Color(0.48f, 1.0f, 0.56f), 2.2f, 2.6f);
            CreateStudioLight("BackdropGlow", new Vector3(0.00f, 1.56f, -1.35f), new Color(0.20f, 0.52f, 0.26f), 1.8f, 2.4f);

            ApplyStageLayer();
        }

        // Perf: render only the stage (was Everything: the camera culled the whole map each frame)
        private void ApplyStageLayer()
        {
            int layer = LayerMask.NameToLayer(StageLayerName);
            if (layer < 0 || _studioRoot == null) return;
            foreach (Transform t in _studioRoot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            if (_portraitCamera != null) _portraitCamera.cullingMask = 1 << layer;
        }

        private static void ConfigurePortraitCameraUrp(Camera cam)
        {
            Type urpDataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (urpDataType == null || cam == null) return;

            Component camData = cam.gameObject.AddComponent(urpDataType);
            if (camData == null) return;

            try
            {
                PropertyInfo postProp = urpDataType.GetProperty("renderPostProcessing", BindingFlags.Public | BindingFlags.Instance);
                if (postProp != null && postProp.CanWrite) postProp.SetValue(camData, false, null);

                PropertyInfo shadowProp = urpDataType.GetProperty("renderShadows", BindingFlags.Public | BindingFlags.Instance);
                if (shadowProp != null && shadowProp.CanWrite) shadowProp.SetValue(camData, false, null);

                // Select clean Forward renderer index 1 (no SSAO) if present on active URP asset
                RenderPipelineAsset rp = QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline : GraphicsSettings.defaultRenderPipeline;
                if (rp != null)
                {
                    FieldInfo rendererListField = rp.GetType().GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
                    Array rendererList = rendererListField != null ? rendererListField.GetValue(rp) as Array : null;
                    if (rendererList != null && rendererList.Length > 1)
                    {
                        MethodInfo setRendererMethod = urpDataType.GetMethod("SetRenderer", BindingFlags.Public | BindingFlags.Instance);
                        if (setRendererMethod != null)
                        {
                            setRendererMethod.Invoke(camData, new object[] { 1 });
                        }
                    }
                }
            }
            catch
            {
                // Safely ignore reflection mismatches across pipeline versions
            }
        }

        private void CreateStudioLight(string lightName, Vector3 localPos, Color color, float intensity, float range)
        {
            var go = new GameObject(lightName);
            go.transform.SetParent(_studioRoot.transform, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private GameObject _unitPrefab;
        private Emberfront.Core.PlayerSlot _spawnedSlot;
        private bool _spawnedOnline;

        private void SpawnUnitVisual(GameObject unitPrefab)
        {
            _unitPrefab = unitPrefab;
            _spawnedSlot = Emberfront.Core.GameAuthority.LocalSlot;
            _spawnedOnline = Emberfront.Core.GameAuthority.IsOnline;
            if (_unitInstance != null)
            {
                Destroy(_unitInstance);
                _unitInstance = null;
            }

            // Instantiate under an inactive holder first so gameplay scripts never run Awake/OnEnable
            var inactiveHolder = new GameObject("TempInactiveHolder");
            inactiveHolder.SetActive(false);

            _unitInstance = Instantiate(unitPrefab, inactiveHolder.transform);
            _unitInstance.name = "PortraitCommanderVisual";
            var teamColor = _unitInstance.GetComponent<Emberfront.Gameplay.TeamColor>();
            Material teamMat = teamColor != null ? teamColor.MaterialFor(Emberfront.Core.GameAuthority.LocalSlot) : null;
            StripGameplayComponents(_unitInstance);
            if (teamMat != null)
            {
                foreach (var r in _unitInstance.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int m = 0; m < mats.Length; m++)
                        if (mats[m] != null && mats[m].name == "M_ToySoldier_Green") { mats[m] = teamMat; changed = true; }
                    if (changed) r.sharedMaterials = mats;
                }
            }

            _unitInstance.transform.SetParent(_studioRoot.transform, false);
            _unitInstance.transform.localPosition = Vector3.zero;
            _unitInstance.transform.localRotation = Quaternion.identity;
            _unitInstance.transform.localScale = Vector3.one;
            DestroyImmediate(inactiveHolder);

            _unitAnimator = _unitInstance.GetComponentInChildren<Animator>(true);
            if (_unitAnimator != null)
            {
                _unitAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
                _unitAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _unitAnimator.speed = 0.85f;
            }

            _headBone = FindChildByNameRecursive(_unitInstance.transform, "Head");
            HideNonPortraitExtras(_unitInstance.transform);
            SetupMouthRenderer(_unitInstance.transform);
            ApplyStageLayer();
        }

        private static void StripGameplayComponents(GameObject root)
        {
            var navMeshType = Type.GetType("UnityEngine.AI.NavMeshAgent, UnityEngine.AIModule");
            var toRemove = new List<Component>();

            foreach (var comp in root.GetComponentsInChildren<Component>(true))
            {
                if (comp == null || comp is Transform || comp is Animator || comp is Renderer) continue;
                if (comp is Collider || comp is Rigidbody || comp is MonoBehaviour || (navMeshType != null && navMeshType.IsInstanceOfType(comp)))
                {
                    toRemove.Add(comp);
                }
            }

            // Remove leaves first across passes so [RequireComponent] constraints are always satisfied cleanly
            for (int pass = 0; pass < 8 && toRemove.Count > 0; pass++)
            {
                bool removedAny = false;
                for (int i = toRemove.Count - 1; i >= 0; i--)
                {
                    Component candidate = toRemove[i];
                    if (candidate == null)
                    {
                        toRemove.RemoveAt(i);
                        continue;
                    }

                    if (!HasRemainingDependent(candidate, toRemove))
                    {
                        DestroyImmediate(candidate);
                        toRemove.RemoveAt(i);
                        removedAny = true;
                    }
                }

                if (!removedAny) break;
            }
        }

        private static bool HasRemainingDependent(Component target, List<Component> remaining)
        {
            Type targetType = target.GetType();
            GameObject targetGo = target.gameObject;

            for (int i = 0; i < remaining.Count; i++)
            {
                Component other = remaining[i];
                if (other == null || other == target || other.gameObject != targetGo) continue;

                object[] attrs = other.GetType().GetCustomAttributes(typeof(RequireComponent), true);
                for (int a = 0; a < attrs.Length; a++)
                {
                    var req = (RequireComponent)attrs[a];
                    if ((req.m_Type0 != null && req.m_Type0.IsAssignableFrom(targetType)) ||
                        (req.m_Type1 != null && req.m_Type1.IsAssignableFrom(targetType)) ||
                        (req.m_Type2 != null && req.m_Type2.IsAssignableFrom(targetType)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void HideNonPortraitExtras(Transform root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Tool_", StringComparison.OrdinalIgnoreCase) ||
                    t.name.Equals("Beam", StringComparison.OrdinalIgnoreCase) ||
                    t.name.Equals("Ring", StringComparison.OrdinalIgnoreCase) ||
                    t.name.IndexOf("Selection", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    t.gameObject.SetActive(false);
                }
            }
        }

        private void SetupMouthRenderer(Transform root)
        {
            _mouthRenderer = null;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.IndexOf("Mouth", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _mouthRenderer = r;
                    break;
                }
            }

            if (_mouthRenderer == null) return;

            Material templateMat = portraitCatalog != null ? portraitCatalog.mouthDecalMaterial : null;
            if (templateMat != null)
            {
                if (_mouthRuntimeMat != null) Destroy(_mouthRuntimeMat);
                _mouthRuntimeMat = new Material(templateMat) { name = "MCP_MouthRuntime_Mat" };
                _mouthRenderer.sharedMaterial = _mouthRuntimeMat;
            }
            else if (_mouthRenderer.sharedMaterial != null)
            {
                if (_mouthRuntimeMat != null) Destroy(_mouthRuntimeMat);
                _mouthRuntimeMat = new Material(_mouthRenderer.sharedMaterial) { name = "MCP_MouthRuntime_Mat" };
                _mouthRenderer.sharedMaterial = _mouthRuntimeMat;
            }

            SetMouthTexture(_idleMouthTexture);
        }

        private void CacheMouthTextures()
        {
            _mouthByName.Clear();
            _speechPool.Clear();
            _idleMouthTexture = null;

            if (portraitCatalog == null) return;

            RegisterMouthTexture(portraitCatalog.smileTexture);
            RegisterMouthTexture(portraitCatalog.grinTexture);
            RegisterMouthTexture(portraitCatalog.snarlTexture);

            if (portraitCatalog.speechVisemeTextures != null)
            {
                foreach (Texture2D tex in portraitCatalog.speechVisemeTextures)
                {
                    if (tex == null) continue;
                    RegisterMouthTexture(tex);
                    _speechPool.Add(tex);
                }
            }

            _idleMouthTexture = portraitCatalog.smileTexture != null
                ? portraitCatalog.smileTexture
                : (_speechPool.Count > 0 ? _speechPool[0] : null);
        }

        private void RegisterMouthTexture(Texture2D tex)
        {
            if (tex == null) return;
            _mouthByName[tex.name] = tex;
        }

        private void SetMouthTexture(Texture2D tex)
        {
            if (_mouthRuntimeMat == null || tex == null) return;
            if (_mouthRuntimeMat.HasProperty(BaseMapId)) _mouthRuntimeMat.SetTexture(BaseMapId, tex);
            if (_mouthRuntimeMat.HasProperty(MainTexId)) _mouthRuntimeMat.SetTexture(MainTexId, tex);
        }

        private void UpdateTalkState()
        {
            if (!_isTalking) return;

            if (_talkTimerRemaining > 0f)
            {
                _talkTimerRemaining -= Time.unscaledDeltaTime;
                if (_talkTimerRemaining <= 0f)
                {
                    SetTalking(false);
                    return;
                }
            }

            _talkPhase += Time.unscaledDeltaTime;

            if (_speechPool.Count > 0 && Time.unscaledTime >= _nextVisemeSwitchTime)
            {
                int nextIdx;
                if (_speechPool.Count > 1)
                {
                    do
                    {
                        nextIdx = UnityEngine.Random.Range(0, _speechPool.Count);
                    } while (nextIdx == _lastVisemeIndex);
                }
                else
                {
                    nextIdx = 0;
                }

                _lastVisemeIndex = nextIdx;
                SetMouthTexture(_speechPool[nextIdx]);
                _nextVisemeSwitchTime = Time.unscaledTime + UnityEngine.Random.Range(0.075f, 0.135f);
            }
        }

        private void UpdateProceduralHeadMotion()
        {
            if (_headBone == null) return;

            float t = Time.unscaledTime;
            if (_isTalking)
            {
                float nod = Mathf.Sin(_talkPhase * 11.5f) * 3.2f + Mathf.Cos(_talkPhase * 5.2f) * 1.6f;
                float turn = Mathf.Sin(_talkPhase * 4.1f) * 4.5f;
                float tilt = Mathf.Cos(_talkPhase * 6.4f) * 2.1f;
                _headBone.localRotation *= Quaternion.Euler(nod, turn, tilt);
            }
            else
            {
                float idleYaw = Mathf.Sin(t * 0.9f) * 1.1f;
                float idlePitch = Mathf.Sin(t * 1.4f) * 0.9f;
                _headBone.localRotation *= Quaternion.Euler(idlePitch, idleYaw, 0f);
            }
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (cam == _portraitCamera && RenderSettings.fog)
            {
                _savedFogState = RenderSettings.fog;
                RenderSettings.fog = false;
                _fogOverridden = true;
            }
        }

        private void OnEndCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (_fogOverridden && cam == _portraitCamera)
            {
                RenderSettings.fog = _savedFogState;
                _fogOverridden = false;
            }
        }

        private static Transform FindChildByNameRecursive(Transform parent, string targetName)
        {
            if (parent.name.Equals(targetName, StringComparison.OrdinalIgnoreCase)) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindChildByNameRecursive(parent.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }

        private static void DestroyImmediateSafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
