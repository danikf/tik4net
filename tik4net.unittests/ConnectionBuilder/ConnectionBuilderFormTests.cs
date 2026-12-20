#nullable enable

using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.connectionbuilder.Services;
using tik4net.connectionbuilder.ViewModels;

namespace tik4net.unittests.ConnectionBuilder
{
    /// <summary>The form's helpers: Clear, the password warnings, the RoMON explanation and the eye that decrypts a
    /// DPAPI password.</summary>
    [TestClass]
    public class ConnectionBuilderFormTests
    {
        private static ConnectionBuilderViewModel Form(TikConnectionType transport = TikConnectionType.Api)
        {
            var vm = new ConnectionBuilderViewModel();
            vm.SelectedTransport = vm.Transports.First(t => t.Value == transport);
            return vm;
        }

        [TestMethod]
        public void ClearEmptiesTheFormAsItOpened()
        {
            var vm = Form(TikConnectionType.Ssh);
            vm.Host = "AA:BB:CC:DD:EE:01";
            vm.User = "u";
            vm.Password.Source = PasswordSource.Environment;
            vm.Password.Value = "ROUTER_PW";
            vm.RomonEnabled = true;
            vm.RomonHost = "192.0.2.9";
            vm.ConnectTimeoutText = "5";

            vm.ClearCommand.Execute(null);

            Assert.AreEqual("transport=Api", vm.ConnectionString);
            Assert.AreEqual(TikConnectionType.Api, vm.SelectedTransport.Value);
            Assert.AreEqual(PasswordSource.Text, vm.Password.Source);
            Assert.AreEqual(string.Empty, vm.Password.Value);
            Assert.IsFalse(vm.RomonEnabled);
            Assert.AreEqual(string.Empty, vm.ConnectTimeoutText);
            Assert.IsNull(vm.TestResult);
        }

        [TestMethod]
        public void APasswordInClearTextIsWarnedAbout()
        {
            var password = new PasswordViewModel();
            Assert.IsNull(password.Warning, "no password, nothing to warn about");
            password.Value = "secret";
            StringAssert.Contains(password.Warning, "clear text");
        }

        [TestMethod]
        public void AVariableNotSetHereIsWarnedAbout_OneThatIsSetIsNot()
        {
            var password = new PasswordViewModel { Source = PasswordSource.Environment, Value = "T4N_BUILDER_TEST_NOT_SET" };
            StringAssert.Contains(password.Warning, "not set here");

            password.Value = "PATH";
            Assert.IsNull(password.Warning);
            CollectionAssert.Contains(password.EnvironmentVariables.Select(v => v.ToUpperInvariant()).ToList(), "PATH");
        }

        [TestMethod]
        public void AVariablePickedFromTheListBecomesTheValue()
        {
            var password = new PasswordViewModel { Source = PasswordSource.Environment };
            password.PickedVariable = "PATH";
            Assert.AreEqual("env:PATH", password.Written);
        }

        [TestMethod]
        public void AMissingFileIsWarnedAbout_AnExistingOneIsNot()
        {
            string path = Path.GetTempFileName();
            try
            {
                var password = new PasswordViewModel { Source = PasswordSource.File, Value = path + ".missing" };
                StringAssert.Contains(password.Warning, "no file");
                password.Value = path;
                Assert.IsNull(password.Warning);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void DpapiAlwaysSaysWhoCanDecryptIt()
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("DPAPI is Windows-only.");
            var password = new PasswordViewModel { Source = PasswordSource.Dpapi };
            StringAssert.Contains(password.Warning, "Windows account");
        }

        [TestMethod]
        public void RomonIsExplainedWhereTheTransportCannotRelay()
        {
            var vm = Form(TikConnectionType.Api);
            Assert.IsFalse(vm.CanRomon);
            StringAssert.Contains(vm.RomonUnavailableHint, "API");

            vm.SelectedTransport = vm.Transports.First(t => t.Value == TikConnectionType.Telnet);
            Assert.IsTrue(vm.CanRomon);
            Assert.IsNull(vm.RomonUnavailableHint);
        }

        [TestMethod]
        public void TheEyeDecryptsAKeptDpapiPassword_AndTheBlobStays()
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("DPAPI is Windows-only.");
            string blob = TikPassword.ProtectWithDpapi("secret");
            var password = new PasswordViewModel();
            password.Load(blob);
            Assert.IsTrue(password.HasKeptDpapiBlob);
            Assert.IsFalse(password.ShowValue);

            password.ToggleRevealCommand.Execute(null);

            Assert.AreEqual("secret", password.Value);
            Assert.IsTrue(password.ShowValue);
            Assert.AreEqual(blob, password.Written, "decrypting to show it makes no new blob");

            password.ToggleRevealCommand.Execute(null);
            Assert.IsFalse(password.ShowValue);
        }

        [TestMethod]
        public void ABlobThatDoesNotDecryptHereSaysWhy()
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("DPAPI is Windows-only.");
            var password = new PasswordViewModel();
            password.Load("dpapi:AQAAAA==");                  // not a blob this account can open

            password.ToggleRevealCommand.Execute(null);

            Assert.IsFalse(password.ShowValue);
            StringAssert.Contains(password.Warning, "does not decrypt here");
            Assert.AreEqual("dpapi:AQAAAA==", password.Written);
        }

        [TestMethod]
        public void TheEyeShowsATypedPassword()
        {
            var password = new PasswordViewModel { Value = "secret" };
            Assert.IsFalse(password.ShowValue);
            password.ToggleRevealCommand.Execute(null);
            Assert.IsTrue(password.ShowValue);
            password.Source = PasswordSource.Environment;
            Assert.IsTrue(password.ShowValue, "a variable name is never hidden");
        }
    }
}
