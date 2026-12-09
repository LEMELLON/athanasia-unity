using System;
using UnityEngine;

namespace Athanasia.Theme
{
    /// <summary>
    /// Illuminated parchment, watercolor realm, and antique gold palette matching athanasia_map_bg.jpg.
    /// </summary>
    [CreateAssetMenu(fileName = "AthanasiaTheme", menuName = "Athanasia/Theme")]
    public class AthanasiaThemeSO : ScriptableObject
    {
        [Header("Parchment & Ink Surfaces")]
        public Color ParchmentBase = new Color32(0xC9, 0xAA, 0x70, 0xFF);   // #C9AA70
        public Color ParchmentLight = new Color32(0xE7, 0xD4, 0xA8, 0xFF);  // #E7D4A8
        public Color ParchmentDark = new Color32(0x8B, 0x6C, 0x3E, 0xFF);   // #8B6C3E
        public Color BackdropDark = new Color32(0x22, 0x19, 0x12, 0xFF);    // #221912
        public Color InkSepia = new Color32(0x2A, 0x1E, 0x14, 0xFF);        // #2A1E14
        public Color AntiqueGold = new Color32(0xD4, 0xA8, 0x43, 0xFF);     // #D4A843

        [Header("Watercolor Realms")]
        public Color Talvaris = new Color32(0x3E, 0x6B, 0x24, 0xFF);        // #3E6B24
        public Color Liyabarya = new Color32(0xA8, 0x24, 0x24, 0xFF);       // #A82424
        public Color Alonawon = new Color32(0x2C, 0x3E, 0x82, 0xFF);        // #2C3E82
        public Color Himaraya = new Color32(0xC9, 0xD3, 0xDC, 0xFF);        // #C9D3DC
        public Color Aetherya = new Color32(0x5D, 0x3B, 0x82, 0xFF);        // #5D3B82

        [Header("Board Tile Accents")]
        public Color TileDaan = new Color32(0xF5, 0xF2, 0xEB, 0xFF);        // #F5F2EB
        public Color TilePagsubok = new Color32(0x99, 0x1B, 0x1B, 0xFF);    // #991B1B
        public Color TileKapalaran = new Color32(0x1F, 0x5E, 0x20, 0xFF);   // #1F5E20

        /// <summary>
        /// Resets all palette fields to the canonical ATHANASIA illuminated parchment values.
        /// </summary>
        public void ApplyCanonicalPalette()
        {
            ParchmentBase = new Color32(0xC9, 0xAA, 0x70, 0xFF);
            ParchmentLight = new Color32(0xE7, 0xD4, 0xA8, 0xFF);
            ParchmentDark = new Color32(0x8B, 0x6C, 0x3E, 0xFF);
            BackdropDark = new Color32(0x22, 0x19, 0x12, 0xFF);
            InkSepia = new Color32(0x2A, 0x1E, 0x14, 0xFF);
            AntiqueGold = new Color32(0xD4, 0xA8, 0x43, 0xFF);

            Talvaris = new Color32(0x3E, 0x6B, 0x24, 0xFF);
            Liyabarya = new Color32(0xA8, 0x24, 0x24, 0xFF);
            Alonawon = new Color32(0x2C, 0x3E, 0x82, 0xFF);
            Himaraya = new Color32(0xC9, 0xD3, 0xDC, 0xFF);
            Aetherya = new Color32(0x5D, 0x3B, 0x82, 0xFF);

            TileDaan = new Color32(0xF5, 0xF2, 0xEB, 0xFF);
            TilePagsubok = new Color32(0x99, 0x1B, 0x1B, 0xFF);
            TileKapalaran = new Color32(0x1F, 0x5E, 0x20, 0xFF);
        }

        /// <summary>
        /// Looks up a realm color by realm id, display name, or terrain type (case-insensitive).
        /// </summary>
        public Color GetRealmColor(string realmKey)
        {
            if (string.IsNullOrWhiteSpace(realmKey))
            {
                return ParchmentBase;
            }

            switch (realmKey.Trim().ToLowerInvariant())
            {
                case "talvaris":
                case "earth":
                    return Talvaris;
                case "liyabarya":
                case "fire":
                    return Liyabarya;
                case "alonawon":
                case "water":
                    return Alonawon;
                case "himaraya":
                case "air":
                    return Himaraya;
                case "aetherya":
                case "sanctum":
                    return Aetherya;
                default:
                    return ParchmentBase;
            }
        }

        /// <summary>
        /// Looks up a board tile accent color by SpaceKind or GameplayTileType name (case-insensitive).
        /// </summary>
        public Color GetTileColor(string tileKey)
        {
            if (string.IsNullOrWhiteSpace(tileKey))
            {
                return TileDaan;
            }

            switch (tileKey.Trim().ToLowerInvariant())
            {
                case "daan":
                case "ordinary":
                    return TileDaan;
                case "pagsubok":
                    return TilePagsubok;
                case "kapalaran":
                    return TileKapalaran;
                case "start":
                case "starting_gate":
                case "guardian_gate":
                    return AntiqueGold;
                case "aetherya":
                    return Aetherya;
                case "empty":
                    return WithAlpha(ParchmentDark, 0.35f);
                default:
                    return TileDaan;
            }
        }

        /// <summary>
        /// Returns the sliced emblem sprite name in realm_emblems_sheet.png for a given realm or terrain.
        /// </summary>
        public static string GetEmblemSpriteName(string realmKey)
        {
            if (string.IsNullOrWhiteSpace(realmKey))
            {
                return "emblem_aetherya";
            }

            switch (realmKey.Trim().ToLowerInvariant())
            {
                case "talvaris":
                case "earth":
                    return "emblem_talvaris";
                case "liyabarya":
                case "fire":
                    return "emblem_liyabarya";
                case "alonawon":
                case "water":
                    return "emblem_alonawon";
                case "himaraya":
                case "air":
                    return "emblem_himaraya";
                case "aetherya":
                case "sanctum":
                default:
                    return "emblem_aetherya";
            }
        }

        /// <summary>
        /// Returns the given color with a modified alpha channel.
        /// </summary>
        public static Color WithAlpha(Color color, float alpha)
        {
            return new Color(color.r, color.g, color.b, Mathf.Clamp01(alpha));
        }

        /// <summary>
        /// Parses a #RRGGBB or #RRGGBBAA hex string into a Unity Color, returning fallback on failure.
        /// </summary>
        public static Color ParseHex(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                return fallback;
            }

            string normalized = hex.StartsWith("#", StringComparison.Ordinal) ? hex : "#" + hex;
            return ColorUtility.TryParseHtmlString(normalized, out Color parsed) ? parsed : fallback;
        }
    }
}
