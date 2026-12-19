// generated 5.1 (entity-generator skill): the List / Add round trip of /routing/bgp/template.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Routing.Bgp;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class BgpTemplateTest : TestBase
    {
        [TestMethod]
        public void ListBgpTemplatesWillNotFail()
        {
            EnsureCommandAvailable("/routing/bgp/template");
            EnsureRouterOsHas<BgpTemplate>();
            var list = Connection.LoadAll<BgpTemplate>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddBgpTemplateWillNotFail()
        {
            EnsureCommandAvailable("/routing/bgp/template");
            EnsureRouterOsHas<BgpTemplate>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new BgpTemplate
            {
                Name = name,
                As = 65530,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<BgpTemplate>(row.Id);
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
