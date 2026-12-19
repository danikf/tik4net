// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager/profile-limitation.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerProfileLimitationTest : TestBase
    {
        [TestMethod]
        public void ListUserManagerProfileLimitationsWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/profile-limitation");
            EnsureRouterOsHas<UserManagerProfileLimitation>();
            var list = Connection.LoadAll<UserManagerProfileLimitation>();
            Assert.IsNotNull(list);
        }
    }
}
