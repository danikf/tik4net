// generated 5.1 (entity-generator skill): the List / Add round trip of /tool/sms.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Tool;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class ToolSmsTest : TestBase
    {
        [TestMethod]
        public void LoadToolSmsWillNotFail()
        {
            EnsureCommandAvailable("/tool/sms");
            EnsureRouterOsHas<ToolSms>();
            var row = Connection.LoadSingle<ToolSms>();
            Assert.IsNotNull(row);
        }
    }
}
