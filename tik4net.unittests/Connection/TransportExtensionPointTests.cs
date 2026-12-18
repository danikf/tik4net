using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Connection;
using tik4net.Objects;

namespace tik4net.unittests.Connection
{
    /// <summary>
    /// Pins that a transport can be written from <b>outside</b> this assembly — that
    /// <see cref="TikCommandConnectionBase"/> is public in substance and not only in name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It was public in name only. The class was <c>public abstract</c> while <c>RunPrint</c>,
    /// <c>RunAdd</c> and <c>RunNonQuery</c> were <c>internal abstract</c>, and a public abstract class with
    /// internal abstract members cannot be derived anywhere else — the compiler has no way to let a
    /// subclass satisfy a member it cannot see. <c>tik4net.ssh</c> only worked because it is one of four
    /// <c>InternalsVisibleTo</c> friends. The types said "extend me" and the accessibility said no, and
    /// nothing announced that except a confusing compiler error for whoever tried.
    /// </para>
    /// <para>
    /// This test cannot literally compile a foreign transport — the unit-test project is itself a friend
    /// assembly, so it sees everything either way, and a test that derived a transport here would pass just
    /// as happily with the hooks internal again. It checks the accessibility itself instead, which is the
    /// property that actually decides the question.
    /// </para>
    /// </remarks>
    [TestClass]
    public class TransportExtensionPointTests
    {
        private static readonly string[] RequiredHooks =
            { "RunPrint", "RunAdd", "RunNonQuery", "RunRawText" };

        private static readonly string[] OptionalAsyncHooks =
            { "RunPrintAsync", "RunAddAsync", "RunNonQueryAsync", "RunRawTextAsync" };

