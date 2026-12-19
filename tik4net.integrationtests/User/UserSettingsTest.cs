// generated 5.1 (entity-generator skill): the List / Add round trip of /user/settings.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.User;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserSettingsTest : TestBase
    {
        [TestMethod]
        public void LoadUserSettingsWillNotFail()
        {
            EnsureCommandAvailable("/user/settings");
            EnsureRouterOsHas<UserSettings>();
            var row = Connection.LoadSingle<UserSettings>();
            Assert.IsNotNull(row);
        }
    }
}
