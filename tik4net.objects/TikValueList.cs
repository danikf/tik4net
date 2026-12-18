using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace tik4net.Objects
{
    /// <summary>
    /// An immutable list of <see cref="TikValue{T}"/> — a field that holds several values, such as
    /// <c>dst-port=22,8291,1000-2000</c>, <c>connection-state=established,related</c> or <c>hotspot=!from-client,http</c>.
    /// </summary>
    /// <typeparam name="T">The item type: <see cref="TikPortRange"/>, an enum, <c>string</c>, … — never a nullable form;
    /// the property is <c>TikField&lt;TikValueList&lt;T&gt;?&gt;</c>, whose <c>null</c> is "unset the field". On a field
    /// whose members the router negates one by one, a <see cref="TikNegatableValue{T}"/>.</typeparam>
    /// <remarks>
    /// <para>
    /// Each item is a <see cref="TikValue{T}"/>, so an item can be a word <typeparamref name="T"/> cannot hold (a member
    /// a newer RouterOS added) without the rest of the list losing its type. Only a field whose members the router
    /// negates one by one (<c>tcp-flags</c>, <c>hotspot</c>, logging <c>topics</c>) has items that carry their own
    /// <c>!</c>: its item type is <see cref="TikNegatableValue{T}"/>
    /// (<c>TikValueList&lt;TikNegatableValue&lt;FirewallTcpFlag&gt;&gt;</c>). On any other list a <c>!</c> is part of an
    /// item. A <c>!</c> on the whole list (<c>dst-port=!22,8291</c>) is the negation of the
    /// <see cref="TikNegatableField{T}"/> that holds the list: <see cref="Not(T[])"/>.
    /// </para>
    /// <para>
    /// The list is immutable: <see cref="With(TikValue{T}[])"/> and <see cref="Without(TikValue{T}[])"/> return a new one,
    /// so assign the result back (<c>rule.DstPort = rule.DstPort.Value!.With(443)</c>). That is what keeps a copied
    /// property and the change tracker safe: a list changed in place would change the loaded snapshot too, and a save
    /// would send nothing.
    /// </para>
    /// <para>
    /// Two lists are equal when they hold the same items the same number of times, in any order. The router prints some
    /// lists in an order of its own (<c>ack,!syn,fin</c> reads back <c>fin,ack,!syn</c>), so an order-sensitive comparison
    /// would see a change on every reload. A save sends the items in the order the list holds them. A list merge is
    /// stricter: only a list of an enum's members, or one declared <see cref="TikPropertyAttribute.RouterSortsMembers"/>,
    /// ignores order there (see the remarks on <c>TikListMerge.Field</c>).
    /// </para>
    /// <para>
    /// An item never contains a <c>,</c>: the router separates the items with it, so <c>"a,b"</c> as one item would be
    /// sent as two and never equal the two-item list a load returns — a merge would update the row on every run. Every
    /// way of building a list refuses such an item; text that holds several values goes through <see cref="Parse"/>.
    /// </para>
    /// </remarks>
#if NET8_0_OR_GREATER
    [System.Text.Json.Serialization.JsonConverter(typeof(TikValueListJsonConverterFactory))]
#endif
    public sealed class TikValueList<T> : IReadOnlyList<TikValue<T>>, IEquatable<TikValueList<T>>, ITikValueList
    {
        // Whether the items carry their own '!' — the item type says so, nothing else does.
        private static readonly bool MembersNegatable = TikNegatableValue.IsNegatableValue(typeof(T));

        private readonly TikValue<T>[] _items;

        /// <summary>
        /// A list of plain values, one argument per item: <c>new TikValueList&lt;TikPortRange&gt;(22, 8291)</c>,
        /// <c>new TikValueList&lt;string&gt;("1.1.1.1", "8.8.8.8")</c>. For text in the router's spelling
        /// (<c>"1.1.1.1,8.8.8.8"</c>) use <see cref="Parse"/>.
        /// </summary>
        /// <exception cref="ArgumentNullException">An item is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">An item contains a <c>,</c> — it is several items; use <see cref="Parse"/>.</exception>
        public TikValueList(params T[] items)
            : this(Checked(items).Select(i => (TikValue<T>)i))
        {
        }

        /// <summary>
        /// A list whose items may be the router's words:
        /// <c>new TikValueList&lt;FirewallTcpFlag&gt;(FirewallTcpFlag.Syn, TikValue&lt;FirewallTcpFlag&gt;.FromWire("newflag"))</c>.
        /// </summary>
        /// <exception cref="ArgumentNullException">An item holds a <c>null</c> value.</exception>
        /// <exception cref="ArgumentException">An item's value or word contains a <c>,</c>.</exception>
        public TikValueList(params TikValue<T>[] items)
            : this((IEnumerable<TikValue<T>>)(items ?? throw new ArgumentNullException(nameof(items))))
        {
        }

        /// <summary>A list of the given items, in their order.</summary>
        /// <exception cref="ArgumentNullException">An item holds a <c>null</c> value.</exception>
        /// <exception cref="ArgumentException">An item's value or word contains a <c>,</c>.</exception>
        public TikValueList(IEnumerable<TikValue<T>> items)
        {
            _items = (items ?? throw new ArgumentNullException(nameof(items))).ToArray();
            foreach (var item in _items)
            {
                object? member = item.IsWord ? null : item.Value is ITikNegatableValue negatable ? negatable.BoxedValue : item.Value;
                if (!item.IsWord && member == null)
                    throw new ArgumentNullException(nameof(items), "A list item holds a value; null is not one.");
                string? text = item.IsWord ? item.RawValue : member as string;
                if (text != null && text.IndexOf(',') >= 0)
                    throw new ArgumentException("The list item \"" + text + "\" contains ',', which separates the router's "
                        + "items: pass one argument per item, or TikValueList<" + typeof(T).Name + ">.Parse(\"" + text
                        + "\") for text in the router's spelling.", nameof(items));
                if (MembersNegatable && !item.IsWord && text == TikNegation.Bang)
                    // On these lists a bare '!' is the router's whole-list negation, not a member.
                    throw new ArgumentException("A bare '!' is not a member: a '!' on the whole list is written "
                        + "TikValueList<T>.Not(list).", nameof(items));
            }
        }

        private static T[] Checked(T[] items)
        {
            if (items == null)
                throw new ArgumentNullException(nameof(items));
            return items;
        }

        /// <summary>The empty list.</summary>
        public static TikValueList<T> Empty { get; } = new TikValueList<T>(Enumerable.Empty<TikValue<T>>());

        /// <summary>
        /// The list a text spells, the way the router writes it: <c>TikValueList&lt;TikPortRange&gt;.Parse("22,8291,1000-2000")</c>,
        /// <c>TikValueList&lt;TikNegatableValue&lt;FirewallTcpFlag&gt;&gt;.Parse("syn,!ack")</c>. Items are separated by
        /// <c>,</c> (spaces around an item are ignored); the empty text is the empty list. A <c>!</c> in front of an item
        /// negates it on a list of <see cref="TikNegatableValue{T}"/>, and is part of the item on any other.
        /// </summary>
        /// <remarks>
        /// A string does not convert to a list implicitly — C# applies one user-defined conversion per assignment, and the
        /// property's own conversion is the one from <see cref="TikValueList{T}"/>. A <c>!</c> on the whole list is not
        /// part of the list: write it as <see cref="Not(T[])"/>, or parse the field's text with
        /// <see cref="TikNegatableField{T}.Parse"/>.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
        /// <exception cref="FormatException">
        /// An item is empty, is a bare <c>!</c> on a list of <see cref="TikNegatableValue{T}"/> (the router's whole-list
        /// <c>!</c>), or is not a value of <typeparamref name="T"/> — a word an enum has no member for goes in as
        /// <see cref="TikValue{T}.FromWire"/>.
        /// </exception>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public static TikValueList<T> Parse(string text)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));
            return TryParseInternal(text, out TikValueList<T>? result, out FormatException? failure) ? result! : throw failure!;
        }

        /// <summary><see cref="Parse"/> without the exception: false for text <see cref="Parse"/> refuses, <c>null</c> included.</summary>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public static bool TryParse(string? text, out TikValueList<T>? result)
        {
            result = null;
            return text != null && TryParseInternal(text, out result, out _);
        }

        /// <summary>The list <paramref name="text"/> spells, or the <see cref="FormatException"/> <see cref="Parse"/> throws.</summary>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        private static bool TryParseInternal(string text, out TikValueList<T>? result, out FormatException? failure)
        {
            result = null;
            failure = null;
            if (text.Trim().Length == 0)
            {
                result = Empty;
                return true;
            }
            var converter = new TikWireConverter(typeof(T), "TikValueList<" + typeof(T).Name + ">", "Parse");
            var items = new List<TikValue<T>>();
            foreach (string element in text.Split(','))
            {
                string word = element.Trim();
                if (word.Length == 0)
                    failure = new FormatException("\"" + text + "\" has an empty item.");
                else if (MembersNegatable && word == TikNegation.Bang)
                    failure = new FormatException("\"" + text + "\" has a bare '!': a '!' on the whole list is written TikValueList<T>.Not(list).");
                else if (!TikValueListWire.TryParseItem(word, converter, out T value, out FormatException? itemFailure))
                    failure = NotAnItem(word, itemFailure);
                else
                {
                    items.Add(value);
                    continue;
                }
                return false;
            }
            result = new TikValueList<T>(items);
            return true;
        }

        private static FormatException NotAnItem(string word, Exception? inner)
            => new FormatException("\"" + word + "\" is not a " + ItemTypeName
                + (typeof(T).IsEnum || MembersNegatable ? "; a word from another RouterOS version goes in as TikValue<" + ItemTypeName + ">.FromWire(\"" + word + "\")." : "."),
                inner);

        private static string ItemTypeName
            => MembersNegatable ? "TikNegatableValue<" + typeof(T).GenericTypeArguments[0].Name + ">" : typeof(T).Name;

        /// <inheritdoc/>
        public int Count => _items.Length;

        /// <inheritdoc/>
        public TikValue<T> this[int index] => _items[index];

        /// <summary>
        /// The whole list negated — the router's <c>dst-port=!22,8291</c>, a <see cref="TikNegatableField{T}"/> to assign:
        /// <c>rule.DstPort = TikValueList&lt;TikPortRange&gt;.Not(22, 8291)</c>.
        /// </summary>
        /// <exception cref="ArgumentNullException">An item is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">An item contains a <c>,</c>.</exception>
        public static TikNegatableField<TikValueList<T>?> Not(params T[] items)
            => TikNegatableField<TikValueList<T>?>.Not(new TikValueList<T>(items));

        /// <summary>The whole list negated, its items possibly the router's words (<see cref="Not(T[])"/>).</summary>
        /// <exception cref="ArgumentNullException">An item holds a <c>null</c> value.</exception>
        /// <exception cref="ArgumentException">An item's value or word contains a <c>,</c>.</exception>
        public static TikNegatableField<TikValueList<T>?> Not(params TikValue<T>[] items)
            => TikNegatableField<TikValueList<T>?>.Not(new TikValueList<T>(items));

        /// <summary>This list, negated as a whole (<see cref="Not(T[])"/>).</summary>
        /// <exception cref="ArgumentNullException"><paramref name="list"/> is <c>null</c>.</exception>
        public static TikNegatableField<TikValueList<T>?> Not(TikValueList<T> list)
            => TikNegatableField<TikValueList<T>?>.Not(list ?? throw new ArgumentNullException(nameof(list)));

        /// <summary>This list with <paramref name="items"/> appended.</summary>
        /// <exception cref="ArgumentException">An item's value or word contains a <c>,</c>.</exception>
        public TikValueList<T> With(params TikValue<T>[] items)
            => WithInternal(items ?? throw new ArgumentNullException(nameof(items)));

        /// <summary>This list with <paramref name="items"/> appended: <c>ports.With(443)</c>.</summary>
        /// <exception cref="ArgumentException">An item contains a <c>,</c>.</exception>
        public TikValueList<T> With(params T[] items)
            => WithInternal(Checked(items).Select(i => (TikValue<T>)i).ToArray());

        private TikValueList<T> WithInternal(IEnumerable<TikValue<T>> items) => new TikValueList<T>(_items.Concat(items));

        /// <summary>
        /// This list without the items equal to any of <paramref name="items"/> — a negated member matches only a negated
        /// one (<c>flags.Without(TikNegatableValue&lt;TcpFlag&gt;.Not(TcpFlag.Ack))</c>).
        /// </summary>
        public TikValueList<T> Without(params TikValue<T>[] items)
            => WithoutInternal(items ?? throw new ArgumentNullException(nameof(items)));

        /// <summary>This list without the plain items equal to any of <paramref name="items"/>: <c>ports.Without(22)</c>.</summary>
        public TikValueList<T> Without(params T[] items)
            => WithoutInternal(Checked(items).Select(i => (TikValue<T>)i).ToArray());

        private TikValueList<T> WithoutInternal(TikValue<T>[] remove) => new TikValueList<T>(_items.Where(i => !remove.Contains(i)));

        bool ITikValueList.MembersNegatable => MembersNegatable;

        string? ITikValueList.UnknownItems
        {
            get
            {
                var words = _items.Where(i => i.IsWord).Select(i => i.ToString()).ToList();
                return words.Count == 0 ? null : string.Join(",", words);
            }
        }

        /// <inheritdoc/>
        public IEnumerator<TikValue<T>> GetEnumerator() => ((IEnumerable<TikValue<T>>)_items).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();

        /// <summary>The same items the same number of times, in any order.</summary>
        public bool Equals(TikValueList<T>? other)
        {
            if (ReferenceEquals(this, other))
                return true;
            if (other == null || other._items.Length != _items.Length)
                return false;
            var counts = new Dictionary<TikValue<T>, int>();
            foreach (var item in _items)
                counts[item] = counts.TryGetValue(item, out int n) ? n + 1 : 1;
            foreach (var item in other._items)
            {
                if (!counts.TryGetValue(item, out int n) || n == 0)
                    return false;
                counts[item] = n - 1;
            }
            return true;
        }

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is TikValueList<T> other && Equals(other);

        /// <summary>A hash that does not depend on the order of the items, as <see cref="Equals(TikValueList{T})"/> does not.</summary>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = _items.Length;
                foreach (var item in _items)
                    hash += item.GetHashCode() * 31 + 7;
                return hash;
            }
        }

        /// <summary>The same items the same number of times, in any order.</summary>
        public static bool operator ==(TikValueList<T>? a, TikValueList<T>? b) => a is null ? b is null : a.Equals(b);

        /// <summary>The negation of <c>a == b</c>.</summary>
        public static bool operator !=(TikValueList<T>? a, TikValueList<T>? b) => !(a == b);

        /// <summary>The items in the router's spelling, comma-separated: <c>22,8291,1000-2000</c>, <c>!from-client,http</c>.</summary>
        public override string ToString() => string.Join(",", _items.Select(i => i.ToString()));
    }

    /// <summary>The mapper's non-generic view of a <see cref="TikValueList{T}"/>.</summary>
    internal interface ITikValueList
    {
        /// <summary>The items the type cannot hold, comma-separated as the router printed them; else <c>null</c>.</summary>
        string? UnknownItems { get; }

        /// <summary>Whether the items carry their own <c>!</c> — a list of <see cref="TikNegatableValue{T}"/>.</summary>
        bool MembersNegatable { get; }
    }
}
