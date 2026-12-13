using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using tik4net.Connection;
using tik4net.Winbox;

namespace tik4net.WinboxNative
{
    /// <summary>
    /// The parameter that names the rows a write or an action runs on, read the way the binary API reads it
    /// (Docs/winbox-native-m2-protocol.md §25.4–25.5).
    /// </summary>
    /// <remarks>
    /// RouterOS spells the selector per command: <c>number</c> on a command that works on one row (<c>get</c>,
    /// <c>/system/script/run</c>), <c>numbers</c> on one that takes several (<c>set</c>, <c>remove</c>,
    /// <c>reset-counters</c>); <c>.id</c> is an alias of either, and when several are given the last one wins. Its value is
    /// one element or a comma-separated list, each element a <c>*HEX</c> handle, a decimal print position or a row name.
    /// M2 has no request that names several rows, so the native transport resolves the list and sends one request per row.
    /// <para>
    /// The caller's spelling carries the single-item/multi-select rule: a list under <c>number</c> is refused, as the API
    /// refuses it. A list under <c>.id</c> is accepted on every command, although the API refuses it on a single-item one:
    /// which commands those are only the router's grammar (<c>/console/inspect</c>) says, and neither the <c>.jg</c> catalog
    /// nor webfig marks it.
    /// </para>
    /// </remarks>
    internal static class WinboxRecordSelector
    {
        /// <summary>The single-row spelling; the API refuses a list under it.</summary>
        internal const string SingleRowParam = "number";

        private static readonly string[] SelectorParams = { TikSpecialProperties.Id, SingleRowParam, "numbers" };

        /// <summary>
        /// Whether <paramref name="parameterName"/> names target rows rather than carrying a value: <c>.id</c> always,
        /// <c>number</c>/<c>numbers</c> unless the window or action declares a field of that name.
        /// </summary>
        internal static bool IsSelector(string parameterName, WinboxFieldResolver fields)
            => string.Equals(parameterName, TikSpecialProperties.Id, StringComparison.Ordinal)
               || (SelectorParams.Contains(parameterName, StringComparer.Ordinal) && !fields.HasField(parameterName));

        /// <summary>The selector the command gives — the last one when it gives several — or null.</summary>
        internal static ITikCommandParameter? Find(TikCommandDescriptor descriptor, WinboxFieldResolver fields)
            => descriptor.Parameters.LastOrDefault(p => IsSelector(p.Name, fields));

        /// <summary>The selector's elements, in the caller's order.</summary>
        internal static string[] Elements(string value) => value.Split(',');

        /// <summary>A print position: plain ASCII digits, no sign — what RouterOS reads as a row number rather than a name.</summary>
        internal static bool TryParsePrintPosition(string value, out int position)
        {
            position = -1;
            if (value.Length == 0) return false;
            foreach (char c in value)
                if (c < '0' || c > '9') return false;
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out position);
        }

        /// <summary>The same command without its selectors.</summary>
        internal static TikCommandDescriptor Without(TikCommandDescriptor descriptor, WinboxFieldResolver fields)
        {
            var kept = descriptor.Parameters.Where(p => !IsSelector(p.Name, fields)).ToList();
            return kept.Count == descriptor.Parameters.Count ? descriptor : descriptor.With(parameters: kept);
        }

        /// <summary>The same command addressed to the one row <paramref name="id"/> by its <c>.id</c>.</summary>
        internal static TikCommandDescriptor ForRow(TikCommandDescriptor descriptor, WinboxFieldResolver fields, int id)
        {
            var parameters = descriptor.Parameters.Where(p => !IsSelector(p.Name, fields)).ToList();
            parameters.Add(new TikCommandParameter(TikSpecialProperties.Id, WinboxRecordId.Format(unchecked((uint)id)),
                TikCommandParameterFormat.NameValue));
            return descriptor.With(parameters: parameters);
        }
    }
}
