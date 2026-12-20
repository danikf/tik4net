#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.connectionbuilder.Services;
using tik4net.connectionbuilder.ViewModels;
using tik4net.unittests.Api;

namespace tik4net.unittests.ConnectionBuilder
{
    /// <summary>
    /// The app's test connection and MNDP scan: the form through a scripted probe, and the real probe over the binary API
    /// against <see cref="FakeRouterServer"/>.
    /// </summary>
    [TestClass]
    [DoNotParallelize]   // a fake peer answers within a receive timeout
    public class ConnectionBuilderNetworkTests
    {
        private sealed class ScriptedProbe : IRouterProbe
        {
            public Func<string, CancellationToken, Task<string>> Test { get; set; } = (_, _) => Task.FromResult("ok");
            public IReadOnlyList<DiscoveredRouter> Found { get; set; } = Array.Empty<DiscoveredRouter>();
            public List<string> Tested { get; } = new();

            public Task<string> TestAsync(string connectionString, CancellationToken ct)
            {
                Tested.Add(connectionString);
                return Test(connectionString, ct);
            }

            public Task<IReadOnlyList<DiscoveredRouter>> DiscoverAsync(TimeSpan timeout, CancellationToken ct) => Task.FromResult(Found);
        }

        private static ConnectionBuilderViewModel Form(ScriptedProbe probe)
        {
            var vm = new ConnectionBuilderViewModel(probe) { Host = "r", User = "u" };
            return vm;
        }

        [TestMethod]
        public async Task ATestReportsWhatAnswered()
        {
            var probe = new ScriptedProbe { Test = (_, _) => Task.FromResult("Connected over Api to lab") };
            var vm = Form(probe);

            await vm.TestConnectionCommand.ExecuteAsync(null);

            CollectionAssert.AreEqual(new[] { "transport=Api;host=r;user=u" }, probe.Tested);
            Assert.AreEqual("Connected over Api to lab", vm.TestResult);
            Assert.IsTrue(vm.TestSucceeded);
            Assert.IsFalse(vm.IsBusy);
        }

        [TestMethod]
        public async Task AFailedTestSaysWhy_AndAChangedStringClearsTheAnswer()
        {
            var probe = new ScriptedProbe { Test = (_, _) => throw new TikConnectionLoginException(new IOException("refused")) };
            var vm = Form(probe);

            await vm.TestConnectionCommand.ExecuteAsync(null);
            StringAssert.StartsWith(vm.TestResult, nameof(TikConnectionLoginException));
            Assert.IsFalse(vm.TestSucceeded);
            Assert.IsTrue(vm.TestFailed);

            vm.PortText = "1";
            Assert.IsNull(vm.TestResult, "the answer was about another string");
        }

        [TestMethod]
        public void AStringTheSetupWouldRefuseCannotBeTested()
        {
            var vm = Form(new ScriptedProbe());
            Assert.IsTrue(vm.TestConnectionCommand.CanExecute(null));
            vm.User = "";
            Assert.IsFalse(vm.TestConnectionCommand.CanExecute(null), vm.Problem);
            vm.User = "u";
            vm.PortText = "eighty";
            Assert.IsFalse(vm.TestConnectionCommand.CanExecute(null), "a field that is not a value");
        }

        [TestMethod]
        public async Task ACancelledTestSaysSo()
        {
            var probe = new ScriptedProbe { Test = async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return "never"; } };
            var vm = Form(probe);

            Task running = vm.TestConnectionCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.IsBusy);
            Assert.IsFalse(vm.TestFailed, "a test still running has not failed");
            vm.TestConnectionCancelCommand.Execute(null);
            await running;

            Assert.AreEqual("Cancelled.", vm.TestResult);
            Assert.IsFalse(vm.IsBusy);
        }

        [TestMethod]
        public async Task APickedRouterFillsTheHostAndTheMac_AndTheTransportChoosesWhichIsWritten()
        {
            var router = new DiscoveredRouter("lab", "AA:BB:CC:DD:EE:FF", "192.0.2.7", "CHR", "7.25.3", "ether1");
            var vm = Form(new ScriptedProbe { Found = new[] { router } });

            await vm.DiscoverCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.HasRouters);
            Assert.IsNull(vm.DiscoveryStatus);

            vm.SelectedRouter = vm.Routers.Single();
            Assert.AreEqual("transport=Api;host=192.0.2.7;user=u", vm.ConnectionString);

            vm.SelectedTransport = vm.Transports.First(t => t.Value == TikConnectionType.MacTelnet);
            Assert.AreEqual("transport=MacTelnet;host=192.0.2.7;routerMac=AA:BB:CC:DD:EE:FF;user=u", vm.ConnectionString);
        }

        [TestMethod]
        public async Task AScanThatHearsNothingSaysWhereMndpReaches()
        {
            var vm = Form(new ScriptedProbe());
            await vm.DiscoverCommand.ExecuteAsync(null);
            Assert.IsFalse(vm.HasRouters);
            StringAssert.Contains(vm.DiscoveryStatus, "segment");
        }

        // ── The real probe ───────────────────────────────────────────────────

        [TestMethod]
        public async Task TheRealProbeReadsTheIdentityAndTheVersion()
        {
            using var server = new FakeRouterServer();
            var received = new List<string>();
            Task peer = Task.Run(() =>
            {
                server.AcceptClient(10000);
                server.ReadSentence();               // login
                server.WriteSentence("!done");
                try
                {
                    while (true)
                    {
                        var words = server.ReadSentence();
                        received.Add(words[0]);
                        switch (words[0])
                        {
                            case "/quit":
                                server.WriteSentence("!fatal", "=message=session terminated on request");
                                return;
                            case "/system/identity/print":
                                server.WriteSentence("!re", "=name=lab");
                                break;
                            case "/system/resource/print":
                                server.WriteSentence("!re", "=version=7.25.3 (stable)", "=board-name=CHR");
                                break;
                        }
                        server.WriteSentence("!done");
                    }
                }
                catch (IOException)
                {
                    // the client closed without /quit
                }
            });

            string result = await new RouterProbe().TestAsync(
                $"transport=Api;host=127.0.0.1;port={server.Port};user=admin;receiveTimeout=10", CancellationToken.None);

            StringAssert.StartsWith(result, "Connected over Api to lab: RouterOS 7.25.3 (stable), CHR");
            Assert.IsTrue(peer.Wait(10000), "the scripted peer did not finish");
            CollectionAssert.IsSubsetOf(new[] { "/system/identity/print", "/system/resource/print" }, received);
        }

        [TestMethod]
        public async Task TheRealProbeWantsATransport()
        {
            var ex = await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => new RouterProbe().TestAsync("host=127.0.0.1;user=admin", CancellationToken.None));
            StringAssert.Contains(ex.Message, "transport");
        }
    }
}
