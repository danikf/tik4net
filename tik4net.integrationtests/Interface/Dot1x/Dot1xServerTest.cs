// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/dot1x/server.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Dot1x;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Dot1xServerTest : TestBase
    {
        [TestMethod]
        public void ListDot1xServersWillNotFail()
        {
            EnsureCommandAvailable("/interface/dot1x/server");
            EnsureRouterOsHas<Dot1xServer>();
            var list = Connection.LoadAll<Dot1xServer>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddDot1xServerWillNotFail()
        {
            EnsureCommandAvailable("/interface/dot1x/server");
            EnsureRouterOsHas<Dot1xServer>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Dot1xServer
            {
                Interface = TestConstants.Interface,
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Dot1xServer>(row.Id);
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
