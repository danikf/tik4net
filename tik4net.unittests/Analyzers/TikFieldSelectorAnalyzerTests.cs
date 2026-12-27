// TikFieldSelectorAnalyzerTests.cs — TIK006: a chosen field of a load that is not a field, reported at compile time.
//
// The snippets compile against the real tik4net.objects. The rule mirrors TikFieldSelection: ChosenFieldsTests shows the
// load refusing what is reported here and sending what is not.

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
    public class TikFieldSelectorAnalyzerTests
    {
        private const string Item = "tik4net.unittests.Objects.ChosenFieldsTests.Item";

        private const string Prologue = @"
using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using tik4net;
using tik4net.Link;
using tik4net.Objects;

static class Snippet
{
    static void Run(ITikConnection connection, TikLinkReadOnlyList<" + Item + "> node, CancellationToken ct, " + Item + @" other)
    {
";

        // Each row: the lambda body over 'x', and whether it is reported.
        [DataTestMethod]
        [DataRow("x.Name", false)]
        [DataRow("x.Id", false)]
        [DataRow("(object?)x.Name", false)]
        [DataRow("x.Name.Value", true)]
        [DataRow("x.Name.IsPresent", true)]
        [DataRow("x", true)]
        [DataRow("x.ToString()", true)]
        [DataRow("new[] { 1 }.Select(y => y + 1)", true)]
        [DataRow("other.Name", true)]
        [DataRow("\"name\"", true)]
        [DataRow("x.Unmapped", true)]
        public void AChosenField_IsReported_ExactlyWhenTheLoadRefusesIt(string body, bool reported)
        {
            var diagnostics = Analyze("connection.LoadAll<" + Item + ">(x => x.Mtu, x => " + body + ");");
            CollectionAssert.AreEqual(reported ? new[] { TikFieldSelectorAnalyzer.DiagnosticId + " " + body } : new string[0],
                diagnostics.Select(d => d.Id + " " + d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan)).ToArray());
        }

        [DataTestMethod]
        [DataRow("connection.LoadAllAsync<" + Item + ">(x => x.Name.Value);")]
        [DataRow("connection.LoadAllAsync<" + Item + ">(ct, x => x.Name.Value);")]
        [DataRow("connection.LoadList<" + Item + ">(x => x.Name == \"a\", x => x.Name.Value);")]
        [DataRow("connection.LoadListAsync<" + Item + ">(x => x.Name == \"a\", x => x.Name.Value);")]
        [DataRow("connection.LoadListAsync<" + Item + ">(x => x.Name == \"a\", ct, x => x.Name.Value);")]
        [DataRow("node.LoadAll(x => x.Name.Value);")]
        [DataRow("node.LoadList(x => x.Name == \"a\", x => x.Name.Value);")]
        [DataRow("node.LoadListAsync(x => x.Name == \"a\", ct, x => x.Name.Value);")]
        [DataRow("connection.LoadAllAsync<" + Item + ">(fields: [x => x.Name.Value], cancellationToken: ct);")]
        [DataRow("connection.LoadAll(new Expression<Func<" + Item + ", object?>>[] { x => x.Name.Value });")]
        public void EveryLoadOfChosenFields_IsChecked(string statement)
            => Assert.AreEqual(1, Analyze(statement).Length, statement);

        [DataTestMethod]
        [DataRow("connection.LoadAllAsync<" + Item + ">(ct);")]
        [DataRow("connection.LoadListAsync<" + Item + ">(x => x.Name == \"a\", ct);")]
        [DataRow("node.LoadAllAsync(ct);")]
        [DataRow("node.LoadListAsync(x => x.Name == \"a\", ct);")]
        [DataRow("connection.LoadAll<" + Item + ">().Select(x => x.Name.Value).ToList();")]
        public void ALoadWithoutChosenFields_CompilesAndIsSilent(string statement)
            => Assert.AreEqual(0, Analyze(statement).Length, statement);

        private static ImmutableArray<Diagnostic> Analyze(string statement)
        {
            if (!(AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa && tpa.Length > 0))
            {
                Assert.Inconclusive("The snippets compile against the CoreCLR reference set, which .NET Framework does not "
                    + "provide - the net10.0 leg runs them.");
                throw new InvalidOperationException();   // unreachable: Inconclusive throws
            }
            var references = tpa.Split(Path.PathSeparator)
                .Where(p => p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && File.Exists(p))
                .Append(typeof(TikFieldSelectorAnalyzerTests).Assembly.Location)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p));
            var compilation = CSharpCompilation.Create("snippet",
                new[] { CSharpSyntaxTree.ParseText(Prologue + statement + "\n    }\n}") }, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            Assert.AreEqual(0, errors.Count, "the snippet itself does not compile:\n" + string.Join("\n", errors));
            return compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new TikFieldSelectorAnalyzer()))
                .GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult();
        }
    }
}
