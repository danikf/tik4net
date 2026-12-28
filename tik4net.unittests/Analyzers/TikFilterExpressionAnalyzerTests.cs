// TikFilterExpressionAnalyzerTests.cs — TIK005: a typed filter part the router cannot evaluate, reported at compile time.
//
// The snippets compile against the real tik4net.objects, not stand-ins. The rule mirrors TikFilterTranslator: every
// lambda reported here is one TypedFilterTests shows the translator refusing, and every silent one a filter it sends.

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Analyzers;

namespace tik4net.unittests.Analyzers
{
    [TestClass]
    public class TikFilterExpressionAnalyzerTests
    {
        private const string Prologue = @"
using System;
using System.Linq.Expressions;
using tik4net;
using tik4net.Objects;
using tik4net.Objects.Ip.Firewall;
using tik4net.unittests.Objects;

static class Snippet
{
    static void Run(ITikConnection connection, string? name, int? none, TypedFilterTests.Item other)
    {
";
        private const string Epilogue = @"
    }
}";

        // Each row: the lambda body over 'x' (a TypedFilterTests.Item), and the text of the part reported, or null.
        [DataTestMethod]
        [DataRow("x.Name == \"a\"", null)]
        [DataRow("x.Name != \"a\" && x.Mtu <= 1500", null)]
        [DataRow("x.Comment == null || x.Comment.IsPresent", null)]
        [DataRow("x.Comment.State == TikFieldState.Absent", null)]
        [DataRow("!(x.Kind == TypedFilterTests.Item.KindType.TypeA)", null)]
        [DataRow("name == null || x.Name == name.ToUpperInvariant()", null)]
        [DataRow("x.Id == \"*1\"", null)]
        [DataRow("x.Name.Value!.StartsWith(\"a\")", "x.Name.Value!.StartsWith(\"a\")")]
        [DataRow("x.Name.Value == \"a\"", "x.Name.Value")]
        [DataRow("x.Mtu > 1 && x.Name == x.Comment.Value", "x.Name == x.Comment.Value")]
        [DataRow("x.Name == other.Name", "x.Name == other.Name")]
        [DataRow("x.Members == new TikValueList<string>(new[] { \"a\" })", "x.Members == new TikValueList<string>(new[] { \"a\" })")]
        [DataRow("x.Kind.State == TikFieldState.Unparsed", "x.Kind.State == TikFieldState.Unparsed")]
        [DataRow("x.Mtu < none", null)]
        [DataRow("x.Mtu < null", "x.Mtu < null")]
        [DataRow("x.Name > \"a\"", "x.Name > \"a\"")]
        [DataRow("x.Mtu > 1 && x.Name <= \"a\"", "x.Name <= \"a\"")]
        [DataRow("x.Kind > TypedFilterTests.Item.KindType.TypeA", "x.Kind > TypedFilterTests.Item.KindType.TypeA")]
        [DataRow("x.Disabled < true", "x.Disabled < true")]
        [DataRow("x.Name == \"a\" ? true : false", "x.Name == \"a\" ? true : false")]
        public void AFilterPart_IsReported_ExactlyWhenTheTranslatorRefusesIt(string body, string? reported)
        {
            RequireCoreClrReferenceSet();
            var diagnostics = Analyze("connection.LoadList<TypedFilterTests.Item>(x => " + body + ");");

            if (reported == null)
                Assert.AreEqual(0, diagnostics.Length, string.Join("\n", diagnostics));
            else
            {
                Assert.AreEqual(1, diagnostics.Length, body + ": " + string.Join("\n", diagnostics));
                Assert.AreEqual(TikFilterExpressionAnalyzer.DiagnosticId, diagnostics[0].Id);
                Assert.AreEqual(reported, SpanText(diagnostics[0]));
            }
        }

        [DataTestMethod]
        [DataRow("connection.LoadSingle<TypedFilterTests.Item>(x => x.Name.Value == \"a\");")]
        [DataRow("connection.LoadSingleOrDefault<TypedFilterTests.Item>(x => x.Name.Value == \"a\");")]
        [DataRow("connection.LoadListAsync<TypedFilterTests.Item>(x => x.Name.Value == \"a\");")]
        [DataRow("connection.LoadSingleAsync<TypedFilterTests.Item>(x => x.Name.Value == \"a\");")]
        [DataRow("connection.LoadSingleOrDefaultAsync<TypedFilterTests.Item>(x => x.Name.Value == \"a\");")]
        [DataRow("Expression<Func<TypedFilterTests.Item, bool>> f = x => x.Name.Value == \"a\"; connection.LoadList(f);")]
        public void EveryOverload_IsChecked_ButOnlyALambdaWrittenInTheCall(string statement)
        {
            RequireCoreClrReferenceSet();
            int expected = statement.StartsWith("Expression", StringComparison.Ordinal) ? 0 : 1;
            Assert.AreEqual(expected, Analyze(statement).Length, statement);
        }

        // The router does not filter the read, so the whole filter is reported, whatever it says.
        [DataTestMethod]
        [DataRow("connection.LoadSingle<tik4net.Objects.TikSystem.SystemResource>(x => x.Version == \"7\");", "x.Version == \"7\"")]
        [DataRow("connection.LoadList<tik4net.Objects.TikSystem.SystemResource>(x => true);", "true")]
        [DataRow("connection.LoadList<tik4net.Objects.Tool.ToolPing>(x => x.Host == \"a\");", "x.Host == \"a\"")]
        public void AFilterOnASingletonOrACommand_IsReportedWhole(string statement, string reported)
        {
            RequireCoreClrReferenceSet();
            Assert.AreEqual(reported, SpanText(Analyze(statement).Single()));
        }

        [TestMethod]
        public void ALinqWhere_IsNotATypedFilter()
        {
            RequireCoreClrReferenceSet();
            Assert.AreEqual(0, Analyze("var rows = connection.LoadAll<TypedFilterTests.Item>().Where(x => x.Name.Value!.StartsWith(\"a\")).ToList();").Length);
        }

        // ── The harness ────────────────────────────────────────────────────────

        private static ImmutableArray<Diagnostic> Analyze(string statement)
        {
            string source = "using System.Linq;\n" + Prologue + statement + Epilogue;
            var compilation = CSharpCompilation.Create("snippet", new[] { CSharpSyntaxTree.ParseText(source) }, References(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            Assert.AreEqual(0, errors.Count, "the snippet itself does not compile:\n" + string.Join("\n", errors));
            return compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new TikFilterExpressionAnalyzer()))
                .GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult();
        }

        // The framework, tik4net, tik4net.objects and this assembly (for TypedFilterTests.Item).
        private static IEnumerable<MetadataReference> References()
        {
            string paths = (string)(AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "");
            return paths.Split(Path.PathSeparator)
                .Where(p => p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && File.Exists(p))
                .Append(typeof(TikFilterExpressionAnalyzerTests).Assembly.Location)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p));
        }

        private static void RequireCoreClrReferenceSet()
        {
            if (!(AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa && tpa.Length > 0))
                Assert.Inconclusive("The snippets compile against the CoreCLR reference set, which .NET Framework does not "
                    + "provide - the net10.0 leg runs them.");
        }

        private static string SpanText(Diagnostic diagnostic)
            => diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan);
    }
}
