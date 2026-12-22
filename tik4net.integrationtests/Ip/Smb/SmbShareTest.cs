// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/smb/shares.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip.Smb;
using tik4net.Objects.TikSystem;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class SmbShareTest : TestBase
    {
        [TestMethod]
        public void ListSmbSharesWillNotFail()
        {
            EnsureCommandAvailable("/ip/smb/shares");
            EnsureRouterOsHas<SmbShare>();
            var list = Connection.LoadAll<SmbShare>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddSmbShareWillNotFail()
        {
            EnsureCommandAvailable("/ip/smb/shares");
            EnsureRouterOsHas<SmbShare>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new SmbShare
            {
                Name = name,
                Directory = name,
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<SmbShare>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(marker, loaded.Comment.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
                // RouterOS 6.49 creates the share's directory and leaves it behind when the share is removed (22 of
                // them on CHR2 by 2026-12-22); the name is this test's own, so the directory is too.
                foreach (var directory in Connection.LoadAll<File>().Where(f => f.Name.Value == name))
                    Connection.Delete(directory);
            }
        }
    }
}
