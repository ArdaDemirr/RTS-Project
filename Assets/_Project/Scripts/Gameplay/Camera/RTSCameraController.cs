using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Classic RTS camera controller (Age of Empires / Civilization style).
    /// Attach directly to the Main Camera GameObject.
    ///
    /// Controls:
    /// - Panning: Arrow keys (and WASD) moving parallel to the horizontal terrain plane.
    /// - Edge Scrolling: Move mouse cursor to screen borders or beyond to pan (supports offscreen edges).
    /// - Corner Scrolling: Generous corner activation zones for responsive diagonal panning.
    /// - Zooming: Mouse scroll wheel moving along the camera's view angle, capped between Min and Max height.
    /// - Fast Pan: Hold Shift to pan faster.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public class RTSCameraController : MonoBehaviour
    {
        [Header("Pan Settings (Keyboard & Edge)")]
        [Tooltip("Horizontal pan speed across the terrain (units/second)")]
        [SerializeField] private float panSpeed = 22.0f;

        [Tooltip("Speed multiplier applied when holding Left or Right Shift")]
        [SerializeField] private float fastPanMultiplier = 2.0f;

        [Tooltip("Enable WASD keys in addition to Arrow keys")]
        [SerializeField] private bool enableKeyboardPan = true;

        [Header("Edge Scrolling (Age of Empires Style)")]
        [Tooltip("Enable panning by moving mouse to screen borders")]
        [SerializeField] private bool enableEdgeScrolling = true;

        [Tooltip("Border thickness in pixels that triggers straight edge scrolling")]
        [Range(5f, 100f)]
        [SerializeField] private float edgeTolerance = 30.0f;

        [Tooltip("Corner zone size in pixels for diagonal scrolling (generous corner detection)")]
        [Range(20f, 250f)]
        [SerializeField] private float cornerTolerance = 90.0f;

        [Tooltip("Allow edge scrolling even when mouse is outside the game view boundaries (e.g. over taskbar, titlebar)")]
        [SerializeField] private bool allowOffscreenEdgeScroll = true;

        [Tooltip("Require the application window to have focus for edge scrolling")]
        [SerializeField] private bool requireFocusForEdgeScroll = false;

        [Header("Zoom Settings")]
        [Tooltip("Zoom speed per scroll step")]
        [SerializeField] private float zoomSpeed = 4.0f;

        [Tooltip("Minimum camera height above ground (maximum zoom-in)")]
        [SerializeField] private float minHeight = 6.0f;

        [Tooltip("Maximum camera height above ground (maximum zoom-out)")]
        [SerializeField] private float maxHeight = 40.0f;

        [Header("Movement Smoothing")]
        [Tooltip("Smoothing responsiveness. Higher = snappier, lower = smoother. Set to 0 to disable.")]
        [SerializeField] private float smoothingSpeed = 14.0f;

        [Header("Map Boundaries (Optional)")]
        [Tooltip("Enable clamping camera position inside specified XZ map bounds")]
        [SerializeField] private bool clampToMapBounds = false;
        [SerializeField] private Vector2 minMapBounds = new Vector2(-20f, -20f);
        [SerializeField] private Vector2 maxMapBounds = new Vector2(150f, 150f);

        private Vector3 _targetPosition;

        public float MinHeight => minHeight;
        public float MaxHeight => maxHeight;
        public float PanSpeed => panSpeed;
        public float EdgeTolerance => edgeTolerance;
        public float CornerTolerance => cornerTolerance;
        public bool AllowOffscreenEdgeScroll => allowOffscreenEdgeScroll;
        public Vector3 TargetPosition => _targetPosition;

        private void Awake()
        {
            _targetPosition = transform.position;

            // Ensure initial height is within clamped zoom range
            ClampTargetHeight();
        }

        private void OnEnable()
        {
            if (_targetPosition == Vector3.zero)
            {
                _targetPosition = transform.position;
            }
        }

        private void Update()
        {
            if (_targetPosition == Vector3.zero)
            {
                _targetPosition = transform.position;
            }

            var keyboard = Keyboard.current;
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

            // Clamp combined input vector to unit length so diagonal pan isn't faster
            if (panInput.sqrMagnitude > 1f)
            {
                panInput.Normalize();
            }

            // 2. Check fast pan modifier (Shift)
            bool isFastPan = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
            float currentPanSpeed = panSpeed * (isFastPan ? fastPanMultiplier : 1.0f);

            // 3. Move along the horizontal XZ plane (independent of camera pitch angle)
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;

            Vector3 panDelta = (forward * panInput.y + right * panInput.x) * (currentPanSpeed * Time.deltaTime);
            _targetPosition += panDelta;

            // 4. Handle Zooming (Scroll wheel)
            if (mouse != null)
            {
                float scrollRaw = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollRaw) > 0.01f)
                {
                    float scrollDir = Mathf.Sign(scrollRaw);
                    ApplyZoom(scrollDir);
                }
            }

            // 5. Clamp to map boundaries if enabled
            if (clampToMapBounds)
            {
                _targetPosition.x = Mathf.Clamp(_targetPosition.x, minMapBounds.x, maxMapBounds.x);
                _targetPosition.z = Mathf.Clamp(_targetPosition.z, minMapBounds.y, maxMapBounds.y);
            }

            // 6. Apply position with optional smooth interpolation
            if (smoothingSpeed > 0f)
            {
                transform.position = Vector3.Lerp(transform.position, _targetPosition, Time.deltaTime * smoothingSpeed);
            }
            else
            {
                transform.position = _targetPosition;
            }
        }

        private Vector2 ReadKeyboardPan(Keyboard keyboard)
        {
            Vector2 input = Vector2.zero;

            // Arrow keys (primary request)
            if (keyboard.upArrowKey.isPressed) input.y += 1f;
            if (keyboard.downArrowKey.isPressed) input.y -= 1f;
            if (keyboard.leftArrowKey.isPressed) input.x -= 1f;
            if (keyboard.rightArrowKey.isPressed) input.x += 1f;

            // WASD keys (secondary convenience)
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;

            return input;
        }

        public Vector2 ReadEdgeScrollForPosition(Vector2 mousePos, int screenW, int screenH)
        {
            // If window focus is required and Unity isn't focused, don't scroll
            if (requireFocusForEdgeScroll && !Application.isFocused)
            {
                return Vector2.zero;
            }

            // If offscreen scrolling is disabled, require mouse inside the window
            if (!allowOffscreenEdgeScroll)
            {
                bool isInsideWindow = mousePos.x >= 0 && mousePos.x <= screenW &&
                                      mousePos.y >= 0 && mousePos.y <= screenH;
                if (!isInsideWindow) return Vector2.zero;
            }

            Vector2 input = Vector2.zero;

            // Determine straight edge proximity (including negative numbers and beyond screen borders)
            bool isLeftEdge   = mousePos.x <= edgeTolerance;
            bool isRightEdge  = mousePos.x >= screenW - edgeTolerance;
            bool isBottomEdge = mousePos.y <= edgeTolerance;
            bool isTopEdge    = mousePos.y >= screenH - edgeTolerance;

            // Determine generous corner zones for diagonal scrolling
            bool isLeftCorner   = mousePos.x <= cornerTolerance;
            bool isRightCorner  = mousePos.x >= screenW - cornerTolerance;
            bool isBottomCorner = mousePos.y <= cornerTolerance;
            bool isTopCorner    = mousePos.y >= screenH - cornerTolerance;

            // 1. Check corners first (diagonal scrolling)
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
            return ReadEdgeScrollForPosition(mousePos, Screen.width, Screen.height);
        }

        private void ApplyZoom(float scrollDir)
        {
            // Moving along view direction:
            // scrollDir > 0 (wheel forward) -> Zoom IN (towards ground, +forward)
            // scrollDir < 0 (wheel backward) -> Zoom OUT (away from ground, -forward)
            Vector3 zoomDelta = transform.forward * (scrollDir * zoomSpeed);
            Vector3 candidatePos = _targetPosition + zoomDelta;

            // Check if forward vector has a vertical component
            if (Mathf.Abs(transform.forward.y) > 0.001f)
            {
                // Clamp candidate height between minHeight and maxHeight
                if (candidatePos.y < minHeight)
                {
                    // Correct position along forward vector so Y sits exactly at minHeight
                    float correction = (minHeight - candidatePos.y) / transform.forward.y;
                    candidatePos += transform.forward * correction;
                }
                else if (candidatePos.y > maxHeight)
                {
                    // Correct position along forward vector so Y sits exactly at maxHeight
                    float correction = (maxHeight - candidatePos.y) / transform.forward.y;
                    candidatePos += transform.forward * correction;
                }
            }
            else
            {
                // Orthographic or flat pitch fallback: clamp Y directly
                candidatePos.y = Mathf.Clamp(candidatePos.y, minHeight, maxHeight);
            }

            _targetPosition = candidatePos;
        }

        private void ClampTargetHeight()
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

        /// <summary>
        /// Programmatically sets camera position and syncs target position immediately.
        /// </summary>
        public void SetPositionInstant(Vector3 position)
        {
            _targetPosition = position;
            ClampTargetHeight();
        }
    }
}
