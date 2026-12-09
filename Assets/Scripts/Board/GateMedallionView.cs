using System;
using Athanasia.Core.Models;
using Athanasia.Theme;
using UnityEngine;

namespace Athanasia.Board
{
    /// <summary>
    /// Renders one of the 5 sliced realm hex emblems at a Gate's center world position
    /// with locked (sealed badge) vs unlocked (antique gold glow) visual state.
    /// </summary>
    public class GateMedallionView : MonoBehaviour
    {
        private const string UrpSpriteUnlitShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";

        private static Sprite _sharedGlowSprite;
        private static Sprite _sharedBadgeSprite;

        private SpriteRenderer _emblemRenderer;
        private SpriteRenderer _glowRenderer;
        private SpriteRenderer _lockBadgeRenderer;
        private Material _ownedMaterial;

        private Gate _gate;
        private AthanasiaThemeSO _theme;
        private bool _isUnlocked;
        private float _unlockPulseTimer;

        public string GateId => _gate != null ? _gate.Id : string.Empty;
        public Gate Gate => _gate;
        public bool IsUnlocked => _isUnlocked;

        private void Awake()
        {
            EnsureRenderers();
        }

        private void Update()
        {
            if (_isUnlocked && _glowRenderer != null && _glowRenderer.enabled)
            {
                _unlockPulseTimer += Time.deltaTime * 2.2f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(_unlockPulseTimer);
                Color gold = _theme != null ? _theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
                _glowRenderer.color = AthanasiaThemeSO.WithAlpha(gold, Mathf.Lerp(0.45f, 0.85f, pulse));
                float scale = Mathf.Lerp(1.05f, 1.18f, pulse);
                _glowRenderer.transform.localScale = new Vector3(scale, scale, 1f);
            }
        }

        private void OnDestroy()
        {
            if (_ownedMaterial != null)
            {
                Destroy(_ownedMaterial);
                _ownedMaterial = null;
            }
        }

        public void Initialize(Gate gate, Sprite emblemSprite, AthanasiaThemeSO theme = null)
        {
            _gate = gate ?? throw new ArgumentNullException(nameof(gate));
            _theme = theme;
            EnsureRenderers();

            if (emblemSprite != null)
            {
                _emblemRenderer.sprite = emblemSprite;
                float maxDim = Mathf.Max(emblemSprite.bounds.size.x, emblemSprite.bounds.size.y, 0.01f);
                float targetDiameter = 0.84f;
                float s = targetDiameter / maxDim;
                _emblemRenderer.transform.localScale = new Vector3(s, s, 1f);
            }

            bool unlocked = gate.Kind == GateKind.starting_gate || gate.State == GateState.unlocked;
            SetUnlocked(unlocked);
        }

        public void SetUnlocked(bool unlocked)
        {
            _isUnlocked = unlocked;
            EnsureRenderers();

            if (_isUnlocked)
            {
                _emblemRenderer.color = Color.white;
                _glowRenderer.enabled = true;
                Color gold = _theme != null ? _theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
                _glowRenderer.color = AthanasiaThemeSO.WithAlpha(gold, 0.65f);
                _lockBadgeRenderer.enabled = false;
            }
            else
            {
                _emblemRenderer.color = new Color(0.76f, 0.72f, 0.66f, 0.92f);
                _glowRenderer.enabled = false;
                _lockBadgeRenderer.enabled = true;
                Color sealColor = _theme != null ? _theme.InkSepia : new Color32(0x2A, 0x1E, 0x14, 0xFF);
                _lockBadgeRenderer.color = sealColor;
            }
        }

