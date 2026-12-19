// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager/profile.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerProfileTest : TestBase
    {
        [TestMethod]
        public void ListUserManagerProfilesWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/profile");
            EnsureRouterOsHas<UserManagerProfile>();
            var list = Connection.LoadAll<UserManagerProfile>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddUserManagerProfileWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/profile");
            EnsureRouterOsHas<UserManagerProfile>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new UserManagerProfile
            {
                Name = name,
                Validity = TikDuration.Parse("30d"),
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<UserManagerProfile>(row.Id);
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
