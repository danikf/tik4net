using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text;
using tik4net.Helpers;
using tik4net.WireTextFormats;

namespace tik4net.Connection
{
    /// <summary>
    /// The connection-string form of a <see cref="TikConnectionSetup"/> — see
    /// <see cref="TikConnectionSetup.FromConnectionString(string)"/> for the keys.
    /// </summary>
    /// <remarks>
    /// ADO.NET's syntax, parsed by <see cref="DbConnectionStringBuilder"/>: <c>key=value</c> pairs separated by <c>;</c>,
    /// keys case-insensitive, a value holding <c>;</c> or <c>=</c> quoted with <c>"</c> or <c>'</c>. Every key is a property
    /// of the setup; an unknown key is refused rather than ignored, so a typo cannot quietly open with a default. The
    /// string is read into a <see cref="TikConnectionStringBuilder"/>, which turns it into the setup: the keys and their
    /// value forms are defined once, here and there.
    /// </remarks>
    internal static class TikConnectionString
    {
        // Canonical key -> its aliases. The canonical spelling is what the builder writes, in this order.
        private static readonly (string Key, string[] Aliases)[] Keys =
        {
            ("transport", new[] { "connectionType" }),
            ("host", new[] { "server", "address" }),
            ("routerMac", new[] { "mac" }),
            ("user", new[] { "username", "uid" }),
            ("password", new[] { "pwd" }),
            ("port", new string[0]),
            ("connectTimeout", new string[0]),
            ("receiveTimeout", new string[0]),
            ("sendTimeout", new string[0]),
            ("encoding", new string[0]),
            ("allowInvalidCertificate", new string[0]),
            ("certificateFingerprint", new string[0]),
            ("sshHostKeyFingerprint", new string[0]),
            ("allowLegacyWinboxLogin", new string[0]),
            ("cancellationMode", new string[0]),
            ("cliReadPageSize", new string[0]),
            ("cliFieldSeparator", new string[0]),
            ("catalogCachePath", new string[0]),
            ("validateWrites", new string[0]),
            ("sendTagWithSyncCommand", new string[0]),
            ("debug", new[] { "debugEnabled" }),
            ("romon.host", new string[0]),
            ("romon.user", new string[0]),
            ("romon.password", new string[0]),
            ("romon.port", new string[0]),
        };

        internal static IEnumerable<string> CanonicalKeys => Keys.Select(k => k.Key);

        /// <summary>The canonical spelling of <paramref name="key"/> or one of its aliases.</summary>
        /// <exception cref="ArgumentException">Not a key.</exception>
        internal static string Canonical(string key, string paramName)
        {
            foreach (var (canonical, aliases) in Keys)
                if (string.Equals(key, canonical, StringComparison.OrdinalIgnoreCase)
                    || aliases.Any(a => string.Equals(key, a, StringComparison.OrdinalIgnoreCase)))
                    return canonical;
            throw new ArgumentException(string.Format(CultureInfo.InvariantCulture,
                "Unknown key '{0}' in the connection string. Known keys: {1}.", key, string.Join(", ", CanonicalKeys)),
                paramName);
        }

        internal static TikConnectionSetup Parse(string connectionString, TikPasswordSources sources)
        {
            Guard.ArgumentNotNullOrEmptyString(connectionString, nameof(connectionString));
            return TikConnectionStringBuilder.ToSetupInternal(ReadKeys(connectionString), sources, readPasswords: true);
        }

        // Every key under its canonical spelling, as typed values; a key named twice (under two of its names) is refused.
        internal static Dictionary<string, object> ReadKeys(string connectionString)
        {
            var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
            var values = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (string key in builder.Keys)
            {
                string canonical = Canonical(key, "connectionString");
                if (values.ContainsKey(canonical))
                    throw new ArgumentException($"The connection string names '{canonical}' twice.", nameof(connectionString));
                values[canonical] = ReadValue(canonical,
                    Convert.ToString(builder[key], CultureInfo.InvariantCulture) ?? string.Empty);
            }
            return values;
        }

        // One key's text as the value the builder holds for it.
        private static object ReadValue(string key, string v)
        {
            switch (key)
            {
                case "transport": return ParseEnum<TikConnectionType>(key, v);
                case "port":
                case "cliReadPageSize":
                case "romon.port": return ParseInt(key, v);
                case "connectTimeout":
                case "receiveTimeout":
                case "sendTimeout": return ParseTime(key, v);
                case "encoding": return ParseEncoding(v);
                case "allowInvalidCertificate":
                case "allowLegacyWinboxLogin":
                case "validateWrites":
                case "sendTagWithSyncCommand":
                case "debug": return ParseBool(key, v);
                case "cancellationMode": return ParseEnum<TikCancellationMode>(key, v);
                default: return v;
            }
        }

