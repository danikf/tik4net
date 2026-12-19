// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager/user.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerUserTest : TestBase
    {
        [TestMethod]
        public void ListUserManagerUsersWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/user");
            EnsureRouterOsHas<UserManagerUser>();
            var list = Connection.LoadAll<UserManagerUser>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddUserManagerUserWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/user");
            EnsureRouterOsHas<UserManagerUser>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new UserManagerUser
            {
                Name = name,
                Password = "t4ntest",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<UserManagerUser>(row.Id);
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