        private static MethodInfo Hook(string name)
        {
            var m = typeof(TikCommandConnectionBase).GetMethod(name,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
            Assert.IsNotNull(m, $"{name} is missing from TikCommandConnectionBase");
            return m!;
        }

        [TestMethod]
        public void TheTransportHooksAreReachableBySubclassesOutsideThisAssembly()
        {
            var wrong = new List<string>();

            foreach (string name in RequiredHooks.Concat(OptionalAsyncHooks))
            {
                var m = Hook(name);
                // IsFamily = protected; IsFamilyOrAssembly = protected internal — both are reachable from a
                // foreign subclass. IsAssembly (internal) is not, and is the state being guarded against.
                if (!(m.IsFamily || m.IsFamilyOrAssembly))
                    wrong.Add($"{name} is {(m.IsAssembly ? "internal" : "not protected")} — a transport in "
                              + "another assembly cannot implement it");
            }

            Assert.AreEqual(0, wrong.Count,
                "TikCommandConnectionBase is public, so its hooks must be protected or the class cannot be "
                + "derived outside tik4net:" + Environment.NewLine + string.Join(Environment.NewLine, wrong));
        }

        [TestMethod]
        public void TheTypesThoseHooksSpeakInArePublic()
        {
            // A protected hook whose parameter or return type is internal is still underivable outside, and
            // fails in a much more confusing way. These two are the whole vocabulary of the extension point.
            foreach (var t in new[] { typeof(TikCommandDescriptor), typeof(TikRecordSentence) })
                Assert.IsTrue(t.IsPublic, $"{t.Name} appears in the hook signatures and must be public");

            Assert.IsTrue(typeof(TikCommandDescriptor).GetConstructors().Any(c => c.IsPublic),
                "a transport receives descriptors, but the tests and any consumer also need to construct one");
            Assert.IsTrue(typeof(TikRecordSentence).GetConstructors().Any(c => c.IsPublic),
                "RunPrint returns these, so a foreign transport must be able to construct them");
        }

        [TestMethod]
        public void TheRequiredHooksAreAbstractAndTheAsyncOnesAreNot()
        {
            // The split is the contract: three hooks every transport must answer, four it may. The async
            // defaults throw rather than wrapping the sync hook in Task.Run, so a transport that cannot
            // await its I/O declines AsyncCommands instead of pretending.
            foreach (string name in new[] { "RunPrint", "RunAdd", "RunNonQuery" })
                Assert.IsTrue(Hook(name).IsAbstract, $"{name} should be abstract — every transport needs it");

            foreach (string name in OptionalAsyncHooks.Concat(new[] { "RunRawText" }))
                Assert.IsFalse(Hook(name).IsAbstract,
                    $"{name} should be virtual with a throwing default, not abstract — it is optional");
        }

        [TestMethod]
        public void TheInternalDispatchShimsStayInternal()
        {
            // The shims exist only so TikGenericCommand can reach the protected hooks from another class.
            // They are not part of the extension point and must not drift into the public surface.
            foreach (string name in RequiredHooks.Concat(OptionalAsyncHooks))
            {
                var shim = typeof(TikCommandConnectionBase).GetMethod("Invoke" + name,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);

                Assert.IsNotNull(shim, $"Invoke{name} is missing — every hook needs its dispatch shim");
                Assert.IsTrue(shim!.IsAssembly, $"Invoke{name} must stay internal");
            }
        }

        /// <summary>
        /// Every transport, the binary API included, sits on <see cref="TikConnectionBase"/>: one copy of the open
        /// state, timeouts, encoding and row trace rather than one per protocol family.
        /// </summary>
        [TestMethod]
        public void EveryTransportDerivesFromTheSharedBase()
        {
            tik4net.Ssh.Tik4NetSsh.Register();
            var stray = new List<string>();
            foreach (TikConnectionType type in Enum.GetValues(typeof(TikConnectionType)))
            {
                using (var connection = TikConnectionRegistry.Create(type))
                    if (!(connection is TikConnectionBase))
                        stray.Add(type + " (" + connection.GetType().Name + ")");
            }
            Assert.AreEqual(0, stray.Count, "not on TikConnectionBase: " + string.Join(", ", stray));
        }

        /// <summary>
        /// A foreign transport derives from <see cref="TikCommandConnectionBase"/>, never straight from
        /// <see cref="TikConnectionBase"/> — that one has no command model, and its constructor says so.
        /// </summary>
        [TestMethod]
        public void TheSharedBaseCannotBeDerivedOutsideThisAssembly()
        {
            var constructors = typeof(TikConnectionBase).GetConstructors(
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsTrue(constructors.Length > 0);
            foreach (var ctor in constructors)
                Assert.IsTrue(ctor.IsFamilyAndAssembly, "TikConnectionBase's constructor must be 'private protected'");
        }

        /// <summary>
        /// The CLI family is tik4net's own: a transport written elsewhere derives from TikCommandConnectionBase. Its
        /// members are reachable from friend assemblies (tik4net.ssh, the tests) and from nothing else.
        /// </summary>
        [TestMethod]
        public void TheCliBaseCannotBeDerivedOutsideThisAssembly()
        {
            var type = typeof(tik4net.Cli.CliConnectionBase);
            foreach (var ctor in type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                Assert.IsTrue(ctor.IsFamilyAndAssembly, "CliConnectionBase's constructor must be 'private protected'");

            // Overrides of TikCommandConnectionBase's hooks stay protected: that accessibility is the base's, not ours.
            var leaked = type.GetMembers(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Select(m => (m.Name, Method: m as MethodBase ?? (m as PropertyInfo)?.GetGetMethod(true)))
                .Where(x => x.Method != null && (x.Method.IsFamily || x.Method.IsFamilyOrAssembly)
                            && !(x.Method is MethodInfo mi && mi.GetBaseDefinition().DeclaringType != type))
                .Select(x => x.Name)
                .ToList();
            Assert.AreEqual(0, leaked.Count, "protected on CliConnectionBase: " + string.Join(", ", leaked));
        }

        /// <summary>
        /// The parameterless <c>Open</c> pair is optional for a foreign transport: it has no default port, so the base's
        /// default throws and names the override to write. (It was abstract: every transport had to write it.)
        /// </summary>
        [TestMethod]
        public void TheParameterlessOpenIsOptional_AndWithoutAPortItSaysWhatToOverride()
        {
            foreach (var open in typeof(TikConnectionBase).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                         .Where(m => (m.Name == "OpenInternal" || m.Name == "OpenInternalAsync") && m.GetParameters().All(p => p.ParameterType != typeof(int))))
                Assert.IsTrue(open.IsVirtual && !open.IsAbstract, open + " should be virtual with a default, not abstract");
            // The public Open reads the password's prefix for every transport; a transport overrides OpenInternal.
            foreach (var open in typeof(TikConnectionBase).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                         .Where(m => m.Name == "Open" || m.Name == "OpenAsync"))
                Assert.IsFalse(open.IsVirtual && !open.IsFinal, open + " should not be overridable");

            using (var foreign = new PortlessTransport())
            {
                var ex = Assert.ThrowsException<NotSupportedException>(() => foreign.Open("192.0.2.1", "u", "p"));
                StringAssert.Contains(ex.Message, "OpenInternal(host, user, password)");
                Assert.ThrowsException<NotSupportedException>(() => foreign.OpenAsync("192.0.2.1", "u", "p").GetAwaiter().GetResult());
            }
        }

        /// <summary>
        /// A transport returns rows and the base keeps only the fields the command's <c>.proplist</c> lists, so a foreign
        /// transport that cannot project (or ignores <c>.proplist</c>) hands a caller what the binary API would.
        /// </summary>
        [TestMethod]
        public void TheBaseTrimsAForeignTransportsRowsToTheProplist()
        {
            using (var foreign = new PortlessTransport())
            {
                foreign.Open("192.0.2.1", 0, "u", "p");
                var rows = foreign.CreateCommand("/ip/address/print").ExecuteList("address").ToList();
                Assert.AreEqual(1, rows.Count);
                CollectionAssert.AreEquivalent(new[] { "address" }, rows[0].Words.Keys.ToArray(),
                    "the transport returned .id, address and comment; only address was asked for");

                var all = foreign.CreateCommand("/ip/address/print").ExecuteList().Single();
                Assert.AreEqual(3, all.Words.Count, "without .proplist every field stays");
            }
        }

        /// <summary>
        /// What the mapper tells tik4net's own transports about an entity (the CLI's stats merge, <c>:serialize</c>,
        /// flags and <c>show-sensitive</c>; WinBox native's labels) travels beside the parameters. A transport written
        /// outside tik4net forwards what it is handed, so <c>RunPrint</c>, <c>RunPrintAsync</c> and the until-done read
        /// must hand it the command's words and nothing else.
        /// </summary>
        [TestMethod]
        public void AForeignTransportIsHandedOnlyTheCommandsWords()
        {
            using (var foreign = new RecordingTransport())
            {
                foreign.Open("192.0.2.1", 0, "u", "p");
                foreign.LoadAll<tik4net.Objects.TikSystem.SystemScript>();
                foreign.LoadAll<tik4net.Objects.Ip.Firewall.FirewallFilter>();
                foreign.LoadAll<tik4net.Objects.Ppp.PppSecret>();
                foreign.LoadAll<tik4net.Objects.Ip.IpAddress>();
                foreign.LoadAllAsync<tik4net.Objects.Ip.Firewall.FirewallFilter>().GetAwaiter().GetResult();
                foreign.CreateCommand("/interface/print")
                    .WithHints(TikEntityMetadataCache.GetMetadata<tik4net.Objects.Interface.Interface>().ReadHints)
                    .ExecuteListUntilDone(TimeSpan.FromSeconds(1)).ToList();

                Assert.AreEqual(6, foreign.Seen.Count, "every read reached the transport");
                var markers = foreign.Seen
                    .SelectMany(d => d.Parameters.Where(p => p.Name.StartsWith(".cli-", StringComparison.Ordinal)
                                                         || p.Name.StartsWith(".winbox-", StringComparison.Ordinal))
                        .Select(p => d.CommandText + " " + p.Name))
                    .ToList();
                Assert.AreEqual(0, markers.Count, "client markers reached a foreign transport: " + string.Join(", ", markers));
                CollectionAssert.AreEqual(new string[0], foreign.Seen[1].Parameters.Select(p => p.Name).ToArray(),
                    "FirewallFilter's load carries no word: its stats merge and flags are hints, not parameters");
            }
        }

        // Records what each read is handed and answers with no rows.
        private sealed class RecordingTransport : TikCommandConnectionBase
        {
            public List<TikCommandDescriptor> Seen { get; } = new List<TikCommandDescriptor>();
            public override TikConnectionCapability Capabilities
                => TikConnectionCapability.Crud | TikConnectionCapability.AsyncCommands;
            protected override void OpenInternal(string host, int port, string user, string password) => SetOpened();
            protected override System.Threading.Tasks.Task OpenInternalAsync(string host, int port, string user, string password,
                System.Threading.CancellationToken cancellationToken = default)
            {
                SetOpened();
                return System.Threading.Tasks.Task.CompletedTask;
            }
            protected override void CloseInternal() => SetClosed();
            protected override IList<TikRecordSentence> RunPrint(TikCommandDescriptor descriptor)
            {
                Seen.Add(descriptor);
                return new List<TikRecordSentence>();
            }
            protected override System.Threading.Tasks.Task<IList<TikRecordSentence>> RunPrintAsync(
                TikCommandDescriptor descriptor, System.Threading.CancellationToken cancellationToken)
                => System.Threading.Tasks.Task.FromResult(RunPrint(descriptor));
            protected override string RunAdd(TikCommandDescriptor descriptor) => "*1";
            protected override void RunNonQuery(TikCommandDescriptor descriptor) { }
        }

        // A foreign transport that writes only what is abstract: no parameterless Open.
        private sealed class PortlessTransport : TikCommandConnectionBase
        {
            protected override void OpenInternal(string host, int port, string user, string password) => SetOpened();
            protected override System.Threading.Tasks.Task OpenInternalAsync(string host, int port, string user, string password,
                System.Threading.CancellationToken cancellationToken = default)
            {
                SetOpened();
                return System.Threading.Tasks.Task.CompletedTask;
            }
            protected override void CloseInternal() => SetClosed();
            // Ignores .proplist: every row carries every field.
            protected override IList<TikRecordSentence> RunPrint(TikCommandDescriptor descriptor)
                => new List<TikRecordSentence>
                {
                    new TikRecordSentence(new Dictionary<string, string>
                    {
                        [".id"] = "*1", ["address"] = "192.0.2.1/24", ["comment"] = "lab",
                    }),
                };
            protected override string RunAdd(TikCommandDescriptor descriptor) => "*1";
            protected override void RunNonQuery(TikCommandDescriptor descriptor) { }
        }

        /// <summary>
        /// The lock the extension point offers is the protected <c>CommandLock</c> property, which a foreign transport
        /// reaches; it was a <c>_cmdLock</c> field, a name that reads as private.
        /// </summary>
        [TestMethod]
        public void TheOfferedLockIsTheProtectedCommandLockProperty()
        {
            var getter = typeof(TikCommandConnectionBase).GetProperty("CommandLock", BindingFlags.Instance | BindingFlags.NonPublic)?.GetGetMethod(true);
            Assert.IsNotNull(getter, "CommandLock is missing");
            Assert.IsTrue(getter!.IsFamily, "CommandLock must be protected: Writing-your-own-transport tells a transport to use it");
            Assert.AreEqual(typeof(System.Threading.SemaphoreSlim), getter.ReturnType);
            Assert.IsNull(typeof(TikCommandConnectionBase).GetField("_cmdLock", BindingFlags.Instance | BindingFlags.NonPublic));
        }

        /// <summary>
        /// The extension point has one diagnostics channel, the row events and <c>DebugEnabled</c>, beside the
        /// process-wide <c>TikWireTrace</c>. The <c>TransportDiagnostic</c> callback it also offered was never
        /// invoked by anything, so it is gone rather than promising output that never came.
        /// </summary>
        [TestMethod]
        public void TheExtensionPointOffersNoUnusedDiagnosticCallback()
            => Assert.IsNull(typeof(TikCommandConnectionBase).GetProperty("TransportDiagnostic"),
                "TransportDiagnostic was never invoked; TikWireTrace is the transport-level trace");

        /// <summary>
        /// What a foreign transport calls from its <c>Open</c>, <c>Close</c> and hooks moved to
        /// <see cref="TikConnectionBase"/>; it must still reach a subclass in another assembly.
        /// </summary>
        [TestMethod]
        public void TheInheritedHelpersStayReachableBySubclasses()
        {
            var wrong = new List<string>();
            foreach (string name in new[] { "SetOpened", "SetClosed", "EnsureOpened", "FireReadRow", "FireWriteRow" })
            {
                var m = typeof(TikConnectionBase).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (m == null || !(m.IsFamily || m.IsFamilyOrAssembly || m.IsPublic))
                    wrong.Add(name);
            }
            foreach (string name in new[] { "SafeModeHeld", "RowTracingEnabled", "DiagnosticPrefix" })
            {
                var getter = typeof(TikConnectionBase).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    ?.GetGetMethod(true);
                if (getter == null || !(getter.IsFamily || getter.IsFamilyOrAssembly || getter.IsPublic))
                    wrong.Add(name);
            }
            Assert.AreEqual(0, wrong.Count, "not reachable from a subclass in another assembly: " + string.Join(", ", wrong));
        }
    }
}