        // The setup as a connection string, the password masked: a setup written to a log must not carry it.
        internal static string Format(TikConnectionSetup setup)
        {
            var parts = new List<string>();
            void Add(string key, object? value)
            {
                if (value == null) return;
                string text = value is bool b ? (b ? "true" : "false")
                    : value is TimeSpan t ? t.ToString("c", CultureInfo.InvariantCulture)
                    : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                parts.Add(key + "=" + Quote(text));
            }

            Add("transport", setup.ConnectionType);
            Add("host", setup.Address.RomonId ?? setup.Host);
            Add("routerMac", setup.RouterMac ?? setup.Address.Mac);
            Add("user", setup.User);
            parts.Add("password=***");
            Add("port", setup.Port);
            if (setup.RomonAgentSetup is TikRomonAgentSetup romon)
            {
                Add("romon.host", romon.Address.Host ?? romon.Address.Mac);
                Add("romon.user", romon.User);
                parts.Add("romon.password=***");
                Add("romon.port", romon.Port);
            }
            return string.Join(";", parts);
        }

        /// <summary>A value as the ADO.NET parser reads it back: quoted when it holds a separator, a quote or edge
        /// whitespace, and when it is empty, so that an empty value stays a value.</summary>
        internal static string Quote(string text)
            => text.Length == 0 || text.IndexOfAny(new[] { ';', '=', '"', '\'' }) >= 0 || text.Trim() != text
                ? "\"" + text.Replace("\"", "\"\"") + "\""
                : text;

        /// <summary>A timeout the setup takes: positive and at most <see cref="int.MaxValue"/> milliseconds, or
        /// <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>.</summary>
        internal static bool IsTimeout(TimeSpan value)
            => value == System.Threading.Timeout.InfiniteTimeSpan
               || (value > TimeSpan.Zero && value.TotalMilliseconds <= int.MaxValue);

        private static int ParseInt(string key, string v)
            => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n
               : throw new ArgumentException($"'{key}={v}' is not a whole number.", "connectionString");

        private static bool ParseBool(string key, string v)
            => TikBoolText.TryParse(v, out bool value) ? value
               : throw new ArgumentException($"'{key}={v}' is not true or false.", "connectionString");

        // Seconds, ADO.NET's way ("15", "2.5"), or a TimeSpan ("00:00:15").
        private static TimeSpan ParseTime(string key, string v)
        {
            if (string.Equals(v, "infinite", StringComparison.OrdinalIgnoreCase))
                return System.Threading.Timeout.InfiniteTimeSpan;
            TimeSpan parsed = ParseSpan(key, v);
            return parsed > TimeSpan.Zero && IsTimeout(parsed) ? parsed
                : throw new ArgumentException($"'{key}={v}' is not a timeout: it is positive, or 'infinite' for no bound of its own.",
                    "connectionString");
        }

        private static TimeSpan ParseSpan(string key, string v)
        {
            if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) && seconds >= 0)
            {
                try { return TimeSpan.FromSeconds(seconds); }
                catch (OverflowException ex)
                {
                    throw new ArgumentException($"'{key}={v}' is more seconds than a TimeSpan holds.", "connectionString", ex);
                }
            }
            return TimeSpan.TryParse(v, CultureInfo.InvariantCulture, out TimeSpan span) && span >= TimeSpan.Zero ? span
                : throw new ArgumentException($"'{key}={v}' is neither seconds nor a TimeSpan.", "connectionString");
        }

        private static TEnum ParseEnum<TEnum>(string key, string v) where TEnum : struct
            => Enum.TryParse(v, ignoreCase: true, out TEnum value) && Enum.IsDefined(typeof(TEnum), value) && !int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
                ? value
                : throw new ArgumentException($"'{key}={v}' is not one of {string.Join(", ", Enum.GetNames(typeof(TEnum)))}.", "connectionString");

        private static Encoding ParseEncoding(string v)
        {
            try { return Encoding.GetEncoding(v); }
            catch (ArgumentException ex)
            {
                throw new ArgumentException($"'encoding={v}' is not an encoding name (utf-8, us-ascii, …).", "connectionString", ex);
            }
        }
    }
}
