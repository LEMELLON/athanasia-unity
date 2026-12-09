using System;
using System.Collections;
using System.Collections.Generic;
using Athanasia.Audio;
using Athanasia.Core.Data;
using Athanasia.Core.Models;
using Athanasia.Theme;
using UnityEngine;

namespace Athanasia.Board
{
    /// <summary>
    /// Represents a player's tabletop token on the board with seat-colored medallion,
    /// procedural hero initial/crest sprite (zero TMPro), shared material for SRP Batcher,
    /// multi-pawn space clustering, hop-by-hop movement animation, and targetable ring.
    /// </summary>
    public class PlayerPawnView : MonoBehaviour
    {
        private const string UrpSpriteUnlitShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";

        private static Material _sharedPawnMaterial;
        private static Sprite _sharedDiscSprite;
        private static Sprite _sharedRingSprite;
        private static readonly Dictionary<char, Sprite> _glyphSprites = new Dictionary<char, Sprite>();

        private SpriteRenderer _discRenderer;
        private SpriteRenderer _rimRenderer;
        private SpriteRenderer _targetRingRenderer;
        private SpriteRenderer _initialRenderer;

        private PlayerState _player;
        private AthanasiaThemeSO _theme;
        private TabletopAudioController _audioController;
        private Coroutine _moveCoroutine;

        private Vector3 _restingLocalPos;
        private bool _isActiveTurn;
        private bool _isTargetable;
        private float _pulseTimer;

        public string PlayerId => _player != null ? _player.Id : string.Empty;
        public PlayerState Player => _player;
        public bool IsMoving => _moveCoroutine != null;

        public event Action<PlayerPawnView> OnPawnClicked;

        private void Awake()
        {
            EnsureVisuals();
        }

        private void Update()
        {
            if (_moveCoroutine != null)
            {
                return;
            }

            if (_isTargetable && _targetRingRenderer != null && _targetRingRenderer.enabled)
            {
                _pulseTimer += Time.deltaTime * 4f;
                float s = Mathf.Lerp(0.40f, 0.48f, 0.5f + 0.5f * Mathf.Sin(_pulseTimer));
                _targetRingRenderer.transform.localScale = new Vector3(s, s, 1f);
            }

            if (_isActiveTurn)
            {
                float bob = Mathf.Sin(Time.time * 3.2f) * 0.022f;
                transform.localPosition = _restingLocalPos + new Vector3(0f, bob, 0f);
            }
        }

        public void Initialize(PlayerState player, AthanasiaThemeSO theme = null, TabletopAudioController audioController = null)
        {
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _theme = theme;
            _audioController = audioController;
            EnsureVisuals();
            SyncPlayerVisual(player);
        }

        public void SyncPlayerVisual(PlayerState player)
        {
            _player = player;
            if (_player == null)
            {
                return;
            }

            EnsureVisuals();

            Color seatColor = AthanasiaThemeSO.ParseHex(_player.Color, new Color32(0xC8, 0x92, 0x3A, 0xFF));
            bool disconnected = _player.ConnectionStatus == PlayerConnectionStatus.disconnected ||
                                _player.ConnectionStatus == PlayerConnectionStatus.left;

            if (_player.IsEliminated == true)
            {
                seatColor = Color.Lerp(seatColor, Color.gray, 0.65f);
                seatColor.a = 0.55f;
            }
            else if (disconnected)
            {
                seatColor.a = 0.55f;
            }

            _discRenderer.color = seatColor;
            _rimRenderer.color = _isActiveTurn
                ? (_theme != null ? _theme.Brass : new Color32(0xC8, 0x92, 0x3A, 0xFF))
                : (disconnected
                    ? (_theme != null ? _theme.Terracotta : new Color32(0xB8, 0x4A, 0x32, 0xFF))
                    : (_theme != null ? _theme.ParchmentInk : new Color32(0xF4, 0xED, 0xE1, 0xFF)));

            string initialStr = ResolveHeroInitial(_player);
            char glyphChar = string.IsNullOrEmpty(initialStr) ? '?' : char.ToUpperInvariant(initialStr[0]);
            _initialRenderer.sprite = GetOrCreateGlyphSprite(glyphChar);
            _initialRenderer.color = _theme != null ? _theme.ParchmentInk : new Color32(0xF4, 0xED, 0xE1, 0xFF);
        }

