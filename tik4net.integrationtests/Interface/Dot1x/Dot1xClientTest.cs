// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/dot1x/client.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface.Dot1x;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class Dot1xClientTest : TestBase
    {
        [TestMethod]
        public void ListDot1xClientsWillNotFail()
        {
            EnsureCommandAvailable("/interface/dot1x/client");
            EnsureRouterOsHas<Dot1xClient>();
            var list = Connection.LoadAll<Dot1xClient>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddDot1xClientWillNotFail()
        {
            EnsureCommandAvailable("/interface/dot1x/client");
            EnsureRouterOsHas<Dot1xClient>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new Dot1xClient
            {
                Interface = TestConstants.Interface,
                EapMethods = new TikValueList<Dot1xClient.EapMethodsType>(Dot1xClient.EapMethodsType.EapMschapv2),
                Identity = "t4ntest",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<Dot1xClient>(row.Id);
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
