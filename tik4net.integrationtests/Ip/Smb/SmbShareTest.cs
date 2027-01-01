// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/smb/shares.
using System;
using System.Linq;
using System.Threading;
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
                RemoveDirectory(name);
            }
        }

        /// <summary>
        /// RouterOS 6.49 creates the share's directory and leaves it behind when the share is removed; the name is the
        /// test's own, so the directory is too. Over the API whatever the leg: a terminal session does not list a
        /// directory for up to a second after it was created. Done once the directory has stayed away for a second,
        /// because parallel legs change the list and RouterOS reuses a deleted file's id.
        /// </summary>
        private static void RemoveDirectory(string name)
        {
            using (var api = LabSetup(TikConnectionType.Api).Create(TikConnectionType.Api))
            {
                var deadline = DateTime.UtcNow.AddSeconds(10);
                var absentSince = DateTime.UtcNow;
                while (DateTime.UtcNow - absentSince < TimeSpan.FromSeconds(1))
                {
                    var directories = api.LoadAll<File>().Where(f => f.Name.Value == name).ToList();
                    foreach (var directory in directories)
                    {
                        try { api.Delete(directory); }
                        catch (TikCommandException) { /* gone, or its id moved on: the next read says */ }
                    }
                    if (directories.Count > 0)
                        absentSince = DateTime.UtcNow;
                    Assert.IsTrue(DateTime.UtcNow < deadline, "the share's directory is still on the router: " + name);
                    Thread.Sleep(100);
                }
            }
        }
    }
}