        public void SetActiveTurn(bool isActive)
        {
            _isActiveTurn = isActive;
            if (!isActive && _moveCoroutine == null)
            {
                transform.localPosition = _restingLocalPos;
            }

            if (_rimRenderer != null)
            {
                Color gold = _theme != null ? _theme.Brass : new Color32(0xC8, 0x92, 0x3A, 0xFF);
                Color ink = _theme != null ? _theme.ParchmentInk : new Color32(0xF4, 0xED, 0xE1, 0xFF);
                _rimRenderer.color = isActive ? gold : ink;
                _rimRenderer.transform.localScale = isActive ? new Vector3(0.36f, 0.36f, 1f) : new Vector3(0.33f, 0.33f, 1f);
            }
        }

        public void SetTargetable(bool targetable, Color? ringColor = null)
        {
            _isTargetable = targetable;
            EnsureVisuals();
            _targetRingRenderer.enabled = targetable;
            if (targetable)
            {
                Color c = ringColor ?? (_theme != null ? _theme.Brass : new Color32(0xC8, 0x92, 0x3A, 0xFF));
                _targetRingRenderer.color = c;
            }
        }

        public void SetRestingPosition(Vector3 baseWorldPos, int slotIndex, int totalAtSpace, bool immediate = true)
        {
            Vector3 offset = ComputeMultiPawnOffset(slotIndex, totalAtSpace);
            _restingLocalPos = new Vector3(baseWorldPos.x + offset.x, baseWorldPos.y + offset.y, -0.1f);

            if (immediate && _moveCoroutine == null)
            {
                transform.localPosition = _restingLocalPos;
            }
        }

        public void MoveAlongPath(IReadOnlyList<Vector3> worldWaypoints, Vector3 finalRestingPos, Action onComplete = null)
        {
            if (_moveCoroutine != null)
            {
                StopCoroutine(_moveCoroutine);
            }

            _restingLocalPos = new Vector3(finalRestingPos.x, finalRestingPos.y, -0.1f);

            if (worldWaypoints == null || worldWaypoints.Count == 0 || !gameObject.activeInHierarchy)
            {
                transform.localPosition = _restingLocalPos;
                onComplete?.Invoke();
                return;
            }

            _moveCoroutine = StartCoroutine(HopPathRoutine(worldWaypoints, _restingLocalPos, onComplete));
        }

        public void NotifyClicked()
        {
            OnPawnClicked?.Invoke(this);
        }

        private IEnumerator HopPathRoutine(IReadOnlyList<Vector3> waypoints, Vector3 finalPos, Action onComplete)
        {
            const float hopDuration = 0.14f;
            const float hopArcHeight = 0.16f;

            Vector3 current = transform.localPosition;
            for (int i = 0; i < waypoints.Count; i++)
            {
                Vector3 target = i == waypoints.Count - 1
                    ? finalPos
                    : new Vector3(waypoints[i].x, waypoints[i].y, -0.1f);

                if (_audioController != null)
                {
                    _audioController.PlayPawnHop();
                }

                float elapsed = 0f;
                while (elapsed < hopDuration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / hopDuration);
                    float smoothT = t * t * (3f - 2f * t);
                    Vector3 pos = Vector3.Lerp(current, target, smoothT);
                    pos.y += Mathf.Sin(t * Mathf.PI) * hopArcHeight;
                    transform.localPosition = pos;

                    float stretch = 1f + Mathf.Sin(t * Mathf.PI) * 0.14f;
                    transform.localScale = new Vector3(1f / Mathf.Sqrt(stretch), stretch, 1f);
                    yield return null;
                }

                transform.localPosition = target;
                transform.localScale = Vector3.one;
                current = target;
            }

            _moveCoroutine = null;
            onComplete?.Invoke();
        }

        public static Vector3 ComputeMultiPawnOffset(int slotIndex, int totalAtSpace)
        {
            if (totalAtSpace <= 1)
            {
                return Vector3.zero;
            }

            float radius = totalAtSpace <= 3 ? 0.14f : 0.18f;
            float angle = (Mathf.PI * 2f * slotIndex) / totalAtSpace + Mathf.PI * 0.25f;
            return new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
        }

