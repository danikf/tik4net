using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace tik4net.Analyzers
{
    /// <summary>
    /// TIK005: a typed filter (<c>connection.LoadList&lt;T&gt;(x =&gt; …)</c>) with a part the router cannot evaluate.
    /// </summary>
    /// <remarks>
    /// The mapper translates the lambda into RouterOS query words and refuses, with <c>ArgumentException</c> before anything is
    /// sent, a part that has none. This reports the same parts at compile time.
    /// <para>
    /// Checked: a lambda passed as a parameter named <c>filter</c> of type <c>Expression&lt;Func&lt;T, bool&gt;&gt;</c> to a
    /// method in the <c>tik4net.Objects</c> or <c>tik4net.Link</c> namespaces (nested ones included). A part that does not
    /// read the lambda's parameter is evaluated before the query is built and is never reported. Reported, in a part that
    /// reads it: a method call (<c>x.Name.Value.StartsWith("a")</c>), a member of a field other than <c>IsPresent</c> and
    /// <c>State</c> (<c>x.Name.Value</c>), two parts of the row compared, a field compared with another field value
    /// (<c>x.Name == other.Name</c>), a list field, a field's <c>State</c> compared with anything but
    /// <c>TikFieldState.Absent</c>, an ordering against <c>null</c> or of a field with no order the router shares (a
    /// <c>string</c>, <c>bool</c>, enum or <c>TikRatePair</c>), and any other expression (<c>?:</c>, <c>??</c>). Reported whole:
    /// a filter on an entity whose read the router does not filter — a singleton, or a command (<c>LoadCommand = ""</c>).
    /// </para>
    /// <para>
    /// The rules are the translator's (<c>TikFilterTranslator</c>); where the analyzer cannot tell — a value it cannot see
    /// at compile time — it stays silent and the run-time check decides.
    /// </para>
    /// </remarks>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class TikFilterExpressionAnalyzer : DiagnosticAnalyzer
    {
        /// <summary>The diagnostic id.</summary>
        public const string DiagnosticId = "TIK005";

        private const string FieldMetadataName = "tik4net.Objects.TikField`1";
        private const string NegatableFieldMetadataName = "tik4net.Objects.TikNegatableField`1";
        private const string ValueListMetadataName = "tik4net.Objects.TikValueList`1";
        private const string FieldStateMetadataName = "tik4net.Objects.TikFieldState";
        private const string ExpressionMetadataName = "System.Linq.Expressions.Expression`1";
        private const string EntityAttributeMetadataName = "tik4net.Objects.TikEntityAttribute";
        private const string RatePairMetadataName = "tik4net.TikRatePair";
        private const int AbsentState = 0;

        private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
            DiagnosticId,
            title: "A typed filter has a part the router cannot evaluate",
            messageFormat: "'{0}' cannot be sent to the router: {1}",
            category: "Usage",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "A typed filter is translated into RouterOS query words, which compare one field of the row with a value "
                + "(==, !=, <, >, <=, >=, == null, IsPresent) joined by &&, || and !. Anything else has no query form, and the load "
                + "throws ArgumentException at run time before anything is sent. Load and filter the rest in LINQ.",
            helpLinkUri: "https://github.com/danikf/tik4net/wiki/High-level-API-reading-data#filters");

        /// <inheritdoc/>
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        /// <inheritdoc/>
        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                var types = Types.Resolve(start.Compilation);
                if (types == null)
                    return; // tik4net.objects is not referenced: no typed filter can be written.
                start.RegisterOperationAction(ctx => AnalyzeInvocation(ctx, types), OperationKind.Invocation);
            });
        }

        private sealed class Types
        {
            internal INamedTypeSymbol Field = null!, NegatableField = null!, ValueList = null!, FieldState = null!, Expression = null!,
                EntityAttribute = null!, RatePair = null!;

            internal static Types? Resolve(Compilation compilation)
            {
                var field = compilation.GetTypeByMetadataName(FieldMetadataName);
                var negatable = compilation.GetTypeByMetadataName(NegatableFieldMetadataName);
                var list = compilation.GetTypeByMetadataName(ValueListMetadataName);
                var state = compilation.GetTypeByMetadataName(FieldStateMetadataName);
                var expression = compilation.GetTypeByMetadataName(ExpressionMetadataName);
                var entity = compilation.GetTypeByMetadataName(EntityAttributeMetadataName);
                var pair = compilation.GetTypeByMetadataName(RatePairMetadataName);
                if (field == null || negatable == null || list == null || state == null || expression == null || entity == null || pair == null)
                    return null;
                return new Types { Field = field, NegatableField = negatable, ValueList = list, FieldState = state, Expression = expression,
                    EntityAttribute = entity, RatePair = pair };
            }

            internal bool IsField(ITypeSymbol? type)
                => type is INamedTypeSymbol named && (Same(named.OriginalDefinition, Field) || Same(named.OriginalDefinition, NegatableField));

            internal bool IsList(ITypeSymbol fieldType)
            {
                var value = ((INamedTypeSymbol)fieldType).TypeArguments[0];
                return value is INamedTypeSymbol named && Same(named.OriginalDefinition, ValueList);
            }

            // As TikFilterTranslator.HasNoOrder.
            internal bool HasNoOrder(ITypeSymbol fieldType)
            {
                var value = ((INamedTypeSymbol)fieldType).TypeArguments[0];
                if (value is INamedTypeSymbol nullable && nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
                    value = nullable.TypeArguments[0];
                return value.SpecialType == SpecialType.System_String || value.SpecialType == SpecialType.System_Boolean
                    || value.TypeKind == TypeKind.Enum || Same(value, RatePair);
            }

            // Why the router does not filter the entity's read, or null when it does. The attribute is inherited.
            internal string? WhyNotFiltered(ITypeSymbol entity)
            {
                for (ITypeSymbol? type = entity; type != null; type = type.BaseType)
                {
                    var attribute = type.GetAttributes().FirstOrDefault(a => Same(a.AttributeClass, EntityAttribute));
                    if (attribute == null)
                        continue;
                    foreach (var argument in attribute.NamedArguments)
                    {
                        if (argument.Key == "IsSingleton" && argument.Value.Value is true)
                            return "'" + entity.Name + "' is a menu with one row, which RouterOS does not filter; load the row without a "
                                + "filter (LoadSingle) and compare it in your program";
                        if (argument.Key == "LoadCommand" && argument.Value.Value is "")
                            return "'" + entity.Name + "' is a command, whose rows RouterOS does not filter; filter them in LINQ";
                    }
                    return null;
                }
                return null;
            }
        }

        private static bool Same(ISymbol? a, ISymbol? b) => SymbolEqualityComparer.Default.Equals(a, b);

        private static void AnalyzeInvocation(OperationAnalysisContext context, Types types)
        {
            var invocation = (IInvocationOperation)context.Operation;
            if (!IsFilterNamespace(invocation.TargetMethod.ContainingNamespace?.ToDisplayString()))
                return;
            foreach (var argument in invocation.Arguments)
            {
                if (argument.Parameter?.Name != "filter" || !(argument.Parameter.Type is INamedTypeSymbol type)
                    || !Same(type.OriginalDefinition, types.Expression))
                    continue;
                var lambda = argument.Value.DescendantsAndSelf().OfType<IAnonymousFunctionOperation>().FirstOrDefault();
                if (lambda == null || lambda.Symbol.Parameters.Length != 1)
                    continue;
                var row = lambda.Symbol.Parameters[0];
                var body = lambda.Body.Operations.Length == 1 && lambda.Body.Operations[0] is IReturnOperation ret ? ret.ReturnedValue : null;
                if (body == null)
                    continue;
                string? notFiltered = types.WhyNotFiltered(row.Type);
                var refused = notFiltered != null ? (body, notFiltered) : new Checker(types, row).Check(body);
                if (refused != null)
                    context.ReportDiagnostic(Diagnostic.Create(Rule, refused.Value.Part.Syntax.GetLocation(),
                        refused.Value.Part.Syntax.ToString(), refused.Value.Why));
            }
        }

        private static bool IsFilterNamespace(string? ns)
            => ns != null && (IsOrIsUnder(ns, "tik4net.Objects") || IsOrIsUnder(ns, "tik4net.Link"));

        private static bool IsOrIsUnder(string ns, string root)
            => ns == root || ns.StartsWith(root + ".", StringComparison.Ordinal);

        private sealed class Checker
        {
            private readonly Types _types;
            private readonly IParameterSymbol _row;

            internal Checker(Types types, IParameterSymbol row)
            {
                _types = types;
                _row = row;
            }

            // The first part with no query form, or null.
            internal (IOperation Part, string Why)? Check(IOperation operation)
            {
                operation = Unconvert(operation);
                if (!ReadsRow(operation))
                    return null;

                switch (operation)
                {
                    case IBinaryOperation logical when IsLogical(logical.OperatorKind) && logical.Type?.SpecialType == SpecialType.System_Boolean:
                        return Check(logical.LeftOperand) ?? Check(logical.RightOperand);
                    case IUnaryOperation not when not.OperatorKind == UnaryOperatorKind.Not:
                        return Check(not.Operand);
                    case IBinaryOperation comparison when IsComparison(comparison.OperatorKind):
                        return Comparison(comparison);
                    case IPropertyReferenceOperation member when member.Property.Name == "IsPresent" && FieldOf(member.Instance) != null:
                        return null;
                    case IInvocationOperation call:
                        return (call, "'" + call.TargetMethod.Name + "' cannot run on the router, which compares a field with a value "
                            + "and matches no prefix or pattern; load and filter it in LINQ");
                    default:
                        return (operation, "a RouterOS query is made of comparisons of a field with a value, joined by &&, || and !");
                }
            }

            private (IOperation Part, string Why)? Comparison(IBinaryOperation comparison)
            {
                IOperation left = Unconvert(comparison.LeftOperand), right = Unconvert(comparison.RightOperand);
                bool leftReads = ReadsRow(left), rightReads = ReadsRow(right);
                if (leftReads && rightReads)
                    return (comparison, "it compares the row with itself; a query compares one field with a value");

                IOperation fieldSide = leftReads ? left : right, valueSide = leftReads ? right : left;

                if (fieldSide is IPropertyReferenceOperation state && state.Property.Name == "State" && FieldOf(state.Instance) != null)
                {
                    if (comparison.OperatorKind != BinaryOperatorKind.Equals && comparison.OperatorKind != BinaryOperatorKind.NotEquals)
                        return (comparison, "a field's State is compared with == or != only");
                    var constant = valueSide.ConstantValue;
                    if (constant.HasValue && !(constant.Value is int i && i == AbsentState))
                        return (comparison, "the router has no parse state: it can say whether a field has a value "
                            + "(State == TikFieldState.Absent, or IsPresent), not whether its value was readable");
                    return null;
                }

                var field = FieldOf(fieldSide);
                if (field == null)
                {
                    if (fieldSide is IPropertyReferenceOperation member && FieldOf(member.Instance) != null)
                        return (fieldSide, "it reads '" + member.Property.Name + "' of a field; compare the field itself (x.Field == value, "
                            + "x.Field == null)");
                    return Check(fieldSide) ?? (fieldSide, "a query compares one field of the row (x.Field) with a value");
                }
                if (!_types.IsField(field.Type))
                    return null;   // the plain .id: == and != only, which the run-time check enforces
                if (_types.IsList(field.Type))
                    return (comparison, "'" + field.Property.Name + "' is a list, which a query compares by its whole text in the "
                        + "router's order; load and compare the members in LINQ");
                if (Same(valueSide.Type, field.Type))
                    return (comparison, "it compares two field values, which compares their state as well; compare with a value "
                        + "(other." + field.Property.Name + ".Value)");
                if (valueSide.ConstantValue.HasValue && valueSide.ConstantValue.Value == null
                    && comparison.OperatorKind != BinaryOperatorKind.Equals && comparison.OperatorKind != BinaryOperatorKind.NotEquals)
                    return (comparison, "a comparison with null is false for every row; compare with a value, or ask == null");
                if (comparison.OperatorKind != BinaryOperatorKind.Equals && comparison.OperatorKind != BinaryOperatorKind.NotEquals
                    && _types.HasNoOrder(field.Type))
                    return (comparison, "'" + field.Property.Name + "' has no order the router shares with this program (a text, a pair "
                        + "of rates, a word); load and compare it in LINQ");
                return null;
            }

            // 'x.Field' — a property of the lambda's parameter itself.
            private IPropertyReferenceOperation? FieldOf(IOperation? operation)
                => Unconvert(operation) is IPropertyReferenceOperation property && property.Instance != null
                    && Unconvert(property.Instance) is IParameterReferenceOperation parameter && Same(parameter.Parameter, _row)
                    ? property
                    : null;

            private bool ReadsRow(IOperation operation)
                => operation.DescendantsAndSelf().OfType<IParameterReferenceOperation>().Any(p => Same(p.Parameter, _row));

            private static bool IsLogical(BinaryOperatorKind kind)
                => kind == BinaryOperatorKind.ConditionalAnd || kind == BinaryOperatorKind.ConditionalOr
                    || kind == BinaryOperatorKind.And || kind == BinaryOperatorKind.Or;

            private static bool IsComparison(BinaryOperatorKind kind)
                => kind == BinaryOperatorKind.Equals || kind == BinaryOperatorKind.NotEquals
                    || kind == BinaryOperatorKind.LessThan || kind == BinaryOperatorKind.LessThanOrEqual
                    || kind == BinaryOperatorKind.GreaterThan || kind == BinaryOperatorKind.GreaterThanOrEqual;

            private static IOperation Unconvert(IOperation? operation)
            {
                while (operation is IConversionOperation conversion)
                    operation = conversion.Operand;
                return operation!;
            }
        }
    }
}
