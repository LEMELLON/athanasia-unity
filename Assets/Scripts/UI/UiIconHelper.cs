using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    /// <summary>
    /// Helper for binding VectorImage SVG icons and HeroEmblem crests in UI Toolkit.
    /// Icons are populated into a serialized/runtime registry or loaded via AssetDatabase in Editor.
    /// </summary>
    public static class UiIconHelper
    {
        private static readonly Dictionary<string, VectorImage> Cache = new Dictionary<string, VectorImage>();

        public static void RegisterIcon(string key, VectorImage icon)
        {
            if (!string.IsNullOrEmpty(key) && icon != null)
            {
                Cache[key] = icon;
            }
        }

        public static void SetIcon(VisualElement element, string iconKey, Color? tint = null)
        {
            if (element == null || string.IsNullOrEmpty(iconKey)) return;

            if (!Cache.TryGetValue(iconKey, out VectorImage vec) || vec == null)
            {
#if UNITY_EDITOR
                string path = iconKey.StartsWith("hero_")
                    ? $"Assets/UI/Icons/Heroes/{iconKey.Substring(5)}.svg"
                    : $"Assets/UI/Icons/UI/{iconKey}.svg";
                vec = UnityEditor.AssetDatabase.LoadAssetAtPath<VectorImage>(path);
                if (vec != null) Cache[iconKey] = vec;
#endif
            }

            if (vec != null)
            {
                element.style.backgroundImage = new StyleBackground(vec);
            }
            if (tint.HasValue)
            {
                element.style.unityBackgroundImageTintColor = tint.Value;
            }
        }

        public static string NormalizeHeroKey(string avatarId)
        {
            if (string.IsNullOrWhiteSpace(avatarId)) return "hero_manlalakbay";
            return "hero_" + avatarId.Trim().ToLowerInvariant();
        }
    }
}
