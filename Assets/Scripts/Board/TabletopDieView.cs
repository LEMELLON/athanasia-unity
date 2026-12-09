using System;
using System.Collections;
using Athanasia.Audio;
using Athanasia.Theme;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Athanasia.Board
{
    /// <summary>
    /// 2.5D uGUI tumbling tabletop die that spins/bounces and settles cleanly onto lastRoll (1..6),
    /// with clickable roll support and procedural parchment/gold pip styling.
    /// </summary>
    public class TabletopDieView : MonoBehaviour, IPointerClickHandler
    {
        // Standard 3x3 pip indices:
        // 0: TL, 1: TR, 2: ML, 3: MC, 4: MR, 5: BL, 6: BR
        private static readonly bool[][] PipPatterns =
        {
            new[] { false, false, false, true,  false, false, false }, // 1
            new[] { true,  false, false, false, false, false, true  }, // 2
            new[] { true,  false, false, true,  false, false, true  }, // 3
            new[] { true,  true,  false, false, false, true,  true  }, // 4
            new[] { true,  true,  false, true,  false, true,  true  }, // 5
            new[] { true,  true,  true,  false, true,  true,  true  }  // 6
        };

        private static readonly Vector2[] PipNormalizedPositions =
        {
            new Vector2(-0.26f,  0.26f), // TL
            new Vector2( 0.26f,  0.26f), // TR
            new Vector2(-0.26f,  0.00f), // ML
            new Vector2( 0.00f,  0.00f), // MC
            new Vector2( 0.26f,  0.00f), // MR
            new Vector2(-0.26f, -0.26f), // BL
            new Vector2( 0.26f, -0.26f)  // BR
        };

        private static Sprite _roundedSquareSprite;
        private static Sprite _circleSprite;

        [SerializeField] private AthanasiaThemeSO theme;
        [SerializeField] private TabletopAudioController audioController;

        private RectTransform _rootRect;
        private RectTransform _dieBodyRect;
        private RectTransform _shadowRect;
        private Image _shadowImage;
        private Image _borderImage;
        private Image _faceImage;
        private readonly Image[] _pips = new Image[7];

        private Coroutine _rollCoroutine;
        private int _currentValue = 1;
        private bool _interactable = true;
        private bool _built;

        public int CurrentValue => _currentValue;
        public bool IsRolling => _rollCoroutine != null;
        public bool Interactable => _interactable;

        public event Action OnDieClicked;

        private void Awake()
        {
            EnsureBuilt(theme);
        }

        private void Update()
        {
            if (_interactable && _rollCoroutine == null && _dieBodyRect != null)
            {
                float pulse = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 3.5f);
                _dieBodyRect.localScale = new Vector3(pulse, pulse, 1f);
            }
        }

        public void EnsureBuilt(AthanasiaThemeSO themeAsset = null)
        {
            if (themeAsset != null)
            {
                theme = themeAsset;
            }

            if (_built && _dieBodyRect != null)
            {
                ApplyPalette();
                return;
            }

            _rootRect = GetComponent<RectTransform>();
            if (_rootRect == null)
            {
                _rootRect = gameObject.AddComponent<RectTransform>();
            }
            if (_rootRect.sizeDelta.sqrMagnitude < 1f)
            {
                _rootRect.sizeDelta = new Vector2(88f, 88f);
            }

            // Ensure root can receive pointer clicks.
            Image hitTarget = GetComponent<Image>();
            if (hitTarget == null)
            {
                hitTarget = gameObject.AddComponent<Image>();
            }
            hitTarget.color = new Color(1f, 1f, 1f, 0.001f);
            hitTarget.raycastTarget = true;

            _shadowRect = GetOrCreateChildRect("Shadow", _rootRect, out _shadowImage);
            _shadowRect.anchorMin = Vector2.zero;
            _shadowRect.anchorMax = Vector2.one;
            _shadowRect.offsetMin = new Vector2(4f, -6f);
            _shadowRect.offsetMax = new Vector2(4f, -6f);
            _shadowImage.sprite = GetOrCreateRoundedSquareSprite();
            _shadowImage.type = Image.Type.Sliced;
            _shadowImage.raycastTarget = false;

            _dieBodyRect = GetOrCreateChildRect("DieBody", _rootRect, out _borderImage);
            _dieBodyRect.anchorMin = Vector2.zero;
            _dieBodyRect.anchorMax = Vector2.one;
            _dieBodyRect.offsetMin = Vector2.zero;
            _dieBodyRect.offsetMax = Vector2.zero;
            _borderImage.sprite = GetOrCreateRoundedSquareSprite();
            _borderImage.type = Image.Type.Sliced;
            _borderImage.raycastTarget = false;

            RectTransform faceRect = GetOrCreateChildRect("Face", _dieBodyRect, out _faceImage);
            faceRect.anchorMin = Vector2.zero;
            faceRect.anchorMax = Vector2.one;
            faceRect.offsetMin = new Vector2(4f, 4f);
            faceRect.offsetMax = new Vector2(-4f, -4f);
            _faceImage.sprite = GetOrCreateRoundedSquareSprite();
            _faceImage.type = Image.Type.Sliced;
            _faceImage.raycastTarget = false;

            float pipSize = Mathf.Max(10f, _rootRect.sizeDelta.x * 0.16f);
            for (int i = 0; i < 7; i++)
            {
                RectTransform pipRect = GetOrCreateChildRect($"Pip_{i}", faceRect, out Image pipImg);
                Vector2 norm = PipNormalizedPositions[i];
                pipRect.anchorMin = new Vector2(0.5f + norm.x, 0.5f + norm.y);
                pipRect.anchorMax = pipRect.anchorMin;
                pipRect.pivot = new Vector2(0.5f, 0.5f);
                pipRect.anchoredPosition = Vector2.zero;
                pipRect.sizeDelta = new Vector2(pipSize, pipSize);
                pipImg.sprite = GetOrCreateCircleSprite();
                pipImg.raycastTarget = false;
                _pips[i] = pipImg;
            }

            _built = true;
            ApplyPalette();
            SetFaceImmediate(_currentValue);
        }

        public void SetAudioController(TabletopAudioController controller)
        {
            audioController = controller;
        }

        public void SetInteractable(bool interactable)
        {
            _interactable = interactable;
            if (!interactable && _dieBodyRect != null && _rollCoroutine == null)
            {
                _dieBodyRect.localScale = Vector3.one;
            }
            ApplyPalette();
        }

        public void SetFaceImmediate(int value)
        {
            EnsureBuilt(theme);
            _currentValue = Mathf.Clamp(value, 1, 6);
            ApplyPipPattern(_currentValue);
            if (_dieBodyRect != null)
            {
                _dieBodyRect.anchoredPosition = Vector2.zero;
                _dieBodyRect.localRotation = Quaternion.identity;
                _dieBodyRect.localScale = Vector3.one;
            }
            if (_shadowRect != null)
            {
                _shadowRect.localScale = Vector3.one;
            }
        }

        public void RollTo(int targetValue, Action onComplete = null)
        {
            EnsureBuilt(theme);
            int clamped = Mathf.Clamp(targetValue, 1, 6);
            if (_rollCoroutine != null)
            {
                StopCoroutine(_rollCoroutine);
            }

            if (!gameObject.activeInHierarchy)
            {
                SetFaceImmediate(clamped);
                onComplete?.Invoke();
                return;
            }

            _rollCoroutine = StartCoroutine(RollRoutine(clamped, onComplete));
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!_interactable || _rollCoroutine != null)
            {
                return;
            }

            if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            OnDieClicked?.Invoke();
        }

        private IEnumerator RollRoutine(int targetValue, Action onComplete)
        {
            if (audioController != null)
            {
                audioController.PlayDiceClatter();
            }

            const float duration = 0.55f;
            float elapsed = 0f;
            float nextFaceSwap = 0f;
            int tempFace = _currentValue;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                // Bounce parabola + smaller secondary bounce.
                float bounce = t < 0.72f
                    ? Mathf.Sin((t / 0.72f) * Mathf.PI) * 34f
                    : Mathf.Sin(((t - 0.72f) / 0.28f) * Mathf.PI) * 10f;

                _dieBodyRect.anchoredPosition = new Vector2(0f, bounce);
                float angle = Mathf.Lerp(0f, 540f, 1f - Mathf.Pow(1f - t, 2f));
                _dieBodyRect.localRotation = Quaternion.Euler(0f, 0f, angle);

                // Pseudo-2.5D tumble scale modulation.
                float tumbleX = Mathf.Lerp(0.75f, 1.12f, Mathf.Abs(Mathf.Cos(t * Mathf.PI * 5f)));
                float tumbleY = Mathf.Lerp(0.82f, 1.10f, Mathf.Abs(Mathf.Sin(t * Mathf.PI * 4f)));
                _dieBodyRect.localScale = new Vector3(tumbleX, tumbleY, 1f);

                float shadowScale = Mathf.Lerp(1f, 0.72f, Mathf.Clamp01(bounce / 34f));
                _shadowRect.localScale = new Vector3(shadowScale, shadowScale, 1f);

                if (elapsed >= nextFaceSwap)
                {
                    tempFace = (tempFace % 6) + 1;
                    ApplyPipPattern(tempFace);
                    nextFaceSwap = elapsed + Mathf.Lerp(0.045f, 0.11f, t);
                }

                yield return null;
            }

            SetFaceImmediate(targetValue);

            // Brief settle punch.
            float punchElapsed = 0f;
            const float punchDuration = 0.12f;
            while (punchElapsed < punchDuration)
            {
                punchElapsed += Time.unscaledDeltaTime;
                float pt = Mathf.Clamp01(punchElapsed / punchDuration);
                float s = 1f + Mathf.Sin(pt * Mathf.PI) * 0.16f;
                _dieBodyRect.localScale = new Vector3(s, s, 1f);
                yield return null;
            }

            _dieBodyRect.localScale = Vector3.one;
            _rollCoroutine = null;
            onComplete?.Invoke();
        }

        private void ApplyPipPattern(int value)
        {
            bool[] pattern = PipPatterns[Mathf.Clamp(value, 1, 6) - 1];
            for (int i = 0; i < 7; i++)
            {
                if (_pips[i] != null)
                {
                    _pips[i].enabled = pattern[i];
                }
            }
        }

        private void ApplyPalette()
        {
            Color ivory = theme != null ? theme.TileDaan : new Color32(0xF5, 0xF2, 0xEB, 0xFF);
            Color gold = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
            Color ink = theme != null ? theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
            Color crimson = theme != null ? theme.TilePagsubok : new Color32(0x99, 0x1B, 0x1B, 0xFF);

            if (_shadowImage != null)
            {
                _shadowImage.color = new Color(0f, 0f, 0f, 0.36f);
            }

            if (_borderImage != null)
            {
                _borderImage.color = _interactable ? gold : AthanasiaThemeSO.WithAlpha(gold, 0.55f);
            }

            if (_faceImage != null)
            {
                _faceImage.color = _interactable ? ivory : Color.Lerp(ivory, Color.gray, 0.25f);
            }

            for (int i = 0; i < 7; i++)
            {
                if (_pips[i] != null)
                {
                    _pips[i].color = _currentValue == 1 ? crimson : ink;
                }
            }
        }

        private static RectTransform GetOrCreateChildRect(string childName, Transform parent, out Image img)
        {
            Transform existing = parent.Find(childName);
            GameObject go = existing != null ? existing.gameObject : new GameObject(childName, typeof(RectTransform));
            if (existing == null)
            {
                go.transform.SetParent(parent, false);
            }

            img = go.GetComponent<Image>();
            if (img == null)
            {
                img = go.AddComponent<Image>();
            }
            return go.GetComponent<RectTransform>();
        }

        private static Sprite GetOrCreateRoundedSquareSprite()
        {
            if (_roundedSquareSprite != null) return _roundedSquareSprite;

            const int size = 32;
            const int radius = 6;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "DieRoundedSquareTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(radius - x, x - (size - 1 - radius)));
                    float dy = Mathf.Max(0f, Mathf.Max(radius - y, y - (size - 1 - radius)));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((radius + 0.5f - dist));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _roundedSquareSprite = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                32f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(8f, 8f, 8f, 8f));
            return _roundedSquareSprite;
        }

        private static Sprite GetOrCreateCircleSprite()
        {
            if (_circleSprite != null) return _circleSprite;

            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "DiePipCircleTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((0.95f - dist) * 10f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
            return _circleSprite;
        }
    }
}
