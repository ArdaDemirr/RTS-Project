using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Classic RTS camera controller (Age of Empires / Civilization style).
    /// Designed for a Camera Rig pattern:
    /// - Attach directly to the "Camera Rig" parent GameObject (sits on ground plane).
    /// - Child "Main Camera" is offset upwards and backwards, tilted down towards the Rig.
    /// - Also backward-compatible when attached directly to a standalone Camera.
    ///
    /// Controls:
    /// - Panning: Arrow keys & WASD moving parallel to the horizontal ground plane (oriented to current camera yaw).
    /// - Stepped Rotation: Keys 1 and 3 (or Numpad 1 and 3) rotate the Rig by configurable degree steps (e.g. 15° or 30°).
    /// - Edge Scrolling: Move mouse cursor to screen borders or beyond to pan (supports offscreen edges).
    /// - Corner Scrolling: Generous corner activation zones for responsive diagonal panning.
    /// - Zooming: Mouse scroll wheel moving the camera along its view axis, clamped between Min and Max height.
    /// - Fast Pan: Hold Shift to pan faster.
    /// </summary>
    [DisallowMultipleComponent]
    public class RTSCameraController : MonoBehaviour
    {
        [Header("Camera Reference")]
        [Tooltip("Child camera component. If null, automatically resolves via GetComponentInChildren, GetComponent, or Camera.main.")]
        [SerializeField] private Camera targetCamera;

        [Header("Pan Settings (Keyboard & Edge)")]
        [Tooltip("Base horizontal pan speed at default zoom height (units/second)")]
        [SerializeField] private float panSpeed = 44.0f;

        [Tooltip("Scale pan speed smoothly with zoom height (slower close-up for micro, faster zoomed-out for map traversal)")]
        [SerializeField] private bool scalePanWithHeight = true;

        [Tooltip("Pan speed multiplier at minimum zoom height")]
        [SerializeField] private float minHeightPanMultiplier = 0.55f;

        [Tooltip("Pan speed multiplier at maximum zoom height")]
        [SerializeField] private float maxHeightPanMultiplier = 1.65f;

        [Tooltip("Speed multiplier applied when holding Left or Right Shift")]
        [SerializeField] private float fastPanMultiplier = 1.75f;

        [Tooltip("Enable keyboard keys (Arrow keys) for panning")]
        [SerializeField] private bool enableKeyboardPan = true;

        [Tooltip("Allow WASD keys for camera panning in addition to arrow keys (disabled by default so WASD can be used for RTS building/unit command hotkeys)")]
        [SerializeField] private bool allowWasdPan = false;

        [Header("Rotation Settings (1 & 3 Keys)")]
        [Tooltip("Enable stepped rotation using keyboard keys 1 and 3")]
        [SerializeField] private bool enableKeyboardRotation = true;

        [Tooltip("Rotation angle per step in degrees (e.g. 15 or 30)")]
        [SerializeField] private float rotationStepAngle = 30.0f;

        [Tooltip("Speed of smooth rotation interpolation. Set high (e.g. 40+) for snappy rotation, or 0 for instant.")]
        [SerializeField] private float rotationSmoothingSpeed = 10.0f;

        [Header("Edge Scrolling")]
        [Tooltip("Enable panning by moving mouse to screen borders")]
        [SerializeField] private bool enableEdgeScrolling = true;

        [Tooltip("Border thickness in pixels that triggers straight edge scrolling")]
        [Range(5f, 100f)]
        [SerializeField] private float edgeTolerance = 30.0f;

        [Tooltip("Corner zone size in pixels for diagonal scrolling (generous corner detection)")]
        [Range(20f, 250f)]
        [SerializeField] private float cornerTolerance = 90.0f;

        [Tooltip("Outer-rim border thickness (px) for edge scrolling when pointer is over HUD panels")]
        [Range(4f, 60f)]
        [SerializeField] private float uiEdgeTolerance = 14.0f;

        [Tooltip("Outer-rim corner size (px) for diagonal scrolling when pointer is over HUD panels")]
        [Range(10f, 120f)]
        [SerializeField] private float uiCornerTolerance = 32.0f;

        [Tooltip("Allow edge scrolling even when mouse is outside the game view boundaries (e.g. over taskbar, titlebar)")]
        [SerializeField] private bool allowOffscreenEdgeScroll = true;

        [Tooltip("Require the application window to have focus for edge scrolling")]
        [SerializeField] private bool requireFocusForEdgeScroll = false;

        [Header("Zoom Settings")]
        [Tooltip("Zoom speed per scroll step")]
        [SerializeField] private float zoomSpeed = 5.5f;

        [Tooltip("Minimum camera height above ground (maximum zoom-in)")]
        [SerializeField] private float minHeight = 12.0f;

        [Tooltip("Default startup camera height above ground (also used by camera reset key 2)")]
        [SerializeField] private float defaultHeight = 28.0f;

        [Tooltip("Maximum camera height above ground (maximum zoom-out)")]
        [SerializeField] private float maxHeight = 54.0f;

        [Header("Zoom-Coupled Pitch (Rig mode)")]
        [Tooltip("Tilt the camera steeper when zoomed out and flatter when zoomed in (AoE3 style)")]
        [SerializeField] private bool coupleZoomPitch = true;

        [Tooltip("Camera pitch in degrees at minimum height (zoomed in)")]
        [Range(20f, 85f)]
        [SerializeField] private float zoomedInPitch = 42.0f;

        [Tooltip("Camera pitch in degrees at maximum height (zoomed out)")]
        [Range(20f, 85f)]
        [SerializeField] private float zoomedOutPitch = 60.0f;

        [Header("Movement Smoothing")]
        [Tooltip("Smoothing responsiveness. Higher = snappier, lower = smoother. Set to 0 to disable.")]
        [SerializeField] private float smoothingSpeed = 14.0f;

        [Header("Map Boundaries (Optional)")]
        [Tooltip("Enable clamping camera position inside specified XZ map bounds")]
        [SerializeField] private bool clampToMapBounds = true;
        [SerializeField] private Vector2 minMapBounds = new Vector2(0f, 0f);
        [SerializeField] private Vector2 maxMapBounds = new Vector2(384f, 384f);

        [Header("Map Edge Clamping")]
        [Tooltip("Horizontal safe margin from terrain edge so viewport doesn't pan into void")]
        [SerializeField] private float edgeMarginX = 35.0f;
        [Tooltip("Southern safe margin from terrain edge")]
        [SerializeField] private float edgeMarginZMin = 18.0f;
        [Tooltip("Northern safe margin from terrain edge")]
        [SerializeField] private float edgeMarginZMax = 48.0f;

        [Header("Background")]
        [Tooltip("Force solid black camera clear flags when looking past terrain edges (legacy void maps). Disable for room/skybox maps.")]
        [SerializeField] private bool forceBlackBackground = true;

        // Internal state
        private Vector3 _targetPosition;
        private float _targetRotationY;
        private bool _isRotationInitialized;
        private Vector3 _targetCameraLocalPos;
        private float _initialRotationY;
        private Vector3 _initialCameraLocalPos;
        private float _initialHeight;

        // Public properties
        public Camera TargetCamera
        {
            get
            {
                if (targetCamera == null) ResolveTargetCamera();
                return targetCamera;
            }
        }

        public bool IsRigMode
        {
            get
            {
                if (targetCamera == null) ResolveTargetCamera();
                return targetCamera != null && targetCamera.transform != transform;
            }
        }
        public float MinHeight => minHeight;
        public float DefaultHeight => defaultHeight;
        public float MaxHeight => maxHeight;
        public bool CoupleZoomPitch { get => coupleZoomPitch; set => coupleZoomPitch = value; }
        public float ZoomedInPitch => zoomedInPitch;
        public float ZoomedOutPitch => zoomedOutPitch;
        public float PanSpeed => panSpeed;
        public float RotationStepAngle => rotationStepAngle;
        public float RotationSmoothingSpeed => rotationSmoothingSpeed;
        public float EdgeTolerance => edgeTolerance;
        public float CornerTolerance => cornerTolerance;
        public bool AllowOffscreenEdgeScroll => allowOffscreenEdgeScroll;
        public bool AllowWasdPan { get => allowWasdPan; set => allowWasdPan = value; }
        public bool ClampToMapBounds { get => clampToMapBounds; set => clampToMapBounds = value; }
        public Vector2 MinMapBounds { get => minMapBounds; set => minMapBounds = value; }
        public Vector2 MaxMapBounds { get => maxMapBounds; set => maxMapBounds = value; }
        public Vector3 TargetPosition => _targetPosition;
        public float TargetRotationY
        {
            get
            {
                if (!_isRotationInitialized)
                {
                    _targetRotationY = transform.eulerAngles.y;
                    _isRotationInitialized = true;
                }
                return _targetRotationY;
            }
        }
        public Vector3 TargetCameraLocalPos => _targetCameraLocalPos;
        public float InitialRotationY => _initialRotationY;
        public Vector3 InitialCameraLocalPos => _initialCameraLocalPos;
        public static RTSCameraController Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
            EnsureRigAudioListener();

            // Keep the view over the real map: without this the camera can pan off the terrain until only sky is left
            var terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
                minMapBounds = new Vector2(origin.x, origin.z);
                maxMapBounds = new Vector2(origin.x + size.x, origin.z + size.z);
                clampToMapBounds = true;
            }

            ResolveTargetCamera();
            AlignRigToCameraFocalPoint();

            // Near the map edge (P2's base) the view looks past the terrain: show black like unexplored fog, not grey sky
            if (forceBlackBackground && targetCamera != null)
            {
                targetCamera.clearFlags = CameraClearFlags.SolidColor;
                targetCamera.backgroundColor = Color.black;
            }

            _targetPosition = transform.position;
            _targetRotationY = transform.eulerAngles.y;
            _initialRotationY = _targetRotationY;
            _isRotationInitialized = true;

            if (IsRigMode)
            {
                float startH = Mathf.Clamp(defaultHeight, minHeight, maxHeight);
                float startPitch = coupleZoomPitch ? PitchForHeight(startH) : targetCamera.transform.localEulerAngles.x;
                float startZ = -startH / Mathf.Tan(Mathf.Max(15f, startPitch) * Mathf.Deg2Rad);
                _targetCameraLocalPos = new Vector3(0f, startH, startZ);
                _initialCameraLocalPos = _targetCameraLocalPos;
            }
            else
            {
                _initialHeight = Mathf.Clamp(defaultHeight, minHeight, maxHeight);
            }

            ClampTargetHeight();
            if (IsRigMode) ApplyCameraPose(-1f);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void EnsureRigAudioListener()
        {
            // For classic RTS spatial audio, AudioListener belongs on the camera rig at ground look-at point
            // so directional stereo panning and distance attenuation naturally match what is on the player's screen.
            AudioListener childListener = null;
            if (targetCamera != null) childListener = targetCamera.GetComponent<AudioListener>();
            if (childListener == null) childListener = GetComponentInChildren<AudioListener>();

            var rigListener = GetComponent<AudioListener>();
            if (rigListener == null) rigListener = gameObject.AddComponent<AudioListener>();
            rigListener.enabled = true;

            if (childListener != null && childListener != rigListener)
            {
                childListener.enabled = false;
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (!Application.isPlaying && targetCamera != null && targetCamera.transform != transform)
            {
                if (Mathf.Abs(targetCamera.transform.localPosition.x) > 0.05f)
                {
                    AlignRigToCameraFocalPoint();
                }
            }
        }
#endif

        /// <summary>
        /// Ensures the Camera Rig sits at the camera's ground look-at point and eliminates any accidental lateral offset.
        /// This ensures stepped rotation (keys 1 and 3) smoothly orbits around what the player is looking at on the ground.
        /// </summary>
        public void AlignRigToCameraFocalPoint()
        {
            if (!IsRigMode || targetCamera == null) return;

            // Check if the camera has an unintended lateral offset (e.g. accidentally moved laterally in Scene view)
            if (Mathf.Abs(targetCamera.transform.localPosition.x) > 0.05f)
            {
                Vector3 camWorldPos = targetCamera.transform.position;
                Vector3 camForward = targetCamera.transform.forward;

                Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, transform.position.y, 0f));
                Ray ray = new Ray(camWorldPos, camForward);

                if (groundPlane.Raycast(ray, out float enter) && enter > 0.1f && enter < 1000f)
                {
                    Vector3 groundFocalPoint = ray.GetPoint(enter);

                    transform.position = groundFocalPoint;
                    _targetPosition = groundFocalPoint;

                    Vector3 newLocalPos = transform.InverseTransformPoint(camWorldPos);
                    newLocalPos.x = 0f;
                    targetCamera.transform.localPosition = newLocalPos;
                    _targetCameraLocalPos = newLocalPos;
                }
                else
                {
                    var lp = targetCamera.transform.localPosition;
                    lp.x = 0f;
                    targetCamera.transform.localPosition = lp;
                    _targetCameraLocalPos = lp;
                }
            }
        }

        private void OnEnable()
        {
            ResolveTargetCamera();

            if (_targetPosition == Vector3.zero && transform.position != Vector3.zero)
            {
                _targetPosition = transform.position;
            }

            if (IsRigMode && _targetCameraLocalPos == Vector3.zero && targetCamera.transform.localPosition != Vector3.zero)
            {
                _targetCameraLocalPos = targetCamera.transform.localPosition;
            }
        }

        private void ResolveTargetCamera()
        {
            if (targetCamera != null) return;

            targetCamera = GetComponentInChildren<Camera>();
            if (targetCamera == null)
            {
                targetCamera = GetComponent<Camera>();
            }
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
        }

        private void Update()
        {
            var keyboard = TextInputFocus.IsTyping ? null : Keyboard.current;   // typing in a field: no key pan/rotate
            var mouse = Mouse.current;

            // 1. Gather pan input (Keyboard + Edge scrolling)
            Vector2 panInput = Vector2.zero;

            if (enableKeyboardPan && keyboard != null)
            {
                panInput += ReadKeyboardPan(keyboard);
            }

            if (enableEdgeScrolling && mouse != null)
            {
                panInput += ReadEdgeScroll(mouse);
            }

            if (panInput.sqrMagnitude > 1f)
            {
                panInput.Normalize();
            }

            // 2. Height-scaled pan speed + fast pan modifier (Shift)
            bool isFastPan = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
            float curH = IsRigMode && targetCamera != null ? targetCamera.transform.localPosition.y : transform.position.y;
            float heightFactor = scalePanWithHeight
                ? Mathf.Lerp(minHeightPanMultiplier, maxHeightPanMultiplier, Mathf.InverseLerp(minHeight, maxHeight, curH))
                : 1.0f;
            float currentPanSpeed = panSpeed * heightFactor * (isFastPan ? fastPanMultiplier : 1.0f);

            // 3. Move along the horizontal XZ plane oriented to the Rig's current heading
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;

            Vector3 panDelta = (forward * panInput.y + right * panInput.x) * (currentPanSpeed * Time.deltaTime);
            _targetPosition += panDelta;

            // 4. Stepped rotation (1 and 3 keys)
            if (enableKeyboardRotation && keyboard != null)
            {
                ReadRotationInput(keyboard);
            }

            // Apply rotation smoothing
            if (rotationSmoothingSpeed > 0f)
            {
                Quaternion targetRot = Quaternion.Euler(0f, _targetRotationY, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * rotationSmoothingSpeed);
            }
            else
            {
                transform.rotation = Quaternion.Euler(0f, _targetRotationY, 0f);
            }

            // 5. Handle Zooming (Scroll wheel) — skip when pointer is over HUD/scroll panels (e.g. AiCommanderPanel)
            if (mouse != null)
            {
                float scrollRaw = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollRaw) > 0.01f)
                {
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    bool overUi = es != null && es.IsPointerOverGameObject();
                    if (!overUi)
                    {
                        float scrollDir = Mathf.Sign(scrollRaw);
                        ApplyZoom(scrollDir);
                    }
                }
            }

            // 6. Clamp to map boundaries if enabled (safe margins prevent seeing the black void beyond terrain)
            if (clampToMapBounds)
            {
                _targetPosition = ClampPositionToMapBounds(_targetPosition);
            }

            // 7. Apply position smoothing (Rig position)
            if (smoothingSpeed > 0f)
            {
                transform.position = Vector3.Lerp(transform.position, _targetPosition, Time.deltaTime * smoothingSpeed);
            }
            else
            {
                transform.position = _targetPosition;
            }

            // 8. Apply camera local position smoothing (Zoom in Rig mode)
            if (IsRigMode)
            {
                ApplyCameraPose(Time.deltaTime);
            }
        }

        /// <summary>Camera pitch (degrees) for a camera height: steeper when high, flatter when low (smoothstep).</summary>
        public float PitchForHeight(float height)
        {
            float t = Mathf.InverseLerp(minHeight, maxHeight, height);
            t = t * t * (3f - 2f * t);
            return Mathf.Lerp(zoomedInPitch, zoomedOutPitch, t);
        }

        /// <summary>Moves the rig camera toward the zoom target; deltaTime less than 0 (or no smoothing) snaps instantly.</summary>
        public void ApplyCameraPose(float deltaTime)
        {
            if (!IsRigMode) return;
            Transform cam = targetCamera.transform;
            bool instant = smoothingSpeed <= 0f || deltaTime < 0f;
            float k = instant ? 1f : Mathf.Clamp01(deltaTime * smoothingSpeed);

            if (!coupleZoomPitch)
            {
                cam.localPosition = Vector3.Lerp(cam.localPosition, _targetCameraLocalPos, k);
                return;
            }

            // Zoom state is the target height; pitch and distance behind the focal point derive from the smoothed height,
            // so the camera keeps looking at the rig origin while the angle changes.
            Vector3 cur = cam.localPosition;
            float h = Mathf.Lerp(cur.y, _targetCameraLocalPos.y, k);
            float x = Mathf.Lerp(cur.x, _targetCameraLocalPos.x, k);
            float pitch = PitchForHeight(h);
            float z = -h / Mathf.Tan(pitch * Mathf.Deg2Rad);
            cam.localPosition = new Vector3(x, h, z);
            cam.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        private Vector2 ReadKeyboardPan(Keyboard keyboard)
        {
            Vector2 input = Vector2.zero;

            // Arrow keys (standard RTS camera pan)
            if (keyboard.upArrowKey.isPressed) input.y += 1f;
            if (keyboard.downArrowKey.isPressed) input.y -= 1f;
            if (keyboard.leftArrowKey.isPressed) input.x -= 1f;
            if (keyboard.rightArrowKey.isPressed) input.x += 1f;

            // WASD keys (only when explicitly enabled, leaving W, A, S, D free for RTS hotkeys)
            if (allowWasdPan)
            {
                if (keyboard.wKey.isPressed) input.y += 1f;
                if (keyboard.sKey.isPressed) input.y -= 1f;
                if (keyboard.aKey.isPressed) input.x -= 1f;
                if (keyboard.dKey.isPressed) input.x += 1f;
            }

            return input;
        }

        private void ReadRotationInput(Keyboard keyboard)
        {
            // 1 Key (Digit 1 or Numpad 1) -> Rotate Left (counter-clockwise)
            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame)
            {
                RotateStep(-1f);
            }

            // 2 Key (Digit 2 or Numpad 2) -> Reset to initial rotation and zoom level
            if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame)
            {
                ResetCameraView();
            }

            // 3 Key (Digit 3 or Numpad 3) -> Rotate Right (clockwise)
            if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame)
            {
                RotateStep(1f);
            }
        }

        /// <summary>
        /// Resets the camera orientation and zoom level back to their initial values recorded at startup.
        /// </summary>
        public void ResetCameraView()
        {
            _targetRotationY = _initialRotationY;
            if (IsRigMode)
            {
                _targetCameraLocalPos = _initialCameraLocalPos;
            }
            else
            {
                _targetPosition.y = _initialHeight;
            }
        }

        /// <summary>
        /// Centers camera on a given world position, clamped to map boundaries.
        /// </summary>
        public void FocusOn(Vector3 worldPos, bool smooth = true)
        {
            Vector3 target = new Vector3(worldPos.x, transform.position.y, worldPos.z);
            _targetPosition = clampToMapBounds ? ClampPositionToMapBounds(target) : target;
            if (!smooth)
            {
                transform.position = _targetPosition;
            }
        }

        /// <summary>
        /// Manually triggers a stepped rotation (e.g. from UI buttons or scripts).
        /// direction < 0 rotates left, direction > 0 rotates right.
        /// </summary>
        public void RotateStep(float direction)
        {
            if (!_isRotationInitialized)
            {
                _targetRotationY = transform.eulerAngles.y;
                _isRotationInitialized = true;
            }
            _targetRotationY += Mathf.Sign(direction) * rotationStepAngle;
        }

        public Vector2 ReadEdgeScrollForPosition(Vector2 mousePos, int screenW, int screenH)
        {
            return ReadEdgeScrollForPosition(mousePos, screenW, screenH, edgeTolerance, cornerTolerance);
        }

        public Vector2 ReadEdgeScrollForPosition(Vector2 mousePos, int screenW, int screenH, float edgeTol, float cornerTol)
        {
            // Builds: an unfocused window, or a cursor outside it (e.g. over the second game window while testing
            // multiplayer), must not pan, or the camera drifts off the map and only the sky is left on screen.
            bool editor = Application.isEditor;
            if ((requireFocusForEdgeScroll || !editor) && !Application.isFocused)
            {
                return Vector2.zero;
            }

            if (!allowOffscreenEdgeScroll || !editor)
            {
                bool isInsideWindow = mousePos.x >= 0 && mousePos.x <= screenW &&
                                      mousePos.y >= 0 && mousePos.y <= screenH;
                if (!isInsideWindow) return Vector2.zero;
            }

            Vector2 input = Vector2.zero;

            bool isLeftEdge   = mousePos.x <= edgeTol;
            bool isRightEdge  = mousePos.x >= screenW - edgeTol;
            bool isBottomEdge = mousePos.y <= edgeTol;
            bool isTopEdge    = mousePos.y >= screenH - edgeTol;

            bool isLeftCorner   = mousePos.x <= cornerTol;
            bool isRightCorner  = mousePos.x >= screenW - cornerTol;
            bool isBottomCorner = mousePos.y <= cornerTol;
            bool isTopCorner    = mousePos.y >= screenH - cornerTol;

            // 1. Diagonal corner scrolling
            if (isLeftCorner && isTopCorner)
            {
                input.x -= 1f;
                input.y += 1f;
            }
            else if (isRightCorner && isTopCorner)
            {
                input.x += 1f;
                input.y += 1f;
            }
            else if (isLeftCorner && isBottomCorner)
            {
                input.x -= 1f;
                input.y -= 1f;
            }
            else if (isRightCorner && isBottomCorner)
            {
                input.x += 1f;
                input.y -= 1f;
            }
            // 2. Straight edges
            else
            {
                if (isLeftEdge) input.x -= 1f;
                if (isRightEdge) input.x += 1f;
                if (isBottomEdge) input.y -= 1f;
                if (isTopEdge) input.y += 1f;
            }

            return input;
        }

        private Vector2 ReadEdgeScroll(Mouse mouse)
        {
            Vector2 mousePos = mouse.position.ReadValue();
            var es = UnityEngine.EventSystems.EventSystem.current;
            bool overUi = es != null && es.IsPointerOverGameObject();
            if (overUi)
            {
                // Don't pan while dragging a minimap/scrollbar or interacting with a held mouse button on HUD
                if (mouse.leftButton.isPressed || mouse.rightButton.isPressed) return Vector2.zero;
                // Allow edge scrolling along the outer screen rim even over HUD panels (minimap, AI panel, bottom/top bars)
                return ReadEdgeScrollForPosition(mousePos, Screen.width, Screen.height, uiEdgeTolerance, uiCornerTolerance);
            }
            return ReadEdgeScrollForPosition(mousePos, Screen.width, Screen.height);
        }

        private void ApplyZoom(float scrollDir)
        {
            if (IsRigMode)
            {
                // In Rig mode: move child camera along its local forward direction
                Vector3 localForward = targetCamera.transform.localRotation * Vector3.forward;
                Vector3 zoomDelta = localForward * (scrollDir * zoomSpeed);
                Vector3 candidateLocalPos = _targetCameraLocalPos + zoomDelta;

                if (Mathf.Abs(localForward.y) > 0.001f)
                {
                    if (candidateLocalPos.y < minHeight)
                    {
                        float correction = (minHeight - candidateLocalPos.y) / localForward.y;
                        candidateLocalPos += localForward * correction;
                    }
                    else if (candidateLocalPos.y > maxHeight)
                    {
                        float correction = (maxHeight - candidateLocalPos.y) / localForward.y;
                        candidateLocalPos += localForward * correction;
                    }
                }
                else
                {
                    candidateLocalPos.y = Mathf.Clamp(candidateLocalPos.y, minHeight, maxHeight);
                }

                _targetCameraLocalPos = candidateLocalPos;
            }
            else
            {
                // Standalone mode: move entire transform along forward
                Vector3 zoomDelta = transform.forward * (scrollDir * zoomSpeed);
                Vector3 candidatePos = _targetPosition + zoomDelta;

                if (Mathf.Abs(transform.forward.y) > 0.001f)
                {
                    if (candidatePos.y < minHeight)
                    {
                        float correction = (minHeight - candidatePos.y) / transform.forward.y;
                        candidatePos += transform.forward * correction;
                    }
                    else if (candidatePos.y > maxHeight)
                    {
                        float correction = (maxHeight - candidatePos.y) / transform.forward.y;
                        candidatePos += transform.forward * correction;
                    }
                }
                else
                {
                    candidatePos.y = Mathf.Clamp(candidatePos.y, minHeight, maxHeight);
                }

                _targetPosition = candidatePos;
            }
        }

        private void ClampTargetHeight()
        {
            if (IsRigMode)
            {
                Vector3 localForward = targetCamera.transform.localRotation * Vector3.forward;
                if (Mathf.Abs(localForward.y) > 0.001f)
                {
                    if (_targetCameraLocalPos.y < minHeight)
                    {
                        float correction = (minHeight - _targetCameraLocalPos.y) / localForward.y;
                        _targetCameraLocalPos += localForward * correction;
                    }
                    else if (_targetCameraLocalPos.y > maxHeight)
                    {
                        float correction = (maxHeight - _targetCameraLocalPos.y) / localForward.y;
                        _targetCameraLocalPos += localForward * correction;
                    }
                }
                else
                {
                    _targetCameraLocalPos.y = Mathf.Clamp(_targetCameraLocalPos.y, minHeight, maxHeight);
                }

                targetCamera.transform.localPosition = _targetCameraLocalPos;
            }
            else
            {
                if (Mathf.Abs(transform.forward.y) > 0.001f)
                {
                    if (_targetPosition.y < minHeight)
                    {
                        float correction = (minHeight - _targetPosition.y) / transform.forward.y;
                        _targetPosition += transform.forward * correction;
                    }
                    else if (_targetPosition.y > maxHeight)
                    {
                        float correction = (maxHeight - _targetPosition.y) / transform.forward.y;
                        _targetPosition += transform.forward * correction;
                    }
                }
                else
                {
                    _targetPosition.y = Mathf.Clamp(_targetPosition.y, minHeight, maxHeight);
                }

                transform.position = _targetPosition;
            }
        }

        private void Start() => FocusOnLocalBase();

        /// <summary>
        /// Centers the view on the local player's town center (else their first unit).
        /// Runs at start, and again after joining online, because P2's base is elsewhere on the map.
        /// </summary>
        public void FocusOnLocalBase()
        {
            var slot = Emberfront.Core.GameAuthority.LocalSlot;
            Vector3? focus = null;
            foreach (var b in Building.Active)
                if (b != null && b.Owner == slot && b.CanonicalBuildingId == "town_center") { focus = b.transform.position; break; }
            if (focus == null)
                foreach (var u in Unit.Active)
                    if (u != null && u.Owner == slot && u.Role != UnitRole.Animal) { focus = u.transform.position; break; }
            if (focus == null) return;

            _targetPosition = new Vector3(focus.Value.x, transform.position.y, focus.Value.z);
            if (clampToMapBounds)
            {
                _targetPosition = ClampPositionToMapBounds(_targetPosition);
            }
            transform.position = _targetPosition;
        }

        public Vector3 ClampPositionToMapBounds(Vector3 pos)
        {
            if (!clampToMapBounds) return pos;

            float currentH = (IsRigMode && targetCamera != null) ? targetCamera.transform.position.y : pos.y;
            float hNorm = Mathf.InverseLerp(minHeight, maxHeight, currentH);

            float effectiveMarginX = Mathf.Lerp(edgeMarginX * 0.85f, edgeMarginX * 1.25f, hNorm);
            float effectiveMarginZMin = Mathf.Lerp(edgeMarginZMin * 0.85f, edgeMarginZMin * 1.25f, hNorm);
            float effectiveMarginZMax = Mathf.Lerp(edgeMarginZMax * 0.85f, edgeMarginZMax * 1.35f, hNorm);

            pos.x = Mathf.Clamp(pos.x, minMapBounds.x + effectiveMarginX, maxMapBounds.x - effectiveMarginX);
            pos.z = Mathf.Clamp(pos.z, minMapBounds.y + effectiveMarginZMin, maxMapBounds.y - effectiveMarginZMax);
            return pos;
        }

        /// <summary>
        /// Programmatically sets camera / rig position and syncs target position immediately.
        /// </summary>
        public void SetPositionInstant(Vector3 position)
        {
            _targetPosition = clampToMapBounds ? ClampPositionToMapBounds(position) : position;
            transform.position = _targetPosition;
            ClampTargetHeight();
        }

        /// <summary>
        /// Programmatically sets target rotation Y angle immediately.
        /// </summary>
        public void SetRotationInstant(float yAngle)
        {
            _targetRotationY = yAngle;
            _isRotationInitialized = true;
            transform.rotation = Quaternion.Euler(0f, _targetRotationY, 0f);
        }
    }
}
