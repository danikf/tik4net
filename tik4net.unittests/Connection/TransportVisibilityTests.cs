// TransportVisibilityTests.cs — a caller reaches a transport through its interface, never its class.
//
// The concrete transports are internal: their constructors already were, so a caller could not build one, and
// beyond their interfaces they offered nothing but a DefaultPort constant (and the API and REST transports not even
// that). TikConnectionType.DefaultPort() answers for every type instead. TikConnectionBase and
// TikCommandConnectionBase stay public: they are the documented base for a transport of your own.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Connection;

namespace tik4net.unittests.Connection
{
    [TestClass]
    public class TransportVisibilityTests
    {
        [TestMethod]
        public void NoConcreteTransportIsPublic()
        {
            var assemblies = new[] { typeof(ITikConnection).Assembly, typeof(tik4net.Ssh.Tik4NetSsh).Assembly };
            var extensionPoints = new[] { typeof(TikConnectionBase), typeof(TikCommandConnectionBase) };

            var exported = assemblies
                .SelectMany(a => a.GetExportedTypes())
                .Where(t => t.IsClass && typeof(TikConnectionBase).IsAssignableFrom(t) && !extensionPoints.Contains(t))
                .Select(t => t.FullName)
                .ToList();

            CollectionAssert.AreEqual(Array.Empty<string>(), exported,
                "a concrete transport is public again: callers hold the typed interface (ITikCliConnection, …), " +
                "and a public class freezes every member it carries");
        }

        [TestMethod]
        public void EveryConnectionTypeHasItsDefaultPort()
        {
            var expected = new[]
            {
                (TikConnectionType.Api, 8728), (TikConnectionType.ApiSsl, 8729),
                (TikConnectionType.Rest, 80), (TikConnectionType.RestSsl, 443),
                (TikConnectionType.Ssh, 22), (TikConnectionType.Telnet, 23),
                (TikConnectionType.WinboxCli, 8291), (TikConnectionType.WinboxNative, 8291),
                (TikConnectionType.MacTelnet, 20561), (TikConnectionType.WinboxCliMac, 20561),
                (TikConnectionType.WinboxNativeMac, 20561),
            };

            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(TikConnectionType)), expected.Select(e => e.Item1).ToArray(),
                "a connection type was added without its expected port here");
            foreach (var (type, port) in expected)
                Assert.AreEqual(port, type.DefaultPort(), type.ToString());
        }

        [TestMethod]
        public void AnUndeclaredConnectionTypeHasNoDefaultPort()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => ((TikConnectionType)999).DefaultPort());
        }
    }
}
