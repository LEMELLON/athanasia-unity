using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UIElements;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Athanasia.Board
{
    /// <summary>
    /// Smooth orthographic tabletop camera controller supporting:
    /// - FitToBounds() for coordinate-agnostic framing
    /// - Mouse wheel zoom-to-cursor & drag pan
    /// - EnhancedTouch 1-finger pan & 2-finger pinch zoom
    /// - Clean UITK (UIDocument.panel.Pick) + EventSystem pointer-over-UI checks
    /// </summary>
    public class BoardCameraController : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [SerializeField] private AthanasiaBoardView boardView;
        [SerializeField] private float boardHalfExtent = 5.4f;
        [SerializeField] private float minOrthoSize = 1.8f;
        [SerializeField] private float maxOrthoSize = 7.2f;
        [SerializeField] private float defaultOrthoSize = 5.4f;
        [SerializeField] private float zoomSpeed = 0.35f;
        [SerializeField] private float pinchZoomSpeed = 0.012f;
        [SerializeField] private float smoothTime = 14f;

        private static readonly List<UIDocument> RegisteredUiDocs = new List<UIDocument>();

        private Vector3 _targetPosition;
        private float _targetOrthoSize;
        private bool _isDragging;
        private Vector2 _lastPointerScreenPos;
        private float _lastPinchDistance;
        private float _lastReportedZoomPct = -1f;

        public bool PanBlocked { get; set; }

        public float CurrentZoomPercent
        {
            get
            {
                Camera cam = Cam;
                float ortho = cam != null ? cam.orthographicSize : _targetOrthoSize;
                return Mathf.Round((defaultOrthoSize / Mathf.Max(0.1f, ortho)) * 100f);
            }
        }

        public float MinZoomPercent => Mathf.Round((defaultOrthoSize / Mathf.Max(0.1f, maxOrthoSize)) * 100f);
        public float MaxZoomPercent => Mathf.Round((defaultOrthoSize / Mathf.Max(0.1f, minOrthoSize)) * 100f);

        public event Action<float> OnZoomChanged;

        private Camera Cam
        {
            get
            {
                if (targetCamera == null)
                {
                    targetCamera = GetComponent<Camera>();
                    if (targetCamera == null) targetCamera = Camera.main;
                }
                return targetCamera;
            }
        }

        public static void RegisterUiDocument(UIDocument doc)
        {
            if (doc != null && !RegisteredUiDocs.Contains(doc))
            {
                RegisteredUiDocs.Add(doc);
            }
        }

        public static void UnregisterUiDocument(UIDocument doc)
        {
            if (doc != null) RegisteredUiDocs.Remove(doc);
        }

        private void OnEnable()
        {
            EnhancedTouchSupport.Enable();
        }

        private void OnDisable()
        {
            EnhancedTouchSupport.Disable();
        }

        private void Awake()
        {
            Camera cam = Cam;
            if (cam != null)
            {
                cam.orthographic = true;
                _targetOrthoSize = Mathf.Clamp(defaultOrthoSize, minOrthoSize, maxOrthoSize);
                _targetPosition = new Vector3(0f, 0f, -10f);
                cam.orthographicSize = _targetOrthoSize;
                cam.transform.position = _targetPosition;
                ClampTargetTransform(cam);
            }
        }

        private void LateUpdate()
        {
            Camera cam = Cam;
            if (cam == null) return;

            HandleMouseInput(cam);
            HandleEnhancedTouchInput(cam);
            ClampTargetTransform(cam);

            float t = 1f - Mathf.Exp(-smoothTime * Time.unscaledDeltaTime);
            cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, _targetOrthoSize, t);
            cam.transform.position = Vector3.Lerp(cam.transform.position, _targetPosition, t);

            float pct = CurrentZoomPercent;
            if (!Mathf.Approximately(pct, _lastReportedZoomPct))
            {
                _lastReportedZoomPct = pct;
                OnZoomChanged?.Invoke(pct);
            }
        }

        public void ResetView()
        {
            if (boardView != null)
            {
                FitToBounds(boardView.NormalizedWorldBounds, immediate: true);
            }
            else
            {
                FitToBounds(new Bounds(Vector3.zero, new Vector3(10f, 10f, 0.1f)), immediate: true);
            }
        }

        public void FitToBounds()
        {
            Bounds b = boardView != null
                ? boardView.NormalizedWorldBounds
                : new Bounds(Vector3.zero, new Vector3(10f, 10f, 0.1f));
            FitToBounds(b, immediate: false);
        }

        public void FitToBounds(Bounds bounds, bool immediate = false)
        {
            Camera cam = Cam;
            if (cam == null) return;

            float aspect = Mathf.Max(0.1f, cam.aspect);
            float halfH = Mathf.Max(bounds.extents.y, bounds.extents.x / aspect);
            _targetOrthoSize = Mathf.Clamp(halfH + 1.15f, minOrthoSize, maxOrthoSize);
            _targetPosition = new Vector3(bounds.center.x, bounds.center.y, -10f);
            ClampTargetTransform(cam);

            if (immediate)
            {
                cam.orthographicSize = _targetOrthoSize;
                cam.transform.position = _targetPosition;
            }
        }

        public void SetZoomPercent(float percent)
        {
            float clampedPct = Mathf.Clamp(percent, MinZoomPercent, MaxZoomPercent);
            _targetOrthoSize = Mathf.Clamp(defaultOrthoSize / (clampedPct / 100f), minOrthoSize, maxOrthoSize);
            ClampTargetTransform(Cam);
        }

        public void StepZoom(float deltaPercent)
        {
            SetZoomPercent(CurrentZoomPercent + deltaPercent);
        }

        public void FocusWorldPosition(Vector2 worldPos, float? targetOrthoSize = null)
        {
            Camera cam = Cam;
            if (cam == null) return;

            if (targetOrthoSize.HasValue)
            {
                _targetOrthoSize = Mathf.Clamp(targetOrthoSize.Value, minOrthoSize, maxOrthoSize);
            }

            _targetPosition = new Vector3(worldPos.x, worldPos.y, -10f);
            ClampTargetTransform(cam);
        }

        private void HandleMouseInput(Camera cam)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 screenPos = mouse.position.ReadValue();
            bool pointerOverUi = IsPointerOverAnyUi(screenPos, -1);

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f && !pointerOverUi)
            {
                float step = Mathf.Sign(scrollY) * zoomSpeed * (_targetOrthoSize * 0.25f);
                Vector3 beforeWorld = cam.ScreenToWorldPoint(screenPos);
                _targetOrthoSize = Mathf.Clamp(_targetOrthoSize - step, minOrthoSize, maxOrthoSize);

                // Zoom toward cursor
                float ratio = _targetOrthoSize / Mathf.Max(0.01f, cam.orthographicSize);
                Vector3 camPos = _targetPosition;
                Vector3 offset = beforeWorld - camPos;
                _targetPosition = new Vector3(
                    beforeWorld.x - offset.x * ratio,
                    beforeWorld.y - offset.y * ratio,
                    -10f);
            }

            if (PanBlocked)
            {
                _isDragging = false;
                return;
            }

            bool middleOrRightDown = mouse.middleButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame;
            bool leftDown = mouse.leftButton.wasPressedThisFrame;

            if ((middleOrRightDown || leftDown) && !pointerOverUi)
            {
                _isDragging = true;
                _lastPointerScreenPos = screenPos;
            }

            bool anyPanHeld = mouse.middleButton.isPressed || mouse.rightButton.isPressed || mouse.leftButton.isPressed;
            if (_isDragging && anyPanHeld)
            {
                Vector2 screenDelta = screenPos - _lastPointerScreenPos;
                if (screenDelta.sqrMagnitude > 0.01f)
                {
                    Vector3 worldPrev = cam.ScreenToWorldPoint(_lastPointerScreenPos);
                    Vector3 worldCurr = cam.ScreenToWorldPoint(screenPos);
                    Vector3 worldDelta = worldPrev - worldCurr;
                    _targetPosition += new Vector3(worldDelta.x, worldDelta.y, 0f);
                    _lastPointerScreenPos = screenPos;
                }
            }
            else
            {
                _isDragging = false;
            }
        }

        private void HandleEnhancedTouchInput(Camera cam)
        {
            var activeTouches = Touch.activeTouches;
            int count = activeTouches.Count;
            if (count == 0)
            {
                _lastPinchDistance = 0f;
                return;
            }

            if (count >= 2)
            {
                Vector2 p0 = activeTouches[0].screenPosition;
                Vector2 p1 = activeTouches[1].screenPosition;
                float dist = Vector2.Distance(p0, p1);
                if (_lastPinchDistance > 0.01f)
                {
                    float diff = dist - _lastPinchDistance;
                    _targetOrthoSize = Mathf.Clamp(_targetOrthoSize - diff * pinchZoomSpeed, minOrthoSize, maxOrthoSize);
                }
                _lastPinchDistance = dist;
                _isDragging = false;
                return;
            }

            _lastPinchDistance = 0f;
            Touch primary = activeTouches[0];
            if (PanBlocked || IsPointerOverAnyUi(primary.screenPosition, primary.touchId)) return;

            if (primary.phase == UnityEngine.InputSystem.TouchPhase.Moved)
            {
                Vector2 delta = primary.delta;
                if (delta.sqrMagnitude > 0.01f)
                {
                    Vector3 worldDelta = cam.ScreenToWorldPoint(Vector3.zero) - cam.ScreenToWorldPoint(delta);
                    _targetPosition += new Vector3(worldDelta.x, worldDelta.y, 0f);
                }
            }
        }

        private void ClampTargetTransform(Camera cam)
        {
            if (cam == null) return;
            float halfH = _targetOrthoSize;
            float halfW = halfH * cam.aspect;

            float maxOffsetX = Mathf.Max(0f, boardHalfExtent - halfW);
            float maxOffsetY = Mathf.Max(0f, boardHalfExtent - halfH);

            _targetPosition.x = Mathf.Clamp(_targetPosition.x, -maxOffsetX, maxOffsetX);
            _targetPosition.y = Mathf.Clamp(_targetPosition.y, -maxOffsetY, maxOffsetY);
            _targetPosition.z = -10f;
        }

        /// <summary>
        /// Checks both UI Toolkit (UIDocument.rootVisualElement.panel.Pick) and legacy EventSystem.
        /// </summary>
        public static bool IsPointerOverAnyUi(Vector2 screenPos, int pointerId = -1)
        {
            if (EventSystem.current != null)
            {
                bool over = pointerId >= 0
                    ? EventSystem.current.IsPointerOverGameObject(pointerId)
                    : EventSystem.current.IsPointerOverGameObject();
                if (over) return true;
            }

            // Lazy-populate UIDocuments if none explicitly registered
            if (RegisteredUiDocs.Count == 0)
            {
                UIDocument[] found = FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i] != null) RegisteredUiDocs.Add(found[i]);
                }
            }

            for (int i = RegisteredUiDocs.Count - 1; i >= 0; i--)
            {
                UIDocument doc = RegisteredUiDocs[i];
                if (doc == null)
                {
                    RegisteredUiDocs.RemoveAt(i);
                    continue;
                }
                if (!doc.isActiveAndEnabled) continue;

                VisualElement root = doc.rootVisualElement;
                if (root == null || root.panel == null) continue;

                Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screenPos.x, Screen.height - screenPos.y));
                VisualElement picked = root.panel.Pick(panelPos);
                if (picked != null && picked.pickingMode != PickingMode.Ignore)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
