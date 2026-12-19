// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager/attribute.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerAttributeTest : TestBase
    {
        [TestMethod]
        public void ListUserManagerAttributesWillNotFail()
        {
            EnsureCommandAvailable("/user-manager/attribute");
            EnsureRouterOsHas<UserManagerAttribute>();
            var list = Connection.LoadAll<UserManagerAttribute>();
            Assert.IsNotNull(list);
        }
    }
}
