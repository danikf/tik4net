// generated 5.1 (entity-generator skill): the List / Add round trip of /user/aaa.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.User;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserAaaTest : TestBase
    {
        [TestMethod]
        public void LoadUserAaaWillNotFail()
        {
            EnsureCommandAvailable("/user/aaa");
            EnsureRouterOsHas<UserAaa>();
            var row = Connection.LoadSingle<UserAaa>();
            Assert.IsNotNull(row);
        }
    }
}
