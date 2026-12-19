// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager/limitation.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerLimitationTest : TestBase
    {
        [TestMethod]
        public void ListUserManagerLimitationsWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/limitation");
            EnsureRouterOsHas<UserManagerLimitation>();
            var list = Connection.LoadAll<UserManagerLimitation>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddUserManagerLimitationWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/limitation");
            EnsureRouterOsHas<UserManagerLimitation>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new UserManagerLimitation
            {
                Name = name,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<UserManagerLimitation>(row.Id);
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
