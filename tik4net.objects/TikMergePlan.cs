using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Objects.Tracking;

namespace tik4net.Objects
{
    /// <summary>
    /// What a <see cref="TikListMerge{TEntity}"/> will do, decided before anything is sent: which rows are inserted, updated,
    /// deleted and moved, and each field's old and new value. Read it (<see cref="Changes"/>), print it
    /// (<see cref="ToString"/>), and send exactly it with <see cref="Apply()"/>. Made by
    /// <see cref="TikListMerge{TEntity}.CreatePlan"/>.
    /// </summary>
    /// <remarks>
    /// The plan holds the values it was made with: changing the entities afterwards does not change what is sent. What the
    /// merge's operation filter vetoed is not in it.
    /// </remarks>
    /// <typeparam name="TEntity">Type of the merged entity.</typeparam>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public sealed class TikMergePlan<TEntity>
                    where TEntity : new()
    {
        private readonly ITikConnection _connection;
        private readonly TikEntityMetadata _metadata;
        private readonly Func<TEntity, string> _keyExtractor;
        private readonly Action<TikListMerge<TEntity>.MergeOperation, TEntity?, TEntity?>? _dmlLogCallback;
        private readonly Action<TEntity, int, int>? _moveLogCallback;
        private readonly TikEntityPropertyAccessor[] _mergedFields;
        private readonly TikEntityPropertyAccessor[] _createFields;
        private readonly string[] _createFieldNames;

        private readonly List<PlannedDelete> _deletes = new List<PlannedDelete>();
        private readonly List<PlannedUpdate> _updates = new List<PlannedUpdate>();
        private readonly List<PlannedInsert> _inserts = new List<PlannedInsert>();
        // Ordered entity: the rows the ordering pass places, in expected order (inserts included), and the same rows as the
        // entities the pass sends.
        private readonly List<PlacedRow> _desired = new List<PlacedRow>();
        private readonly List<TEntity> _desiredEntities = new List<TEntity>();
        private IReadOnlyList<TikListSyncStep>? _orderSteps;
        private string[] _desiredIdsInRouterOrder = new string[0];
        private readonly List<TEntity> _result = new List<TEntity>();
        private IReadOnlyList<TikMergeChange<TEntity>> _changes = new TikMergeChange<TEntity>[0];
        private int _applied;

        internal TikMergePlan(ITikConnection connection, TikEntityMetadata metadata, Func<TEntity, string> keyExtractor,
            Action<TikListMerge<TEntity>.MergeOperation, TEntity?, TEntity?>? dmlLogCallback, Action<TEntity, int, int>? moveLogCallback,
            IEnumerable<TikEntityPropertyAccessor> mergedFields, IEnumerable<TikEntityPropertyAccessor> justForInsertFields)
        {
            _connection = connection;
            _metadata = metadata;
            _keyExtractor = keyExtractor;
            _dmlLogCallback = dmlLogCallback;
            _moveLogCallback = moveLogCallback;
            _mergedFields = mergedFields.ToArray();
            _createFields = _mergedFields.Concat(justForInsertFields).Distinct().ToArray();
            _createFieldNames = _createFields.Select(f => f.FieldName).ToArray();
        }

        /// <summary>The router path of the merged menu (<c>/ip/firewall/filter</c>).</summary>
        public string EntityPath => _metadata.EntityPath;

        /// <summary>
        /// The changes in the order they are sent: deletes, updates, then inserts and moves. On an ordered menu the last two
        /// go from the end of the list to its beginning, each row in front of one that is already in place.
        /// </summary>
        public IReadOnlyList<TikMergeChange<TEntity>> Changes => _changes;

        /// <summary>Whether there is anything to send, moves included.</summary>
        public bool HasChanges => InsertCount + UpdateCount + DeleteCount + MoveCount > 0;

        /// <summary>Number of rows to insert.</summary>
        public int InsertCount => _inserts.Count;

        /// <summary>Number of rows to update.</summary>
        public int UpdateCount => _updates.Count;

        /// <summary>Number of rows to delete.</summary>
        public int DeleteCount => _deletes.Count;

        /// <summary>Number of rows to move. An inserted row is created in its place and is not counted here.</summary>
        public int MoveCount => _orderSteps?.Count(s => s.Kind == TikListSyncStepKind.Move) ?? 0;

        /// <summary>
        /// The plan as text for a log or an approval: a line with the counts, then every change with its fields. Secrets are
        /// printed as <c>***</c>.
        /// </summary>
        public override string ToString()
        {
            var counts = new[] { (DeleteCount, "delete"), (UpdateCount, "update"), (InsertCount, "insert"), (MoveCount, "move") }
                .Where(c => c.Item1 > 0)
                .Select(c => c.Item1.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + c.Item2 + (c.Item1 == 1 ? "" : "s"));
            var text = new StringBuilder(EntityPath).Append(": ").Append(HasChanges ? string.Join(", ", counts) : "no changes");
            foreach (var change in _changes)
                text.Append(Environment.NewLine).Append(change);
            return text.ToString();
        }

        /// <summary>
        /// Sends the plan, as <see cref="TikListMerge{TEntity}.Save"/> does, whose remarks say what a failure part-way leaves.
        /// The merge's log callbacks are called.
        /// </summary>
        /// <returns>The rows on the router afterwards (see <see cref="TikListMerge{TEntity}.Save"/>).</returns>
        /// <exception cref="InvalidOperationException">The plan was applied before, also when that failed part-way: load the
        /// rows again and make a new plan. Nothing was sent.</exception>
        public IEnumerable<TEntity> Apply() => ApplyInternal(false);

        /// <summary>
        /// Sends the plan, first checking that the router still holds what the plan was made from.
        /// </summary>
        /// <param name="verifyUnchanged">
        /// Reads the rows the plan depends on again before the first command (the whole menu when they are more than 50), and sends nothing when a row to be updated or
        /// deleted is gone, has another key, or has another value in a field the plan changes (for a delete, in any merged
        /// field), or when the plan inserts in place or moves and the merged rows are gone or in another order.
        /// </param>
        /// <returns>The rows on the router afterwards (see <see cref="TikListMerge{TEntity}.Save"/>).</returns>
        /// <remarks>
        /// Not a transaction: a change made between the check and the write is not noticed. Neither is a row somebody added,
        /// even one with the key of a row to insert, because the plan cannot tell it from a row outside the merged part
        /// of the table.
        /// </remarks>
        /// <exception cref="TikMergeConflictException">The router holds something else. Nothing was sent.</exception>
        /// <exception cref="InvalidOperationException">The plan was applied before. Nothing was sent.</exception>
        public IEnumerable<TEntity> Apply(bool verifyUnchanged) => ApplyInternal(verifyUnchanged);

        /// <summary>Async <see cref="Apply()"/>. Cancellation is checked before each command; the commands already sent stay
        /// applied.</summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The rows on the router afterwards (see <see cref="TikListMerge{TEntity}.Save"/>).</returns>
        /// <exception cref="InvalidOperationException">The plan was applied before. Nothing was sent.</exception>
        /// <exception cref="OperationCanceledException">Cancelled between two commands.</exception>
        public Task<IEnumerable<TEntity>> ApplyAsync(CancellationToken cancellationToken = default(CancellationToken))
            => ApplyInternalAsync(false, cancellationToken);

        /// <summary>Async <see cref="Apply(bool)"/>. Cancellation is checked before each command; the commands already sent stay
        /// applied.</summary>
        /// <param name="verifyUnchanged">Checks first that the router still holds what the plan was made from; see
        /// <see cref="Apply(bool)"/>.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The rows on the router afterwards (see <see cref="TikListMerge{TEntity}.Save"/>).</returns>
        /// <exception cref="TikMergeConflictException">The router holds something else. Nothing was sent.</exception>
        /// <exception cref="InvalidOperationException">The plan was applied before. Nothing was sent.</exception>
        /// <exception cref="OperationCanceledException">Cancelled between two commands.</exception>
        public Task<IEnumerable<TEntity>> ApplyAsync(bool verifyUnchanged, CancellationToken cancellationToken = default(CancellationToken))
            => ApplyInternalAsync(verifyUnchanged, cancellationToken);

        // ── Building: TikListMerge decides, the plan keeps what it needs to send and to describe it ─────────────

        internal void AddDelete(TEntity row, string key)
            => _deletes.Add(new PlannedDelete(row, key, IdOf(row),
                _mergedFields.Select(f => new FieldValue(f, f.GetRaw(row!), null)).ToArray()));

        /// <summary>An existing row that is expected too; <paramref name="changed"/> are its fields to write, none for no update.</summary>
        internal void AddExisting(TEntity row, TEntity expected, string key, IReadOnlyList<FieldValue> changed)
        {
            if (changed.Count > 0)
                _updates.Add(new PlannedUpdate(row, expected, key, IdOf(row), changed, _result.Count));
            _result.Add(row);
            if (!TikListSync.IsDynamic(_metadata, row)) // the router refuses to move it, or anything in front of it
                AddDesired(new PlacedRow(row, expected, key, IdOf(row), null), row);
        }

        internal void AddInsert(TEntity expected, string key)
        {
            // Sent from a copy, so the row goes out as it was planned, and without an .id it may carry from another router.
            var copy = expected.CloneEntity();
            _metadata.IdProperty?.SetEntityValue(copy!, null);
            var insert = new PlannedInsert(copy, expected, key);
            _inserts.Add(insert);
            _result.Add(expected);
            AddDesired(new PlacedRow(default(TEntity), expected, key, null, insert), copy);
        }

        private void AddDesired(PlacedRow row, TEntity entity)
        {
            _desired.Add(row);
            _desiredEntities.Add(entity);
        }

        /// <summary>Closes the list: the rows the merge leaves alone, and on an ordered entity the ordering pass.</summary>
        internal void Complete(IEnumerable<TEntity> kept, IEnumerable<TEntity> original)
        {
            _result.AddRange(kept);
            if (!_metadata.IsOrdered)
                return;
            var originals = original.ToList();
            _orderSteps = TikListSyncPlanner.PlanOrder(_desired.Select(row => row.Insert == null ? row.Key : null).ToList(),
                originals.Select(_keyExtractor));
            var ids = new HashSet<string>(_desired.Where(row => row.Insert == null).Select(row => row.Id ?? ""));
            _desiredIdsInRouterOrder = originals.Select(row => IdOf(row) ?? "").Where(ids.Contains).ToArray();
        }

        /// <summary>Fills <see cref="Changes"/>.</summary>
        internal void Describe()
        {
            var none = new TikMergeFieldChange[0];
            var changes = new List<TikMergeChange<TEntity>>();
            changes.AddRange(_deletes.Select(d => new TikMergeChange<TEntity>(TikMergeChangeKind.Delete, d.Key, d.Id, d.Row, default(TEntity),
                d.Fields.Select(f => new TikMergeFieldChange(f.Accessor, f.OldText, null)).Where(f => f.OldValue != null).ToArray())));
            changes.AddRange(_updates.Select(u => new TikMergeChange<TEntity>(TikMergeChangeKind.Update, u.Key, u.Id, u.Row, u.Expected,
                u.Fields.Select(f => new TikMergeFieldChange(f.Accessor, f.OldText, f.NewText)).ToArray())));
            if (_orderSteps == null)
                changes.AddRange(_inserts.Select(i => DescribeInsert(i, null)));
            else
                foreach (var step in _orderSteps)
                {
                    var row = _desired[step.Row];
                    string? before = step.Anchor == TikListSyncPlanner.Tail ? null : _desired[step.Anchor].Key;
                    changes.Add(row.Insert != null ? DescribeInsert(row.Insert, before)
                        : new TikMergeChange<TEntity>(TikMergeChangeKind.Move, row.Key, row.Id, row.Original, row.Expected, none, before));
                }
            _changes = changes.AsReadOnly();
        }

        private TikMergeChange<TEntity> DescribeInsert(PlannedInsert insert, string? beforeKey)
            => new TikMergeChange<TEntity>(TikMergeChangeKind.Insert, insert.Key, null, default(TEntity), insert.Expected,
                _createFields.Where(f => !f.IsReadOnly)
                    .Select(f => new TikMergeFieldChange(f, null, f.GetEntityValue(insert.Copy!))).Where(f => f.NewValue != null).ToArray(),
                beforeKey);

        /// <summary>The rows once this is sent, an updated one as a copy, so nothing the caller holds changes.</summary>
        internal List<TEntity> SimulatedResult()
        {
            var result = _result.ToList();
            foreach (var update in _updates)
                result[update.ResultIndex] = UpdatedCopy(update);
            return result;
        }

        // ── Refusals before the first command ───────────────────────────────────────────────────────────────────

        /// <summary>
        /// What is refused before the first command, with the rule <c>SaveListDifferences</c> uses: the verbs this plan needs,
        /// and with <see cref="TikConnectionSetup.ValidateWrites"/> every update and insert built and thrown away. An update
        /// is checked on a copy carrying the new values, because they are written onto the caller's row only when it is
        /// saved, and a refusal must leave that row as it was.
        /// </summary>
        internal void Preflight()
        {
            EnsureVerbs();
            ValidateWrites();
        }

        /// <summary>
        /// <see cref="Preflight"/> without holding the caller's thread: the menu's description, which validating may read
        /// from the router, has only a synchronous read.
        /// </summary>
        internal async Task PreflightAsync(CancellationToken cancellationToken)
        {
            EnsureVerbs();
            if (_connection is ITikMenuSchemaConnection described && described.ValidateWrites)
                await Task.Run(ValidateWrites, cancellationToken).ConfigureAwait(false);
        }

        private void EnsureVerbs()
            => TikConnectionExtensions.EnsureListVerbs(_metadata, InsertCount > 0, DeleteCount > 0, UpdateCount > 0);

        private void ValidateWrites()
            => TikConnectionExtensions.ValidateListWrites(_connection, _metadata,
                _updates.Select(update => (UpdatedCopy(update), (IEnumerable<string>?)update.FieldNames)),
                _inserts.Select(insert => insert.Copy), _createFieldNames);

        // The row as the update leaves it, without touching the row itself.
        private TEntity UpdatedCopy(PlannedUpdate update)
        {
            var copy = update.Row.CloneEntity();
            TikChangeTracker.For(_connection).ShareSnapshot(update.Row!, copy!);   // cleared fields and loaded values, as the row has them
            update.WriteTo(copy);
            return copy;
        }

        // ── Sending ─────────────────────────────────────────────────────────────────────────────────────────────

        internal IEnumerable<TEntity> ApplyInternal(bool verifyUnchanged)
        {
            EnsureNotApplied(_applied);
            if (verifyUnchanged && HasChanges)
                EnsureUnchanged(TikConnectionExtensions.LoadListInternal<TEntity>(_connection, TouchedRowsFilter()));
            EnsureNotApplied(Interlocked.Exchange(ref _applied, 1));

            foreach (var delete in _deletes)
            {
                LogDml(TikListMerge<TEntity>.MergeOperation.Delete, delete.Row, default(TEntity));
                TikConnectionExtensions.DeleteInternal(_connection, delete.Row);
            }

            foreach (var update in _updates)
            {
                LogDml(TikListMerge<TEntity>.MergeOperation.Update, update.Row, update.Expected);
                update.WriteTo(update.Row);
                TikConnectionExtensions.SaveInternal(_connection, update.Row, update.FieldNames, TikSaveMode.Default);
            }

            if (_orderSteps != null)
                TikListSync.ApplyOrder(_connection, _metadata, _desiredEntities, _orderSteps, _createFieldNames, LogStep, FinishStep);
            else
                foreach (var insert in _inserts)
                {
                    LogDml(TikListMerge<TEntity>.MergeOperation.Insert, default(TEntity), insert.Expected);
                    TikConnectionExtensions.SaveInternal(_connection, insert.Copy, _createFieldNames, TikSaveMode.Default);
                    FinishInsert(insert);
                }

            return _result;
        }

        internal async Task<IEnumerable<TEntity>> ApplyInternalAsync(bool verifyUnchanged, CancellationToken cancellationToken)
        {
            EnsureNotApplied(_applied);
            if (verifyUnchanged && HasChanges)
                EnsureUnchanged(await TikConnectionAsyncExtensions.LoadListInternalAsync<TEntity>(_connection, cancellationToken,
                    TouchedRowsFilter()).ConfigureAwait(false));
            EnsureNotApplied(Interlocked.Exchange(ref _applied, 1));

            foreach (var delete in _deletes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                LogDml(TikListMerge<TEntity>.MergeOperation.Delete, delete.Row, default(TEntity));
                await TikConnectionAsyncExtensions.DeleteInternalAsync(_connection, delete.Row, cancellationToken).ConfigureAwait(false);
            }

            foreach (var update in _updates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                LogDml(TikListMerge<TEntity>.MergeOperation.Update, update.Row, update.Expected);
                update.WriteTo(update.Row);
                await TikConnectionAsyncExtensions.SaveInternalAsync(_connection, update.Row, update.FieldNames, TikSaveMode.Default,
                    cancellationToken).ConfigureAwait(false);
            }

            if (_orderSteps != null)
                await TikListSync.ApplyOrderAsync(_connection, _metadata, _desiredEntities, _orderSteps, _createFieldNames,
                    LogStep, FinishStep, cancellationToken).ConfigureAwait(false);
            else
                foreach (var insert in _inserts)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    LogDml(TikListMerge<TEntity>.MergeOperation.Insert, default(TEntity), insert.Expected);
                    await TikConnectionAsyncExtensions.SaveInternalAsync(_connection, insert.Copy, _createFieldNames, TikSaveMode.Default,
                        cancellationToken).ConfigureAwait(false);
                    FinishInsert(insert);
                }

            return _result;
        }

