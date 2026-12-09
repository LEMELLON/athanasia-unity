using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Athanasia.Theme;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Athanasia.Editor.Art
{
    /// <summary>
    /// Configures map artwork, cleanly slices the 5 realm emblems (merging inner strokes into 5 hexes),
    /// configures SVG VectorImages with Preserve Viewport, generates TextCore FontAssets for UI Toolkit,
    /// and updates AthanasiaTheme.asset.
    /// </summary>
    public static class AthanasiaAssetImporter
    {
        public const string MapBackgroundPath = "Assets/Art/Map/athanasia_map_bg.jpg";
        public const string EmblemsSheetPath = "Assets/Art/Map/realm_emblems_sheet.png";
        public const string ThemeFolderPath = "Assets/Data";
        public const string ThemeAssetPath = "Assets/Data/AthanasiaTheme.asset";
        public const string FontsFolderPath = "Assets/UI/Fonts";
        public const string IconsFolderPath = "Assets/UI/Icons";
        public const string PanelTextSettingsPath = "Assets/UI/PanelTextSettings.asset";

        private const byte AlphaThreshold = 16;
        private const int MinComponentPixels = 1000;

        private struct EmblemComponent
        {
            public int MinX;
            public int MinY;
            public int MaxX;
            public int MaxY;
            public int PixelCount;

            public float CenterX => (MinX + MaxX) * 0.5f;
            public float CenterY => (MinY + MaxY) * 0.5f;
            public int Width => MaxX - MinX + 1;
            public int Height => MaxY - MinY + 1;
            public Rect ToRect() => new Rect(MinX, MinY, Width, Height);

            public bool ContainsOrOverlaps(EmblemComponent other, int pad = 12)
            {
                return other.MaxX >= MinX - pad &&
                       other.MinX <= MaxX + pad &&
                       other.MaxY >= MinY - pad &&
                       other.MinY <= MaxY + pad;
            }

            public void MergeWith(EmblemComponent other)
            {
                if (other.MinX < MinX) MinX = other.MinX;
                if (other.MinY < MinY) MinY = other.MinY;
                if (other.MaxX > MaxX) MaxX = other.MaxX;
                if (other.MaxY > MaxY) MaxY = other.MaxY;
                PixelCount += other.PixelCount;
            }
        }

        [MenuItem("Athanasia/Import Map Art, SVGs, Fonts & Theme")]
        public static void ImportAndSliceAll()
        {
            ConfigureMapBackground();
            ConfigureAndSliceEmblemsSheet();
            ConfigureAllSvgIcons();
            BuildTextCoreFontAssets();
            AssetDatabase.ImportAsset("Assets/UI/Styles/AthanasiaTokens.uss", ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset("Assets/UI/Cards/PhysicalCards.uss", ImportAssetOptions.ForceUpdate);
            CreateOrUpdateThemeAsset();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AthanasiaAssetImporter] Imported map art, 5 realm emblems, SVG icons, TextCore fonts, and Dark Basalt AthanasiaTheme.asset.");
        }

        private static void ConfigureAllSvgIcons()
        {
            if (!AssetDatabase.IsValidFolder(IconsFolderPath))
            {
                return;
            }

            string[] guids = AssetDatabase.FindAssets("", new[] { IconsFolderPath });
            int updated = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                AssetImporter importer = AssetImporter.GetAtPath(path);
                if (importer == null)
                {
                    continue;
                }

                var so = new SerializedObject(importer);
                SerializedProperty viewportProp = so.FindProperty("m_ViewportOptions");
                if (viewportProp != null && viewportProp.intValue != 1)
                {
                    viewportProp.intValue = 1; // PreserveViewport
                    so.ApplyModifiedPropertiesWithoutUndo();
                    importer.SaveAndReimport();
                    updated++;
                }
            }

            Debug.Log($"[AthanasiaAssetImporter] Verified SVG PreserveViewport on {guids.Length} icons ({updated} updated).");
        }

        private static void BuildTextCoreFontAssets()
        {
            if (!AssetDatabase.IsValidFolder(FontsFolderPath))
            {
                return;
            }

            string[] ttfPaths = Directory.GetFiles(FontsFolderPath, "*.ttf", SearchOption.TopDirectoryOnly);
            FontAsset defaultSansAsset = null;

            foreach (string diskPath in ttfPaths)
            {
                string assetPath = diskPath.Replace("\\", "/");
                Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(assetPath);
                if (sourceFont == null)
                {
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                    sourceFont = AssetDatabase.LoadAssetAtPath<Font>(assetPath);
                }

                if (sourceFont == null)
                {
                    Debug.LogWarning($"[AthanasiaAssetImporter] Could not load Font at '{assetPath}'.");
                    continue;
                }

                string faPath = Path.ChangeExtension(assetPath, null) + "_SDF.asset";
                FontAsset existingFa = AssetDatabase.LoadAssetAtPath<FontAsset>(faPath);
                if (existingFa == null)
                {
                    FontAsset created = FontAsset.CreateFontAsset(sourceFont);
                    if (created != null)
                    {
                        created.name = Path.GetFileNameWithoutExtension(faPath);
                        AssetDatabase.CreateAsset(created, faPath);
                        if (created.atlasTexture != null)
                        {
                            created.atlasTexture.name = created.name + "_Atlas";
                            AssetDatabase.AddObjectToAsset(created.atlasTexture, created);
                        }
                        if (created.material != null)
                        {
                            created.material.name = created.name + "_Mat";
                            AssetDatabase.AddObjectToAsset(created.material, created);
                        }
                        EditorUtility.SetDirty(created);
                        existingFa = created;
                    }
                }

                if (assetPath.IndexOf("PlusJakartaSans", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    defaultSansAsset = existingFa;
                }
                else if (defaultSansAsset == null)
                {
                    defaultSansAsset = existingFa;
                }
            }

            if (defaultSansAsset != null)
            {
                PanelTextSettings pts = AssetDatabase.LoadAssetAtPath<PanelTextSettings>(PanelTextSettingsPath);
                if (pts == null)
                {
                    pts = ScriptableObject.CreateInstance<PanelTextSettings>();
                    AssetDatabase.CreateAsset(pts, PanelTextSettingsPath);
                }

                var so = new SerializedObject(pts);
                SerializedProperty defProp = so.FindProperty("m_DefaultFontAsset");
                if (defProp != null)
                {
                    defProp.objectReferenceValue = defaultSansAsset;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorUtility.SetDirty(pts);
            }
        }

        private static void ConfigureMapBackground()
        {
            var importer = AssetImporter.GetAtPath(MapBackgroundPath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.sRGBTexture = true;
            importer.maxTextureSize = 2048;
            importer.spritePixelsToUnits = 100f;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spritePivot = new Vector2(0.5f, 0.5f);
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        private static void ConfigureAndSliceEmblemsSheet()
        {
            var importer = AssetImporter.GetAtPath(EmblemsSheetPath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            bool needsPreImport =
                importer.textureType != TextureImporterType.Sprite ||
                importer.spriteImportMode != SpriteImportMode.Multiple ||
                !importer.isReadable ||
                importer.mipmapEnabled ||
                !importer.sRGBTexture ||
                importer.maxTextureSize < 2048;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.isReadable = true;
            importer.mipmapEnabled = false;
            importer.sRGBTexture = true;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = 2048;
            importer.spritePixelsToUnits = 100f;

            if (needsPreImport)
            {
                importer.SaveAndReimport();
            }

            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(EmblemsSheetPath);
            if (texture == null)
            {
                return;
            }

            List<EmblemComponent> raw = DetectEmblemComponents(texture);
            List<EmblemComponent> merged = MergeNestedOrAdjacentComponents(raw);

            if (merged.Count != 5)
            {
                Debug.LogWarning($"[AthanasiaAssetImporter] Expected 5 realm emblems, detected {merged.Count} (raw={raw.Count}).");
            }
            if (merged.Count == 0)
            {
                return;
            }

            var namedRects = AssignEmblemNames(merged);
            var factory = new SpriteDataProviderFactories();
            factory.Init();
            ISpriteEditorDataProvider dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
            dataProvider.InitSpriteEditorDataProvider();

            SpriteRect[] existingRects = dataProvider.GetSpriteRects() ?? Array.Empty<SpriteRect>();
            var existingIdsByName = new Dictionary<string, GUID>(StringComparer.Ordinal);
            foreach (SpriteRect existing in existingRects)
            {
                if (!string.IsNullOrEmpty(existing.name) && !existingIdsByName.ContainsKey(existing.name))
                {
                    existingIdsByName[existing.name] = existing.spriteID;
                }
            }

            var spriteRects = new SpriteRect[namedRects.Count];
            for (int i = 0; i < namedRects.Count; i++)
            {
                string spriteName = namedRects[i].name;
                GUID spriteId = existingIdsByName.TryGetValue(spriteName, out GUID savedId)
                    ? savedId
                    : GUID.Generate();

                spriteRects[i] = new SpriteRect
                {
                    name = spriteName,
                    rect = namedRects[i].rect,
                    alignment = SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                    border = Vector4.zero,
                    spriteID = spriteId
                };
            }

            dataProvider.SetSpriteRects(spriteRects);
            dataProvider.Apply();
            importer.SaveAndReimport();
        }

        private static List<EmblemComponent> MergeNestedOrAdjacentComponents(List<EmblemComponent> raw)
        {
            // Sort largest bounding box first so the 5 outer hexagon frames absorb inner glyphs
            // whose centers lie inside the hexagon's core radius (avoids merging adjacent hex corners).
            List<EmblemComponent> sorted = raw
                .OrderByDescending(c => c.Width * c.Height)
                .ToList();

            var merged = new List<EmblemComponent>(5);
            foreach (EmblemComponent comp in sorted)
            {
                bool absorbed = false;
                for (int i = 0; i < merged.Count; i++)
                {
                    float dx = comp.CenterX - merged[i].CenterX;
                    float dy = comp.CenterY - merged[i].CenterY;
                    float maxRadius = Mathf.Max(merged[i].Width, merged[i].Height) * 0.45f;
                    if ((dx * dx + dy * dy) <= maxRadius * maxRadius)
                    {
                        EmblemComponent updated = merged[i];
                        updated.MergeWith(comp);
                        merged[i] = updated;
                        absorbed = true;
                        break;
                    }
                }

                if (!absorbed)
                {
                    merged.Add(comp);
                }
            }

            return merged;
        }

        private static List<EmblemComponent> DetectEmblemComponents(Texture2D texture)
        {
            int width = texture.width;
            int height = texture.height;
            Color32[] pixels = texture.GetPixels32();
            bool[] visited = new bool[pixels.Length];
            var queue = new Queue<int>(4096);
            var components = new List<EmblemComponent>(32);

            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * width;
                for (int x = 0; x < width; x++)
                {
                    int startIdx = rowOffset + x;
                    if (visited[startIdx] || pixels[startIdx].a <= AlphaThreshold)
                    {
                        continue;
                    }

                    visited[startIdx] = true;
                    queue.Clear();
                    queue.Enqueue(startIdx);

                    var comp = new EmblemComponent
                    {
                        MinX = x,
                        MaxX = x,
                        MinY = y,
                        MaxY = y,
                        PixelCount = 0
                    };

                    while (queue.Count > 0)
                    {
                        int idx = queue.Dequeue();
                        int cx = idx % width;
                        int cy = idx / width;

                        comp.PixelCount++;
                        if (cx < comp.MinX) comp.MinX = cx;
                        if (cx > comp.MaxX) comp.MaxX = cx;
                        if (cy < comp.MinY) comp.MinY = cy;
                        if (cy > comp.MaxY) comp.MaxY = cy;

                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int ny = cy + dy;
                            if (ny < 0 || ny >= height) continue;
                            int nRow = ny * width;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dy == 0) continue;
                                int nx = cx + dx;
                                if (nx < 0 || nx >= width) continue;
                                int nIdx = nRow + nx;
                                if (!visited[nIdx] && pixels[nIdx].a > AlphaThreshold)
                                {
                                    visited[nIdx] = true;
                                    queue.Enqueue(nIdx);
                                }
                            }
                        }
                    }

                    if (comp.PixelCount >= MinComponentPixels)
                    {
                        components.Add(comp);
                    }
                }
            }

            return components;
        }

        private static List<(string name, Rect rect)> AssignEmblemNames(List<EmblemComponent> components)
        {
            List<EmblemComponent> byTopRowFirst = components
                .OrderByDescending(c => c.CenterY)
                .ToList();

            var result = new List<(string name, Rect rect)>(components.Count);

            if (byTopRowFirst.Count == 5)
            {
                List<EmblemComponent> topRow = byTopRowFirst.Take(3).OrderBy(c => c.CenterX).ToList();
                List<EmblemComponent> bottomRow = byTopRowFirst.Skip(3).OrderBy(c => c.CenterX).ToList();

                result.Add(("emblem_talvaris", topRow[0].ToRect()));
                result.Add(("emblem_aetherya", topRow[1].ToRect()));
                result.Add(("emblem_himaraya", topRow[2].ToRect()));
                result.Add(("emblem_liyabarya", bottomRow[0].ToRect()));
                result.Add(("emblem_alonawon", bottomRow[1].ToRect()));
            }
            else
            {
                for (int i = 0; i < byTopRowFirst.Count; i++)
                {
                    result.Add(($"emblem_{i}", byTopRowFirst[i].ToRect()));
                }
            }

            return result;
        }

        private static void CreateOrUpdateThemeAsset()
        {
            if (!AssetDatabase.IsValidFolder(ThemeFolderPath))
            {
                AssetDatabase.CreateFolder("Assets", "Data");
            }

            var theme = AssetDatabase.LoadAssetAtPath<AthanasiaThemeSO>(ThemeAssetPath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
                theme.ApplyCanonicalPalette();
                AssetDatabase.CreateAsset(theme, ThemeAssetPath);
            }
            else
            {
                theme.ApplyCanonicalPalette();
                EditorUtility.SetDirty(theme);
            }
        }
    }
}
