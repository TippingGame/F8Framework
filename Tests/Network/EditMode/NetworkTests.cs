using System;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class NetworkTests
    {
        private class Channel : INetworkChannel
        {
            public string Host => "test.invalid";
            public int Port => 0;
            public string ChannelName { get; set; }
            public int Ticks, Closes;
            public Action DuringTick;
            public void Close() => Closes++;
            public void TickRefresh()
            {
                Ticks++;
                DuringTick?.Invoke();
            }
        }

        private NetworkManager manager;
        private Channel lobby, game;

        [SetUp]
        public void Create()
        {
            manager = new NetworkManager();
            manager.OnInit(null);
            lobby = new Channel { ChannelName = "lobby" };
            game = new Channel { ChannelName = "game" };
            manager.AddChannel(lobby);
            manager.AddChannel(game);
        }

        [TearDown]
        public void Destroy() => manager?.OnTermination();

        [Test]
        public void LookupAndCloseTargetOnlyRequestedChannel()
        {
            Assert.AreSame(game, manager.PeekChannel("game"));
            Assert.IsTrue(manager.HasChannel("lobby"));
            Assert.IsNull(manager.PeekChannel("unknown"));
            Assert.IsFalse(manager.CloseChannel("unknown"));
            Assert.IsTrue(manager.CloseChannel(game));
            Assert.AreEqual(1, game.Closes);
            Assert.AreEqual(0, lobby.Closes);
            Assert.IsTrue(manager.CloseChannel("lobby"));
            Assert.AreEqual(1, lobby.Closes);
        }

        [Test]
        public void RemovalInsideTickAppliesBeforeNextTickWithoutSkippingPeer()
        {
            lobby.DuringTick = () => manager.RemoveChannel(lobby);
            manager.OnUpdate();
            manager.OnUpdate();
            Assert.AreEqual(1, lobby.Ticks);
            Assert.AreEqual(2, game.Ticks);
            Assert.IsFalse(manager.HasChannel("lobby"));
            Assert.AreEqual(1, manager.NetworkChannelCount);
        }

        [Test]
        public void MissingRemovalReportsErrorAndDoesNotAffectPeers()
        {
            LogAssert.Expect(LogType.Error, "不存在：unknown");
            manager.RemoveChannel("unknown");
            manager.RemoveChannel("game");
            manager.OnUpdate();
            Assert.AreEqual(0, game.Ticks);
            Assert.AreEqual(1, lobby.Ticks);
            CollectionAssert.AreEqual(new[] { lobby }, manager.GetAllChannels());
        }

        [Test]
        public void TerminationClosesEveryRegisteredChannel()
        {
            manager.OnTermination();
            manager = null;
            Assert.AreEqual(1, lobby.Closes);
            Assert.AreEqual(1, game.Closes);
        }
    }
}
