// generated 5.1 (entity-generator skill): the List / Add round trip of /interface/macsec/profile.
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Interface;

namespace tik4net.integrationtests
{
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class InterfaceMacsecProfileTest : TestBase
    {
        [TestMethod]
        public void ListInterfaceMacsecProfilesWillNotFail()
        {
            EnsureCommandAvailable("/interface/macsec/profile");
            EnsureRouterOsHas<InterfaceMacsecProfile>();
            var list = Connection.LoadAll<InterfaceMacsecProfile>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddInterfaceMacsecProfileWillNotFail()
        {
            EnsureCommandAvailable("/interface/macsec/profile");
            EnsureRouterOsHas<InterfaceMacsecProfile>();
            string marker = Guid.NewGuid().ToString();
            string name = "t4ntest-" + marker.Substring(0, 8);
            var row = new InterfaceMacsecProfile
            {
                Name = name,
            };
            if (TikRouterOsRange.Has<InterfaceMacsecProfile>(GetMikrotikVersion(), nameof(InterfaceMacsecProfile.Ciphers)))
                row.Ciphers = InterfaceMacsecProfile.CiphersType.AesGcm128;
            SaveTracked(row);
            try
            {
                var loaded = Connection.LoadById<InterfaceMacsecProfile>(row.Id);
                Assert.IsNotNull(loaded);
                Assert.AreEqual(name, loaded.Name.Value);
            }
            finally
            {
                try { Connection.Delete(row); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
