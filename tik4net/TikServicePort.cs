using System;
using System.Globalization;
using tik4net.Helpers;

namespace tik4net
{
    /// <summary>
    /// A TCP or UDP port the router reports, with the service name it gives a port it knows: <c>8291 (winbox)</c>,
    /// <c>5678 (discovery)</c>, or a bare <c>6667</c> — the flows of <c>/tool/torch</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The binary API, REST and the CLI print the same text (7.25.3): the number, and after a space the service name in
    /// parentheses where the router has one. Its list is its own — <c>3986 (winbox-old)</c>, <c>6667</c> with no name —
    /// so the name is read, never derived. WinBox native sends the number alone, and reads with no
    /// <see cref="Name"/>.
    /// </para>
    /// <para>
    /// Two readings of one port are equal whether or not they carry the name: equality and ordering are on
    /// <see cref="Number"/>, as two spellings of one <see cref="TikHexNumber"/> are equal.
    /// </para>
    /// </remarks>
    public readonly struct TikServicePort : IEquatable<TikServicePort>, IComparable<TikServicePort>, IComparable
    {
        /// <summary>The highest port number.</summary>
        public const int MaxNumber = 65535;

        /// <summary>The port number, 0 to 65535.</summary>
        public int Number { get; }

        /// <summary>
        /// The router's name for the port (<c>winbox</c>, <c>discovery</c>), or <c>null</c> where it has none or the
        /// transport does not carry it (WinBox native).
        /// </summary>
        public string? Name { get; }

        /// <summary>A port and, optionally, the router's name for it.</summary>
        /// <param name="number">The port number, 0 to 65535.</param>
        /// <param name="name">The router's name for it; <c>null</c> or empty for none.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is outside 0 to 65535.</exception>
        public TikServicePort(int number, string? name = null)
        {
            if (number < 0 || number > MaxNumber)
                throw new ArgumentOutOfRangeException(nameof(number), number, "A port is 0 to " + MaxNumber + ".");
            Number = number;
            Name = string.IsNullOrEmpty(name) ? null : name;
        }

        /// <summary>Reads a port as the router prints it: <c>8291</c> or <c>8291 (winbox)</c>.</summary>
        /// <param name="value">The value as the router wrote it.</param>
        /// <exception cref="ArgumentException"><paramref name="value"/> is null or empty.</exception>
        /// <exception cref="FormatException"><paramref name="value"/> is not a port in either form.</exception>
        public static TikServicePort Parse(string value)
        {
            Guard.ArgumentNotNullOrEmptyString(value, nameof(value));

            if (TryParseInternal(value, out TikServicePort result))
                return result;

            throw new FormatException($"'{value}' is not a RouterOS port. Expected 8291 or 8291 (winbox).");
        }

        /// <summary><see cref="Parse"/> without the exception.</summary>
        /// <param name="value">The value as the router wrote it.</param>
        /// <param name="result">The parsed port.</param>
        public static bool TryParse(string? value, out TikServicePort result) => TryParseInternal(value, out result);

        private static bool TryParseInternal(string? value, out TikServicePort result)
        {
            result = default;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            string text = value!.Trim();
            string? name = null;
            int space = text.IndexOf(' ');
            if (space >= 0)
            {
                // "8291 (winbox)": one name, in parentheses, after the number.
                string rest = text.Substring(space + 1).Trim();
                if (rest.Length < 3 || rest[0] != '(' || rest[rest.Length - 1] != ')')
                    return false;
                name = rest.Substring(1, rest.Length - 2).Trim();
                if (name.Length == 0 || name.IndexOfAny(new[] { '(', ')', ' ' }) >= 0)
                    return false;
                text = text.Substring(0, space);
            }

            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number > MaxNumber)
                return false;

            result = new TikServicePort(number, name);
            return true;
        }

        /// <summary>The router's form: <c>8291 (winbox)</c>, or the number alone when there is no <see cref="Name"/>.</summary>
        public override string ToString()
            => Name == null
                ? Number.ToString(CultureInfo.InvariantCulture)
                : Number.ToString(CultureInfo.InvariantCulture) + " (" + Name + ")";

        /// <summary>A port with no name.</summary>
        /// <param name="number">The port number, 0 to 65535.</param>
        public static implicit operator TikServicePort(int number) => new TikServicePort(number);

        /// <summary>The port number — see <see cref="Number"/>.</summary>
        /// <param name="value">The value.</param>
        public static explicit operator int(TikServicePort value) => value.Number;

        /// <summary>Equality on the number: <c>8291 (winbox)</c> and <c>8291</c> are the same port.</summary>
        /// <param name="other">The value to compare with.</param>
        public bool Equals(TikServicePort other) => Number == other.Number;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is TikServicePort other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode() => Number.GetHashCode();

        /// <summary>Orders by the number.</summary>
        /// <param name="other">The value to compare with.</param>
        public int CompareTo(TikServicePort other) => Number.CompareTo(other.Number);

        int IComparable.CompareTo(object? obj)
        {
            if (obj == null) return 1;
            if (obj is TikServicePort other) return CompareTo(other);
            throw new ArgumentException("Object is not a " + nameof(TikServicePort) + ".", nameof(obj));
        }

        /// <summary>Equality operator — see <see cref="Equals(TikServicePort)"/>.</summary>
        public static bool operator ==(TikServicePort left, TikServicePort right) => left.Equals(right);

        /// <summary>Inequality operator — see <see cref="Equals(TikServicePort)"/>.</summary>
        public static bool operator !=(TikServicePort left, TikServicePort right) => !left.Equals(right);

        /// <summary>Ordering operator — see <see cref="CompareTo(TikServicePort)"/>.</summary>
        public static bool operator <(TikServicePort left, TikServicePort right) => left.CompareTo(right) < 0;

        /// <summary>Ordering operator — see <see cref="CompareTo(TikServicePort)"/>.</summary>
        public static bool operator >(TikServicePort left, TikServicePort right) => left.CompareTo(right) > 0;

        /// <summary>Ordering operator — see <see cref="CompareTo(TikServicePort)"/>.</summary>
        public static bool operator <=(TikServicePort left, TikServicePort right) => left.CompareTo(right) <= 0;

        /// <summary>Ordering operator — see <see cref="CompareTo(TikServicePort)"/>.</summary>
        public static bool operator >=(TikServicePort left, TikServicePort right) => left.CompareTo(right) >= 0;
    }
}
