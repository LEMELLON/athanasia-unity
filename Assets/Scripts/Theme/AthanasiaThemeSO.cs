using System;
using UnityEngine;

namespace Athanasia.Theme
{
    /// <summary>
    /// Warm Editorial Dark Basalt palette matching athanasia-demo-app-v2/src/index.css.
    /// </summary>
    [CreateAssetMenu(fileName = "AthanasiaTheme", menuName = "Athanasia/Theme")]
    public class AthanasiaThemeSO : ScriptableObject
    {
        [Header("Dark Basalt & Editorial Ink")]
        public Color Basalt = new Color32(0x14, 0x12, 0x10, 0xFF);          // #141210
        public Color Surface = new Color32(0x1C, 0x19, 0x17, 0xFF);         // #1C1917
        public Color SurfaceSelected = new Color32(0x25, 0x1F, 0x17, 0xFF); // #251F17
        public Color StoneHairline = new Color32(0x2E, 0x29, 0x24, 0xFF);   // #2E2924
        public Color ParchmentInk = new Color32(0xF4, 0xED, 0xE1, 0xFF);    // #F4EDE1
        public Color AshInk = new Color32(0xA8, 0x9F, 0x91, 0xFF);          // #A89F91
        public Color Brass = new Color32(0xC8, 0x92, 0x3A, 0xFF);           // #C8923A
        public Color BrassHover = new Color32(0xD6, 0xA0, 0x49, 0xFF);      // #D6A049
        public Color Terracotta = new Color32(0xB8, 0x4A, 0x32, 0xFF);      // #B84A32
        public Color Jade = new Color32(0x2F, 0x7A, 0x5B, 0xFF);            // #2F7A5B

        [Header("Legacy Aliases (for Board/Theme compatibility)")]
        public Color BackdropDark = new Color32(0x14, 0x12, 0x10, 0xFF);
        public Color ParchmentBase = new Color32(0x1C, 0x19, 0x17, 0xFF);
        public Color ParchmentLight = new Color32(0xF4, 0xED, 0xE1, 0xFF);
        public Color ParchmentDark = new Color32(0x2E, 0x29, 0x24, 0xFF);
        public Color InkSepia = new Color32(0xF4, 0xED, 0xE1, 0xFF);
        public Color AntiqueGold = new Color32(0xC8, 0x92, 0x3A, 0xFF);

        [Header("Mineral Pigment Realms")]
        public Color Talvaris = new Color32(0x2F, 0x7A, 0x5B, 0xFF);        // #2F7A5B Earth
        public Color Liyabarya = new Color32(0xB8, 0x4A, 0x32, 0xFF);       // #B84A32 Fire
        public Color Alonawon = new Color32(0x3A, 0x6F, 0x8F, 0xFF);        // #3A6F8F Water
        public Color Himaraya = new Color32(0x7D, 0x63, 0x96, 0xFF);        // #7D6396 Air
        public Color Aetherya = new Color32(0xC8, 0x92, 0x3A, 0xFF);        // #C8923A Sanctuary

        [Header("Board Tile Accents")]
        public Color TileDaan = new Color32(0x78, 0x70, 0x66, 0xFF);        // #787066
        public Color TilePagsubok = new Color32(0x6B, 0x9B, 0xB8, 0xFF);    // #6B9BB8
        public Color TileKapalaran = new Color32(0xC8, 0x92, 0x3A, 0xFF);   // #C8923A

        public void ApplyCanonicalPalette()
        {
            Basalt = new Color32(0x14, 0x12, 0x10, 0xFF);
            Surface = new Color32(0x1C, 0x19, 0x17, 0xFF);
            SurfaceSelected = new Color32(0x25, 0x1F, 0x17, 0xFF);
            StoneHairline = new Color32(0x2E, 0x29, 0x24, 0xFF);
            ParchmentInk = new Color32(0xF4, 0xED, 0xE1, 0xFF);
            AshInk = new Color32(0xA8, 0x9F, 0x91, 0xFF);
            Brass = new Color32(0xC8, 0x92, 0x3A, 0xFF);
            BrassHover = new Color32(0xD6, 0xA0, 0x49, 0xFF);
            Terracotta = new Color32(0xB8, 0x4A, 0x32, 0xFF);
            Jade = new Color32(0x2F, 0x7A, 0x5B, 0xFF);

            BackdropDark = Basalt;
            ParchmentBase = Surface;
            ParchmentLight = ParchmentInk;
            ParchmentDark = StoneHairline;
            InkSepia = ParchmentInk;
            AntiqueGold = Brass;

            Talvaris = new Color32(0x2F, 0x7A, 0x5B, 0xFF);
            Liyabarya = new Color32(0xB8, 0x4A, 0x32, 0xFF);
            Alonawon = new Color32(0x3A, 0x6F, 0x8F, 0xFF);
            Himaraya = new Color32(0x7D, 0x63, 0x96, 0xFF);
            Aetherya = new Color32(0xC8, 0x92, 0x3A, 0xFF);

            TileDaan = new Color32(0x78, 0x70, 0x66, 0xFF);
            TilePagsubok = new Color32(0x6B, 0x9B, 0xB8, 0xFF);
            TileKapalaran = new Color32(0xC8, 0x92, 0x3A, 0xFF);
        }

        public Color GetRealmColor(string realmKey)
        {
            if (string.IsNullOrWhiteSpace(realmKey)) return Surface;

            switch (realmKey.Trim().ToLowerInvariant())
            {
                case "talvaris":
                case "earth":
                case "realm_talvaris":
                    return Talvaris;
                case "liyabarya":
                case "alabarya":
                case "fire":
                case "realm_alabarya":
                    return Liyabarya;
                case "alonawon":
                case "water":
                case "realm_alonawon":
                    return Alonawon;
                case "himaraya":
                case "air":
                case "realm_himaraya":
                    return Himaraya;
                case "aetherya":
                case "sanctum":
                case "aether":
                case "realm_aetherya":
                    return Aetherya;
                default:
                    return Surface;
            }
        }

        public Color GetTileColor(string tileKey)
        {
            if (string.IsNullOrWhiteSpace(tileKey)) return TileDaan;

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
                    return Jade;
                case "guardian_gate":
                    return Brass;
                case "aetherya":
                    return Aetherya;
                case "empty":
                    return WithAlpha(Surface, 0.35f);
                default:
                    return TileDaan;
            }
        }

        public static string GetEmblemSpriteName(string realmKey)
        {
            if (string.IsNullOrWhiteSpace(realmKey)) return "emblem_aetherya";
            switch (realmKey.Trim().ToLowerInvariant())
            {
                case "talvaris":
                case "earth":
                case "realm_talvaris":
                    return "emblem_talvaris";
                case "liyabarya":
                case "alabarya":
                case "fire":
                case "realm_alabarya":
                    return "emblem_liyabarya";
                case "alonawon":
                case "water":
                case "realm_alonawon":
                    return "emblem_alonawon";
                case "himaraya":
                case "air":
                case "realm_himaraya":
                    return "emblem_himaraya";
                default:
                    return "emblem_aetherya";
            }
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            return new Color(color.r, color.g, color.b, Mathf.Clamp01(alpha));
        }

        public static Color ParseHex(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            string normalized = hex.StartsWith("#", StringComparison.Ordinal) ? hex : "#" + hex;
            return ColorUtility.TryParseHtmlString(normalized, out Color parsed) ? parsed : fallback;
        }
    }
}
