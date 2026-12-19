using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Link;
using tik4net.Objects;
using tik4net.Objects.UserManager;

namespace tik4net.integrationtests
{
    /// <summary>
    /// The wiki's 'User Manager with TikLink' page, run: a limitation, a profile carrying it, a user and the user's profile,
    /// through <c>connection.Link.UserManager</c>, read back and removed. It leaves the server's settings alone.
    /// </summary>
    [TestClass]
    [TestCategory(TestCategories.AnyRouter)]
    public class UserManagerScenarioTest : TestBase
    {
        [TestMethod]
        public void APlanGivenToAUserReadsBackThroughTheTree()
        {
            EnsureCommandAvailable("/user-manager/user-profile");
            EnsureRouterOsHas<UserManagerUserProfile>();

            string tag = "t4ntest-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var um = Connection.Link.UserManager;
            var limitation = new UserManagerLimitation
            {
                Name = tag + "-lim",
                RateLimitRx = TikDataRate.Parse("10M"),
                RateLimitTx = TikDataRate.Parse("20M"),
                TransferLimit = 50L * 1000 * 1000 * 1000,
            };
            var profile = new UserManagerProfile { Name = tag + "-prof", Validity = TikDuration.Parse("30d"), StartsWhen = UserManagerProfile.StartsWhenType.FirstAuth };
            var link = new UserManagerProfileLimitation { Profile = tag + "-prof", Limitation = tag + "-lim" };
            var user = new UserManagerUser { Name = tag, Password = "t4ntest", SharedUsers = "1" };
            var plan = new UserManagerUserProfile { User = tag, Profile = tag + "-prof" };
            try
            {
                um.Limitation.Save(limitation);
                um.Profile.Save(profile);
                um.ProfileLimitation.Save(link);
                um.User.Save(user);
                um.UserProfile.Save(plan);

                var readLimitation = um.Limitation.LoadSingle(l => l.Name == tag + "-lim");
                Assert.AreEqual(10_000_000L, readLimitation.RateLimitRx.Value?.Value);
                Assert.AreEqual(50L * 1000 * 1000 * 1000, readLimitation.TransferLimit.Value);
                Assert.AreEqual(TimeSpan.FromDays(30), um.Profile.LoadSingle(p => p.Name == tag + "-prof").Validity.Value?.Value);
                Assert.AreEqual(tag + "-lim", um.ProfileLimitation.LoadList(x => x.Profile == tag + "-prof").Single().Limitation.Value);
                var readPlan = um.UserProfile.LoadList(p => p.User == tag).Single();
                Assert.AreEqual(tag + "-prof", readPlan.Profile.Value);
                Assert.IsFalse(string.IsNullOrEmpty(readPlan.State.Value), "the router says in which state the plan is");
            }
            finally
            {
                foreach (Action cleanup in new Action[]
                {
                    () => { if (plan.Id != null) um.UserProfile.Delete(plan); },
                    () => { if (user.Id != null) um.User.Delete(user); },
                    () => { if (link.Id != null) um.ProfileLimitation.Delete(link); },
                    () => { if (profile.Id != null) um.Profile.Delete(profile); },
                    () => { if (limitation.Id != null) um.Limitation.Delete(limitation); },
                })
                {
                    try { cleanup(); }
                    catch { /* best-effort cleanup */ }
                }
            }
        }
    }
}
