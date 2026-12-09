using System;
using System.Collections.Generic;
using System.Linq;
using Athanasia.Theme;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace Athanasia.Editor.Art
{
    /// <summary>
    /// Configures map artwork import settings, slices realm emblems via BFS flood-fill,
    /// and creates/updates the canonical AthanasiaTheme ScriptableObject asset.
    /// </summary>
    public static class AthanasiaAssetImporter
    {
        public const string MapBackgroundPath = "Assets/Art/Map/athanasia_map_bg.jpg";
        public const string EmblemsSheetPath = "Assets/Art/Map/realm_emblems_sheet.png";
        public const string ThemeFolderPath = "Assets/Data";
        public const string ThemeAssetPath = "Assets/Data/AthanasiaTheme.asset";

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
            public Rect ToRect() => new Rect(MinX, MinY, MaxX - MinX + 1, MaxY - MinY + 1);
        }

        [MenuItem("Athanasia/Import Map Art & Theme")]
        public static void ImportAndSliceAll()
        {
            ConfigureMapBackground();
            ConfigureAndSliceEmblemsSheet();
            CreateOrUpdateThemeAsset();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AthanasiaAssetImporter] Imported map art, sliced 5 realm emblems, and updated AthanasiaTheme.asset.");
        }

        private static void ConfigureMapBackground()
        {
            var importer = AssetImporter.GetAtPath(MapBackgroundPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[AthanasiaAssetImporter] Map background not found at '{MapBackgroundPath}'.");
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
                Debug.LogWarning($"[AthanasiaAssetImporter] Realm emblems sheet not found at '{EmblemsSheetPath}'.");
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
                Debug.LogError($"[AthanasiaAssetImporter] Failed to load Texture2D at '{EmblemsSheetPath}'.");
                return;
            }

            List<EmblemComponent> components = DetectEmblemComponents(texture);
            if (components.Count != 5)
            {
                Debug.LogWarning($"[AthanasiaAssetImporter] Expected 5 realm emblems, detected {components.Count}.");
            }

            if (components.Count == 0)
            {
                return;
            }

            var namedRects = AssignEmblemNames(components);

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

        private static List<EmblemComponent> DetectEmblemComponents(Texture2D texture)
        {
            int width = texture.width;
            int height = texture.height;
            Color32[] pixels = texture.GetPixels32();
            bool[] visited = new bool[pixels.Length];
            var queue = new Queue<int>(4096);
            var components = new List<EmblemComponent>(8);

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
            // Unity's GetPixels32() uses bottom-up Y, so larger CenterY means higher in the image.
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
