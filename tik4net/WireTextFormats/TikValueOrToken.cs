using System;

namespace tik4net.WireTextFormats
{
    /// <summary>
    /// What <see cref="TikDuration"/> and <see cref="TikDataRate"/> share: a value, or the word the router used in place of
    /// one, or neither (the type's default). Two of them are equal on the value, and on the word ignoring its case. In order,
    /// neither comes first, then the values, then the words: RouterOS puts <c>none</c> above every length of time.
    /// </summary>
    internal readonly struct TikValueOrToken<TValue> : IEquatable<TikValueOrToken<TValue>>, IComparable<TikValueOrToken<TValue>>
        where TValue : struct, IComparable<TValue>
    {
        internal readonly TValue? Value;
        internal readonly string? Token;

        internal TikValueOrToken(TValue? value, string? token)
        {
            Value = value;
            Token = token;
        }

        internal TikValueKind Kind(bool isKnownWord)
            => Value.HasValue ? TikValueKind.Value
             : Token == null ? TikValueKind.Empty
             : isKnownWord ? TikValueKind.Special
             : TikValueKind.Unknown;

        public bool Equals(TikValueOrToken<TValue> other)
            => Nullable.Equals(Value, other.Value)
            && string.Equals(Token, other.Token, StringComparison.OrdinalIgnoreCase);

        public int CompareTo(TikValueOrToken<TValue> other)
        {
            if (Value.HasValue && other.Value.HasValue)
                return Value.Value.CompareTo(other.Value.Value);
            if (Token != null && other.Token != null)
                return StringComparer.OrdinalIgnoreCase.Compare(Token, other.Token);
            return Rank.CompareTo(other.Rank);
        }

        private int Rank => Value.HasValue ? 1 : Token != null ? 2 : 0;

        public override bool Equals(object? obj) => obj is TikValueOrToken<TValue> other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = Value.HasValue ? Value.Value.GetHashCode() : 0;
                return (h * 397) ^ (Token == null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Token));
            }
        }
    }
}
