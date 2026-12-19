// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/ipipv6.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Tunnel;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class InterfaceIpipv6Test : TestBase
    {
        [TestMethod]
        public void ListInterfaceIpipv6sWillNotFail()
        {
            EnsureCommandAvailable("/interface/ipipv6");
            EnsureRouterOsHas<InterfaceIpipv6>();
            var list = Connection.LoadAll<InterfaceIpipv6>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfaceIpipv6WillNotFail()
        {
            EnsureCommandAvailable("/interface/ipipv6");
            EnsureRouterOsHas<InterfaceIpipv6>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new InterfaceIpipv6
            {
                Name = name,
                RemoteAddress = "2001:db8::52",
                Disabled = true,
                Comment = marker,
            };
            SkipIfWinboxNativeCannot("/interface/ipipv6 add", () => SaveTracked(row));
            try
            {
                var loaded = Connection.LoadById<InterfaceIpipv6>(row.Id);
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
