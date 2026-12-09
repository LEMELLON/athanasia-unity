using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.MapEditor;
using Athanasia.Theme;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Athanasia.Tests.PlayMode
{
    [TestFixture]
    public class MapEditorPlayModeTests
    {
        private GameObject _canvasGo;
        private GameObject _eventSystemGo;
        private AthanasiaThemeSO _theme;
        private string _savedFilePath;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
            _theme.ApplyCanonicalPalette();

            _eventSystemGo = new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));

            _canvasGo = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = _canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (!string.IsNullOrEmpty(_savedFilePath) && File.Exists(_savedFilePath))
            {
                File.Delete(_savedFilePath);
            }

            if (_canvasGo != null)
            {
                Object.Destroy(_canvasGo);
            }
            if (_eventSystemGo != null)
            {
                Object.Destroy(_eventSystemGo);
            }
            if (_theme != null)
            {
                Object.Destroy(_theme);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator MapEditor_LoadCanonical_EditTile_SaveAndReloadJson_PreservesRoundTripParity()
        {
            var editorGo = new GameObject("MapEditorController", typeof(RectTransform), typeof(MapEditorController));
            editorGo.transform.SetParent(_canvasGo.transform, false);
            var controller = editorGo.GetComponent<MapEditorController>();

            controller.EnsureBuilt(_theme);
            controller.OpenEditor();
            controller.LoadCanonicalMap();
            yield return null;

            Assert.IsTrue(controller.IsOpen);
            Assert.IsNotNull(controller.CurrentMap);

            List<ValidationIssue> issues = controller.GetValidationIssues();
            List<ValidationIssue> errors = issues.Where(i => i.Severity == ValidationSeverity.error).ToList();
            Assert.AreEqual(0, errors.Count, "Canonical map should have 0 validation errors in MapEditor.");

            // Pick a non-Aetherya, non-StartingGate connector tile and flip its tileType
            TriangleTile targetTile = controller.CurrentMap.TriangleTiles.First(t =>
                t.Enabled &&
                t.IsAetherya != true &&
                t.IsStartingGateCell != true &&
                (t.GateIds == null || t.GateIds.Count == 0));

            GameplayTileType originalType = targetTile.TileType;
            GameplayTileType newType = originalType == GameplayTileType.pagsubok
                ? GameplayTileType.kapalaran
                : GameplayTileType.pagsubok;

            bool painted = controller.PaintTile(targetTile.Id, newType, targetTile.RealmId);
            Assert.IsTrue(painted, "PaintTile should succeed on connector tile.");
            Assert.AreEqual(newType, targetTile.TileType);
            yield return null;

            string expectedHash = BoardAdapter.ComputeMapContentHash(controller.CurrentMap);
            int expectedTileCount = controller.CurrentMap.TriangleTiles.Count;
            int expectedGateCount = controller.CurrentMap.Gates.Count;

            _savedFilePath = controller.SaveMapToJson("playmode_roundtrip_test");
            Assert.IsFalse(string.IsNullOrEmpty(_savedFilePath));
            Assert.IsTrue(File.Exists(_savedFilePath));

            // Reset to starter map first so reloading proves JSON deserialization actually restores the edited map
            controller.LoadStarterMap();
            yield return null;
            Assert.AreNotEqual(expectedTileCount, controller.CurrentMap.TriangleTiles.Count);

            bool loaded = controller.LoadMapFromJson(_savedFilePath);
            Assert.IsTrue(loaded, "LoadMapFromJson should succeed.");
            yield return null;

            Assert.AreEqual(expectedTileCount, controller.CurrentMap.TriangleTiles.Count);
            Assert.AreEqual(expectedGateCount, controller.CurrentMap.Gates.Count);
            Assert.AreEqual(expectedHash, BoardAdapter.ComputeMapContentHash(controller.CurrentMap));

            TriangleTile reloadedTile = controller.CurrentMap.TriangleTiles.First(t => t.Id == targetTile.Id);
            Assert.AreEqual(newType, reloadedTile.TileType, "Edited tile type must survive JSON save/load round-trip.");
        }
    }
}
