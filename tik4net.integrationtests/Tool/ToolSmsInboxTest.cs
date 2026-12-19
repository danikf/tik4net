// generated 5.1 (entity-generator skill): the List / Add round trip of /tool/sms/inbox.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Tool;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class ToolSmsInboxTest : TestBase
    {
        [TestMethod]
        public void ListToolSmsInboxesWillNotFail()
        {
            EnsureCommandAvailable("/tool/sms/inbox");
            EnsureRouterOsHas<ToolSmsInbox>();
            var list = Connection.LoadAll<ToolSmsInbox>();
            Assert.IsNotNull(list);
        }
    }
}
