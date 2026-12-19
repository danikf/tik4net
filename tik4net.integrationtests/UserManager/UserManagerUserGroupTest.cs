// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager/user/group.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerUserGroupTest : TestBase
    {
        [TestMethod]
        public void ListUserManagerUserGroupsWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/user/group");
            EnsureRouterOsHas<UserManagerUserGroup>();
            var list = Connection.LoadAll<UserManagerUserGroup>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddUserManagerUserGroupWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/user/group");
            EnsureRouterOsHas<UserManagerUserGroup>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new UserManagerUserGroup
            {
                Name = name,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<UserManagerUserGroup>(row.Id);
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
