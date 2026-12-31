using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using tik4net.Connection;
using tik4net.WireTextFormats;

namespace tik4net.Cli
{
    /// <summary>
    /// The <c>?&lt;name=</c> and <c>?&gt;name=</c> of a query over a terminal. The console compares numbers and durations as
    /// the binary API does, and text not at all (Docs/findings-cli.md 3), so <see cref="CliCommandBuilder.BuildWhereClause"/>
    /// asks it for every row that may match and <see cref="Apply"/> keeps the ones that do.
    /// </summary>
    internal static class CliComparisonFilter
    {
        private static readonly Regex Number = new Regex(@"^-?[0-9]+$", RegexOptions.CultureInvariant);
        private static readonly Regex Duration = new Regex(@"^(([0-9]+(w|d|h|ms|us|m|s))+|[0-9]+:[0-9]{2}:[0-9]{2})$", RegexOptions.CultureInvariant);

        /// <summary>Whether the filter word is a comparison: <c>&gt;count</c>, <c>&lt;count</c>.</summary>
        internal static bool IsComparison(string name) => name.Length > 1 && (name[0] == '<' || name[0] == '>');

        /// <summary>The <c>:typeof</c> of the fields the console compares with this value as the API does; <c>null</c> when
        /// there are none.</summary>
        internal static string? ConsoleTypeOf(string value)
            => Number.IsMatch(value) ? "num" : Duration.IsMatch(value) ? "time" : null;

        /// <summary>
        /// The command with every field of a combined query that holds a comparison named among its flag fields, so that a
        /// router whose print leaves flags out (before 7.20) is asked for them: <see cref="Apply"/> needs their values.
        /// </summary>
        internal static TikCommandDescriptor WithFieldsItReads(TikCommandDescriptor descriptor)
        {
            var filters = Filters(descriptor.Parameters);
            if (!filters.Any(f => IsComparison(f.Name)) || !filters.Any(f => f.Name[0] == '#'))
                return descriptor;
            var fields = descriptor.Hints.FlagFields
                .Concat(filters.Where(f => f.Name[0] != '#').Select(f => FieldOf(f.Name)).Where(n => n[0] != '.'))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return descriptor.With(hints: descriptor.Hints.WithFlagFields(fields));
        }

        /// <summary>The rows the query's comparisons hold for. The rest of the query is the console's, which has applied it.</summary>
        /// <exception cref="TikCommandTrapException">A comparison of text on a field the console knows and does not print: neither
        /// side can decide it, and every row would come back as a match.</exception>
        internal static IList<TikRecordSentence> Apply(IList<TikRecordSentence> rows, IList<ITikCommandParameter> parameters, ITikCommand command)
        {
            var filters = Filters(parameters);
            if (rows.Count == 0 || !filters.Any(f => IsComparison(f.Name)))
                return rows;

            var printed = new HashSet<string>(rows.SelectMany(r => r.Words.Keys), StringComparer.OrdinalIgnoreCase);
            var undecided = filters.FirstOrDefault(f => IsComparison(f.Name) && !printed.Contains(FieldOf(f.Name))
                                                        && ConsoleTypeOf(f.Value ?? string.Empty) == null);
            if (undecided != null && !filters.Any(f => f.Name[0] == '#'))
                throw new TikCommandTrapException(command, new TikTrapSentenceResult("the filter '?" + undecided.Name + "=" + undecided.Value
                    + "' cannot be applied over a terminal: the console does not compare text, and it does not print '"
                    + FieldOf(undecided.Name) + "'"));
            return rows.Where(r => Holds(r, filters, printed)).ToList();
        }

        private static List<ITikCommandParameter> Filters(IList<ITikCommandParameter> parameters)
            => parameters.Where(p => p.ParameterFormat == TikCommandParameterFormat.Filter && p.Name.Length > 0
                                     && p.Name != TikSpecialProperties.Proplist && p.Name != TikSpecialProperties.Tag).ToList();

        private static string FieldOf(string name)
            => name.Length > 1 && (name[0] == '<' || name[0] == '>' || name[0] == '-') ? name.Substring(1) : name;

        // The postfix query over one row, in three values: null is a field no row was printed with, which only the console
        // could judge. A part without a comparison is the console's altogether, so it is judged only where one is under the
        // same operator.
        private static bool Holds(TikRecordSentence row, List<ITikCommandParameter> filters, HashSet<string> printed)
        {
            var stack = new Stack<(bool? Value, bool Compares)>();
            foreach (var f in filters)
            {
                if (f.Name == "#!")
                {
                    var a = stack.Pop();
                    stack.Push((!a.Value, a.Compares));
                }
                else if (f.Name == "#|" || f.Name == "#&")
                {
                    var b = stack.Pop();
                    var a = stack.Pop();
                    stack.Push((f.Name == "#|" ? a.Value | b.Value : a.Value & b.Value, a.Compares || b.Compares));
                }
                else if (f.Name[0] != '#')
                    stack.Push((Judge(row, f, printed), IsComparison(f.Name)));
            }
            return stack.All(c => !c.Compares || c.Value != false);
        }

        private static bool? Judge(TikRecordSentence row, ITikCommandParameter filter, HashSet<string> printed)
        {
            string field = FieldOf(filter.Name);
            if (!printed.Contains(field))
                return null;
            string value = row.GetResponseFieldOrDefault(field, string.Empty) ?? string.Empty;
            if (IsComparison(filter.Name))
            {
                if (value.Length == 0)
                    return false;
                int order = TikWireOrder.Compare(value, filter.Value);
                return filter.Name[0] == '<' ? order < 0 : order > 0;
            }
            if (filter.Name[0] == '-')
                return value.Length == 0;
            if (filter.Value == null)
                return value.Length > 0;
            return string.Equals(value, filter.Value, StringComparison.Ordinal)
                || (TikBoolText.TryParse(value, out bool a) && TikBoolText.TryParse(filter.Value, out bool b) && a == b)
                || (value.Length > 0 && filter.Value.Length > 0 && TikWireOrder.Compare(value, filter.Value) == 0);
        }
    }
}
