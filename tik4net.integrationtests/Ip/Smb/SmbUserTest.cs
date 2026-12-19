// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/smb/users.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip.Smb;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class SmbUserTest : TestBase
    {
        [TestMethod]
        public void ListSmbUsersWillNotFail()
        {
            EnsureCommandAvailable("/ip/smb/users");
            EnsureRouterOsHas<SmbUser>();
            var list = Connection.LoadAll<SmbUser>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddSmbUserWillNotFail()
        {
            EnsureCommandAvailable("/ip/smb/users");
            EnsureRouterOsHas<SmbUser>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new SmbUser
            {
                Name = name,
                Password = "t4ntest",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<SmbUser>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(marker, loaded.Comment.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