        /// <summary>
        /// Resolves the sliced emblem sprite name for a Gate, accounting for canonical realm IDs
        /// (including "realm_alabarya" -> "emblem_liyabarya").
        /// </summary>
        public static string ResolveEmblemSpriteName(Gate gate)
        {
            if (gate == null)
            {
                return "emblem_aetherya";
            }

            string key = !string.IsNullOrEmpty(gate.RealmToId) ? gate.RealmToId : gate.RealmFromId;
            if (string.IsNullOrEmpty(key))
            {
                return gate.Kind == GateKind.starting_gate ? "emblem_talvaris" : "emblem_aetherya";
            }

            string lower = key.Trim().ToLowerInvariant();
            if (lower.Contains("talvaris") || lower.Contains("earth")) return "emblem_talvaris";
            if (lower.Contains("liyab") || lower.Contains("alabarya") || lower.Contains("fire")) return "emblem_liyabarya";
            if (lower.Contains("alonawon") || lower.Contains("agos") || lower.Contains("water")) return "emblem_alonawon";
            if (lower.Contains("himaraya") || lower.Contains("amihan") || lower.Contains("air")) return "emblem_himaraya";
            return "emblem_aetherya";
        }

        private void EnsureRenderers()
        {
            if (_ownedMaterial == null)
            {
                Shader shader = Shader.Find(UrpSpriteUnlitShader);
                if (shader == null) shader = Shader.Find("Sprites/Default");
                _ownedMaterial = new Material(shader);
            }

            if (_glowRenderer == null)
            {
                _glowRenderer = GetOrCreateChildRenderer("UnlockGlow", 1);
                _glowRenderer.sprite = GetOrCreateGlowSprite();
                _glowRenderer.transform.localScale = new Vector3(1.1f, 1.1f, 1f);
            }

            if (_emblemRenderer == null)
            {
                _emblemRenderer = GetOrCreateChildRenderer("EmblemSprite", 2);
            }

            if (_lockBadgeRenderer == null)
            {
                _lockBadgeRenderer = GetOrCreateChildRenderer("LockSealBadge", 3);
                _lockBadgeRenderer.sprite = GetOrCreateLockBadgeSprite();
                _lockBadgeRenderer.transform.localPosition = new Vector3(0.28f, -0.28f, 0f);
                _lockBadgeRenderer.transform.localScale = new Vector3(0.24f, 0.24f, 1f);
            }
        }

        private SpriteRenderer GetOrCreateChildRenderer(string childName, int sortingOrder)
        {
            Transform child = transform.Find(childName);
            GameObject go = child != null ? child.gameObject : new GameObject(childName);
            if (child == null)
            {
                go.transform.SetParent(transform, false);
            }

            SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
            if (sr == null)
            {
                sr = go.AddComponent<SpriteRenderer>();
            }

            sr.sharedMaterial = _ownedMaterial;
            sr.sortingOrder = sortingOrder;
            return sr;
        }

        private static Sprite GetOrCreateGlowSprite()
        {
            if (_sharedGlowSprite != null) return _sharedGlowSprite;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "GateUnlockGlowTex",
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
                    float alpha = Mathf.Clamp01(1f - dist);
                    alpha = alpha * alpha * (dist > 0.35f ? 1f : 0.45f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _sharedGlowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 64f);
            return _sharedGlowSprite;
        }

        private static Sprite GetOrCreateLockBadgeSprite()
        {
            if (_sharedBadgeSprite != null) return _sharedBadgeSprite;

            const int size = 48;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "GateLockSealTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);

                    if (dist > 0.96f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // Gold outer ring, dark wax interior, keyhole silhouette in white/gold.
                    bool isRing = dist >= 0.78f;
                    bool isLockBody = Mathf.Abs(nx) <= 0.34f && ny >= -0.38f && ny <= 0.08f;
                    bool isShackle = ny > 0.08f && ny <= 0.42f && Mathf.Abs(nx) <= 0.26f &&
                                     (Mathf.Abs(nx) >= 0.14f || ny >= 0.30f);

                    if (isRing || isLockBody || isShackle)
                    {
                        pixels[y * size + x] = new Color32(0xE7, 0xD4, 0xA8, 0xFF);
                    }
                    else
                    {
                        pixels[y * size + x] = Color.white;
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _sharedBadgeSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 48f);
            return _sharedBadgeSprite;
        }
    }
}
