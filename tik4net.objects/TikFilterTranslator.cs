using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace tik4net.Objects
{
    /// <summary>
    /// Translates a typed filter, <c>x =&gt; x.List == "blocked" &amp;&amp; x.Disabled == false</c>, into the RouterOS query words a
    /// load sends, which every transport already understands (the API sends them, the others translate them).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rule behind every word: the router's answer is the answer the same lambda gives over the loaded rows. A field
    /// compared with a value is <c>?f=v</c>; <c>!=</c> is that word negated (<c>?#!</c>), so a row without the field
    /// matches, as in memory; <c>&lt;=</c> is <c>&lt;</c> or <c>==</c>, so a row without the field does not; <c>== null</c>
    /// is <c>?-f</c> (no value) and <c>!= null</c> the bare <c>?f</c>. <c>x.F.IsPresent</c> is <c>?f</c> and
    /// <c>x.F.State == TikFieldState.Absent</c> is <c>?-f</c>; the router cannot tell an Unparsed field from a present one.
    /// </para>
    /// <para>
    /// A part that does not depend on the row has no query word — every word names a field of the row — so it is
    /// evaluated here, in C#'s order: the right side of <c>&amp;&amp;</c> and <c>||</c> only when the left does not decide.
    /// The result is folded exactly (<c>true || X</c> is true, <c>false || X</c> is X). A filter that folds to
    /// <c>true</c> sends no word; one that folds to <c>false</c> sends <c>?-.id</c>, which no row matches (the query
    /// language has no literal false), so the load is still one call to the router.
    /// </para>
    /// <para>
    /// Anything else is refused before a word is sent: a method call (the router cannot match a prefix or a pattern),
    /// <c>.Value</c>, two fields compared with each other, a list field, a field of another object, an ordering of a field
    /// that has none the router shares (<see cref="Translator.HasNoOrder"/>).
    /// </para>
    /// <para>
    /// So is every filter on an entity whose read the router does not filter: a singleton and a command (<c>/ping</c>, a
    /// monitor). The API and REST answer such a read as if the query were not there, WinBox native applies it and the CLI
    /// traps (measured on 7.25.3), so no word would mean the same on all of them.
    /// </para>
    /// <para>
    /// A date is spelled as the router prints it, not as a save writes it: RouterOS 7 compares a date in a query by its
    /// text over the API, <c>2026-08-14 23:41:11</c>, and finds nothing for <c>aug/14/2026 23:41:11</c>, which is what
    /// RouterOS 6 prints. An equality asks for both spellings, so it holds on either; an ordering is the RouterOS 7 one, as
    /// RouterOS 6 orders its dates by the name of the month.
    /// </para>
    /// </remarks>
    internal static class TikFilterTranslator
    {
        /// <summary>The word no row matches: every row has an <c>.id</c>.</summary>
        internal const string MatchesNothing = "-" + TikSpecialProperties.Id;

        /// <summary>The query words for <paramref name="filter"/>, in the order they are sent.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="filter"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A part of <paramref name="filter"/> has no RouterOS query form.</exception>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        internal static ITikCommandParameter[] Translate<TEntity>(ITikConnection connection, Expression<Func<TEntity, bool>> filter)
        {
            if (filter == null)
                throw new ArgumentNullException(nameof(filter));
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            EnsureTheReadIsFiltered(metadata);
            var translator = new Translator(metadata, filter.Parameters[0]);
            Node node = translator.Translate(filter.Body);

            var words = new List<(string Name, string? Value)>();
            if (node is Constant constant)
            {
                if (!constant.Value)
                    words.Add((MatchesNothing, null));
            }
            else
            {
                // The query ANDs whatever it leaves on the stack, so the top-level conjuncts go one after another.
                foreach (Node conjunct in Conjuncts(node))
                    conjunct.Emit(words);
            }
            return words.Select(w => connection.CreateParameter(w.Name, w.Value, TikCommandParameterFormat.Filter)).ToArray();
        }

        // Whatever the filter says, 'x => true' included: the refusal is about the entity, not about the value of a variable.
        private static void EnsureTheReadIsFiltered(TikEntityMetadata metadata)
        {
            string? why = metadata.IsSingleton ? "it is a menu with one row. Load the row without a filter (LoadSingle) and compare it in your program."
                : string.IsNullOrEmpty(metadata.LoadCommand) ? "it is a command, not a list of rows. Give it its parameters, and filter its rows in LINQ."
                : null;
            if (why != null)
                throw new ArgumentException("The filter cannot be sent to the router: RouterOS does not filter '" + metadata.EntityPath
                    + "' — " + why, "filter");
        }

        private static IEnumerable<Node> Conjuncts(Node node)
            => node is And and ? Conjuncts(and.Left).Concat(Conjuncts(and.Right)) : new[] { node };

        // ── The boolean tree, folded as it is built ─────────────────────────

        private abstract class Node
        {
            internal abstract void Emit(List<(string Name, string? Value)> words);
        }

        private sealed class Constant : Node
        {
            internal static readonly Constant True = new Constant(true), False = new Constant(false);
            private Constant(bool value) { Value = value; }
            internal bool Value { get; }
            internal static Constant Of(bool value) => value ? True : False;
            internal override void Emit(List<(string Name, string? Value)> words)
                => throw new InvalidOperationException("A constant is folded away before the words are written.");
        }

        private sealed class Word : Node
        {
            private readonly string _name;
            private readonly string? _value;
            internal Word(string name, string? value) { _name = name; _value = value; }
            internal override void Emit(List<(string Name, string? Value)> words) => words.Add((_name, _value));
        }

        private sealed class And : Node
        {
            internal And(Node left, Node right) { Left = left; Right = right; }
            internal Node Left { get; }
            internal Node Right { get; }
            internal override void Emit(List<(string Name, string? Value)> words)
            {
                Left.Emit(words);
                Right.Emit(words);
                words.Add(("#&", null));
            }
        }

        private sealed class Or : Node
        {
            private readonly Node _left, _right;
            internal Or(Node left, Node right) { _left = left; _right = right; }
            internal override void Emit(List<(string Name, string? Value)> words)
            {
                _left.Emit(words);
                _right.Emit(words);
                words.Add(("#|", null));
            }
        }

        private sealed class Not : Node
        {
            internal Not(Node operand) { Operand = operand; }
            internal Node Operand { get; }
            internal override void Emit(List<(string Name, string? Value)> words)
            {
                Operand.Emit(words);
                words.Add(("#!", null));
            }
        }

        private static Node MakeAnd(Node left, Node right)
        {
            if (left is Constant l)
                return l.Value ? right : Constant.False;
            if (right is Constant r)
                return r.Value ? left : Constant.False;
            return new And(left, right);
        }

        private static Node MakeOr(Node left, Node right)
        {
            if (left is Constant l)
                return l.Value ? Constant.True : right;
            if (right is Constant r)
                return r.Value ? Constant.True : left;
            return new Or(left, right);
        }

        private static Node MakeNot(Node operand)
        {
            if (operand is Constant c)
                return Constant.Of(!c.Value);
            if (operand is Not not)
                return not.Operand;
            return new Not(operand);
        }

        // ── The translation ─────────────────────────────────────────────────

        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        private sealed class Translator
        {
            private readonly TikEntityMetadata _metadata;
            private readonly ParameterExpression _row;

            internal Translator(TikEntityMetadata metadata, ParameterExpression row)
            {
                _metadata = metadata;
                _row = row;
            }

            internal Node Translate(Expression expression)
            {
                if (!DependsOnRow(expression))
                    return Constant.Of((bool)Evaluate(expression)!);

                switch (expression.NodeType)
                {
                    case ExpressionType.AndAlso:
                    {
                        var b = (BinaryExpression)expression;
                        Node left = Translate(b.Left);
                        return left is Constant l && !l.Value ? left : MakeAnd(left, Translate(b.Right));
                    }
                    case ExpressionType.OrElse:
                    {
                        var b = (BinaryExpression)expression;
                        Node left = Translate(b.Left);
                        return left is Constant l && l.Value ? left : MakeOr(left, Translate(b.Right));
                    }
                    case ExpressionType.And when expression.Type == typeof(bool):
                    {
                        var b = (BinaryExpression)expression;
                        return MakeAnd(Translate(b.Left), Translate(b.Right));
                    }
                    case ExpressionType.Or when expression.Type == typeof(bool):
                    {
                        var b = (BinaryExpression)expression;
                        return MakeOr(Translate(b.Left), Translate(b.Right));
                    }
                    case ExpressionType.Not when expression.Type == typeof(bool):
                        return MakeNot(Translate(((UnaryExpression)expression).Operand));
                    case ExpressionType.Equal:
                    case ExpressionType.NotEqual:
                    case ExpressionType.LessThan:
                    case ExpressionType.LessThanOrEqual:
                    case ExpressionType.GreaterThan:
                    case ExpressionType.GreaterThanOrEqual:
                        return Comparison((BinaryExpression)expression);
                    case ExpressionType.MemberAccess:
                        return Presence((MemberExpression)expression);
                    default:
                        throw Refuse(expression, NotAComparison(expression));
                }
            }

            // x.F.IsPresent: the field has a value.
            private Node Presence(MemberExpression member)
            {
                if (member.Member.Name == nameof(TikField<object>.IsPresent) && member.Expression is MemberExpression field
                    && FieldOf(field) is TikEntityPropertyAccessor accessor && accessor.IsWrapped)
                    return new Word(accessor.FieldName, null);
                throw Refuse(member, NotAComparison(member));
            }

            private Node Comparison(BinaryExpression comparison)
            {
                if (StateComparison(comparison) is Node state)
                    return state;

                bool leftIsRow = DependsOnRow(comparison.Left), rightIsRow = DependsOnRow(comparison.Right);
                if (leftIsRow && rightIsRow)
                    throw Refuse(comparison, "it compares the row with itself. A RouterOS query compares one field with a value.");

                Expression fieldSide = leftIsRow ? comparison.Left : comparison.Right;
                Expression valueSide = leftIsRow ? comparison.Right : comparison.Left;
                ExpressionType op = leftIsRow ? comparison.NodeType : Mirror(comparison.NodeType);

                var accessor = fieldSide is MemberExpression member ? FieldOf(member) : null;
                if (accessor == null)
                    throw Refuse(comparison, FieldExpected(fieldSide));
                if (accessor.ItemType != null)
                    throw Refuse(comparison, "'" + accessor.PropertyName + "' is a list. A RouterOS query compares the list's whole text, "
                        + "in the router's order; load and compare the members in LINQ.");
                if (accessor.IsWrapped && valueSide.Type == accessor.PropertyType)
                    throw Refuse(comparison, "it compares two " + accessor.PropertyType.Name.Split('`')[0] + " values, which compares their "
                        + "state as well. Compare the field with a value: x." + accessor.PropertyName + " == other." + accessor.PropertyName + ".Value.");
                if (!accessor.IsWrapped && op != ExpressionType.Equal && op != ExpressionType.NotEqual)
                    throw Refuse(comparison, "an .id is compared with == or != only.");

                object? value = Evaluate(valueSide);
                string field = accessor.FieldName;
                if (value == null)
                {
                    switch (op)
                    {
                        case ExpressionType.Equal: return new Word("-" + field, null);
                        case ExpressionType.NotEqual: return new Word(field, null);
                        default:
                            throw Refuse(comparison, "a comparison with null is false for every row; compare with a value, or ask == null.");
                    }
                }

                bool isOrdering = op != ExpressionType.Equal && op != ExpressionType.NotEqual;
                if (isOrdering && HasNoOrder(accessor))
                    throw Refuse(comparison, "'" + accessor.PropertyName + "' has no order the router shares with this program (a text, "
                        + "a pair of rates, a word). Load and compare it in LINQ.");
                if (value is DateTime date)
                    return DateComparison(field, op, date);

                string? word = accessor.FilterWord(value);
                switch (op)
                {
                    case ExpressionType.Equal: return new Word(field, word);
                    case ExpressionType.NotEqual: return MakeNot(new Word(field, word));
                    case ExpressionType.LessThan: return new Word("<" + field, word);
                    case ExpressionType.GreaterThan: return new Word(">" + field, word);
                    case ExpressionType.LessThanOrEqual: return MakeOr(new Word("<" + field, word), new Word(field, word));
                    default: return MakeOr(new Word(">" + field, word), new Word(field, word));
                }
            }

            // A text (a name, an address or a number: only the router knows which it is), a pair of rates, a bool and a word of
            // an enum: '<' compiles on every field, and the router's answer is not the one it gives in memory.
            internal static bool HasNoOrder(TikEntityPropertyAccessor accessor)
            {
                if (!accessor.IsWrapped)
                    return false;
                Type declared = accessor.PropertyType.GetTypeInfo().GenericTypeArguments[0];
                Type type = Nullable.GetUnderlyingType(declared) ?? declared;
                return type == typeof(string) || type == typeof(TikRatePair) || type == typeof(bool) || type.GetTypeInfo().IsEnum;
            }

            // The router prints whole seconds, and midnight with or without its time of day, so a word names a second: '>' the
            // longer spelling and '<' the shorter, which keeps midnight itself out of both. A value between two seconds
            // equals no row.
            private static Node DateComparison(string field, ExpressionType op, DateTime value)
            {
                var second = new DateTime(value.Ticks - value.Ticks % TimeSpan.TicksPerSecond);
                bool whole = second.Ticks == value.Ticks;
                DateTime ceiling = whole ? second : second.AddSeconds(1);

                Node Above() => new Word(">" + field, second.ToString(TikDateTimeHelper.DateTimeFormat, CultureInfo.InvariantCulture));
                Node Below() => new Word("<" + field, ceiling.ToString(
                    ceiling.TimeOfDay == TimeSpan.Zero ? TikDateTimeHelper.DateFormat : TikDateTimeHelper.DateTimeFormat, CultureInfo.InvariantCulture));
                Node Same() => whole
                    ? DateSpellings(second).Select(text => (Node)new Word(field, text)).Aggregate(MakeOr)
                    : Constant.False;

                switch (op)
                {
                    case ExpressionType.Equal: return Same();
                    case ExpressionType.NotEqual: return MakeNot(Same());
                    case ExpressionType.LessThan: return Below();
                    case ExpressionType.GreaterThan: return Above();
                    case ExpressionType.LessThanOrEqual: return MakeOr(Below(), Same());
                    default: return MakeOr(Above(), Same());
                }
            }

            // As RouterOS 7 prints it, then as RouterOS 6 does; at midnight each also without the time of day.
            private static IEnumerable<string> DateSpellings(DateTime value)
            {
                var formats = value.TimeOfDay == TimeSpan.Zero
                    ? new[] { TikDateTimeHelper.DateTimeFormat, TikDateTimeHelper.DateFormat,
                        TikDateTimeHelper.LegacyDateTimeFormat, TikDateTimeHelper.LegacyDateFormat }
                    : new[] { TikDateTimeHelper.DateTimeFormat, TikDateTimeHelper.LegacyDateTimeFormat };
                return formats.Select(f => value.ToString(f, CultureInfo.InvariantCulture).ToLowerInvariant());
            }

            // x.F.State == TikFieldState.Absent, or !=: the field has no value, or has one. Present and Unparsed cannot be
            // told apart by the router, which has no parse state.
            private Node? StateComparison(BinaryExpression comparison)
            {
                Expression left = StripConvert(comparison.Left), right = StripConvert(comparison.Right);
                bool stateLeft = IsState(left), stateRight = IsState(right);
                if (!stateLeft && !stateRight)
                    return null;
                var member = (MemberExpression)(stateLeft ? left : right);
                Expression other = stateLeft ? right : left;
                var accessor = FieldOf((MemberExpression)member.Expression!)!;
                if (DependsOnRow(other))
                    throw Refuse(comparison, "it compares the row with itself. A RouterOS query compares one field with a value.");
                object? raw = Evaluate(other);
                var state = raw == null ? (TikFieldState?)null : (TikFieldState)Convert.ToInt32(raw, CultureInfo.InvariantCulture);
                if (state != TikFieldState.Absent)
                    throw Refuse(comparison, "the router has no parse state: it can say whether a field has a value (State == "
                        + "TikFieldState.Absent, or IsPresent), not whether its value was readable.");
                switch (comparison.NodeType)
                {
                    case ExpressionType.Equal: return new Word("-" + accessor.FieldName, null);
                    case ExpressionType.NotEqual: return new Word(accessor.FieldName, null);
                    default: throw Refuse(comparison, "a field's State is compared with == or != only.");
                }
            }

            private bool IsState(Expression expression)
                => expression is MemberExpression member && member.Member.Name == nameof(TikField<object>.State)
                    && member.Type == typeof(TikFieldState) && member.Expression is MemberExpression field
                    && FieldOf(field) is TikEntityPropertyAccessor accessor && accessor.IsWrapped;

            // The mapped property 'x.F' of the row itself; null for anything else.
            private TikEntityPropertyAccessor? FieldOf(MemberExpression member)
            {
                if (member.Expression != _row || !(member.Member is PropertyInfo))
                    return null;
                return _metadata.PropertyList.FirstOrDefault(p => p.PropertyName == member.Member.Name);
            }

            private string FieldExpected(Expression fieldSide)
            {
                if (fieldSide is MemberExpression member && member.Expression is MemberExpression inner && FieldOf(inner) != null)
                    return "it reads '" + member.Member.Name + "' of a field. Compare the field itself: x." + inner.Member.Name
                        + " == value, x." + inner.Member.Name + " == null.";
                if (fieldSide is MemberExpression own && own.Expression == _row)
                    return "'" + own.Member.Name + "' is not a mapped field of " + _metadata.EntityPath + ".";
                return "a RouterOS query compares one field of the row (x.Field) with a value.";
            }

            private static string NotAComparison(Expression expression)
                => expression is MethodCallExpression call
                    ? "'" + call.Method.Name + "' cannot run on the router: it compares a field with a value (==, !=, <, >, <=, >=, "
                        + "== null) and nothing else — no prefix, no pattern. Load and filter the rest in LINQ."
                    : "a RouterOS query is made of comparisons of a field with a value, joined by &&, || and !.";

            private static ArgumentException Refuse(Expression part, string why)
                => new ArgumentException("The filter cannot be sent to the router: " + part + " — " + why, "filter");

            private static ExpressionType Mirror(ExpressionType op)
            {
                switch (op)
                {
                    case ExpressionType.LessThan: return ExpressionType.GreaterThan;
                    case ExpressionType.GreaterThan: return ExpressionType.LessThan;
                    case ExpressionType.LessThanOrEqual: return ExpressionType.GreaterThanOrEqual;
                    case ExpressionType.GreaterThanOrEqual: return ExpressionType.LessThanOrEqual;
                    default: return op;
                }
            }

            private static Expression StripConvert(Expression expression)
            {
                while (expression.NodeType == ExpressionType.Convert || expression.NodeType == ExpressionType.ConvertChecked)
                    expression = ((UnaryExpression)expression).Operand;
                return expression;
            }

            private bool DependsOnRow(Expression expression)
            {
                var finder = new RowFinder(_row);
                finder.Visit(expression);
                return finder.Found;
            }

            private sealed class RowFinder : ExpressionVisitor
            {
                private readonly ParameterExpression _row;
                internal RowFinder(ParameterExpression row) { _row = row; }
                internal bool Found { get; private set; }

                public override Expression? Visit(Expression? node) => Found ? node : base.Visit(node);

                protected override Expression VisitParameter(ParameterExpression node)
                {
                    if (node == _row)
                        Found = true;
                    return node;
                }
            }

            // A part that does not depend on the row, evaluated: a constant or a captured variable directly, anything else
            // compiled.
            private static object? Evaluate(Expression expression)
            {
                switch (expression)
                {
                    case ConstantExpression constant:
                        return constant.Value;
                    case MemberExpression member when member.Expression == null || member.Expression is ConstantExpression:
                    {
                        object? target = member.Expression == null ? null : ((ConstantExpression)member.Expression).Value;
                        if (member.Member is FieldInfo field)
                            return field.GetValue(target);
                        if (member.Member is PropertyInfo property)
                            return property.GetValue(target);
                        break;
                    }
                    case UnaryExpression convert when convert.NodeType == ExpressionType.Convert:
                    {
                        // A conversion to the nullable form of the value's own type changes nothing boxed.
                        object? value = Evaluate(convert.Operand);
                        if (value == null || convert.Type.GetTypeInfo().IsAssignableFrom(value.GetType().GetTypeInfo())
                            || Nullable.GetUnderlyingType(convert.Type) == value.GetType())
                            return value;
                        break;
                    }
                }
                return Expression.Lambda<Func<object?>>(Expression.Convert(expression, typeof(object))).Compile()();
            }
        }
    }
}
