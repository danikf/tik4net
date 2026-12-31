using System;
using System.Globalization;
using System.Net;

namespace tik4net.WireTextFormats
{
    /// <summary>
    /// The order RouterOS compares two values in for <c>?&lt;name=</c> and <c>?&gt;name=</c>, for a query evaluated here
    /// instead of on the router: WinBox native and the polled reads (<c>TikQueryStack</c>), and text over the CLI (<c>CliComparisonFilter</c>).
    /// </summary>
    /// <remarks>
    /// The router compares by the field's type, which the printed text does not name, so the type is read off the two texts:
    /// both numbers, both durations, both rates, both addresses, both dates, both hexadecimal; anything else by its text,
    /// ordinally. Measured over the API on 7.25.3: a duration compares by its length, a word standing in for one
    /// (<c>none</c>) is above every length, and a prefix compares by its address, then by its length.
    /// <para>Everything is read in the invariant culture: the wire format is the same on every machine.</para>
    /// </remarks>
    internal static class TikWireOrder
    {
        /// <summary>Negative when <paramref name="a"/> is below <paramref name="b"/>, positive when above, zero when neither.</summary>
        internal static int Compare(string? a, string? b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
                return string.CompareOrdinal(a, b);

            if (TryNumber(a!, out double na) && TryNumber(b!, out double nb))
                return na.CompareTo(nb);
            // At least one a real length: two words have no length to compare. Before the rates, as '1m' reads as either.
            if (TikDuration.TryParse(a, out TikDuration da) && TikDuration.TryParse(b, out TikDuration db) && (da.HasValue || db.HasValue))
                return da.Order(db);
            // A bare number asked of a duration is seconds: '?>timeout=5' selects what '?>timeout=5s' does (7.25.3, 6.49.21).
            if (TryNumber(b!, out double seconds) && TikDuration.TryParse(a, out da) && da.HasValue)
                return da.Value!.Value.TotalSeconds.CompareTo(seconds);
            if (TikDataRate.TryParse(a, out TikDataRate ra) && TikDataRate.TryParse(b, out TikDataRate rb) && (ra.HasValue || rb.HasValue))
                return ra.Order(rb);
            if (TryAddress(a!, out byte[] aa, out int pa) && TryAddress(b!, out byte[] ab, out int pb))
                return CompareAddresses(aa, pa, ab, pb);
            if (TikDateTimeHelper.TryFromTikDateTime(a!, out DateTime ta) && TikDateTimeHelper.TryFromTikDateTime(b!, out DateTime tb))
                return ta.CompareTo(tb);
            if (TryHex(a!, out ulong ha) && TryHex(b!, out ulong hb))
                return ha.CompareTo(hb);
            return string.CompareOrdinal(a, b);
        }

        private static bool TryNumber(string text, out double number)
            => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);

        private static bool TryHex(string text, out ulong number)
        {
            number = 0;
            return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && ulong.TryParse(text.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number);
        }

        // An IPv4 or IPv6 address, with or without a prefix length; without one it is the whole address.
        private static bool TryAddress(string text, out byte[] address, out int prefix)
        {
            address = Array.Empty<byte>();
            prefix = 0;
            int slash = text.IndexOf('/');
            string head = slash < 0 ? text : text.Substring(0, slash);
            // IPAddress reads '10' and '10.1' as addresses too; RouterOS prints all four parts.
            if (head.IndexOf(':') < 0 && head.Split('.').Length != 4)
                return false;
            if (!IPAddress.TryParse(head, out IPAddress? parsed))
                return false;
            address = parsed.GetAddressBytes();
            prefix = address.Length * 8;
            return slash < 0 || int.TryParse(text.Substring(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out prefix);
        }

        private static int CompareAddresses(byte[] a, int prefixA, byte[] b, int prefixB)
        {
            if (a.Length != b.Length)
                return a.Length.CompareTo(b.Length);   // IPv4 before IPv6
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i])
                    return a[i].CompareTo(b[i]);
            return prefixA.CompareTo(prefixB);
        }
    }
}
