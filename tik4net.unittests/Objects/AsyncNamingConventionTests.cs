using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.unittests.Objects
{
    /// <summary>
    /// Keeps the <c>Async</c> suffix meaning one thing in the O/R mapper's public surface: the method
    /// returns something you can <c>await</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It did not. <c>LoadAsync</c> and <c>LoadListenAsync</c> started a command on a background thread and
    /// handed back a running <see cref="ITikCommand"/> (or nothing at all) — while
    /// <c>TikConnectionAsyncExtensions</c> offered <c>LoadListAsync</c>, <c>LoadAllAsync</c> and
    /// <c>SaveAsync</c>, which return <see cref="Task"/>. Both are extension methods on
    /// <see cref="ITikConnection"/> in the same namespace, so they merge into one completion list and a
    /// caller typing <c>connection.Load</c> got both spellings with nothing to separate them. The wiki had
    /// to carry a "not part of this family despite the name" warning on two pages, which is the tell that
    /// the name was doing the damage.
    /// </para>
    /// <para>
    /// 4.x renamed the pair <c>LoadWithCallback</c> / <c>LoadListenWithCallback</c>; since 5.0 they return the
    /// <see cref="Task"/> that ends with the load and are <c>LoadWithCallbackAsync</c> /
    /// <c>LoadListenWithCallbackAsync</c>, which the suffix now describes truthfully. Both earlier spellings survive as
    /// error-level <see cref="ObsoleteAttribute"/> redirects, which this test allows and no others — a new
    /// non-awaitable <c>…Async</c> fails.
    /// </para>
    /// </remarks>
    [TestClass]
    public class AsyncNamingConventionTests
    {
        private static IEnumerable<MethodInfo> PublicMapperMethods()
            => typeof(tik4net.Objects.TikConnectionExtensions).Assembly
                .GetTypes()
                .Where(t => t.IsPublic && t.IsAbstract && t.IsSealed)   // static classes
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly));

        private static bool IsAwaitable(Type t)
            => typeof(Task).IsAssignableFrom(t)
               || t.Name == "ValueTask" || (t.IsGenericType && t.Name.StartsWith("ValueTask", StringComparison.Ordinal))
               || t.Name.StartsWith("IAsyncEnumerable", StringComparison.Ordinal);

        [TestMethod]
        public void AMethodNamedAsyncReturnsSomethingAwaitable()
        {
            var offenders = PublicMapperMethods()
                .Where(m => m.Name.EndsWith("Async", StringComparison.Ordinal))
                .Where(m => !IsAwaitable(m.ReturnType))
                // The two deprecated forwarders, kept so existing code compiles. They carry [Obsolete]
                // naming their replacement, so nobody reaches them without being told.
                .Where(m => m.GetCustomAttribute<ObsoleteAttribute>() == null)
                .Select(m => $"{m.DeclaringType!.Name}.{m.Name} returns {m.ReturnType.Name}")
                .Distinct()
                .OrderBy(s => s)
                .ToList();

            Assert.AreEqual(0, offenders.Count,
                "these are named '…Async' but cannot be awaited, so they sort next to the Task-based methods "
                + "in IntelliSense and read as if 'await' would work. Name a callback/handle-returning method "
                + "for what it does (…WithCallback):" + Environment.NewLine
                + string.Join(Environment.NewLine, offenders));
        }

        [TestMethod]
        public void TheDeprecatedCallbackNamesStillExistAndPointSomewhere()
        {
            // The rename is only safe while the old spelling keeps compiling. If these disappear, that was a
            // breaking change and belongs in a major version with a note in the wiki's History page.
            var deprecated = PublicMapperMethods()
                .Where(m => m.GetCustomAttribute<ObsoleteAttribute>() != null)
                .Where(m => m.Name == "LoadAsync" || m.Name == "LoadListenAsync")
                .ToList();

            Assert.AreEqual(4, deprecated.Count,
                "expected the four forwarders (LoadAsync/LoadListenAsync on ITikConnection and ITikCommand)");

            foreach (var m in deprecated)
                StringAssert.Contains(m.GetCustomAttribute<ObsoleteAttribute>()!.Message!, "WithCallback",
                    $"{m.Name}'s obsolete message should name its replacement");
        }

        [TestMethod]
        public void TheCallbackLoadsAreReachableUnderTheirNewNames()
        {
            foreach (string name in new[] { "LoadWithCallbackAsync", "LoadListenWithCallbackAsync" })
            {
                var found = PublicMapperMethods().Where(m => m.Name == name).ToList();
                CollectionAssert.AreEquivalent(new[] { typeof(ITikConnection), typeof(ITikCommand) },
                    found.Select(m => m.GetParameters()[0].ParameterType).Distinct().ToList(),
                    $"{name} should exist on both ITikConnection and ITikCommand");
                Assert.IsTrue(found.All(m => m.GetCustomAttribute<ObsoleteAttribute>() == null),
                    $"{name} is the replacement and must not itself be obsolete");
                Assert.IsTrue(found.All(m => typeof(Task).IsAssignableFrom(m.ReturnType)), $"{name} returns a Task");
            }
        }

        [TestMethod]
        public void The4xCallbackNamesAreErrorsThatNameTheirReplacement()
        {
            var old = PublicMapperMethods().Where(m => m.Name == "LoadWithCallback" || m.Name == "LoadListenWithCallback").ToList();
            Assert.AreEqual(5, old.Count, "the 4.x shapes: two LoadWithCallback and one LoadListenWithCallback on "
                + "ITikConnection, one of each on ITikCommand");
            foreach (var m in old)
            {
                var obsolete = m.GetCustomAttribute<ObsoleteAttribute>();
                Assert.IsTrue(obsolete != null && obsolete.IsError, m.Name + " must be an error-level redirect");
                StringAssert.Contains(obsolete!.Message!, m.Name + "Async");
            }
        }
    }
}
