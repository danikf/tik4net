using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.MacTelnet;

namespace tik4net.unittests.MacTelnet
{
    /// <summary>
    /// A SESSIONSTART sent again carries a session key of its own. RouterOS starts a session for every SESSIONSTART it
    /// reads, so a busy router that gets the same key twice opens the login twice under it: it sends two challenges and
    /// checks the proof against the later one, which refuses a correct password.
    /// </summary>
    [TestClass]
    [DoNotParallelize]   // the client resends on a timer
    public class MacLayerSessionStartTests
    {
        private const byte PktSessionStart = 0, PktAck = 2, PktEnd = 255;
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        private UdpClient _router;

        [TestInitialize]
        public void Init()
        {
            _router = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            _router.Client.ReceiveTimeout = 3000;
        }

        [TestCleanup]
        public void Cleanup() => _router?.Close();

        [TestMethod]
        public void AResentStart_HasItsOwnKey_AndTheAnsweredOneIsTheSession()
        {
            using (var client = new StartingTransport((IPEndPoint)_router.Client.LocalEndPoint))
            {
                var start = Task.Run(() => client.Start());
                ushort[] keys = { ReadKey(PktSessionStart), ReadKey(PktSessionStart), ReadKey(PktSessionStart) };
                Assert.AreEqual(3, keys.Distinct().Count(), "every SESSIONSTART starts a session, so none may share a key");

                // The busy router gets to the FIRST one only now.
                Acknowledge(client, keys[0]);
                Assert.IsTrue(start.Wait(3000), "the late answer to the first start was not taken");
                Assert.AreEqual(keys[0], client.Key);

                // The sessions the router will start for the others are ended.
                var ended = new HashSet<ushort>();
                while (ended.Count < 2) ended.Add(ReadKey(PktEnd));
                CollectionAssert.AreEquivalent(keys.Skip(1).ToArray(), ended.ToArray());
            }
        }

        [TestMethod]
        public void AStartAnsweredAtOnce_IsTheOnlyOne()
        {
            using (var client = new StartingTransport((IPEndPoint)_router.Client.LocalEndPoint))
            {
                var start = Task.Run(() => client.Start());
                ushort key = ReadKey(PktSessionStart);
                Acknowledge(client, key);
                Assert.IsTrue(start.Wait(3000));
                Assert.AreEqual(key, client.Key);
                _router.Client.ReceiveTimeout = 600;
                IPEndPoint ep = null;
                Assert.ThrowsException<SocketException>(() => _router.Receive(ref ep), "nothing more to send");
            }
        }

        [TestMethod]
        public void AnOpenGivenUp_EndsEverySessionItStarted()
        {
            var keys = new List<ushort>();
            using (var client = new StartingTransport((IPEndPoint)_router.Client.LocalEndPoint))
            {
                var start = Task.Run(() => { try { client.Start(); } catch (ObjectDisposedException) { /* the END went out */ } });
                keys.Add(ReadKey(PktSessionStart));
                keys.Add(ReadKey(PktSessionStart));
                client.End();
                Assert.IsTrue(start.Wait(5000));
            }
            var ended = new HashSet<ushort>();
            while (ended.Count < 2) ended.Add(ReadKey(PktEnd));
            CollectionAssert.AreEquivalent(keys, ended.ToArray());
        }

        // The session key of the next packet of this type; others are skipped.
        private ushort ReadKey(byte type)
        {
            while (true)
            {
                IPEndPoint ep = null;
                byte[] pkt = _router.Receive(ref ep);
                if (pkt[1] == type) return (ushort)((pkt[14] << 8) | pkt[15]);
            }
        }

        private void Acknowledge(StartingTransport client, ushort key)
        {
            byte[] pkt = new byte[22];
            pkt[0] = 1; pkt[1] = PktAck;
            pkt[2] = 0x02; pkt[7] = 0x02;
            pkt[8] = 0x02; pkt[13] = 0x01;
            pkt[16] = (byte)(key >> 8); pkt[17] = (byte)key;
            _router.Send(pkt, pkt.Length, client.LocalEndPoint);
        }

        private sealed class StartingTransport : MacLayerTransport
        {
            internal StartingTransport(IPEndPoint peer)
            {
                // What BaseConnect would leave behind, minus NIC selection.
                Set("_udp", new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)));
                Set("_routerEp", peer);
                Set("_routerUnicastEp", peer);
                Set("_localMac", new byte[] { 0x02, 0, 0, 0, 0, 0x01 });
                Set("_routerMac", new byte[] { 0x02, 0, 0, 0, 0, 0x02 });
                Set("_sessionKey", (ushort)0x1234);
            }

            internal void Start() => StartSession(5000);
            internal void End() => Send(PktEnd, null);
            internal ushort Key => _sessionKey;
            internal IPEndPoint LocalEndPoint => (IPEndPoint)Udp.Client.LocalEndPoint;

            private void Set(string field, object value)
                => typeof(MacLayerTransport).GetField(field, Flags).SetValue(this, value);
        }
    }
}