        private static void EnsureNotApplied(int applied)
        {
            if (applied != 0)
                throw new InvalidOperationException("This merge plan was applied already; load the rows again and make a new one. "
                    + "Nothing was sent.");
        }

        private void LogDml(TikListMerge<TEntity>.MergeOperation operation, TEntity? oldEntity, TEntity? newEntity)
            => _dmlLogCallback?.Invoke(operation, oldEntity, newEntity);

        private void LogStep(TikListSyncStep step, TEntity entity)
        {
            var insert = _desired[step.Row].Insert;
            if (insert != null)
                LogDml(TikListMerge<TEntity>.MergeOperation.Insert, default(TEntity), insert.Expected);
            else
                _moveLogCallback?.Invoke(entity, step.OldIndex, step.NewIndex);
        }

        private void FinishStep(TikListSyncStep step, TEntity entity)
        {
            var insert = _desired[step.Row].Insert;
            if (insert != null)
                FinishInsert(insert);
        }

        // The caller's row gets the .id, and the values that were sent as its tracked state.
        private void FinishInsert(PlannedInsert insert)
        {
            _metadata.IdProperty?.SetEntityValue(insert.Expected!, IdOf(insert.Copy));
            TikChangeTracker.For(_connection).ShareSnapshot(insert.Copy!, insert.Expected!);
        }

