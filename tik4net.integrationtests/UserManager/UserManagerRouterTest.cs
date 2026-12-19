// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager/router.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerRouterTest : TestBase
    {
        [TestMethod]
        public void ListUserManagerRoutersWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/router");
            EnsureRouterOsHas<UserManagerRouter>();
            var list = Connection.LoadAll<UserManagerRouter>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddUserManagerRouterWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/router");
            EnsureRouterOsHas<UserManagerRouter>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new UserManagerRouter
            {
                Name = name,
                Address = "192.0.2.10",
                SharedSecret = "t4ntest",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<UserManagerRouter>(row.Id);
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
