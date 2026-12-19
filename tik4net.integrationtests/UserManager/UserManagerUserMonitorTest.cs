// generated 5.1 (entity-generator skill): /user-manager/user/monitor read for a throwaway user, through TikLink.
using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerUserMonitorTest : TestBase
    {
        [TestMethod]
        public void MonitorOfANewUserReadsNothingUsed()
        {
            EnsureCommandAvailable("/user-manager/user");
            EnsureRouterOsHas<UserManagerUserMonitor>();
            string marker = Guid.NewGuid().ToString();
            var user = new UserManagerUser { Name = "t4ntest-" + marker.Substring(0, 8), Password = "x", Comment = marker };
            SaveTracked(user);
            try
            {
                var used = Connection.Link.UserManager.User.Monitor.Execute(user);
                Assert.AreEqual(0L, used.TotalDownload.Value);
                Assert.AreEqual(0L, used.TotalUpload.Value);
                Assert.AreEqual(0, used.ActiveSessions.Value);
                Assert.AreEqual(TimeSpan.Zero, used.TotalUptime.Value?.Value);
            }
            finally
            {
                try { Connection.Delete(user); }
                catch { /* best-effort cleanup */ }
            }
        }

        [TestMethod]
        public void MonitorOfARemovedUserThrows()
        {
            EnsureCommandAvailable("/user-manager/user");
            EnsureRouterOsHas<UserManagerUserMonitor>();
            string marker = Guid.NewGuid().ToString();
            var user = new UserManagerUser { Name = "t4ntest-" + marker.Substring(0, 8), Password = "x", Comment = marker };
            SaveTracked(user);
            Connection.Delete(user);

            // The API traps "no such item"; every transport must refuse rather than answer with an empty reading.
            try
            {
                var used = Connection.GetUserManagerUserMonitorSnapshot(user);
                Assert.Fail("a monitor of a removed user read: " + used);
            }
            catch (TikCommandTrapException) { }
        }
    }
}
