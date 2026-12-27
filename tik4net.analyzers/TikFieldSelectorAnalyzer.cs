using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace tik4net.Analyzers
{
    /// <summary>
    /// TIK006: a chosen field of a load (<c>connection.LoadAll&lt;T&gt;(x =&gt; x.Name, …)</c>) that is not a field.
    /// </summary>
    /// <remarks>
    /// The mapper turns each lambda into the router's field name and refuses, with <c>ArgumentException</c> before anything
    /// is sent, one that is not a mapped property of the entity itself. This reports the same lambdas at compile time.
    /// <para>
    /// Checked: a lambda passed to a parameter named <c>fields</c> of type <c>Expression&lt;Func&lt;T, object&gt;&gt;[]</c> of a
    /// method in the <c>tik4net.Objects</c> or <c>tik4net.Link</c> namespaces (nested ones included). Reported: anything but
    /// <c>x.Property</c> — <c>x.Name.Value</c>, <c>x</c>, a call, a cast — and a property without <c>[TikProperty]</c>.
    /// </para>
    /// <para>The rules are the run-time check's (<c>TikFieldSelection</c>).</para>
    /// </remarks>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class TikFieldSelectorAnalyzer : DiagnosticAnalyzer
    {
        /// <summary>The diagnostic id.</summary>
        public const string DiagnosticId = "TIK006";

        private const string PropertyAttributeMetadataName = "tik4net.Objects.TikPropertyAttribute";
        private const string ExpressionMetadataName = "System.Linq.Expressions.Expression`1";

        private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
            DiagnosticId,
            title: "A chosen field of a load is not a field of the entity",
            messageFormat: "'{0}' does not choose a field: {1}",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "A load of chosen fields takes mapped properties of the entity itself (x => x.Name). For anything else the "
                + "load throws ArgumentException at run time before anything is sent.",
            helpLinkUri: "https://github.com/danikf/tik4net/wiki/High-level-API-reading-data#only-some-fields");

        /// <inheritdoc/>
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        /// <inheritdoc/>
        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                var attribute = start.Compilation.GetTypeByMetadataName(PropertyAttributeMetadataName);
                var expression = start.Compilation.GetTypeByMetadataName(ExpressionMetadataName);
                if (attribute == null || expression == null)
                    return; // tik4net.objects is not referenced: no field can be chosen.
                start.RegisterOperationAction(ctx => AnalyzeInvocation(ctx, attribute, expression), OperationKind.Invocation);
            });
        }

        private static void AnalyzeInvocation(OperationAnalysisContext context, INamedTypeSymbol attribute, INamedTypeSymbol expression)
        {
            var invocation = (IInvocationOperation)context.Operation;
            string? ns = invocation.TargetMethod.ContainingNamespace?.ToDisplayString();
            if (ns == null || !(IsOrIsUnder(ns, "tik4net.Objects") || IsOrIsUnder(ns, "tik4net.Link")))
                return;
            foreach (var argument in invocation.Arguments)
            {
                if (argument.Parameter?.Name != "fields" || !(argument.Parameter.Type is IArrayTypeSymbol array)
                    || !Same(array.ElementType.OriginalDefinition, expression))
                    continue;
                // The arguments of the params, an array, or a collection expression (which Roslyn 3.8 has no type for); a
                // lambda inside another one belongs to what that one calls.
                foreach (var lambda in argument.Value.DescendantsAndSelf().OfType<IAnonymousFunctionOperation>())
                {
                    if (IsInsideLambda(lambda, argument) || lambda.Symbol.Parameters.Length != 1 || lambda.Body.Operations.Length != 1
                        || !(lambda.Body.Operations[0] is IReturnOperation ret) || ret.ReturnedValue == null)
                        continue;
                    var body = ret.ReturnedValue;
                    string? why = Refusal(body, lambda.Symbol.Parameters[0], attribute);
                    if (why != null)
                        context.ReportDiagnostic(Diagnostic.Create(Rule, body.Syntax.GetLocation(), body.Syntax.ToString(), why));
                }
            }
        }

        private static bool IsInsideLambda(IOperation lambda, IOperation argument)
        {
            for (var parent = lambda.Parent; parent != null && parent != argument; parent = parent.Parent)
                if (parent is IAnonymousFunctionOperation)
                    return true;
            return false;
        }

        // Why the lambda's body names no field, or null when it does.
        private static string? Refusal(IOperation body, IParameterSymbol row, INamedTypeSymbol attribute)
        {
            // The boxing to object; a user-defined conversion reads the field's value.
            while (body is IConversionOperation conversion && conversion.OperatorMethod == null)
                body = conversion.Operand;
            if (!(body is IPropertyReferenceOperation reference) || !(reference.Instance is IParameterReferenceOperation parameter)
                || !Same(parameter.Parameter, row))
                return "name a property of the entity itself, as in x => x.Name";
            for (IPropertySymbol? property = reference.Property; property != null; property = property.OverriddenProperty)
                if (property.GetAttributes().Any(a => Same(a.AttributeClass, attribute)))
                    return null;
            return "'" + reference.Property.Name + "' has no [TikProperty], so there is no field of the router to load";
        }

        private static bool Same(ISymbol? a, ISymbol? b) => SymbolEqualityComparer.Default.Equals(a, b);

        private static bool IsOrIsUnder(string ns, string root)
            => ns == root || ns.StartsWith(root + ".", StringComparison.Ordinal);
    }
}
