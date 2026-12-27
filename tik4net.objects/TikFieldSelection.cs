using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using tik4net.Connection;
using tik4net.Helpers;

namespace tik4net.Objects
{
    /// <summary>
    /// The fields a load was asked for (<c>x =&gt; x.Name, x =&gt; x.Comment</c>), as the <c>.proplist</c> it sends.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>.id</c> is always asked for, so a loaded row can be saved and deleted, and always <b>last</b>. RouterOS 6 stops a
    /// <c>.proplist</c> at the first name it does not know and says nothing about it, so a row that comes back without its
    /// <c>.id</c> is a list that was cut short: <see cref="IsCutShort"/>. The load then reads the whole rows and keeps the
    /// chosen fields with <see cref="Trim"/>. RouterOS 7 ignores an unknown name.
    /// </para>
    /// <para>
    /// An entity without an <c>.id</c> has nothing to tell a cut list by, so its rows are read whole at once.
    /// </para>
    /// </remarks>
    internal sealed class TikFieldSelection
    {
        private readonly string _proplist;

        private TikFieldSelection(string proplist, bool canBeSent)
        {
            _proplist = proplist;
            CanBeSent = canBeSent;
        }

        /// <summary>Whether the list may be sent to the router: a cut one is recognized by the missing <c>.id</c>.</summary>
        internal bool CanBeSent { get; }

        /// <summary>The selection <paramref name="fields"/> make, or <c>null</c> when they name none: the whole row.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="fields"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">One of <paramref name="fields"/> is not a mapped property of the entity.</exception>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        internal static TikFieldSelection? Of<TEntity>(Expression<Func<TEntity, object?>>[] fields)
        {
            Guard.ArgumentNotNull(fields, nameof(fields));
            if (fields.Length == 0)
                return null;

            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            var names = fields.Select(field => Resolve(metadata, field))
                .SelectMany(property => new[] { property.FieldName }.Concat(property.AlternateNames))
                .Where(name => name != TikSpecialProperties.Id)
                .Distinct(StringComparer.Ordinal);
            if (metadata.HasIdProperty)
                names = names.Concat(new[] { TikSpecialProperties.Id });
            return new TikFieldSelection(string.Join(",", names), metadata.HasIdProperty);
        }

        // The mapped property a selector names; anything else is refused here, before a word is sent.
        private static TikEntityPropertyAccessor Resolve<TEntity>(TikEntityMetadata metadata, Expression<Func<TEntity, object?>> field)
        {
            if (field == null)
                throw new ArgumentException("A chosen field is null.", "fields");

            Expression body = field.Body;
            // The boxing to object the compiler adds. A conversion with a method reads the field's value: not a field.
            while (body is UnaryExpression convert && convert.NodeType == ExpressionType.Convert && convert.Method == null)
                body = convert.Operand;
            if (!(body is MemberExpression member) || member.Expression != field.Parameters[0])
                throw new ArgumentException("'" + field + "' does not choose a field: name a property of "
                    + typeof(TEntity).Name + " itself, as in x => x.Name.", "fields");

            return metadata.Properties.FirstOrDefault(p => p.PropertyName == member.Member.Name)
                ?? throw new ArgumentException("The property '" + member.Member.Name + "' of " + typeof(TEntity).Name
                    + " has no [TikProperty], so there is no field of the router to load.", "fields");
        }

        /// <summary><paramref name="parameters"/> with the chosen fields as the command's <c>.proplist</c>.</summary>
        internal ITikCommandParameter[] AddTo(ITikConnection connection, ITikCommandParameter[] parameters)
            => parameters.Concat(new[]
            {
                connection.CreateParameter(TikSpecialProperties.Proplist, _proplist, TikCommandParameterFormat.NameValue),
            }).ToArray();

        /// <summary>Whether the router dropped the end of the list: a row without the <c>.id</c> that was asked for last.</summary>
        internal static bool IsCutShort(IEnumerable<ITikReSentence> rows)
            => rows.Any(row => !row.Words.ContainsKey(TikSpecialProperties.Id));

        /// <summary>The whole rows, cut down to the chosen fields.</summary>
        internal IReadOnlyList<ITikReSentence> Trim(IEnumerable<ITikReSentence> wholeRows)
            => TikProplist.Trim(wholeRows, _proplist);
    }
}
