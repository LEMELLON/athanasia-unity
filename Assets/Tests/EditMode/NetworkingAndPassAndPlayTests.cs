using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Athanasia.Networking;
using NUnit.Framework;

namespace Athanasia.Tests.EditMode
{
    public class NetworkingAndPassAndPlayTests
    {
        [Test]
        public void EmbeddedHostServer_And_TwoWebSocketClients_SyncCreateJoinPlayAndChat()
        {
            Task.Run(async () =>
            {
                using var server = new EmbeddedHostServer();
                Assert.That(server.Start(0), Is.True, "EmbeddedHostServer must bind an ephemeral port.");

                (bool healthy, string healthMsg) = await WebSocketRoomTransport.CheckHealthAsync(server.LoopbackUrl);
                Assert.That(healthy, Is.True, healthMsg);

                var hostUser = new UserProfile { Id = "u_host", Name = "Datu Host", Avatar = "datu", Color = "#10b981" };
                var guestUser = new UserProfile { Id = "u_guest", Name = "Babaylan Guest", Avatar = "babaylan", Color = "#ef4444" };

                using var hostTransport = new WebSocketRoomTransport(server.LoopbackUrl);
                using var guestTransport = new WebSocketRoomTransport(server.LoopbackUrl);

                RoomMetadata created = await hostTransport.CreateRoom(
                    hostUser,
                    "Test Relay Room",
                    CanonicalMapFactory.CreateCanonicalJourneyMap());
                Assert.That(created, Is.Not.Null);
                Assert.That(created.RoomCode, Is.Not.Empty);

                List<RoomMetadata> listed = await WebSocketRoomTransport.FetchActiveRoomsAsync(server.LoopbackUrl);
                Assert.That(listed.Count, Is.EqualTo(1));
                Assert.That(listed[0].RoomCode, Is.EqualTo(created.RoomCode));

                RoomMetadata joined = await guestTransport.JoinRoom(created.RoomCode, guestUser);
                Assert.That(joined.Players.Count, Is.EqualTo(2), Newtonsoft.Json.JsonConvert.SerializeObject(joined));

                // Allow SUBSCRIBE_ROOM frames to process, then start match on Host
                await Task.Delay(120);
                hostTransport.Tick(0.016f);
                guestTransport.Tick(0.016f);

                hostTransport.StartMatch();

                for (int i = 0; i < 20; i++)
                {
                    await Task.Delay(30);
                    hostTransport.Tick(0.03f);
                    guestTransport.Tick(0.03f);
                    if (guestTransport.CurrentRoom?.Status == "playing") break;
                }

                Assert.That(guestTransport.CurrentRoom?.Status, Is.EqualTo("playing"), "Guest must receive authoritative playing state via WS.");
                Assert.That(guestTransport.CurrentRoom?.GameState?.Players.Count, Is.EqualTo(4), "Match should auto-fill to 4 seats.");

                // Test Chat relay
                RuntimeChatMessage receivedChat = null;
                guestTransport.OnChatMessage += msg => receivedChat = msg;
                hostTransport.SendChat(new RuntimeChatMessage
                {
                    SenderId = hostUser.Id,
                    SenderName = hostUser.Name,
                    Text = "Mabuhay!"
                });

                for (int i = 0; i < 20 && receivedChat == null; i++)
                {
                    await Task.Delay(25);
                    hostTransport.Tick(0.025f);
                    guestTransport.Tick(0.025f);
                }

                Assert.That(receivedChat, Is.Not.Null);
                Assert.That(receivedChat.Text, Is.EqualTo("Mabuhay!"));
            }).GetAwaiter().GetResult();
        }

        [Test]
        public void LocalRoomTransport_AddLocalPlayer_SupportsMultiHumanPassAndPlay()
        {
            Task.Run(async () =>
            {
                using var local = new LocalRoomTransport();
                var host = new UserProfile { Id = "p1", Name = "Player 1", Avatar = "datu" };
                await local.CreateRoom(host, "Hotseat Match");

                RoomPlayer p2 = local.AddLocalPlayer("Player 2", "babaylan");
                RoomPlayer p3 = local.AddLocalPlayer("Player 3", "mandirigma");

                Assert.That(p2, Is.Not.Null);
                Assert.That(p3, Is.Not.Null);
                Assert.That(local.CurrentRoom.Players.Count, Is.EqualTo(3));
                Assert.That(p2.IsBot, Is.False);
                Assert.That(p3.IsBot, Is.False);

                local.StartMatch();
                Assert.That(local.CurrentRoom.Status, Is.EqualTo("playing"));
                Assert.That(local.CurrentRoom.GameState.Players.Count, Is.EqualTo(4), "3 humans + 1 auto-filled bot = 4 players.");
            }).GetAwaiter().GetResult();
        }
    }
}
