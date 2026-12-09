using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    /// <summary>
    /// Tracks root VisualElement dimensions and Screen.safeArea to toggle .bp-mobile vs .bp-desktop
    /// and apply notch/home-bar safe-area padding across PC and mobile devices.
    /// </summary>
    public sealed class ResponsiveBreakpointController
    {
        public const float MobileMaxWidth = 1024f;
        public const string DesktopClass = "bp-desktop";
        public const string MobileClass = "bp-mobile";

        private VisualElement _root;
        private Rect _lastSafeArea = Rect.zero;
        private int _lastScreenW = -1;
        private int _lastScreenH = -1;

        public bool IsMobile { get; private set; }
        public event Action<bool> OnBreakpointChanged;

        public void Attach(VisualElement root)
        {
            if (_root != null)
            {
                _root.UnregisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            }

            _root = root;
            if (_root == null) return;

            _root.RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            Evaluate(_root.resolvedStyle.width, _root.resolvedStyle.height);
            ApplySafeArea();
        }

        public void Detach()
        {
            if (_root != null)
            {
                _root.UnregisterCallback<GeometryChangedEvent>(OnGeometryChanged);
                _root = null;
            }
        }

        public void Tick()
        {
            if (_root == null) return;
            if (Screen.safeArea != _lastSafeArea || Screen.width != _lastScreenW || Screen.height != _lastScreenH)
            {
                ApplySafeArea();
                Evaluate(_root.resolvedStyle.width, _root.resolvedStyle.height);
            }
        }

        private void OnGeometryChanged(GeometryChangedEvent evt)
        {
            Evaluate(evt.newRect.width, evt.newRect.height);
            ApplySafeArea();
        }

        private void Evaluate(float width, float height)
        {
            if (_root == null) return;
            float w = width > 1f ? width : Screen.width;
            float h = height > 1f ? height : Screen.height;
            bool nextMobile = w < MobileMaxWidth || h > w;

            if (nextMobile != IsMobile || (!_root.ClassListContains(DesktopClass) && !_root.ClassListContains(MobileClass)))
            {
                IsMobile = nextMobile;
                _root.EnableInClassList(MobileClass, nextMobile);
                _root.EnableInClassList(DesktopClass, !nextMobile);
                OnBreakpointChanged?.Invoke(nextMobile);
            }
        }

        private void ApplySafeArea()
        {
            if (_root == null || _root.panel == null) return;
            int w = Screen.width;
            int h = Screen.height;
            if (w <= 0 || h <= 0) return;

            Rect safe = Screen.safeArea;
            _lastSafeArea = safe;
            _lastScreenW = w;
            _lastScreenH = h;

            Vector2 leftTop = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(safe.xMin, h - safe.yMax));
            Vector2 rightBottom = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(w - safe.xMax, safe.yMin));

            _root.style.paddingLeft = Mathf.Max(0f, leftTop.x);
            _root.style.paddingTop = Mathf.Max(0f, leftTop.y);
            _root.style.paddingRight = Mathf.Max(0f, rightBottom.x);
            _root.style.paddingBottom = Mathf.Max(0f, rightBottom.y);
        }
    }
}
