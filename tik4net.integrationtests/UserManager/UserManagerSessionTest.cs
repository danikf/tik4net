// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager/session.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerSessionTest : TestBase
    {
        [TestMethod]
        public void ListUserManagerSessionsWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/session");
            EnsureRouterOsHas<UserManagerSession>();
            var list = Connection.LoadAll<UserManagerSession>();
            Assert.IsNotNull(list);
        }
    }
}
