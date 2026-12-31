// generated 5.1 (entity-generator skill): the List / Add round trip of /disk.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class DiskTest : TestBase
    {
        [TestMethod]
        public void ListDisksWillNotFail()
        {
            EnsureCommandAvailable("/disk");
            EnsureRouterOsHas<Disk>();
            var list = Connection.LoadAll<Disk>();
            Assert.IsNotNull(list);
        }

        // A RAM disk is the one kind any router can make without hardware. Its row carries the fields the disk window does not
        // draw, and leaves out the ones its state gives no value (7.25.3).
        [TestMethod]
        public void ARamDisk_ReadsTheSameOverEveryTransport()
        {
            EnsureCommandAvailable("/disk");
            EnsureMinRouterOsVersion(7, "/disk add");
            string slot = "t4n" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var row = new Disk { Type = "ramdisk", RamdiskSize = 8388608, Slot = slot };
            try { SaveTracked(row); }
            catch (TikCommandTrapException ex) when (ex.Message.Contains("type"))
            {
                Assert.Inconclusive("this router has no RAM disks: " + ex.Message);   // without the rose-storage package
            }
            try
            {
                var loaded = Connection.LoadById<Disk>(row.Id);
                Assert.AreEqual(slot, loaded.Slot.Value);
                Assert.AreEqual(8388608, loaded.RamdiskSize.Value);
                Assert.AreEqual(512, loaded.SectorSize.Value);
                Assert.AreEqual("", loaded.Parent.Value);
                Assert.AreEqual("", loaded.SlotDefault.Value);
                Assert.AreEqual("-", loaded.Fs.Value);
                Assert.IsFalse(loaded.State.IsPresent, "state");
                Assert.IsFalse(loaded.SmbServerUser.IsPresent, "smb-server-user while smb-sharing is off");
                Assert.IsFalse(loaded.RaidRole.IsPresent, "raid-role outside a RAID");
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
