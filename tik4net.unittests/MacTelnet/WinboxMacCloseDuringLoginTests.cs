using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Crypto;
using tik4net.MacTelnet;
using tik4net.Winbox;

namespace tik4net.unittests.MacTelnet
{
    /// <summary>
    /// A MAC-WinBox session closed (an open cancelled) while the router checks the login's proof: the END waits for the
    /// router's answer.
    /// </summary>
    /// <remarks>
    /// RouterOS takes an END sent in between (it answers it with its own) but finishes the login all the same, and the
    /// WinBox session that login opens is then ended by nothing: a second END does not reach it, and it stays in
    /// <c>/user/active</c>. Measured on 7.21.5 and 7.25.3 (Docs/findings-mactelnet.md §9.1).
    /// </remarks>
    [TestClass]
    [DoNotParallelize]
    public class WinboxMacCloseDuringLoginTests
    {
        private const byte PktSessionStart = 0, PktData = 1, PktAck = 2, PktEnd = 255;
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestMethod]
        public async Task ACloseWhileTheRouterChecksTheProof_SendsItsEndAfterTheAnswer()
        {
            using (var router = new LoginRouter(answersProof: true))
            {
                var open = router.StartLogin();
                Assert.IsTrue(router.ProofTaken.Wait(5000), "the client's proof must arrive");

                router.Session.Dispose();   // what a cancel does, on another thread than the open's

                Assert.IsTrue(router.EndTaken.Wait(5000), "the close must end the session");
                CollectionAssert.AreEqual(new[] { "proof", "answer", "end" }, router.Events);
                Assert.IsNotNull(await open, "a login whose session was closed under it must not succeed");
            }
        }

        [TestMethod]
        public async Task ACloseWhileTheRouterNeverAnswersTheProof_StillEndsTheSession_WithinItsBound()
        {
            using (var router = new LoginRouter(answersProof: false))
            {
                var open = router.StartLogin();
                Assert.IsTrue(router.ProofTaken.Wait(5000), "the client's proof must arrive");

                var watch = Stopwatch.StartNew();
                router.Session.Dispose();

                Assert.IsTrue(watch.ElapsedMilliseconds < 4500, $"the close took {watch.ElapsedMilliseconds} ms");
                Assert.IsTrue(router.EndTaken.Wait(2000), "the close must end the session");
                Assert.IsNotNull(await open);
            }
        }

        [TestMethod]
        public async Task ACloseBeforeTheProof_EndsTheSessionAtOnce_AndNoProofFollows()
        {
            using (var router = new LoginRouter(answersProof: true, answersHello: false))
            {
                var open = router.StartLogin();
                Assert.IsTrue(router.HelloTaken.Wait(5000), "the client's hello must arrive");

                var watch = Stopwatch.StartNew();
                router.Session.Dispose();

                Assert.IsTrue(watch.ElapsedMilliseconds < 1000, $"nothing to wait for, yet the close took {watch.ElapsedMilliseconds} ms");
                Assert.IsTrue(router.EndTaken.Wait(2000), "the close must end the session");
                Assert.IsNotNull(await open);
                CollectionAssert.AreEqual(new[] { "end" }, router.Events);
            }
        }

        // The router's end of a MAC-WinBox login over loopback UDP, up to its confirmation, which takes it AnswerDelayMs.
        private sealed class LoginRouter : IDisposable
        {
            private const int AnswerDelayMs = 300;

            private readonly UdpClient _router = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            private readonly IPEndPoint _client;
            private readonly bool _answersHello, _answersProof;
            private readonly List<string> _events = new List<string>();
            private readonly Task _script;
            private volatile bool _stopped;
            private uint _outCounter;