        private string? IdOf(TEntity row) => _metadata.IdProperty?.GetEntityValue(row!);

        // ── verifyUnchanged ─────────────────────────────────────────────────────────────────────────────────────

        // Above this many rows the query is longer than it is worth, and the whole menu is read.
        private const int MaxFilteredRows = 50;

        // The rows the check looks at, by .id: a large table over a slow transport is not read for a few rows of it.
        private ITikCommandParameter[] TouchedRowsFilter()
        {
            var ids = _deletes.Select(d => d.Id).Concat(_updates.Select(u => u.Id))
                .Concat(PlacesRows ? _desiredIdsInRouterOrder : Array.Empty<string>())
                .Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            if (ids.Count == 0 || ids.Count > MaxFilteredRows)
                return Array.Empty<ITikCommandParameter>();
            var words = new List<ITikCommandParameter>();
            foreach (string? id in ids)
            {
                words.Add(_connection.CreateParameter(TikSpecialProperties.Id, id!, TikCommandParameterFormat.Filter));
                if (words.Count > 1)
                    words.Add(_connection.CreateParameter("#|", null!, TikCommandParameterFormat.Filter));
            }
            return words.ToArray();
        }

        private bool PlacesRows => _orderSteps != null && _orderSteps.Count > 0;

        private void EnsureUnchanged(IEnumerable<TEntity> now)
        {
            var rows = now.ToList();
            var byId = new Dictionary<string, TEntity>(StringComparer.Ordinal);
            foreach (var row in rows)
                byId[IdOf(row) ?? ""] = row;

            var conflicts = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var delete in _deletes)
                CheckRow(byId, seen, conflicts, delete.Id, delete.Key, delete.Fields);
            foreach (var update in _updates)
                CheckRow(byId, seen, conflicts, update.Id, update.Key, update.Fields);

