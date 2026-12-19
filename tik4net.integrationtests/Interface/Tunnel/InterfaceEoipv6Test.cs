// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/eoipv6.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Tunnel;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class InterfaceEoipv6Test : TestBase
    {
        [TestMethod]
        public void ListInterfaceEoipv6sWillNotFail()
        {
            EnsureCommandAvailable("/interface/eoipv6");
            EnsureRouterOsHas<InterfaceEoipv6>();
            var list = Connection.LoadAll<InterfaceEoipv6>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfaceEoipv6WillNotFail()
        {
            EnsureCommandAvailable("/interface/eoipv6");
            EnsureRouterOsHas<InterfaceEoipv6>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new InterfaceEoipv6
            {
                Name = name,
                RemoteAddress = "2001:db8::50",
                TunnelId = 450,
                Disabled = true,
                Comment = marker,
            };
            SkipIfWinboxNativeCannot("/interface/eoipv6 add", () => SaveTracked(row));
            try
            {
                var loaded = Connection.LoadById<InterfaceEoipv6>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(marker, loaded.Comment.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
