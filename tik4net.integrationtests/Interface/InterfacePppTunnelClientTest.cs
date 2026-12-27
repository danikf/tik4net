using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.integrationtests
{
    /// <summary>
    /// The SSTP, OVPN and L2TP client fields WinBox names or splits differently, written and read back on every transport.
    /// </summary>
    [TestClass]
    public class InterfacePppTunnelClientTest : TestBase
    {
        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void SstpClientFieldsAreWrittenAndRead()
        {
            // RouterOS 6 prints and takes the port with the address, RouterOS 7 as a field of its own.
            bool joined = GetMikrotikVersion().Major < 7;
            WithClient("sstp-client", id =>
            {
                AssertRow("sstp-client", id, "max-mru=1500 authentication=pap,chap,mschap1,mschap2 "
                    + (joined ? "connect-to=192.0.2.1:443 http-proxy=0.0.0.0:443" : "connect-to=192.0.2.1 port=443 hw-crypto=false"));

                Set("sstp-client", id, "max-mru=1400", "authentication=pap,mschap2");
                if (joined) Set("sstp-client", id, "connect-to=192.0.2.2:444", "http-proxy=192.0.2.9:3128");
                else Set("sstp-client", id, "connect-to=192.0.2.2", "port=444", "http-proxy=192.0.2.9", "proxy-port=3128");
                AssertRow("sstp-client", id, "max-mru=1400 authentication=pap,mschap2 " + (joined
                    ? "connect-to=192.0.2.2:444 http-proxy=192.0.2.9:3128"
                    : "connect-to=192.0.2.2 port=444 http-proxy=192.0.2.9 proxy-port=3128"));
            });
        }

        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void OvpnClientFieldsAreWrittenAndRead()
        {
            EnsureMinRouterOsVersion(7, "route-nopull and tls-version of an OVPN client");
            WithClient("ovpn-client", id =>
            {
                AssertRow("ovpn-client", id, "route-nopull=false hw-crypto=false tls-version=any");
                Set("ovpn-client", id, "route-nopull=yes", "tls-version=only-1.2");
                AssertRow("ovpn-client", id, "route-nopull=true hw-crypto=false tls-version=only-1.2");
            });
        }

        [TestMethod]
        [TestCategory(TestCategories.AnyRouter)]
        public void L2tpClientFieldsAreWrittenAndRead()
        {
            EnsureMinRouterOsVersion(7, "l2tp-proto-version");
            WithClient("l2tp-client", id =>
            {
                AssertRow("l2tp-client", id, "l2tp-proto-version=l2tpv2");
                Set("l2tp-client", id, "l2tp-proto-version=l2tpv3-udp", "l2tpv3-circuit-id=abc");
                AssertRow("l2tp-client", id, "l2tp-proto-version=l2tpv3-udp l2tpv3-circuit-id=abc");
            });
        }

        // A disabled client of a unique name: it never dials, and is removed whatever the body does.
        private void WithClient(string menu, Action<string> body)
        {
            var add = Command(menu, "add", null, "name=t4n" + Guid.NewGuid().ToString("N").Substring(0, 8),
                "connect-to=192.0.2.1", "user=t4n", "disabled=yes");
            string id = add.ExecuteScalar();
            try { body(id); }
            finally { Command(menu, "remove", id).ExecuteNonQuery(); }
        }

        private void Set(string menu, string id, params string[] fields) => Command(menu, "set", id, fields).ExecuteNonQuery();

        private ITikCommand Command(string menu, string verb, string id, params string[] fields)
        {
            var command = Connection.CreateCommand("/interface/" + menu + "/" + verb);
            if (id != null) command.AddParameter(".id", id, TikCommandParameterFormat.NameValue);
            foreach (string field in fields)
                command.AddParameter(field.Split('=')[0], field.Substring(field.IndexOf('=') + 1), TikCommandParameterFormat.NameValue);
            return command;
        }

        private void AssertRow(string menu, string id, string expected)
        {
            var print = Connection.CreateCommand("/interface/" + menu + "/print");
            print.AddParameter(".id", id, TikCommandParameterFormat.Filter);
            var row = print.ExecuteSingleRow();
            Assert.AreEqual(expected, string.Join(" ", expected.Split(' ').Select(f => f.Split('=')[0])
                .Select(name => name + "=" + row.GetResponseFieldOrDefault(name, "(none)"))));
        }
    }
}
