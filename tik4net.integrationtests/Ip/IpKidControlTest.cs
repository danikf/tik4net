// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/kid-control.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class IpKidControlTest : TestBase
    {
        [TestMethod]
        public void ListIpKidControlsWillNotFail()
        {
            EnsureCommandAvailable("/ip/kid-control");
            EnsureRouterOsHas<IpKidControl>();
            var list = Connection.LoadAll<IpKidControl>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpKidControlWillNotFail()
        {
            EnsureCommandAvailable("/ip/kid-control");
            EnsureRouterOsHas<IpKidControl>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new IpKidControl
            {
                Name = name,
                Disabled = true,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<IpKidControl>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(name, loaded.Name.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
