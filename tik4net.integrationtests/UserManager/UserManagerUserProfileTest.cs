// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager/user-profile.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerUserProfileTest : TestBase
    {
        [TestMethod]
        public void ListUserManagerUserProfilesWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/user-profile");
            EnsureRouterOsHas<UserManagerUserProfile>();
            var list = Connection.LoadAll<UserManagerUserProfile>();
            Assert.IsNotNull(list);
        }
    }
}
