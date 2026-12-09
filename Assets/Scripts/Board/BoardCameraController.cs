using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Athanasia.Board
{
    /// <summary>
    /// Controls the orthographic tabletop camera constrained to the 10.8 x 10.8 parchment board,
    /// supporting mouse wheel / pinch zoom, middle/right/single-drag pan, and PanBlocked guard.
    /// </summary>
    public class BoardCameraController : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float boardHalfExtent = 5.4f;
        [SerializeField] private float minOrthoSize = 2.2f;
        [SerializeField] private float maxOrthoSize = 6.2f;
        [SerializeField] private float defaultOrthoSize = 5.6f;
        [SerializeField] private float zoomSpeed = 0.35f;
        [SerializeField] private float pinchZoomSpeed = 0.015f;

        private bool _isDragging;
        private Vector2 _lastPointerScreenPos;
        private float _lastPinchDistance;

        public bool PanBlocked { get; set; }

        private Camera Cam
        {
            get
            {
                if (targetCamera == null)
                {
                    targetCamera = GetComponent<Camera>();
                    if (targetCamera == null)
                    {
                        targetCamera = Camera.main;
                    }
                }
                return targetCamera;
            }
        }

        private void Awake()
        {
            if (Cam != null)
            {
                Cam.orthographic = true;
                ClampCameraTransform();
            }
        }

        private void LateUpdate()
        {
            Camera cam = Cam;
            if (cam == null)
            {
                return;
            }

            HandleMouseInput(cam);
            HandleTouchInput(cam);
            ClampCameraTransform();
        }

        public void ResetView()
        {
            Camera cam = Cam;
            if (cam == null)
            {
                return;
            }

            cam.orthographicSize = Mathf.Clamp(defaultOrthoSize, minOrthoSize, maxOrthoSize);
            cam.transform.position = new Vector3(0f, 0f, -10f);
            ClampCameraTransform();
        }

        public void FocusWorldPosition(Vector2 worldPos, float? targetOrthoSize = null)
        {
            Camera cam = Cam;
            if (cam == null)
            {
                return;
            }

            if (targetOrthoSize.HasValue)
            {
                cam.orthographicSize = Mathf.Clamp(targetOrthoSize.Value, minOrthoSize, maxOrthoSize);
            }

            cam.transform.position = new Vector3(worldPos.x, worldPos.y, -10f);
            ClampCameraTransform();
        }

        private void HandleMouseInput(Camera cam)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return;
            }

            bool pointerOverUi = IsPointerOverUi(-1);

            // Scroll wheel zoom
            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f && !pointerOverUi)
            {
                float step = Mathf.Sign(scrollY) * zoomSpeed * (cam.orthographicSize * 0.25f);
                Vector3 beforeWorld = cam.ScreenToWorldPoint(mouse.position.ReadValue());
                cam.orthographicSize = Mathf.Clamp(cam.orthographicSize - step, minOrthoSize, maxOrthoSize);
                Vector3 afterWorld = cam.ScreenToWorldPoint(mouse.position.ReadValue());
                Vector3 delta = beforeWorld - afterWorld;
                cam.transform.position += new Vector3(delta.x, delta.y, 0f);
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
                _lastPointerScreenPos = mouse.position.ReadValue();
            }

            bool anyPanHeld = mouse.middleButton.isPressed || mouse.rightButton.isPressed || mouse.leftButton.isPressed;
            if (_isDragging && anyPanHeld)
            {
                Vector2 currentPos = mouse.position.ReadValue();
                Vector2 screenDelta = currentPos - _lastPointerScreenPos;
                if (screenDelta.sqrMagnitude > 0.01f)
                {
                    Vector3 worldPrev = cam.ScreenToWorldPoint(_lastPointerScreenPos);
                    Vector3 worldCurr = cam.ScreenToWorldPoint(currentPos);
                    Vector3 worldDelta = worldPrev - worldCurr;
                    cam.transform.position += new Vector3(worldDelta.x, worldDelta.y, 0f);
                    _lastPointerScreenPos = currentPos;
                }
            }
            else
            {
                _isDragging = false;
            }
        }

        private void HandleTouchInput(Camera cam)
        {
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen == null)
            {
                return;
            }

            var touches = touchscreen.touches;
            int activeCount = 0;
            Vector2 p0 = Vector2.zero;
            Vector2 p1 = Vector2.zero;
            int id0 = 0;

            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (!touch.press.isPressed)
                {
                    continue;
                }

                if (activeCount == 0)
                {
                    p0 = touch.position.ReadValue();
                    id0 = touch.touchId.ReadValue();
                }
                else if (activeCount == 1)
                {
                    p1 = touch.position.ReadValue();
                }
                activeCount++;
            }

            if (activeCount == 2)
            {
                float dist = Vector2.Distance(p0, p1);
                if (_lastPinchDistance > 0.01f)
                {
                    float diff = dist - _lastPinchDistance;
                    cam.orthographicSize = Mathf.Clamp(cam.orthographicSize - diff * pinchZoomSpeed, minOrthoSize, maxOrthoSize);
                }
                _lastPinchDistance = dist;
                _isDragging = false;
                return;
            }

            _lastPinchDistance = 0f;

            if (activeCount == 1 && !PanBlocked && !IsPointerOverUi(id0))
            {
                var primary = touches[0];
                if (primary.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Moved)
                {
                    Vector2 delta = primary.delta.ReadValue();
                    Vector3 worldDelta = cam.ScreenToWorldPoint(Vector3.zero) - cam.ScreenToWorldPoint(delta);
                    cam.transform.position += new Vector3(worldDelta.x, worldDelta.y, 0f);
                }
            }
        }

        private void ClampCameraTransform()
        {
            Camera cam = Cam;
            if (cam == null)
            {
                return;
            }

            float halfH = cam.orthographicSize;
            float halfW = halfH * cam.aspect;

            Vector3 pos = cam.transform.position;
            float maxOffsetX = Mathf.Max(0f, boardHalfExtent - halfW);
            float maxOffsetY = Mathf.Max(0f, boardHalfExtent - halfH);

            pos.x = Mathf.Clamp(pos.x, -maxOffsetX, maxOffsetX);
            pos.y = Mathf.Clamp(pos.y, -maxOffsetY, maxOffsetY);
            pos.z = -10f;
            cam.transform.position = pos;
        }

        private static bool IsPointerOverUi(int pointerId)
        {
            if (EventSystem.current == null)
            {
                return false;
            }

            return pointerId >= 0
                ? EventSystem.current.IsPointerOverGameObject(pointerId)
                : EventSystem.current.IsPointerOverGameObject();
        }
    }
}
