using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects.Ip;
using tik4net.Objects;
using tik4net.Objects.Ip.Dns;
using System.Linq;
using System.Diagnostics;
using tik4net.Link;
using tik4net.Connection;

namespace tik4net.integrationtests
{
    [TestClass]
    public class IpDnsTest : TestBase
    {
        /// <summary>
        /// The flush empties the cache: a name resolved first (over a side API connection, as WinBox native cannot run
        /// <c>:resolve</c>) is gone after the transport under test flushed it.
        /// </summary>
        [TestMethod]
        [TestLock("/ip/dns/cache")]
        public void FlushDnsCacheEmptiesTheCache()
        {
            using (var api = TikConnectionRegistry.Create(TikConnectionType.Api))
            {
                api.Open(LabConfig.Get("host"), LabConfig.Get("user"), LabConfig.Get("pass") ?? "");
                // Only the name the test resolves: the router resolves names of its own (apps.mikrotik.com, for the package
                // and cloud checks) at any moment, so a count of the whole cache can be 1 right after a flush.
                string Cached() => api.ExecuteScript(":put [:len [/ip dns cache find where name=\"mikrotik.com\"]]");
                void Resolve()
                {
                    if (api.ExecuteScript(":do { :resolve mikrotik.com; :put ok } on-error={ :put failed }") != "ok" || Cached() == "0")
                        Assert.Inconclusive("The router cannot resolve a name, so its DNS cache stays empty and a flush shows nothing.");
                }

                Resolve();
                Connection.FlushDnsCache();
                Assert.AreEqual("0", Cached(), "FlushDnsCache");

                Resolve();
                Connection.FlushDnsCacheAsync().GetAwaiter().GetResult();
                Assert.AreEqual("0", Cached(), "FlushDnsCacheAsync");

                Resolve();
                Connection.Link.Ip.Dns.Cache.Flush();
                Assert.AreEqual("0", Cached(), "Link.Ip.Dns.Cache.Flush");
            }
        }

        [TestMethod]
        public void LoadIpDnsSettingsWillNotFail()
        {
            var list = Connection.LoadAll<IpDns>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void LoadIpDnsSettings2WillNotFail()
        {
            var dnsConfiguration = Connection.LoadSingle<IpDns>();
            Assert.IsNotNull(dnsConfiguration);
        }

        [TestMethod]
        public void LoadStaticDnsWillNotFail()
        {
            var dnsConfiguration = Connection.LoadAll<DnsStatic>();
            Assert.IsNotNull(dnsConfiguration);
        }

        [TestMethod]
        public void CreateStaticDnsWillNotFail()
        {
            //create item
            var dnsItem = new DnsStatic()
            {
                Address = "1.1.1.1",
                Name = Guid.NewGuid().ToString(),

            };
            SaveTracked(dnsItem);

            //Load all
            var items = Connection.LoadAll<DnsStatic>();

            //Asserts
            var item = items.SingleOrDefault(i => i.Name == dnsItem.Name);
            Assert.IsNotNull(item);
            Assert.AreEqual(dnsItem.Address, item.Address);            

            //cleanup
            Connection.Delete(item);
        }


        [TestMethod]
        public void StaticDnsRecordWithRegexWillNotFail_Issue77()
        {
            // pre-cleanup: remove leftovers from previous failed runs
            foreach (var leftover in Connection.LoadAll<DnsStatic>()
                .Where(d => d.Address == "1.1.1.1" && d.Regexp == "*.local"))
                Connection.Delete(leftover);

            var dnsItem = new DnsStatic()
            {
                Address = "1.1.1.1",
                Regexp = "*.local",
            };
            SaveTracked(dnsItem);

            try
            {
                var items = Connection.LoadAll<DnsStatic>();
                var item = items.SingleOrDefault(i => i.Address == dnsItem.Address && i.Regexp == dnsItem.Regexp);
                Assert.IsNotNull(item);
                Assert.AreEqual(dnsItem.Regexp, item.Regexp);
                Assert.IsTrue(string.IsNullOrWhiteSpace(item.Name.Value));
            }
            finally
            {
                Connection.Delete(dnsItem);
            }
        }
    }
}
