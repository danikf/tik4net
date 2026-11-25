#nullable enable
using System;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace tik4net.unittests.Connection
{
    /// <summary>
    /// <c>connection.ExecuteNonQuery(text)</c> / <c>ExecuteScalar(text)</c> reflect on nothing, so a trimmed or AOT
    /// caller must not be warned for them. They lived in the mapper's <c>TikConnectionExtensions</c>, whose class-level
    /// <c>[RequiresUnreferencedCode]</c> / <c>[RequiresDynamicCode]</c> cover every member:
    /// a raw command drew IL2026 and IL3050. They are in tik4net.dll now, with no such attribute on them or their class.
    /// </summary>
    [TestClass]
    public class ConnectionCommandExtensionsTrimmingTests
    {
        [DataTestMethod]
        [DataRow(nameof(TikConnectionCommandExtensions.ExecuteNonQuery))]
        [DataRow(nameof(TikConnectionCommandExtensions.ExecuteScalar))]
        public void TheRawHelpers_CarryNoTrimmingRequirement(string name)
        {
            MethodInfo method = typeof(TikConnectionCommandExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == name && m.GetParameters().FirstOrDefault()?.ParameterType == typeof(ITikConnection));

            foreach (MemberInfo member in new MemberInfo[] { method, method.DeclaringType! })
            {
                // By name: net48 has neither attribute, and the netstandard2.0 build carries its own internal copies.
                string[] requirements = member.GetCustomAttributes(inherit: false).Select(a => a.GetType().Name)
                    .Where(n => n == "RequiresUnreferencedCodeAttribute" || n == "RequiresDynamicCodeAttribute").ToArray();
                Assert.AreEqual(0, requirements.Length, member.Name + ": " + string.Join(", ", requirements));
            }
            Assert.AreEqual(typeof(ITikConnection).Assembly, method.DeclaringType!.Assembly,
                "In tik4net.dll, the trim- and AOT-safe assembly, not the mapper's.");
        }
    }
}
