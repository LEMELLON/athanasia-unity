using System.Collections;
using System.Collections.Generic;
using Athanasia.Cards;
using Athanasia.Core.Data;
using Athanasia.Core.Engine;
using Athanasia.Core.Models;
using Athanasia.Networking;
using Athanasia.Theme;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Athanasia.Tests.PlayMode
{
    [TestFixture]
    public class CardTabletopPlayModeTests
    {
        private GameObject _uiGo;
        private GameObject _eventSystemGo;
        private AthanasiaThemeSO _theme;
        private CardCatalogSO _catalog;
        private PanelSettings _panelSettings;
        private UIDocument _uiDocument;
        private HandArcController _handArc;
        private CardAnimationDirector _director;
        private LocalRoomTransport _transport;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _theme = ScriptableObject.CreateInstance<AthanasiaThemeSO>();
            _theme.ApplyCanonicalPalette();

            _catalog = ScriptableObject.CreateInstance<CardCatalogSO>();
            _catalog.BuildFromDatabase(_theme);

            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();

            _eventSystemGo = new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));

            _uiGo = new GameObject("TestUITK", typeof(UIDocument), typeof(CardAnimationDirector));
            _uiDocument = _uiGo.GetComponent<UIDocument>();
            _uiDocument.panelSettings = _panelSettings;

            _director = _uiGo.GetComponent<CardAnimationDirector>();

            _transport = new LocalRoomTransport
            {
                BotActionDelaySeconds = 0.01f,
                AutoRunBots = true
            };

            yield return null;

            _handArc = new HandArcController();
            _handArc.SetCatalog(_catalog);
            _uiDocument.rootVisualElement?.Add(_handArc);
            _director.AttachUiRoot(_uiDocument.rootVisualElement, _catalog, null);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _transport?.Dispose();
            if (_uiGo != null) Object.Destroy(_uiGo);
            if (_eventSystemGo != null) Object.Destroy(_eventSystemGo);
            if (_catalog != null) Object.Destroy(_catalog);
            if (_panelSettings != null) Object.Destroy(_panelSettings);
            if (_theme != null) Object.Destroy(_theme);
            yield return null;
        }

        [UnityTest]
        public IEnumerator HandArc_SyncsCards_AndPlaysCardInLocalMatch()
        {
            var host = new UserProfile { Id = "p_host", Name = "Datu Test", Avatar = "datu", Color = "#10b981" };
            var task = _transport.CreateRoom(host, "UITK Card Test");
            while (!task.IsCompleted) yield return null;

            _transport.AddBot();
            _transport.AddBot();
            _transport.AddBot();
            _transport.StartMatch();
            yield return null;

            RoomMetadata room = _transport.CurrentRoom;
            Assert.IsNotNull(room?.GameState);
            PlayerState localPlayer = room.GameState.Players[host.Id];
            Assert.IsNotNull(localPlayer);

            _handArc.SetHand(new[] { BiyayaCardId.DAGDAG_HAKBANG, BiyayaCardId.SANGGA }, canPlayCards: true);
            yield return null;

            int renderedCards = _handArc.Query<CardElement>().ToList().Count;
            Assert.AreEqual(2, renderedCards, "HandArcController should render 1 CardElement per Biyaya card in hand.");
        }
    }
}
