using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using tik4net.WireTextFormats;

namespace tik4net.Testing
{
    /// <summary>
    /// A read's rows as <see cref="TikFakeConnection.WithEntities{TEntity}(Func{IEnumerable{TEntity}})"/> evaluates them:
    /// the query, as a postfix stack the way RouterOS reads it, and the field list; a refusal for anything else that would
    /// change which rows come back.
    /// </summary>
    internal sealed class TikFakeRead
    {
        // Print arguments that change how a row is printed, not which rows: the fake prints every row the same way.
        private static readonly HashSet<string> HarmlessArguments = new HashSet<string>(StringComparer.Ordinal)
        {
            "detail", "stats", "without-paging", "terse", "brief", "show-ids", "show-sensitive", "as-value", "value-list", "oid",
        };

        // The query in the order it was sent: a predicate pushes its answer, an operator ('|', '&', '!') pops and pushes.
        private readonly List<(Func<IReadOnlyDictionary<string, string>, bool>? Predicate, char Operator)> _query
            = new List<(Func<IReadOnlyDictionary<string, string>, bool>? Predicate, char Operator)>();
        private int _depth;
        private HashSet<string>? _fields;

        private TikFakeRead()
        {
        }

        /// <exception cref="InvalidOperationException">A row the fake cannot evaluate.</exception>
        internal static TikFakeRead Parse(IEnumerable<string> rows)
        {
            var read = new TikFakeRead();
            foreach (string row in rows.Skip(1))
            {
                if (row.StartsWith(TikSpecialProperties.Tag + "=", StringComparison.Ordinal))
                    continue;
                if (row.StartsWith("?", StringComparison.Ordinal))
                    read.AddFilter(row);
                else if (row.StartsWith("=" + TikSpecialProperties.Proplist + "=", StringComparison.Ordinal))
                    read._fields = new HashSet<string>(
                        row.Substring(TikSpecialProperties.Proplist.Length + 2).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries),
                        StringComparer.Ordinal);
                else if (!(row.StartsWith("=", StringComparison.Ordinal) && HarmlessArguments.Contains(NameOf(row.Substring(1)))))
                    throw Refused(row);
            }
            return read;
        }

        private void AddFilter(string row)
        {
            string body = row.Substring(1);
            if (body.Length == 0)
                throw Refused(row);
            if (body[0] == '#')
            {
                AddOperator(row, NameOf(body.Substring(1)));
                return;
            }
            _depth++;
            if (body[0] == '-')
            {
                // '?-name': the row has no value for it.
                string absent = NameOf(body.Substring(1));
                _query.Add((words => !words.TryGetValue(absent, out var v) || v.Length == 0, ' '));
                return;
            }
            if (body[0] == '<' || body[0] == '>')
            {
                char op = body[0];
                int at = body.IndexOf('=');
                if (at < 0)
                    throw Refused(row);
                string field = body.Substring(1, at - 1), than = body.Substring(at + 1);
                _query.Add((words => words.TryGetValue(field, out var v) && Ordered(v, than, op), ' '));
                return;
            }
            int eq = body.IndexOf('=');
            if (eq < 0)
            {
                _query.Add((words => words.TryGetValue(body, out var v) && v.Length > 0, ' '));
                return;
            }
            string name = body.Substring(0, eq);
            string value = Canonical(body.Substring(eq + 1));
            _query.Add((words => words.TryGetValue(name, out var v) && Canonical(v) == value, ' '));
        }

        // '?#|', '?#&', '?#!'. The other stack operations (a copy of an item) and an operator with nothing under it are
        // refused, as the router would answer them in a way the fake does not model.
        private void AddOperator(string row, string ops)
        {
            if (ops.Length != 1 || "|&!".IndexOf(ops[0]) < 0)
                throw Refused(row);
            int needs = ops[0] == '!' ? 1 : 2;
            if (_depth < needs)
                throw Refused(row);
            _depth -= needs - 1;
            _query.Add((null, ops[0]));
        }

        // As TikQueryStack compares: numbers by value in the invariant culture, anything else ordinally.
        private static bool Ordered(string value, string than, char op)
        {
            int cmp = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
                && double.TryParse(than, NumberStyles.Float, CultureInfo.InvariantCulture, out var b)
                ? a.CompareTo(b)
                : string.CompareOrdinal(value, than);
            return op == '<' ? cmp < 0 : cmp > 0;
        }

        // A boolean is the same value in either spelling: the mapper writes yes/no, the API prints true/false.
        private static string Canonical(string word)
            => TikBoolText.TryParse(word, out bool value) ? (value ? "true" : "false") : word;

        private static string NameOf(string nameAndValue)
        {
            int eq = nameAndValue.IndexOf('=');
            return eq < 0 ? nameAndValue : nameAndValue.Substring(0, eq);
        }

        private static InvalidOperationException Refused(string row)
            => new InvalidOperationException($"TikFakeConnection.WithEntities answers a plain read; '{row}' changes which "
                + "rows a router returns in a way the fake does not evaluate. Script this read with WithResponse.");

        internal bool Matches(IReadOnlyDictionary<string, string> words)
        {
            var stack = new Stack<bool>();
            foreach (var (predicate, op) in _query)
            {
                if (predicate != null)
                    stack.Push(predicate(words));
                else if (op == '!')
                    stack.Push(!stack.Pop());
                else
                {
                    bool right = stack.Pop(), left = stack.Pop();
                    stack.Push(op == '|' ? left || right : left && right);
                }
            }
            // Whatever the query leaves on the stack is ANDed; no query matches every row.
            return stack.All(b => b);
        }

        internal Dictionary<string, string> Project(Dictionary<string, string> words)
            => _fields == null ? words : words.Where(w => _fields.Contains(w.Key)).ToDictionary(w => w.Key, w => w.Value);
    }
}
