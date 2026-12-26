using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;
using tik4net.Objects.Ip.Ipsec;

namespace tik4net.integrationtests
{
    [TestClass]
    public class IpsecProfileTest : TestBase
    {
        [TestMethod]
        public void ListIpsecProfilesWillNotFail()
        {
            EnsureCommandAvailable("/ip/ipsec/profile");
            var list = Connection.LoadAll<IpsecProfile>();
            Assert.IsNotNull(list);
        }

        [TestMethod]
        public void AddIpsecProfileWillNotFail()
        {
            EnsureCommandAvailable("/ip/ipsec/profile");
            // Use a short alphanumeric marker; RouterOS profile names are plain identifiers.
            string marker = "t4n" + Guid.NewGuid().ToString("N").Substring(0, 12);
            var profile = new IpsecProfile
            {
                Name = marker,
            };
            SaveTracked(profile);

            var loaded = Connection.LoadById<IpsecProfile>(profile.Id);
            Assert.IsNotNull(loaded);
            Assert.AreEqual(marker, loaded.Name);

            Connection.Delete(loaded);
        }

        [TestMethod]
        public void DpdInterval_IsWrittenAndReadBack()
        {
            EnsureCommandAvailable("/ip/ipsec/profile");
            var profile = SaveTracked(new IpsecProfile
            {
                Name = "t4n" + Guid.NewGuid().ToString("N").Substring(0, 12),
                DpdInterval = TikDuration.Parse("8s"),
            });
            Assert.AreEqual(TikDuration.Parse("8s"), Connection.LoadById<IpsecProfile>(profile.Id).DpdInterval.Value, "add");

            profile.DpdInterval = TikDuration.Parse("2m");
            Connection.Save(profile);
            Assert.AreEqual(TikDuration.Parse("2m"), Connection.LoadById<IpsecProfile>(profile.Id).DpdInterval.Value, "set 2m");

            profile.DpdInterval = TikField<TikDuration?>.FromWire("disable-dpd");
            Connection.Save(profile);
            Assert.AreEqual("disable-dpd", Connection.LoadById<IpsecProfile>(profile.Id).DpdInterval.RawValue, "set disable-dpd");

            profile.DpdInterval = TikDuration.Parse("15s");
            Connection.Save(profile);
            Assert.AreEqual(TikDuration.Parse("15s"), Connection.LoadById<IpsecProfile>(profile.Id).DpdInterval.Value, "set 15s");
            Connection.Delete(profile);
        }

        [TestMethod]
        public void EveryPpkValue_IsWrittenAndReadBack()
        {
            EnsureCommandAvailable("/ip/ipsec/profile");
            EnsureMinRouterOsVersion(7, "ppk");
            var profile = SaveTracked(new IpsecProfile { Name = "t4n" + Guid.NewGuid().ToString("N").Substring(0, 12), Ppk = IpsecProfile.PpkType.Psk });
            Assert.AreEqual(IpsecProfile.PpkType.Psk, Connection.LoadById<IpsecProfile>(profile.Id).Ppk.Value, "add");

            foreach (var ppk in new[] { IpsecProfile.PpkType.Qkd, IpsecProfile.PpkType.PskIkeInitial, IpsecProfile.PpkType.No })
            {
                profile.Ppk = ppk;
                Connection.Save(profile);
                Assert.AreEqual(ppk, Connection.LoadById<IpsecProfile>(profile.Id).Ppk.Value, "set");
            }
            Connection.Delete(profile);
        }
    }
}