            if (PlacesRows)
            {
                foreach (var placed in _desired.Where(row => row.Insert == null))
                    CheckRow(byId, seen, conflicts, placed.Id, placed.Key, Array.Empty<FieldValue>());
                var ids = new HashSet<string>(_desiredIdsInRouterOrder);
                if (ids.All(byId.ContainsKey) && !rows.Select(row => IdOf(row) ?? "").Where(ids.Contains).SequenceEqual(_desiredIdsInRouterOrder))
                    conflicts.Add("the rows are in another order");
            }

            if (conflicts.Count > 0)
                throw new TikMergeConflictException(EntityPath, conflicts.AsReadOnly());
        }

        private void CheckRow(Dictionary<string, TEntity> byId, HashSet<string> seen, List<string> conflicts,
            string? id, string key, IReadOnlyList<FieldValue> fields)
        {
            if (!seen.Add(id ?? ""))
                return;
            string name = TikMergeFieldChange.Quote(key) + " (" + id + ")";
            if (!byId.TryGetValue(id ?? "", out var row))
            {
                conflicts.Add(name + " is gone");
                return;
            }
            string keyNow = _keyExtractor(row);
            if (keyNow != key)
            {
                conflicts.Add(name + " now has the key " + TikMergeFieldChange.Quote(keyNow));
                return;
            }
            foreach (var field in fields)
            {
                object? value = field.Accessor.GetRaw(row!);
                if (!field.Accessor.MergeEquals(field.Old, value))
                    conflicts.Add(name + " " + field.Accessor.FieldName + " was " + TikMergeFieldChange.Show(field.OldText, field.Accessor.IsSensitive)
                        + " and is " + TikMergeFieldChange.Show(field.Accessor.TextOfRaw(value), field.Accessor.IsSensitive));
            }
        }

        // ── What is planned ─────────────────────────────────────────────────────────────────────────────────────

        /// <summary>A field with its value now and the value it gets, both as the property holds them.</summary>
        internal sealed class FieldValue
        {
            public FieldValue(TikEntityPropertyAccessor accessor, object? old, object? @new)
            {
                Accessor = accessor;
                Old = old;
                New = @new;
            }

            public TikEntityPropertyAccessor Accessor { get; }
            public object? Old { get; }
            public object? New { get; }
            public string? OldText => Accessor.TextOfRaw(Old);
            public string? NewText => Accessor.TextOfRaw(New);
        }

        private sealed class PlannedDelete
        {
            public PlannedDelete(TEntity row, string key, string? id, IReadOnlyList<FieldValue> fields)
            {
                Row = row;
                Key = key;
                Id = id;
                Fields = fields;
            }

            public TEntity Row { get; }
            public string Key { get; }
            public string? Id { get; }
            public IReadOnlyList<FieldValue> Fields { get; }
        }

        private sealed class PlannedUpdate
        {
            public PlannedUpdate(TEntity row, TEntity expected, string key, string? id, IReadOnlyList<FieldValue> fields, int resultIndex)
            {
                Row = row;
                Expected = expected;
                Key = key;
                Id = id;
                Fields = fields;
                FieldNames = fields.Select(f => f.Accessor.FieldName).ToArray();
                ResultIndex = resultIndex;
            }

            public TEntity Row { get; }
            public TEntity Expected { get; }
            public string Key { get; }
            public string? Id { get; }
            /// <summary>The fields that differ: only these are written.</summary>
            public IReadOnlyList<FieldValue> Fields { get; }
            public string[] FieldNames { get; }
            /// <summary>Where the row sits in the result.</summary>
            public int ResultIndex { get; }

            public void WriteTo(TEntity destination)
            {
                foreach (var field in Fields)
                {
                    object? merged = field.New;
                    // The merge's rule is that an Absent expected value unsets the field, while Save leaves an Absent one
                    // alone - so it is written as the assigned null it means here.
                    if (merged is ITikField wrapped && wrapped.State == TikFieldState.Absent)
                        merged = field.Accessor.AssignedNull();
                    field.Accessor.SetRaw(destination!, merged);
                }
            }
        }

        private sealed class PlannedInsert
        {
            public PlannedInsert(TEntity copy, TEntity expected, string key)
            {
                Copy = copy;
                Expected = expected;
                Key = key;
            }

            /// <summary>What is sent: the expected row as it was when the plan was made.</summary>
            public TEntity Copy { get; }
            public TEntity Expected { get; }
            public string Key { get; }
        }

        private sealed class PlacedRow
        {
            public PlacedRow(TEntity? original, TEntity expected, string key, string? id, PlannedInsert? insert)
            {
                Original = original;
                Expected = expected;
                Key = key;
                Id = id;
                Insert = insert;
            }

            public TEntity? Original { get; }
            public TEntity Expected { get; }
            public string Key { get; }
            public string? Id { get; }
            /// <summary>Set for a row this plan creates.</summary>
            public PlannedInsert? Insert { get; }
        }
    }
}
