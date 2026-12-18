// CommandFactoryParityTests.cs — the seven ITikConnection factories are TikConnectionBase's, and the fake derives from it
// (CC21b). Each factory builds the same command on the fake, the binary API and a transport over TikCommandConnectionBase,
// and each refuses an unpaired list and an empty name with the same exception. The command classes all derive from
// TikCommandBase, which nothing outside tik4net can derive from.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Api;
using tik4net.Connection;
using tik4net.Testing;

namespace tik4net.unittests.Connection
{
    [TestClass]
    public class CommandFactoryParityTests
    {
        /// <summary>A transport that never runs anything: only the factories are under test.</summary>
        private sealed class InertConnection : TikCommandConnectionBase
        {
            public override TikConnectionCapability Capabilities => TikConnectionCapability.Crud;
            protected override IList<TikRecordSentence> RunPrint(TikCommandDescriptor descriptor) => throw new NotSupportedException();
            protected override string RunAdd(TikCommandDescriptor descriptor) => throw new NotSupportedException();
            protected override void RunNonQuery(TikCommandDescriptor descriptor) => throw new NotSupportedException();
            protected override string RunRawText(TikCommandDescriptor descriptor) => throw new NotSupportedException();
            protected override void OpenInternal(string host, string user, string password) { }
            protected override void OpenInternal(string host, int port, string user, string password) { }
            protected override Task OpenInternalAsync(string host, string user, string password, CancellationToken cancellationToken = default) => Task.CompletedTask;
            protected override Task OpenInternalAsync(string host, int port, string user, string password, CancellationToken cancellationToken = default) => Task.CompletedTask;
            protected override void CloseInternal() { }
        }

        private static IEnumerable<(string Transport, ITikConnection Connection)> Connections()
        {
            yield return ("generic", new InertConnection());
            yield return ("api", new ApiConnection(false));
            yield return ("fake", new TikFakeConnection());
        }

        // What a command is, as far as a factory decides it: text, default format, and each parameter's name, value and format.
        private static string Shape(ITikCommand command)
            => command.CommandText + " | " + command.DefaultParameterFormat + " | "
                + string.Join("; ", command.Parameters.Select(p => p.Name + "=" + (p.Value ?? "<null>") + ":" + p.ParameterFormat));

        private static IEnumerable<(string Factory, Func<ITikConnection, ITikCommand> Create)> Factories()
        {
            yield return ("CreateCommand()", c => c.CreateCommand());
            yield return ("CreateCommand(text, params)", c => c.CreateCommand("/ip/address/print",
                c.CreateParameter("interface", "ether1"), c.CreateParameter("disabled", null, TikCommandParameterFormat.Filter)));
            yield return ("CreateCommand(text, format, params)", c => c.CreateCommand("/ip/address/set",
                TikCommandParameterFormat.NameValue, c.CreateParameter(".id", "*1")));
            yield return ("CreateCommandAndParameters(text, pairs)", c => c.CreateCommandAndParameters("/ip/address/print",
                "interface", "ether1", "dynamic", "false"));
            yield return ("CreateCommandAndParameters(text, format, pairs)", c => c.CreateCommandAndParameters("/ip/address/set",
                TikCommandParameterFormat.NameValue, ".id", "*1", "comment", null!));
        }

        [TestMethod]
        public void EveryFactory_BuildsTheSameCommand_OnEveryConnection()
        {
            foreach (var (factory, create) in Factories())
            {
                var shapes = Connections().Select(c => (c.Transport, Shape: Shape(create(c.Connection)))).ToList();
                foreach (var (transport, shape) in shapes.Skip(1))
                    Assert.AreEqual(shapes[0].Shape, shape, factory + ": " + transport + " against " + shapes[0].Transport);
            }
        }

        [TestMethod]
        public void BothParameterFactories_BuildTheSameParameter_OnEveryConnection()
        {
            foreach (var (transport, connection) in Connections())
            {
                var unformatted = connection.CreateParameter("name", "v");
                var formatted = connection.CreateParameter("name", "v", TikCommandParameterFormat.Tag);
                Assert.AreEqual("name=v:Default", unformatted.Name + "=" + unformatted.Value + ":" + unformatted.ParameterFormat, transport);
                Assert.AreEqual("name=v:Tag", formatted.Name + "=" + formatted.Value + ":" + formatted.ParameterFormat, transport);
                // One parameter class for every connection: the fake has no class of its own.
                Assert.AreEqual(typeof(TikCommandParameter), unformatted.GetType(), transport);
            }
        }

        [TestMethod]
        public void EveryConnection_MakesItsCommandFromTikCommandBase()
        {
            foreach (var (transport, connection) in Connections())
                Assert.IsInstanceOfType(connection.CreateCommand(), typeof(TikCommandBase), transport);
        }

