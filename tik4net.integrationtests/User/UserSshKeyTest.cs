// generated 5.1 (entity-generator skill): the List / Add round trip of /user/ssh-keys.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.User;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserSshKeyTest : TestBase
    {
        [TestMethod]
        public void ListUserSshKeysWillNotFail()
        {
            EnsureCommandAvailable("/user/ssh-keys");
            EnsureRouterOsHas<UserSshKey>();
            var list = Connection.LoadAll<UserSshKey>();
            Assert.IsNotNull(list);
        }
    }
}
