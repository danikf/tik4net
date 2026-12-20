using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.connectionbuilder.ViewModels;

namespace tik4net.unittests.ConnectionBuilder
{
    /// <summary>
    /// The connection-string builder app's form: the fields write the string, the string fills the fields, and only the
    /// keys the chosen transport uses are written. No window is involved.
    /// </summary>
    [TestClass]
    public class ConnectionBuilderViewModelTests
    {
        private static ConnectionBuilderViewModel Form(TikConnectionType? transport = TikConnectionType.Api)
        {
            var vm = new ConnectionBuilderViewModel();
            vm.SelectedTransport = vm.Transports.First(t => t.Value == transport);
            return vm;
        }

        [TestMethod]
        public void TheFieldsWriteTheString()
        {
            var vm = Form(TikConnectionType.ApiSsl);
            vm.Host = "192.168.88.1";
            vm.User = "admin";
            vm.Password.Value = "secret";
            vm.PortText = "8730";
            vm.ConnectTimeoutText = "5";
            vm.AllowInvalidCertificate = true;

            Assert.AreEqual("transport=ApiSsl;host=192.168.88.1;user=admin;password=secret;port=8730;connectTimeout=5;allowInvalidCertificate=true",
                vm.ConnectionString);
            Assert.IsNull(vm.Problem);
            Assert.IsNull(vm.FieldErrors);
        }

        [TestMethod]
        public void TheStringFillsTheFields()
        {
            var vm = Form();
            vm.ConnectionString = "connectionType=MacTelnet;mac=AA:BB:CC:DD:EE:FF;uid=admin;pwd=env:ROUTER_PW;receiveTimeout=infinite;"
                + "cliFieldSeparator=\"\";cancellationMode=AbandonAndClose;debug=false";

            Assert.AreEqual(TikConnectionType.MacTelnet, vm.SelectedTransport.Value);
            Assert.AreEqual("AA:BB:CC:DD:EE:FF", vm.RouterMac);
            Assert.AreEqual("admin", vm.User);
            Assert.AreEqual(PasswordSource.Environment, vm.Password.Source);
            Assert.AreEqual("ROUTER_PW", vm.Password.Value);
            Assert.AreEqual("infinite", vm.ReceiveTimeoutText);
            Assert.IsTrue(vm.NoCliFieldSeparator);
            Assert.AreEqual(TikCancellationMode.AbandonAndClose, vm.SelectedCancellationMode.Value);
            Assert.AreEqual(false, vm.SelectedDebug.Value);
            Assert.IsTrue(vm.ShowRouterMac);
            Assert.IsNull(vm.Problem, "no host is fine: the MAC addresses the router");
        }

        [TestMethod]
        public void EditingTheStringDoesNotRewriteIt_ButTheNextFieldChangeWritesItCanonically()
        {
            var vm = Form();
            const string typed = "Server=r;UID=u";
            vm.ConnectionString = typed;
            Assert.AreEqual(typed, vm.ConnectionString, "the text being typed stays as typed");

            vm.PortText = "1";
            Assert.AreEqual("host=r;user=u;port=1", vm.ConnectionString);
        }

        [TestMethod]
        public void AStringThatCannotBeReadSaysWhy_AndLeavesTheFields()
        {
            var vm = Form();
            vm.Host = "r";
            vm.ConnectionString = "host=r;tranport=Api";

            StringAssert.Contains(vm.Problem, "tranport");
            Assert.AreEqual("r", vm.Host);
            Assert.AreEqual(TikConnectionType.Api, vm.SelectedTransport.Value);
        }