        private static (Type Type, string ParamName, string Message) Refusal(Action call, string what)
        {
            try
            {
                call();
            }
            catch (ArgumentException ex)
            {
                return (ex.GetType(), ex.ParamName, ex.Message);
            }
            Assert.Fail(what + " was not refused");
            throw new InvalidOperationException();
        }

        [TestMethod]
        public void AnUnpairedList_IsRefusedAlike_ByTheFactoryAndTheCommand_OnEveryConnection()
        {
            var refusals = new List<(string What, (Type, string, string) Refusal)>();
            foreach (var (transport, connection) in Connections())
            {
                refusals.Add((transport + " CreateCommandAndParameters", Refusal(
                    () => connection.CreateCommandAndParameters("/ip/address/print", "interface", "ether1", "disabled"), transport)));
                refusals.Add((transport + " CreateCommandAndParameters(format)", Refusal(
                    () => connection.CreateCommandAndParameters("/ip/address/print", TikCommandParameterFormat.Filter,
                        "interface", "ether1", "disabled"), transport)));
                var command = connection.CreateCommand("/ip/address/print");
                refusals.Add((transport + " AddParameterAndValues", Refusal(
                    () => command.AddParameterAndValues("interface", "ether1", "disabled"), transport)));
                Assert.AreEqual(0, command.Parameters.Count, transport + ": nothing is added");
            }
            foreach (var (what, refusal) in refusals.Skip(1))
                Assert.AreEqual(refusals[0].Refusal, refusal, what + " against " + refusals[0].What);
        }

        [TestMethod]
        public void AnEmptyName_IsRefusedAlike_ByTheFactoryAndTheCommand_OnEveryConnection()
        {
            var refusals = new List<(string What, (Type, string, string) Refusal)>();
            foreach (var (transport, connection) in Connections())
            {
                refusals.Add((transport + " CreateCommandAndParameters", Refusal(
                    () => connection.CreateCommandAndParameters("/ip/address/print", "", "x"), transport)));
                refusals.Add((transport + " AddParameterAndValues", Refusal(
                    () => connection.CreateCommand("/ip/address/print").AddParameterAndValues("", "x"), transport)));
                refusals.Add((transport + " CreateParameter", Refusal(() => connection.CreateParameter("", "x"), transport)));
            }
            foreach (var (what, refusal) in refusals.Skip(1))
                Assert.AreEqual(refusals[0].Refusal, refusal, what + " against " + refusals[0].What);
        }

        // ── Compile-time checks ───────────────────────────────────────────────

        private static IEnumerable<Diagnostic> CompileErrors(string source)
        {
            // net10.0 lists its framework; on net48, the assemblies loaded here (netstandard among them) are enough.
            var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
            var paths = tpa != null
                ? tpa.Split(System.IO.Path.PathSeparator)
                : AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a.Location.Length > 0)
                    .Select(a => a.Location).ToArray();
            var references = paths.Where(p => !p.EndsWith("tik4net.dll", StringComparison.OrdinalIgnoreCase))
                .Select(p => MetadataReference.CreateFromFile(p))
                .Append(MetadataReference.CreateFromFile(typeof(ITikConnection).Assembly.Location));
            return CSharpCompilation.Create("outside_tik4net", new[] { CSharpSyntaxTree.ParseText(source) }, references,
                    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
                .GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        }

        [TestMethod]
        public void TikCommandBase_CannotBeDerivedFrom_OutsideTik4net()
        {
            // The control: the type itself is public, so naming it compiles.
            Assert.AreEqual("", string.Join("\n", CompileErrors(
                "public static class Uses { public static bool Is(tik4net.ITikCommand c) => c is tik4net.Connection.TikCommandBase; }")));

            var errors = CompileErrors(@"
public sealed class Outside : tik4net.Connection.TikCommandBase
{
    public Outside() : base(null!, null, tik4net.TikCommandParameterFormat.Default, null) { }
}").Select(d => d.Id).ToList();
            CollectionAssert.Contains(errors, "CS0122", string.Join(", ", errors));
        }

        [TestMethod]
        public void CreateCommandWithOnlyAFormat_IsRemoved_WithTheReplacementInTheError()
        {
            var errors = CompileErrors(@"
using tik4net;
public static class Caller
{
    public static tik4net.ITikCommand Make(tik4net.ITikConnection c) => c.CreateCommand(tik4net.TikCommandParameterFormat.NameValue);
}").ToList();
            Assert.AreEqual(1, errors.Count, string.Join("\n", errors));
            Assert.AreEqual("CS0619", errors[0].Id);
            StringAssert.Contains(errors[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture), "DefaultParameterFormat");
        }
    }
}
