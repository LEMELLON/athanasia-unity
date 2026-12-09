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
using UnityEngine.UIElements;

namespace Athanasia.Tests.PlayMode
{
    [TestFixture]
    public class MapEditorPlayModeTests
    {
        private GameObject _editorGo;
        private GameObject _eventSystemGo;
        private AthanasiaThemeSO _theme;
        private PanelSettings _panelSettings;
        private string _savedFilePath;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
            _theme.ApplyCanonicalPalette();

            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _eventSystemGo = new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));

            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (!string.IsNullOrEmpty(_savedFilePath) && File.Exists(_savedFilePath))
                File.Delete(_savedFilePath);

            if (_editorGo != null) Object.Destroy(_editorGo);
            if (_eventSystemGo != null) Object.Destroy(_eventSystemGo);
            if (_panelSettings != null) Object.Destroy(_panelSettings);
            if (_theme != null) Object.Destroy(_theme);

            yield return null;
        }

        [UnityTest]
        public IEnumerator MapEditor_LoadCanonical_EditTile_SaveAndReloadJson_PreservesRoundTripParity()
        {
            _editorGo = new GameObject("MapEditorController", typeof(UIDocument), typeof(MapEditorController));
            var uiDoc = _editorGo.GetComponent<UIDocument>();
            uiDoc.panelSettings = _panelSettings;
            var controller = _editorGo.GetComponent<MapEditorController>();

            controller.EnsureBuilt(_theme);
            controller.OpenEditor();
            controller.LoadCanonicalMap();
            yield return null;

            Assert.IsTrue(controller.IsOpen);
            Assert.IsNotNull(controller.CurrentMap);

            List<ValidationIssue> issues = controller.GetValidationIssues();
            List<ValidationIssue> errors = issues.Where(i => i.Severity == ValidationSeverity.error).ToList();
            Assert.AreEqual(0, errors.Count, "Canonical map should have 0 validation errors in MapEditor.");

            TriangleTile targetTile = controller.CurrentMap.TriangleTiles.First(t =>
                t.Enabled &&
                t.IsAetherya != true &&
                t.IsStartingGateCell != true &&
                (t.GateIds == null || t.GateIds.Count == 0));

            GameplayTileType newType = targetTile.TileType == GameplayTileType.pagsubok
                ? GameplayTileType.kapalaran
                : GameplayTileType.pagsubok;

            bool painted = controller.PaintTile(targetTile.Id, newType, targetTile.RealmId);
            Assert.IsTrue(painted, "PaintTile should succeed on connector tile.");
            Assert.AreEqual(newType, targetTile.TileType);
            yield return null;

            string expectedHash = BoardAdapter.ComputeMapContentHash(controller.CurrentMap);
            string mapsDir = Path.Combine(Application.persistentDataPath, "Maps");
            Directory.CreateDirectory(mapsDir);
            _savedFilePath = Path.Combine(mapsDir, "uitk_playmode_roundtrip_test.json");
            File.WriteAllText(_savedFilePath, Newtonsoft.Json.JsonConvert.SerializeObject(controller.CurrentMap));

            controller.LoadStarterMap();
            yield return null;

            bool loaded = controller.LoadMapFromJson(_savedFilePath);
            Assert.IsTrue(loaded, "LoadMapFromJson should succeed.");
            Assert.AreEqual(expectedHash, BoardAdapter.ComputeMapContentHash(controller.CurrentMap));
        }
    }
}