            internal LoginRouter(bool answersProof, bool answersHello = true)
            {
                _answersProof = answersProof;
                _answersHello = answersHello;
                var peer = (IPEndPoint)_router.Client.LocalEndPoint;
                var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));   // the session disposes it
                Set("_udp", udp);
                Set("_routerEp", peer);
                Set("_routerUnicastEp", peer);
                Set("_localMac", new byte[] { 0x02, 0, 0, 0, 0, 0x01 });
                Set("_routerMac", new byte[] { 0x02, 0, 0, 0, 0, 0x02 });
                _client = (IPEndPoint)udp.Client.LocalEndPoint;
                _script = Task.Factory.StartNew(Run, TaskCreationOptions.LongRunning);
            }

            internal WinboxMacM2Session Session { get; } = new WinboxMacM2Session(null);
            internal ManualResetEventSlim HelloTaken { get; } = new ManualResetEventSlim();
            internal ManualResetEventSlim ProofTaken { get; } = new ManualResetEventSlim();
            internal ManualResetEventSlim EndTaken { get; } = new ManualResetEventSlim();
            internal string[] Events { get { lock (_events) return _events.ToArray(); } }

            /// <summary>Runs the login; its result is what it failed with, null when it succeeded.</summary>
            internal Task<Exception> StartLogin() => Task.Factory.StartNew(() =>
            {
                try { typeof(WinboxMacM2Session).GetMethod("MacAuthEcSrp5", Flags).Invoke(Session, new object[] { "admin", "", 8000 }); }
                catch (TargetInvocationException ex) { return ex.InnerException; }
                return null;
            }, TaskCreationOptions.LongRunning);

            private void Run()
            {
                Stopwatch proofTaken = null;
                uint taken = 0;
                while (!_stopped)
                {
                    if (_answersProof && proofTaken != null && proofTaken.ElapsedMilliseconds >= AnswerDelayMs)
                    {
                        proofTaken = null;
                        Note("answer");
                        Send(PktData, WinboxChunkFraming.Chunk(new byte[32], WinboxChunkFraming.EncryptedTag));
                    }
                    if (!_router.Client.Poll(5000, SelectMode.SelectRead)) continue;
                    IPEndPoint ep = null;
                    byte[] pkt = _router.Receive(ref ep);
                    if (pkt[1] == PktSessionStart) { Send(PktAck, null, 0); continue; }
                    if (pkt[1] == PktEnd) { Note("end"); EndTaken.Set(); continue; }
                    if (pkt[1] != PktData) continue;

                    uint offset = ((uint)pkt[18] << 24) | ((uint)pkt[19] << 16) | ((uint)pkt[20] << 8) | pkt[21];
                    bool resent = offset < taken;
                    if (!resent) taken = offset + (uint)(pkt.Length - 22);
                    Send(PktAck, null, taken);
                    if (resent) continue;
                    if (offset == 0)
                    {
                        HelloTaken.Set();
                        if (_answersHello) Send(PktData, WinboxChunkFraming.Chunk(Challenge(), WinboxChunkFraming.EncryptedTag));
                    }
                    else
                    {
                        Note("proof");
                        proofTaken = Stopwatch.StartNew();
                        ProofTaken.Set();
                    }
                }
            }

            private static byte[] Challenge()
            {
                var (x, parity) = EcSrp5.GenPublicKey(Enumerable.Range(101, 32).Select(i => (byte)i).ToArray());
                return x.Concat(new[] { (byte)parity }).Concat(new byte[16]).ToArray();
            }

            private void Note(string what) { lock (_events) _events.Add(what); }

            private void Send(byte type, byte[] payload, uint? counter = null)
            {
                uint at = counter ?? _outCounter;
                byte[] pkt = new byte[22 + (payload?.Length ?? 0)];
                pkt[0] = 1; pkt[1] = type;
                pkt[2] = 0x02; pkt[7] = 0x02;    // source: the router
                pkt[8] = 0x02; pkt[13] = 0x01;   // destination: the client; the session key is 0 on both sides
                pkt[18] = (byte)(at >> 24); pkt[19] = (byte)(at >> 16); pkt[20] = (byte)(at >> 8); pkt[21] = (byte)at;
                if (payload != null) { Buffer.BlockCopy(payload, 0, pkt, 22, payload.Length); _outCounter += (uint)payload.Length; }
                _router.Send(pkt, pkt.Length, _client);
            }

            private void Set(string field, object value) => typeof(MacLayerTransport).GetField(field, Flags).SetValue(Session, value);

            public void Dispose()
            {
                Session.Dispose();
                _stopped = true;
                try { _script.Wait(2000); } catch (AggregateException) { /* the test is over */ }
                _router.Dispose();
            }
        }
    }
}
