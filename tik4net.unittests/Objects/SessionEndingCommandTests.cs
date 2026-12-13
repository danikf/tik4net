#nullable enable
// SessionEndingCommandTests.cs — connection.Reboot() / Shutdown(): returns once the router has taken the command, and
// the connection is closed afterwards on every transport. The binary API half is here, against the fake router; the CLI
// half, where the console asks first, is in CliConfirmedCommandTests.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Api;
using tik4net.Objects.TikSystem;
using tik4net.unittests.Api;

namespace tik4net.unittests.Objects
{
    [TestClass]
    [DoNotParallelize]   // a fake peer answers within a receive timeout
    public class SessionEndingCommandTests
    {
        private static ApiConnection OpenOn(FakeRouterServer server)
        {
            var connection = new ApiConnection(false);
            connection.ReceiveTimeout = TimeSpan.FromSeconds(5);
            connection.Open("127.0.0.1", server.Port, "admin", "");
            return connection;
        }

        /// <summary>The router as RouterOS answers a reboot over the API: <c>!done</c>, then it closes the socket.</summary>
        private static Task RouterThatTakesIt(FakeRouterServer server, List<string> received)
            => Task.Run(() =>
            {
                server.AcceptClient();
                server.ReadSentence(); server.WriteSentence("!done");   // login
                received.AddRange(server.ReadSentence());
                server.WriteSentence("!done");
                server.CloseClientConnection();
            });

        [DataTestMethod]
        [DataRow("/system/reboot", false)]
        [DataRow("/system/reboot", true)]
        [DataRow("/system/shutdown", false)]
        [DataRow("/system/shutdown", true)]
        public void TheCommandIsSent_AndTheConnectionIsClosedAfterTheRouterTookIt(string command, bool awaited)
        {
            using var server = new FakeRouterServer();
            var received = new List<string>();
            var router = RouterThatTakesIt(server, received);
            using var connection = OpenOn(server);

            if (command == "/system/reboot")
            {
                if (awaited) connection.RebootAsync().GetAwaiter().GetResult();
                else connection.Reboot();
            }
            else
            {
                if (awaited) connection.ShutdownAsync().GetAwaiter().GetResult();
                else connection.Shutdown();
            }

            Assert.IsTrue(router.Wait(5000));
            Assert.AreEqual(command, received[0]);
            Assert.IsFalse(connection.IsOpened, "the router ends the session; the helper closes the connection");
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ASocketDroppedBeforeTheRouterTookIt_Throws(bool awaited)
        {
            using var server = new FakeRouterServer();
            var router = Task.Run(() =>
            {
                server.AcceptClient();
                server.ReadSentence(); server.WriteSentence("!done");   // login
                server.ReadSentence();                                  // the reboot — never answered
                server.CloseClientConnection();
            });
            using var connection = OpenOn(server);

            Assert.ThrowsException<TikCommandFatalException>(() =>
            {
                if (awaited) connection.RebootAsync().GetAwaiter().GetResult();
                else connection.Reboot();
            }, "whether the router took the reboot is unknown: the caller must hear of it");
            Assert.IsTrue(router.Wait(5000));
        }

        [TestMethod]
        public void ACancelledToken_SendsNothing()
        {
            using var server = new FakeRouterServer();
            var router = Task.Run(() =>
            {
                server.AcceptClient();
                server.ReadSentence(); server.WriteSentence("!done");   // login
            });
            using var connection = OpenOn(server);
            Assert.IsTrue(router.Wait(5000));
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();

            Assert.ThrowsException<OperationCanceledException>(
                () => connection.RebootAsync(cancelled.Token).GetAwaiter().GetResult());
            Assert.IsTrue(connection.IsOpened, "nothing was sent, so nothing was closed");
        }

        [TestMethod]
        public void ANullConnection_Throws()
        {
            Assert.ThrowsException<ArgumentNullException>(() => SystemRebootCommandExtensions.Reboot(null!));
            Assert.ThrowsException<ArgumentNullException>(() => SystemShutdownCommandExtensions.ShutdownAsync(null!).GetAwaiter().GetResult());
        }
    }
}