        [TestMethod]
        public void AKeyTheTransportDoesNotUseIsNotWritten_AndComesBackWithATransportThatDoes()
        {
            var vm = Form(TikConnectionType.MacTelnet);
            vm.RouterMac = "AA:BB:CC:DD:EE:FF";
            vm.User = "u";
            StringAssert.Contains(vm.ConnectionString, "routerMac=AA:BB:CC:DD:EE:FF");

            vm.SelectedTransport = vm.Transports.First(t => t.Value == TikConnectionType.Api);
            Assert.IsFalse(vm.ShowRouterMac);
            Assert.IsFalse(vm.ConnectionString.Contains("routerMac"), vm.ConnectionString);

            vm.SelectedTransport = vm.Transports.First(t => t.Value == TikConnectionType.WinboxCliMac);
            StringAssert.Contains(vm.ConnectionString, "routerMac=AA:BB:CC:DD:EE:FF", "the field kept its value");
        }

        [TestMethod]
        public void ThroughRomonTheHostIsTheTargetsId_AndThePortIsTheAgents()
        {
            var vm = Form(TikConnectionType.Ssh);
            vm.Host = "AA:BB:CC:DD:EE:01";
            vm.User = "t";
            vm.PortText = "2200";
            vm.RomonEnabled = true;
            vm.RomonHost = "192.0.2.9";
            vm.RomonUser = "a";
            vm.RomonPassword.Value = "ap";
            vm.RomonPortText = "2222";

            Assert.IsFalse(vm.ShowPort);
            Assert.AreEqual("Target's RoMON id", vm.HostLabel);
            Assert.AreEqual("transport=Ssh;host=AA:BB:CC:DD:EE:01;user=t;romon.host=192.0.2.9;romon.user=a;romon.password=ap;romon.port=2222",
                vm.ConnectionString);
            Assert.IsNull(vm.Problem);

            vm.SelectedTransport = vm.Transports.First(t => t.Value == TikConnectionType.Api);
            Assert.IsFalse(vm.CanRomon);
            Assert.IsFalse(vm.UseRomon, "the API cannot relay: the RoMON keys go, the port comes back");
            Assert.AreEqual("transport=Api;host=AA:BB:CC:DD:EE:01;user=t;port=2200", vm.ConnectionString);
        }

        [TestMethod]
        public void AFieldThatIsNotAValueIsReported_AndLeftOut()
        {
            var vm = Form();
            vm.Host = "r";
            vm.User = "u";
            vm.PortText = "eighty";
            vm.ConnectTimeoutText = "0";

            Assert.AreEqual("transport=Api;host=r;user=u", vm.ConnectionString);
            StringAssert.Contains(vm.FieldErrors, "Port");
            StringAssert.Contains(vm.FieldErrors, "Connect timeout");
        }

        [TestMethod]
        public void WhatTheSetupWouldRefuseIsAProblem()
        {
            var vm = Form();
            vm.Host = "r";
            StringAssert.Contains(vm.Problem, "user");

            vm.User = "u";
            vm.CertificateFingerprint = "abc";      // shown only on TLS, so not written on the API
            Assert.IsNull(vm.Problem);
            vm.SelectedTransport = vm.Transports.First(t => t.Value == TikConnectionType.ApiSsl);
            StringAssert.Contains(vm.Problem, "certificateFingerprint");
        }

        [TestMethod]
        public void APasswordThatLooksLikeAPrefixIsWrittenPlain()
        {
            var vm = Form();
            vm.Password.Value = "env:not-a-variable";
            StringAssert.Contains(vm.ConnectionString, "password=plain:env:not-a-variable");

            var back = Form();
            back.ConnectionString = vm.ConnectionString;
            Assert.AreEqual(PasswordSource.Text, back.Password.Source);
            Assert.AreEqual("env:not-a-variable", back.Password.Value);
        }

        [TestMethod]
        public void ADpapiPasswordDecryptsToWhatWasTyped_AndAReadBlobIsKept()
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("DPAPI is Windows-only.");

            var vm = Form();
            vm.Host = "r";
            vm.User = "u";
            vm.Password.Source = PasswordSource.Dpapi;
            vm.Password.Value = "secret";
            string written = vm.Password.Written!;
            StringAssert.StartsWith(written, "dpapi:");
            Assert.AreEqual("secret", TikPassword.Resolve(written));
            Assert.AreEqual(written, new TikConnectionStringBuilder(vm.ConnectionString).Password, "quoted: base64 ends in =");

