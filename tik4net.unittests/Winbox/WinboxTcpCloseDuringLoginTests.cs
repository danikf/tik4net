using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Crypto;
using tik4net.Winbox;

namespace tik4net.unittests.Winbox
{
    /// <summary>
    /// A WinBox session over TCP closed (an open cancelled) while the router checks the login's proof: the socket closes
    /// after the router's answer.
    /// </summary>
    /// <remarks>
    /// RouterOS finishes a login whose connection is closed in between, and the WinBox session it opens then stays in
    /// <c>/user/active</c>. Measured on 7.21.5 and 7.25.3 (Docs/findings-winbox.md §13.3). The MAC-layer counterpart is
    /// <c>WinboxMacCloseDuringLoginTests</c>.
    /// </remarks>
    [TestClass]
    [DoNotParallelize]
    public class WinboxTcpCloseDuringLoginTests
    {
        [TestMethod]
        public async Task ACloseWhileTheRouterChecksTheProof_ClosesTheSocketAfterTheAnswer()
        {
            using (var router = new LoginRouter(answersHello: true, answersProof: true))
            {
                var open = router.StartOpen();
                Assert.IsTrue(router.ProofTaken.Wait(5000), "the client's proof must arrive");

                router.Session.Dispose();   // what a cancel does, on another thread than the open's

                Assert.IsTrue(router.Closed.Wait(5000), "the close must close the socket");
                CollectionAssert.AreEqual(new[] { "proof", "answer", "closed" }, router.Events);
                Assert.IsInstanceOfType(await open, typeof(ObjectDisposedException), "a login whose session was closed under it must not succeed");
            }
        }

        [TestMethod]
        public async Task ACloseWhileTheRouterNeverAnswersTheProof_StillClosesTheSocket_WithinItsBound()
        {
            using (var router = new LoginRouter(answersHello: true, answersProof: false))
            {
                var open = router.StartOpen();
                Assert.IsTrue(router.ProofTaken.Wait(5000), "the client's proof must arrive");

                var watch = Stopwatch.StartNew();
                router.Session.Dispose();

                Assert.IsTrue(watch.ElapsedMilliseconds < 4500, $"the close took {watch.ElapsedMilliseconds} ms");
                Assert.IsTrue(router.Closed.Wait(2000), "the close must close the socket");
                Assert.IsNotNull(await open);
            }
        }

        [TestMethod]
        public async Task ACloseBeforeTheProof_ClosesTheSocketAtOnce_AndNoProofFollows()
        {
            using (var router = new LoginRouter(answersHello: false, answersProof: true))
            {
                var open = router.StartOpen();
                Assert.IsTrue(router.HelloTaken.Wait(5000), "the client's hello must arrive");

                var watch = Stopwatch.StartNew();
                router.Session.Dispose();

                Assert.IsTrue(watch.ElapsedMilliseconds < 1000, $"nothing to wait for, yet the close took {watch.ElapsedMilliseconds} ms");
                Assert.IsTrue(router.Closed.Wait(2000), "the close must close the socket");
                Assert.IsNotNull(await open);
                CollectionAssert.AreEqual(new[] { "closed" }, router.Events);
            }
        }

        // The router's end of a WinBox login over loopback TCP, up to its confirmation, which takes it AnswerDelayMs.
        private sealed class LoginRouter : IDisposable
        {
            private const int AnswerDelayMs = 300;

            private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly bool _answersHello, _answersProof;
            private readonly List<string> _events = new List<string>();
            private readonly Task _script;
            private volatile bool _stopped;

            internal LoginRouter(bool answersHello, bool answersProof)
            {
                _answersHello = answersHello;
                _answersProof = answersProof;
                _listener.Start();
                _script = Task.Factory.StartNew(Run, TaskCreationOptions.LongRunning);
            }

            internal WinboxM2Session Session { get; } = new WinboxM2Session();
            internal ManualResetEventSlim HelloTaken { get; } = new ManualResetEventSlim();
            internal ManualResetEventSlim ProofTaken { get; } = new ManualResetEventSlim();
            internal ManualResetEventSlim Closed { get; } = new ManualResetEventSlim();
            internal string[] Events { get { lock (_events) return _events.ToArray(); } }

            /// <summary>Runs the open; its result is what it failed with, null when it succeeded.</summary>
            internal Task<Exception> StartOpen() => Task.Factory.StartNew<Exception>(() =>
            {
                int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                try { Session.Open("127.0.0.1", port, "admin", "", 8000, 8000); }
                catch (Exception ex) { return ex; }
                return null;
            }, TaskCreationOptions.LongRunning);

            private void Run()
            {
                try
                {
                    using (var client = _listener.AcceptTcpClient())
                    {
                        var stream = client.GetStream();
                        ReadFrame(stream);
                        HelloTaken.Set();
                        if (_answersHello)
                        {
                            WriteFrame(stream, Challenge());
                            ReadFrame(stream);
                            Note("proof");
                            ProofTaken.Set();
                            if (_answersProof && !WaitForClose(client, AnswerDelayMs))
                            {
                                Note("answer");
                                WriteFrame(stream, new byte[32]);
                            }
                        }
                        while (!_stopped && !WaitForClose(client, 50)) { }
                    }
                }
                catch (IOException) { NoteClosed(); }
                catch (SocketException) { /* the listener was stopped: no client came */ }
            }

            // True once the client has closed its side (EOF or a reset); false when it has not within the time.
            private bool WaitForClose(TcpClient client, int ms)
            {
                if (!client.Client.Poll(ms * 1000, SelectMode.SelectRead)) return false;
                int n;
                try { n = client.Client.Receive(new byte[256]); }
                catch (SocketException) { n = 0; }
                if (n > 0) return false;
                NoteClosed();
                return true;
            }

            private void NoteClosed()
            {
                if (Closed.IsSet) return;
                Note("closed");
                Closed.Set();
            }

            private static byte[] Challenge()
            {
                var (x, parity) = EcSrp5.GenPublicKey(Enumerable.Range(101, 32).Select(i => (byte)i).ToArray());
                return x.Concat(new[] { (byte)parity }).Concat(new byte[16]).ToArray();
            }

            private static void ReadFrame(Stream stream)
            {
                int length = ReadExact(stream, 2)[0];
                ReadExact(stream, length);
            }

            private static byte[] ReadExact(Stream stream, int count)
            {
                var buf = new byte[count];
                for (int at = 0, n; at < count; at += n)
                    if ((n = stream.Read(buf, at, count - at)) <= 0) throw new EndOfStreamException();
                return buf;
            }

            private static void WriteFrame(Stream stream, byte[] payload)
            {
                byte[] frame = new byte[] { (byte)payload.Length, WinboxChunkFraming.EncryptedTag }.Concat(payload).ToArray();
                stream.Write(frame, 0, frame.Length);
            }

            private void Note(string what) { lock (_events) _events.Add(what); }

            public void Dispose()
            {
                Session.Dispose();
                _stopped = true;
                _listener.Stop();
                try { _script.Wait(2000); } catch (AggregateException) { /* the test is over */ }
            }
        }
    }
}
