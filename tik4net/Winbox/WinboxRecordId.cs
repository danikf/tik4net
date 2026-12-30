using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace tik4net.Winbox
{
    /// <summary>
    /// The RouterOS <c>*HEX</c> record handle (<c>.id</c>) and the M2 record id it stands for: one parse and one format
    /// for every native path that reads or writes it. Also the <c>**</c> id a row named by its name carries
    /// (<see cref="FormatName"/>).
    /// </summary>
    internal static class WinboxRecordId
    {
        /// <summary>
        /// Reads a <c>*HEX</c> handle (<c>"*1A"</c> → <c>0x1A</c>). The id is a u32 read by its bits, so a handle with
        /// the high bit set (a route's <c>*80000019</c>, <c>/queue/type</c>'s <c>*FFFFFFFA</c>) parses to a negative
        /// <see cref="int"/>, which is what the M2 layer sends. <c>false</c> for anything else — a friendly name, a
        /// <c>**</c> name id, or no value at all.
        /// </summary>
        internal static bool TryParse(string? text, out int id)
        {
            id = 0;
            return !string.IsNullOrEmpty(text) && text!.StartsWith("*")
                   && int.TryParse(text.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
        }

        /// <summary>The <c>*HEX</c> handle of an M2 record id.</summary>
        internal static string Format(uint id) => "*" + id.ToString("X", CultureInfo.InvariantCulture);

        /// <summary>The <c>*HEX</c> handle of a record id the decoder read as a (non-negative) 64-bit number.</summary>
        internal static string Format(ulong id) => "*" + id.ToString("X", CultureInfo.InvariantCulture);

        // Paths whose rows the API names by their name rather than by a handle, and the RouterOS version that began it:
        // 7.21's "console - changed file id format". Measured: 6.49.21 prints a file's *HEX handle (the M2 one native
        // reads), 7.21.5 and 7.25.3 the '**' id (2026-12-22). No other path of the entity catalog prints one on 7.25.3.
        private static readonly Dictionary<string, Version> NameIdSince = new Dictionary<string, Version>(StringComparer.Ordinal)
        {
            ["/file"] = new Version(7, 21),
        };

        /// <summary>
        /// Whether the API names a row of <paramref name="apiPath"/> by its name (<see cref="FormatName"/>) on a router
        /// of <paramref name="routerVersion"/>. <c>false</c> on an unknown version: the handle still addresses the row
        /// over WinBox native.
        /// </summary>
        internal static bool IdIsTheName(string apiPath, Version? routerVersion)
            => routerVersion != null && NameIdSince.TryGetValue(apiPath, out var since) && routerVersion >= since;

        /// <summary>
        /// The window that takes a RENAME of a file on RouterOS 7.21+, addressed by the file's name
        /// (<see cref="WinboxM2Protocol.RecordKey.NameId"/>). The numeric-handle window <c>[72]</c> answers success to a
        /// new name there and changes nothing (7.21.5 and 7.25.3, 2026-12-30).
        /// </summary>
        internal static readonly WinboxHandler FilesByName = new WinboxHandler(72, 5);

        // The '**' id is the row's name as an M2 field — key 0xFE0010 (the Name key, sfe0010), then the string's type byte
        // and length — written as one big-endian number in base62. Type 0x21 carries a one-byte length, 0x20 a two-byte
        // little-endian one, as every M2 string does. Both measured on 7.25.3: names of 5 to 59 bytes and one of 301.
        private const string Base62 = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        private static readonly byte[] NameKey = { 0x10, 0x00, 0xFE };
        private const byte ShortString = 0x21, LongString = 0x20;

        /// <summary>
        /// The <c>**</c> id the API gives a row named <paramref name="name"/> (<c>autosupout.rif</c> →
        /// <c>**YHreAtYW0Rzfws6wJ5xXOmqd4</c>), on the paths <see cref="IdIsTheName"/> names.
        /// </summary>
        internal static string FormatName(string name)
        {
            byte[] text = Encoding.UTF8.GetBytes(name);
            var bytes = new List<byte>(NameKey.Length + 3 + text.Length);
            bytes.AddRange(NameKey);
            if (text.Length <= 0xFF)
            {
                bytes.Add(ShortString);
                bytes.Add((byte)text.Length);
            }
            else
            {
                bytes.Add(LongString);
                bytes.Add((byte)(text.Length & 0xFF));
                bytes.Add((byte)(text.Length >> 8));
            }
            bytes.AddRange(text);
            return "**" + ToBase62(bytes.ToArray());
        }

        /// <summary>
        /// Reads a <c>**</c> id back to the name it carries. <c>false</c> for a <c>*HEX</c> handle, a name, and a
        /// <c>**</c> text that does not hold a whole name field.
        /// </summary>
        internal static bool TryParseName(string? text, out string? name)
        {
            name = null;
            if (text == null || text.Length < 3 || !text.StartsWith("**", StringComparison.Ordinal))
                return false;
            byte[]? bytes = FromBase62(text, 2);
            if (bytes == null || bytes.Length < NameKey.Length + 2)
                return false;
            for (int i = 0; i < NameKey.Length; i++)
                if (bytes[i] != NameKey[i])
                    return false;

            int at = NameKey.Length;
            int length;
            if (bytes[at] == ShortString)
            {
                length = bytes[at + 1];
                at += 2;
            }
            else if (bytes[at] == LongString && bytes.Length >= at + 3)
            {
                length = bytes[at + 1] | (bytes[at + 2] << 8);
                at += 3;
            }
            else
                return false;
            if (bytes.Length - at != length)
                return false;
            name = Encoding.UTF8.GetString(bytes, at, length);
            return true;
        }

        private static string ToBase62(byte[] bigEndian)
        {
            var digits = new StringBuilder();
            var number = (byte[])bigEndian.Clone();
            int start = 0;
            while (start < number.Length)
            {
                int remainder = 0;
                for (int i = start; i < number.Length; i++)
                {
                    int value = (remainder << 8) | number[i];
                    number[i] = (byte)(value / 62);
                    remainder = value % 62;
                }
                digits.Insert(0, Base62[remainder]);
                while (start < number.Length && number[start] == 0) start++;
            }
            return digits.ToString();
        }

        private static byte[]? FromBase62(string text, int from)
        {
            var number = new List<byte>();   // little-endian while it is built
            for (int i = from; i < text.Length; i++)
            {
                int digit = Base62.IndexOf(text[i]);
                if (digit < 0)
                    return null;
                int carry = digit;
                for (int b = 0; b < number.Count; b++)
                {
                    int value = number[b] * 62 + carry;
                    number[b] = (byte)value;
                    carry = value >> 8;
                }
                for (; carry > 0; carry >>= 8)
                    number.Add((byte)carry);
            }
            number.Reverse();
            return number.ToArray();
        }
    }
}
