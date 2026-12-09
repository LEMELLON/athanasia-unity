using UnityEngine;

namespace Athanasia.UI
{
    /// <summary>
    /// Applies Screen.safeArea to the attached RectTransform's anchorMin/anchorMax
    /// so UI panels respect mobile landscape notches and rounded corners.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaFitter : MonoBehaviour
    {
        [SerializeField] private bool applyLeft = true;
        [SerializeField] private bool applyRight = true;
        [SerializeField] private bool applyTop = true;
        [SerializeField] private bool applyBottom = true;

        private RectTransform _rectTransform;
        private Rect _lastSafeArea = Rect.zero;
        private int _lastScreenWidth = -1;
        private int _lastScreenHeight = -1;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            Refresh();
        }

        private void OnEnable()
        {
            if (_rectTransform == null)
            {
                _rectTransform = GetComponent<RectTransform>();
            }
            Refresh();
        }

        private void Update()
        {
            if (Screen.safeArea != _lastSafeArea ||
                Screen.width != _lastScreenWidth ||
                Screen.height != _lastScreenHeight)
            {
                Refresh();
            }
        }

        /// <summary>
        /// Recomputes and applies normalized safe-area anchors to the RectTransform.
        /// </summary>
        public void Refresh()
        {
            if (_rectTransform == null)
            {
                _rectTransform = GetComponent<RectTransform>();
                if (_rectTransform == null)
                {
                    return;
                }
            }

            int width = Screen.width;
            int height = Screen.height;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            Rect safeArea = Screen.safeArea;
            _lastSafeArea = safeArea;
            _lastScreenWidth = width;
            _lastScreenHeight = height;

            Vector2 anchorMin = safeArea.position;
            Vector2 anchorMax = safeArea.position + safeArea.size;

            anchorMin.x = applyLeft ? Mathf.Clamp01(anchorMin.x / width) : 0f;
            anchorMin.y = applyBottom ? Mathf.Clamp01(anchorMin.y / height) : 0f;
            anchorMax.x = applyRight ? Mathf.Clamp01(anchorMax.x / width) : 1f;
            anchorMax.y = applyTop ? Mathf.Clamp01(anchorMax.y / height) : 1f;

            _rectTransform.anchorMin = anchorMin;
            _rectTransform.anchorMax = anchorMax;
            _rectTransform.offsetMin = Vector2.zero;
            _rectTransform.offsetMax = Vector2.zero;
        }
    }
}