        private static string ResolveHeroInitial(PlayerState player)
        {
            if (!string.IsNullOrEmpty(player.Avatar))
            {
                foreach (AvatarPreset preset in AvatarCatalog.DefaultAvatars)
                {
                    if (string.Equals(preset.Id, player.Avatar, StringComparison.OrdinalIgnoreCase))
                    {
                        return preset.Initial;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(player.Name))
            {
                return player.Name.Trim().Substring(0, 1).ToUpperInvariant();
            }

            return "?";
        }

        private void EnsureVisuals()
        {
            if (_sharedPawnMaterial == null)
            {
                Shader shader = Shader.Find(UrpSpriteUnlitShader);
                if (shader == null) shader = Shader.Find("Sprites/Default");
                _sharedPawnMaterial = new Material(shader) { name = "SharedPawnSpriteMat" };
            }

            if (_targetRingRenderer == null)
            {
                _targetRingRenderer = CreateChildSprite("TargetRing", 8, GetOrCreateRingSprite(), 0.42f);
                _targetRingRenderer.enabled = false;
            }

            if (_rimRenderer == null)
            {
                _rimRenderer = CreateChildSprite("Rim", 9, GetOrCreateDiscSprite(), 0.33f);
            }

            if (_discRenderer == null)
            {
                _discRenderer = CreateChildSprite("Disc", 10, GetOrCreateDiscSprite(), 0.28f);
            }

            if (_initialRenderer == null)
            {
                _initialRenderer = CreateChildSprite("HeroInitial", 11, GetOrCreateGlyphSprite('?'), 0.20f);
                _initialRenderer.transform.localPosition = new Vector3(0f, 0f, -0.02f);
            }
        }

        private SpriteRenderer CreateChildSprite(string childName, int sortingOrder, Sprite sprite, float scale)
        {
            Transform child = transform.Find(childName);
            GameObject go = child != null ? child.gameObject : new GameObject(childName);
            if (child == null) go.transform.SetParent(transform, false);

            SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
            if (sr == null) sr = go.AddComponent<SpriteRenderer>();

            sr.sharedMaterial = _sharedPawnMaterial;
            sr.sprite = sprite;
            sr.sortingOrder = sortingOrder;
            go.transform.localScale = new Vector3(scale, scale, 1f);
            return sr;
        }

        private static Sprite GetOrCreateDiscSprite()
        {
            if (_sharedDiscSprite != null) return _sharedDiscSprite;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PawnDiscTex",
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
                    float aa = Mathf.Clamp01((0.96f - dist) * 16f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, aa);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _sharedDiscSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 64f);
            return _sharedDiscSprite;
        }

        private static Sprite GetOrCreateRingSprite()
        {
            if (_sharedRingSprite != null) return _sharedRingSprite;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PawnTargetRingTex",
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
                    float outer = Mathf.Clamp01((0.96f - dist) * 14f);
                    float inner = Mathf.Clamp01((dist - 0.72f) * 14f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, outer * inner);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _sharedRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 64f);
            return _sharedRingSprite;
        }

        private static Sprite GetOrCreateGlyphSprite(char ch)
        {
            ch = char.ToUpperInvariant(ch);
            if (_glyphSprites.TryGetValue(ch, out Sprite cached) && cached != null)
            {
                return cached;
            }

            const int texSize = 32;
            var tex = new Texture2D(texSize, texSize, TextureFormat.RGBA32, false)
            {
                name = $"PawnGlyph_{ch}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };

            var pixels = new Color32[texSize * texSize];
            byte[] rows = Get5x7Bitmap(ch);

            // Render 5x7 bitmap scaled 3x centered in 32x32
            const int scale = 3;
            int startX = (texSize - 5 * scale) / 2;
            int startY = (texSize - 7 * scale) / 2;

            for (int row = 0; row < 7; row++)
            {
                byte bits = rows[6 - row]; // Unity Texture2D Y=0 is bottom
                for (int col = 0; col < 5; col++)
                {
                    bool on = ((bits >> (4 - col)) & 1) == 1;
                    if (!on) continue;

                    for (int sy = 0; sy < scale; sy++)
                    {
                        for (int sx = 0; sx < scale; sx++)
                        {
                            int px = startX + col * scale + sx;
                            int py = startY + row * scale + sy;
                            pixels[py * texSize + px] = new Color32(255, 255, 255, 255);
                        }
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, texSize, texSize), new Vector2(0.5f, 0.5f), 32f);
            _glyphSprites[ch] = sprite;
            return sprite;
        }

        private static byte[] Get5x7Bitmap(char ch)
        {
            switch (ch)
            {
                case 'A': return new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'B': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E };
                case 'C': return new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E };
                case 'D': return new byte[] { 0x1E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x1E };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case 'G': return new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0E };
                case 'H': return new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'I': return new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case 'J': return new byte[] { 0x07, 0x02, 0x02, 0x02, 0x12, 0x12, 0x0C };
                case 'K': return new byte[] { 0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11 };
                case 'L': return new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F };
                case 'M': return new byte[] { 0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11 };
                case 'N': return new byte[] { 0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11 };
                case 'O': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'P': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10 };
                case 'Q': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'S': return new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case 'U': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'V': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04 };
                case 'W': return new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11 };
                case 'X': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11 };
                case 'Y': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04 };
                case 'Z': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F };
                default: return new byte[] { 0x0E, 0x11, 0x02, 0x04, 0x04, 0x00, 0x04 };
            }
        }
    }
}
