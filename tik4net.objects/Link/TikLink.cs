using tik4net.Helpers;

namespace tik4net.Link
{
    /// <summary>
    /// The root of TikLink, the menu tree of a connection: <c>connection.Link</c>. A path after <c>Link</c> is the
    /// router's path on RouterOS 7, and each node offers the O/R mapper's verbs for the entity it leads to —
    /// <c>connection.Link.X.Verb(…)</c> is <c>connection.Verb&lt;T&gt;(…)</c>.
    /// </summary>
    /// <remarks>
    /// A node holds nothing but its connection, so it is cheap to create and nothing needs to be kept or disposed.
    /// <see cref="Of{TEntity}"/> reaches an entity that has no place in the tree (the caller's own, or one only
    /// RouterOS 6 has). The menu properties are C# 14 extension members in the <c>tik4net.Link</c> namespace; an older
    /// compiler sees <c>Link</c> as the static call <c>TikLinkExtensions.get_Link(connection)</c> and keeps the mapper's
    /// API.
    /// </remarks>
    public sealed class TikLink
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

        /// <summary>
        /// A list node for any <c>[TikEntity]</c>, at the path its attribute names — for an entity that has no place in
        /// the tree. The verbs a menu does not offer (the entity's <c>SupportedOperations</c>) are refused when called,
        /// as by the mapper.
        /// </summary>
        /// <typeparam name="TEntity">The entity class; it needs <c>[TikEntity]</c> (TIK004).</typeparam>
        public TikLinkList<TEntity> Of<TEntity>()
            where TEntity : new()
            => new TikLinkList<TEntity>(InnerConnection);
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
