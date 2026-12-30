using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects;

namespace tik4net.Link
{
    /// <summary>
    /// A TikLink node for a menu whose rows can be read and changed but neither added nor removed (<c>/interface</c>,
    /// <c>/interface/ethernet</c>, <c>/ip/service</c>): <see cref="TikLinkReadOnlyList{TEntity}"/> plus the mapper's
    /// <c>Save</c>, which here only updates. The update pattern is load, set properties, <see cref="Save"/>.
    /// </summary>
    /// <remarks>
    /// A row with an empty <c>.id</c> would be an add, which the menu does not offer; the mapper refuses it when called.
    /// A menu that can also remove its rows (<c>/interface/lte</c>) is a <see cref="TikLinkList{TEntity}"/>.
    /// </remarks>
    /// <typeparam name="TEntity">The entity of the menu.</typeparam>
    public sealed class TikLinkSettableList<TEntity> : TikLinkReadOnlyList<TEntity>, ITikLinkExportable
        where TEntity : new()
    {
        /// <summary>A node over <paramref name="connection"/>.</summary>
        /// <param name="connection">The connection the verbs send their commands over.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        public TikLinkSettableList(ITikConnection connection)
            : base(connection)
        {
        }

        string? ITikLinkExportable.ExportPath => TikLinkExportExtensions.PathOf<TEntity>();

        /// <summary>Updates the row; <see cref="TikConnectionExtensions.Save{TEntity}"/>.</summary>
        /// <param name="entity">The row, identified by its <c>.id</c>.</param>
        /// <param name="usedFieldsFilter">The fields to write; <see langword="null"/> writes every one the mode selects.</param>
        /// <param name="saveMode">How the update chooses its fields; <see cref="TikSaveMode.Default"/> is <see cref="TikDefaults.SaveMode"/>.</param>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public void Save(TEntity entity, IEnumerable<string>? usedFieldsFilter = null, TikSaveMode saveMode = TikSaveMode.Default)
            => InnerConnection.Save(entity, usedFieldsFilter, saveMode);

        /// <summary>Updates the row; <see cref="TikConnectionAsyncExtensions.SaveAsync{TEntity}"/>.</summary>
        /// <param name="entity">The row, identified by its <c>.id</c>.</param>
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