            var back = Form();
            back.ConnectionString = vm.ConnectionString;
            Assert.AreEqual(PasswordSource.Dpapi, back.Password.Source);
            Assert.AreEqual(string.Empty, back.Password.Value, "the password is not known");
            Assert.IsTrue(back.Password.HasKeptDpapiBlob);
            back.PortText = "1";
            Assert.AreEqual(written, new TikConnectionStringBuilder(back.ConnectionString).Password, "the blob survives a field change");
        }

        [TestMethod]
        public void TheOutputFormsQuoteTheString()
        {
            const string s = "host=r;user=u;password=\"a\"\"<b>\"";

            StringAssert.Contains(ConnectionBuilderViewModel.Format(s, OutputFormat.AppSettingsJson),
                "\"Router\": \"host=r;user=u;password=\\u0022a\\u0022\\u0022\\u003Cb\\u003E\\u0022\"");
            StringAssert.Contains(ConnectionBuilderViewModel.Format(s, OutputFormat.AppConfig),
                "connectionString=\"host=r;user=u;password=&quot;a&quot;&quot;&lt;b&gt;&quot;\"");
            StringAssert.Contains(ConnectionBuilderViewModel.Format(s, OutputFormat.CSharp),
                "@\"host=r;user=u;password=\"\"a\"\"\"\"<b>\"\"\"");
        }

        [TestMethod]
        public void EditingTheFormThrowsNothing_NotEvenACaughtException()
        {
            // The form validates after every change; an exception thrown and caught there stops a debugger that breaks on
            // thrown exceptions at every keystroke. Counted on this thread only: other tests run alongside.
            int thread = Environment.CurrentManagedThreadId;
            var thrown = new System.Collections.Generic.List<string>();
            void OnThrown(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
            {
                if (Environment.CurrentManagedThreadId == thread)
                    lock (thrown) thrown.Add(e.Exception.GetType().Name + ": " + e.Exception.Message);
            }

            AppDomain.CurrentDomain.FirstChanceException += OnThrown;
            try
            {
                var vm = Form();                                  // empty: no user, no host
                vm.Host = "r";
                vm.User = "u";
                vm.PortText = "eighty";                           // not a number
                vm.PortText = "";
                vm.ConnectTimeoutText = "0";
                vm.SelectedTransport = vm.Transports.First(t => t.Value == TikConnectionType.ApiSsl);
                vm.CertificateFingerprint = "abc";                // not a pin
                vm.SelectedTransport = vm.Transports.First(t => t.Value == TikConnectionType.Ssh);
                vm.SshHostKeyFingerprint = "SHA256:abc";          // not a pin
                vm.RomonEnabled = true;                           // host "r" is no RoMON id, no agent user yet
                vm.RomonHost = "192.0.2.9";
                vm.Host = "AA:BB:CC:DD:EE:01";
                vm.RomonUser = "a";
                vm.SelectedTransport = vm.Transports.First(t => t.Value == TikConnectionType.MacTelnet);
                vm.RomonEnabled = false;
                vm.RouterMac = "not-a-mac";
                vm.Host = "";
                vm.User = "";
                Assert.IsNotNull(vm.Problem, "the last state is still a problem, reported without an exception");
            }
            finally
            {
                AppDomain.CurrentDomain.FirstChanceException -= OnThrown;
            }

            CollectionAssert.AreEqual(Array.Empty<string>(), thrown, string.Join(Environment.NewLine, thrown));
        }

        [TestMethod]
        public void TheOutputFollowsTheString()
        {
            var vm = Form();
            vm.SelectedOutputFormat = vm.OutputFormats.First(f => f.Value == OutputFormat.AppConfig);
            vm.Host = "r";
            StringAssert.Contains(vm.Output, "connectionString=\"transport=Api;host=r\"");
        }
    }
}
