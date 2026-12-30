using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>
    /// A TikLink node for a menu of exactly one row that cannot be written (<c>/system/resource</c>): the mapper's
    /// <see cref="TikConnectionExtensions.LoadSingle{TEntity}(ITikConnection, ITikCommandParameter[])"/> bound to
    /// <typeparamref name="TEntity"/>.
    /// </summary>
    /// <typeparam name="TEntity">The entity of the menu.</typeparam>
    public class TikLinkReadOnlySingleton<TEntity>
        where TEntity : new()
    {
        /// <summary>A node over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the verbs send their commands over.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkReadOnlySingleton(ITikConnection connection)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            InnerConnection = connection;
        }

        /// <summary>The connection the verbs send their commands over.</summary>
        public ITikConnection InnerConnection { get; }

        /// <summary>The menu's row; <see cref="TikConnectionExtensions.LoadSingle{TEntity}(ITikConnection, ITikCommandParameter[])"/>.</summary>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public TEntity LoadSingle()
            => InnerConnection.LoadSingle<TEntity>();

        /// <summary>The menu's row; <see cref="TikConnectionAsyncExtensions.LoadSingleAsync{TEntity}(ITikConnection, CancellationToken, ITikCommandParameter[])"/>.</summary>
        /// <param name="cancellationToken">Cancels the read.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task<TEntity> LoadSingleAsync(CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.LoadSingleAsync<TEntity>(cancellationToken);
    }

    /// <summary>
    /// A TikLink node for a settings menu of exactly one row (<c>/system/identity</c>, <c>/ip/dns</c>):
    /// <see cref="TikLinkReadOnlySingleton{TEntity}"/> plus the mapper's <see cref="TikConnectionExtensions.Save{TEntity}"/>.
    /// The update pattern is load, set properties, <see cref="Save"/>.
    /// </summary>
    /// <typeparam name="TEntity">The entity of the menu.</typeparam>
    public sealed class TikLinkSingleton<TEntity> : TikLinkReadOnlySingleton<TEntity>, ITikLinkExportable
        where TEntity : new()
    {
        /// <summary>A node over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the verbs send their commands over.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkSingleton(ITikConnection connection)
            : base(connection)
        {
        }

        string? ITikLinkExportable.ExportPath => TikLinkExportExtensions.PathOf<TEntity>();

        /// <summary>Writes the row (a <c>set</c> with no <c>.id</c>); <see cref="TikConnectionExtensions.Save{TEntity}"/>.</summary>
        /// <param name="entity">The row.</param>
        /// <param name="usedFieldsFilter">The fields to write; <see langword="null"/> writes every one the mode selects.</param>
        /// <param name="saveMode">How the update chooses its fields; <see cref="TikSaveMode.Default"/> is <see cref="TikDefaults.SaveMode"/>.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public void Save(TEntity entity, IEnumerable<string>? usedFieldsFilter = null, TikSaveMode saveMode = TikSaveMode.Default)
            => InnerConnection.Save(entity, usedFieldsFilter, saveMode);

        /// <summary>Writes the row (a <c>set</c> with no <c>.id</c>); <see cref="TikConnectionAsyncExtensions.SaveAsync{TEntity}"/>.</summary>
        /// <param name="entity">The row.</param>
        /// <param name="usedFieldsFilter">The fields to write; <see langword="null"/> writes every one the mode selects.</param>
        /// <param name="saveMode">How the update chooses its fields; <see cref="TikSaveMode.Default"/> is <see cref="TikDefaults.SaveMode"/>.</param>
        /// <param name="cancellationToken">Cancels the commands.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public Task SaveAsync(TEntity entity, IEnumerable<string>? usedFieldsFilter = null, TikSaveMode saveMode = TikSaveMode.Default,
            CancellationToken cancellationToken = default(CancellationToken))
            => InnerConnection.SaveAsync(entity, usedFieldsFilter, saveMode, cancellationToken);
    }
}
