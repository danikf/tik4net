// generated 5.1 (entity-generator skill): the List / Add round trip of /disk.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class DiskTest : TestBase
    {
        [TestMethod]
        public void ListDisksWillNotFail()
        {
            EnsureCommandAvailable("/disk");
            EnsureRouterOsHas<Disk>();
            var list = Connection.LoadAll<Disk>();
            Assert.IsNotNull(list);
        }
    }
}
