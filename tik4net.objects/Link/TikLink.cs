using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using tik4net.Helpers;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>
    /// The root of TikLink, the menu tree of a connection: <c>connection.Link</c>. A path after <c>Link</c> is the
    /// router's path on RouterOS 7, and each node offers the O/R mapper's verbs for the entity it leads to —
    /// <c>connection.Link.X.Verb(…)</c> is <c>connection.Verb&lt;T&gt;(…)</c>.
    /// </summary>
    /// <remarks>
    /// A node holds nothing but its connection, so it is cheap to create and nothing needs to be kept or disposed.
    /// <see cref="OfList{TEntity}"/>, <see cref="OfOrderedList{TEntity}"/> and <see cref="OfSingle{TEntity}"/> reach an
    /// entity that has no place in the tree (the caller's own, or one only RouterOS 6 has), each checking the entity's
    /// shape when called. The menu properties are C# 14 extension members in the <c>tik4net.Link</c> namespace; an older
    /// compiler sees <c>Link</c> as the static call <c>TikLinkExtensions.get_Link(connection)</c> and keeps the mapper's
    /// API.
    /// </remarks>
    public sealed class TikLink : ITikLinkExportable
    {
        /// <summary>A root over <paramref name="connection"/>; usually reached as <c>connection.Link</c>.</summary>
        /// <param name="connection">The connection every node of the tree sends its commands over.</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLink(ITikConnection connection)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            InnerConnection = connection;
        }

        /// <summary>The connection this root and every node under it send their commands over.</summary>
        public ITikConnection InnerConnection { get; }

        string? ITikLinkExportable.ExportPath => null;

        /// <summary>
        /// A list node for any <c>[TikEntity]</c> that is not a singleton, at the path its attribute names — for an entity
        /// that has no place in the tree. The verbs its menu does not offer (the entity's <c>SupportedOperations</c>) are
        /// refused when called, as by the mapper.
        /// </summary>
        /// <typeparam name="TEntity">The entity class; it needs <c>[TikEntity]</c> (TIK004).</typeparam>
        /// <exception cref="InvalidOperationException"><typeparamref name="TEntity"/> is a singleton (<see cref="OfSingle{TEntity}"/>).</exception>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TikLinkList<TEntity> OfList<TEntity>()
            where TEntity : new()
        {
            RequireShape<TEntity>(singleton: false, ordered: false, nameof(OfList));
            return new TikLinkList<TEntity>(InnerConnection);
        }

        /// <summary>
        /// An ordered list node (<c>Move</c>, <c>MoveToEnd</c>) for any ordered <c>[TikEntity]</c>, at the path its
        /// attribute names — for an entity that has no place in the tree. The verbs its menu does not offer are refused when
        /// called, as by the mapper.
        /// </summary>
        /// <typeparam name="TEntity">The entity class; it needs <c>[TikEntity]</c> (TIK004).</typeparam>
        /// <exception cref="InvalidOperationException"><typeparamref name="TEntity"/> is a singleton, or is not
        /// <see cref="TikEntityAttribute.IsOrdered"/>.</exception>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TikLinkOrderedList<TEntity> OfOrderedList<TEntity>()
            where TEntity : new()
        {
            RequireShape<TEntity>(singleton: false, ordered: true, nameof(OfOrderedList));
            return new TikLinkOrderedList<TEntity>(InnerConnection);
        }

        /// <summary>
        /// A singleton node for any <see cref="TikEntityAttribute.IsSingleton"/> <c>[TikEntity]</c>, at the path its
        /// attribute names — for an entity that has no place in the tree. <c>Save</c> on a menu without <c>set</c> is
        /// refused when called, as by the mapper.
        /// </summary>
        /// <typeparam name="TEntity">The entity class; it needs <c>[TikEntity]</c> (TIK004).</typeparam>
        /// <exception cref="InvalidOperationException"><typeparamref name="TEntity"/> is not a singleton (<see cref="OfList{TEntity}"/>).</exception>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TikLinkSingleton<TEntity> OfSingle<TEntity>()
            where TEntity : new()
        {
            RequireShape<TEntity>(singleton: true, ordered: false, nameof(OfSingle));
            return new TikLinkSingleton<TEntity>(InnerConnection);
        }

        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        private static void RequireShape<TEntity>(bool singleton, bool ordered, string method)
            where TEntity : new()
        {
            var metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            string? problem =
                metadata.IsSingleton != singleton ? (singleton ? "is not a singleton; use OfList" : "is a singleton; use OfSingle")
                : ordered && !metadata.IsOrdered ? "is not ordered; use OfList"
                : null;
            if (problem != null)
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "{0}<{1}>(): {1} ({2}) {3}.",
                    method, typeof(TEntity).Name, metadata.EntityPath, problem));
        }
    }

    /// <summary>The <c>connection.Link</c> root of TikLink.</summary>
    public static class TikLinkExtensions
    {
        /// <summary>The TikLink members of a connection.</summary>
        /// <param name="connection">The connection.</param>
        extension(ITikConnection connection)
        {
            /// <summary>The root of the menu tree over this connection (<see cref="TikLink"/>).</summary>
            public TikLink Link => new TikLink(connection);
        }
    }
}
