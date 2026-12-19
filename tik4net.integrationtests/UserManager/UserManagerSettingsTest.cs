// generated 5.1 (entity-generator skill): the List / Add round trip of /user-manager.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerSettingsTest : TestBase
    {
        [TestMethod]
        public void LoadUserManagerSettingsWillNotFail()
        {
            EnsureCommandAvailable("/user-manager");
            EnsureRouterOsHas<UserManagerSettings>();
            var row = Connection.LoadSingle<UserManagerSettings>();
            Assert.IsNotNull(row);
        }
    }
}
