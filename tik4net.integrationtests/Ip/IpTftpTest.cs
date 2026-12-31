// generated 5.1 (entity-generator skill): the List / Add round trip of /ip/tftp.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class IpTftpTest : TestBase
    {
        [TestMethod]
        public void ListIpTftpsWillNotFail()
        {
            EnsureCommandAvailable("/ip/tftp");
            EnsureRouterOsHas<IpTftp>();
            var list = Connection.LoadAll<IpTftp>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpTftpWillNotFail()
        {
            EnsureCommandAvailable("/ip/tftp");
            EnsureRouterOsHas<IpTftp>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new IpTftp
            {
                ReqFilename = "t4ntest.*",
                RealFilename = "t4ntest.bin",
                Disabled = true,
                Comment = marker,
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<IpTftp>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(marker, loaded.Comment.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }

        [TestMethod]
        public void ReadingWindowSize_IsWrittenAndReadAsItsWord()
        {
            EnsureCommandAvailable("/ip/tftp");
            EnsureRouterOsHas<IpTftp>();
            EnsureMinRouterOsVersion(7, "reading-window-size");
            var row = new IpTftp
            {
                ReqFilename = "t4nwindow.*",
                RealFilename = "t4nwindow.bin",
                Disabled = true,
                ReadingWindowSize = "pipelining",
            };
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<IpTftp>(row.Id);
                Assert.AreEqual("pipelining", loaded.ReadingWindowSize.Value);

                loaded.ReadingWindowSize = "none";
                Connection.Save(loaded);
                Assert.AreEqual("none", Connection.LoadById<IpTftp>(row.Id).ReadingWindowSize.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
