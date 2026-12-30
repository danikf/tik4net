using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Objects
{
    /// <summary>
    /// Provides support to merge actual state on mikrotik (list of entities) with expected state (list of entities).
    /// Provides fluent like api to setup merge operation.
    /// <see cref="Save"/> method should be called to perform modifications on mikrotik router.
    /// </summary>
    /// <typeparam name="TEntity"></typeparam>
    [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
    [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
    public class TikListMerge<TEntity>
                    where TEntity : new()
    {
        /// <summary>
        /// Operation performed during merge process with single entity.
        /// </summary>
        public enum MergeOperation
        {
            /// <summary>
            /// Create new entity
            /// </summary>
            Insert,
            /// <summary>
            /// Update existing entity
            /// </summary>
            Update,
            /// <summary>
            /// Delete existing entity
            /// </summary>
            Delete,
        };

        private readonly ITikConnection _connection;
        private readonly IEnumerable<TEntity> _expected;
        private readonly IEnumerable<TEntity> _original;
        private readonly TikEntityMetadata _metadata;
        // Required fluent setup: Plan refuses to run until WithKey has set it.
        private Func<TEntity, string>? _keyExtractor;
        private Action<MergeOperation, TEntity?, TEntity?>? _dmlLogCallback; //<MergeOperation, oldEntity, newEntity>
        private Action<TEntity, int, int>? _moveLogCallback; //<Entity, oldIndex, newIndex>
        // oldEntity/newEntity are null for the side that doesn't exist: Insert has no oldEntity, Delete has no newEntity.
        private Func<MergeOperation, TEntity?, TEntity?, bool> _filterCallback = (operation, oldE, newE) => true; //default filter - process all
        private readonly List<MergeField> _fields = new List<MergeField>();
        private readonly List<TikEntityPropertyAccessor> _justForInsertFields = new List<TikEntityPropertyAccessor>();

        internal TikListMerge(ITikConnection connection, IEnumerable<TEntity> expected, IEnumerable<TEntity> original)
        {
            _connection = connection;
            _metadata = TikEntityMetadataCache.GetMetadata<TEntity>();
            _expected = expected;
            _original = original;
        }

        /// <summary>A merged field: its property, and what makes (expected value, current value) into the value the row gets.</summary>
        private sealed class MergeField
        {
            public MergeField(TikEntityPropertyAccessor accessor, Func<object?, object?, object?>? merge)
            {
                Accessor = accessor;
                Merge = merge;
            }

            public TikEntityPropertyAccessor Accessor { get; }
            public Func<object?, object?, object?>? Merge { get; }
        }

        // The mapped property the expression names. Anything else is refused here, where the mistake is, and not at Save.
        private TikEntityPropertyAccessor ResolveField<TProperty>(Expression<Func<TEntity, TProperty>> fieldExpression)
        {
            MemberExpression? memberExpression = fieldExpression.Body as MemberExpression;

            if (memberExpression == null)
                throw new ArgumentException("Given expression must be MemberExpression.", nameof(fieldExpression));
            if (!(memberExpression.Expression is ParameterExpression))
                throw new ArgumentException("The field '" + fieldExpression.Body + "' is not a property of "
                    + typeof(TEntity).Name + " itself: name the mapped property.", nameof(fieldExpression));

            return _metadata.Properties.FirstOrDefault(p => p.PropertyName == memberExpression.Member.Name)
                ?? throw new ArgumentException("The property '" + memberExpression.Member.Name + "' of " + typeof(TEntity).Name
                    + " has no [TikProperty]: a merge can only compare and write a mapped field.", nameof(fieldExpression));
        }

        // A field declared again replaces its earlier declaration, in its place.
        private TikListMerge<TEntity> AddField(TikEntityPropertyAccessor accessor, Func<object?, object?, object?>? merge)
        {
            var field = new MergeField(accessor, merge);
            int declared = _fields.FindIndex(f => f.Accessor == accessor);
            if (declared >= 0)
                _fields[declared] = field;
            else
                _fields.Add(field);
            return this;
        }

        /// <summary>
        /// Defines string representation of entity key (entities are the same, if extracted key has the same value).
        /// </summary>
        /// <param name="keyExtractor">Func to extract key value from entity</param>
        /// <returns>this (fluent like API)</returns>
        public TikListMerge<TEntity> WithKey(Func<TEntity, string> keyExtractor)
        {
            _keyExtractor = keyExtractor;
            return this;
        }

        /// <summary>
        /// Register DML log callback {operation, oldValue, newValue} - called on each DML operation.
        /// </summary>
        /// <param name="dmlLogCallback">log callback called on each DML operation - {operation, oldValue, newValue}</param>
        /// <returns>this (fluent like API)</returns>
        public TikListMerge<TEntity> WithDmlLogCallback(Action<MergeOperation, TEntity?, TEntity?> dmlLogCallback)
        {
            _dmlLogCallback = dmlLogCallback;

            return this;
        }

        /// <summary>
        /// Register move log callback {entity, oldIndex, newIndex} - called on each move operation.
        /// </summary>
        /// <param name="moveLogCallback">log callback called on each move operation - {entity, oldIndex, newIndex}</param>
        /// <returns>this (fluent like API)</returns>
        public TikListMerge<TEntity> WithMoveLogCallback(Action<TEntity, int, int> moveLogCallback)
        {
            _moveLogCallback = moveLogCallback;

            return this;
        }

        /// <summary>
        /// Defines field that will be merged (only defined fields will be compared and updated).
        /// </summary>
        /// <typeparam name="TProperty">Field property.</typeparam>
        /// <param name="fieldExpression">Field extraction expression. example: (entity=}entity.Name)</param>
        /// <returns>this (fluent like API)</returns>
        /// <exception cref="ArgumentException">The expression does not name a mapped property of the entity.</exception>
        /// <remarks>
        /// A field compares by the form the router is sent, so a list compares in order: the first DNS server a DHCP client
        /// gets is its primary. The exceptions are a list of an enum's members (<c>connection-state</c>, <c>tcp-flags</c>),
        /// which RouterOS keeps as a bitmask and prints in its own order, and a list declared
        /// <see cref="TikPropertyAttribute.RouterSortsMembers"/> (the radio chain lists), which RouterOS prints sorted: the
        /// same members in any order are no change. A plain <c>string</c> field that holds such a set has to be spelled in
        /// the router's order, or the merge updates the row on every run.
        /// </remarks>
        public TikListMerge<TEntity> Field<TProperty>(Expression<Func<TEntity, TProperty>> fieldExpression)
            => AddField(ResolveField(fieldExpression), null);

        /// <summary>
        /// Defines a merged field whose value the row gets from <paramref name="merge"/> — <c>(expected, current) =&gt;
        /// result</c> — instead of from the expected row as it is. It decides the comparison too: a row whose merged value
        /// equals its current one is not updated. It runs once per row that is in both lists.
        /// </summary>
        /// <remarks>
        /// By default a field takes the expected value, so an expected row that does not carry a field
        /// (<see cref="TikFieldState.Absent"/>) unsets it on the router. When the expected rows come from another RouterOS
        /// version, which may simply lack the field, keep the current value instead:
        /// <code>.Field(e =&gt; e.Comment, (expected, current) =&gt; expected.IfAbsent(current))</code>
        /// When the router does not print a field on some rows because it does not apply to them (mangle
        /// <c>passthrough</c> on a <c>jump</c>), an expected value never matches there and every run updates the row;
        /// leave such rows alone:
        /// <code>.Field(e =&gt; e.Passthrough, (expected, current) =&gt; expected.IfPrintedIn(current))</code>
        /// </remarks>
        /// <typeparam name="TProperty">Field property.</typeparam>
        /// <param name="fieldExpression">Field extraction expression. example: (entity=}entity.Name)</param>
        /// <param name="merge">The value the row gets, from the expected and the current value.</param>
        /// <returns>this (fluent like API)</returns>
        /// <exception cref="ArgumentException">The expression does not name a mapped property of the entity.</exception>
        public TikListMerge<TEntity> Field<TProperty>(Expression<Func<TEntity, TProperty>> fieldExpression,
            Func<TProperty, TProperty, TProperty> merge)
            => AddField(ResolveField(fieldExpression), (expected, current) => merge((TProperty)expected!, (TProperty)current!));

        /// <summary>
        /// Defines field that will be used just when creating new instance of entity (<see cref="MergeOperation.Insert"/>) (not used for update and compare).
        /// </summary>
        /// <typeparam name="TProperty">Field property.</typeparam>
        /// <param name="fieldExpression">Field extraction expression. example: (entity=}entity.Name)</param>
        /// <returns>this (fluent like API)</returns>
        /// <exception cref="ArgumentException">The expression does not name a mapped property of the entity.</exception>
        public TikListMerge<TEntity> JustForInsertField<TProperty>(Expression<Func<TEntity, TProperty>> fieldExpression)
        {
            _justForInsertFields.Add(ResolveField(fieldExpression));

            return this;
        }

        /// <summary>
        /// Register filter callback {operation, oldValue, newValue} - called on each DML operation. Operation will be performed only if true is returned. Otherwise DML operation will be skipped.
        /// </summary>
        /// <param name="filterCallback">log callback called on each DML operation - {operation, oldValue, newValue}. Operation will be performed only if true is returned. Otherwise DML operation will be skipped.</param>
        /// <returns>this (fluent like API)</returns>
        public TikListMerge<TEntity> WithOperationFilter(Func<MergeOperation, TEntity?, TEntity?, bool> filterCallback)
        {
            _filterCallback = filterCallback;

            return this;
        }

        // The fields that differ between `current` and what it gets from `expected`: the expected value, or what the
        // field's merge makes of it. Worked out once per row, so a merge callback runs once.
        private List<TikMergePlan<TEntity>.FieldValue> ChangedFields(TEntity current, TEntity expected)
        {
            var changed = new List<TikMergePlan<TEntity>.FieldValue>();
            foreach (var field in _fields)
            {
                object? old = field.Accessor.GetRaw(current!);
                object? value = field.Accessor.GetRaw(expected!);
                if (field.Merge != null)
                    value = field.Merge(value, old);
                if (!field.Accessor.MergeEquals(old, value))
                    changed.Add(new TikMergePlan<TEntity>.FieldValue(field.Accessor, old, value));
            }
            return changed;
        }

        /// <summary>
        /// Performs update operations on mikrotik router.
        /// Items which are present in 'expected' and are not present in 'original' will be created on mikrotik router.
        /// Items which are present in both 'expected' and 'original' will be compared and updated (if are different - see <see cref="Field{TProperty}(Expression{Func{TEntity, TProperty}})"/>, <see cref="WithKey"/>).
        /// An update sends only the fields that differ.
        /// Items which are not present in 'expected' and are present in 'original' will be deleted from mikrotik router.
        /// </summary>
        /// <returns>The rows on the router after the save, as far as this merge knows them (see the remarks).</returns>
        /// <exception cref="InvalidOperationException"><see cref="WithKey"/> has not been called, or the entity does
        /// not offer a verb the merge needs (see the remarks). Nothing has been sent.</exception>
        /// <remarks>
        /// <para>
        /// <b>The result.</b> The rows of 'original' that were not deleted, with their new values, and the rows that were
        /// inserted, with their ids. A row whose delete the filter vetoed and a dynamic row left out of 'expected' are
        /// there, because they stay on the router; a row whose insert the filter vetoed is not. The rows of 'expected'
        /// come first, in that order, and the rows only in 'original' follow them, in theirs. That is not the
        /// router's order when those rows sit among the others: reload when the position matters.
        /// </para>
        /// <para>
        /// <b>Order.</b> On an ordered entity (<c>IsOrdered</c> — firewall filter, mangle, NAT, simple queues…) the
        /// rows end up in the order of 'expected'. Each row moves at most once, the longest run already in order
        /// stays put, and a new row is created in place (<c>place-before</c>) rather than appended and moved. Rows
        /// of the table that are not in the merge keep their positions; the merged rows are placed among them, and
        /// nothing is placed after the section's current last row, because what follows it is not read — when
        /// the last row changes, that can cost one move more than an unrestricted reorder.
        /// </para>
        /// <para>
        /// <b>Dynamic rows</b> (<c>dynamic=true</c>, e.g. the fasttrack counter rule) are never deleted or moved:
        /// RouterOS refuses both. A field change to one is still sent, and the router's refusal surfaces.
        /// </para>
        /// <para>
        /// <b>Merging part of a table.</b> Only rows in 'original' are ever deleted, so load 'original' with the
        /// same filter that describes what 'expected' covers — one chain, one comment tag. When 'expected' is
        /// deliberately partial ("add and update these, delete nothing"), veto the deletes with
        /// <see cref="WithOperationFilter"/>:
        /// <code>
        /// connection.CreateMerge(expected, original)
        ///     .WithKey(r => r.Comment)
        ///     .Field(r => r.Action)
        ///     .WithOperationFilter((operation, oldEntity, newEntity) => operation != MergeOperation.Delete)
        ///     .Save();
        /// </code>
        /// </para>
        /// <para>
        /// <b>A failure part-way</b> leaves the commands already sent in place — RouterOS has no transaction. The
        /// first error propagates; reload 'original' and run the merge again, and it continues from wherever the
        /// router is. A verb the entity does not offer (<see cref="TikEntityAttribute.SupportedOperations"/>) and,
        /// with <see cref="TikConnectionSetup.ValidateWrites"/>, a field the router does not take are refused before
        /// the first command — and by <see cref="Simulate(out int, out int, out int, out int)"/>, which refuses what
        /// <c>Save</c> would. A missing <c>move</c> is refused at the end of the ordering pass: the creates are sent,
        /// the moves are skipped, and every row exists with only its order wrong.
        /// </para>
        /// </remarks>
        /// <exception cref="TikUnknownFieldException">With <see cref="TikConnectionSetup.ValidateWrites"/>: an update or
        /// insert carries a field the router does not take. Nothing has been sent.</exception>
        /// <seealso cref="Simulate(out int, out int, out int, out int)"/>
        /// <seealso cref="SaveAsync"/>
        /// <seealso cref="CreatePlan"/>
        public IEnumerable<TEntity> Save()
        {
            var plan = Plan();
            plan.Preflight();
            return plan.ApplyInternal(false);
        }

        /// <summary>
        /// Async <see cref="Save"/>: the same commands in the same order, sent through the connection's async
        /// surface. Cancellation is checked before each command; the commands already sent stay applied (see the
        /// remarks on <see cref="Save"/>).
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The rows on the router after the save, as far as this merge knows them (see the remarks on <see cref="Save"/>).</returns>
        /// <exception cref="InvalidOperationException"><see cref="WithKey"/> has not been called, or the entity does
        /// not offer a verb the merge needs (see the remarks on <see cref="Save"/>). Nothing has been sent.</exception>
        /// <exception cref="TikUnknownFieldException">With <see cref="TikConnectionSetup.ValidateWrites"/>: an update or
        /// insert carries a field the router does not take. Nothing has been sent.</exception>
        /// <exception cref="OperationCanceledException">Cancelled between two commands.</exception>
        public async Task<IEnumerable<TEntity>> SaveAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            var plan = Plan();
            await plan.PreflightAsync(cancellationToken).ConfigureAwait(false);
            return await plan.ApplyInternalAsync(false, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Works out what <see cref="Save"/> would do and returns it as a plan: every row to insert, update, delete or
        /// move, with the old and new value of each field. The plan can be read, printed
        /// (<see cref="TikMergePlan{TEntity}.ToString"/>) and then sent, exactly as it was shown, with
        /// <see cref="TikMergePlan{TEntity}.Apply()"/>.
        /// </summary>
        /// <example>
        /// <code>
        /// var plan = connection.CreateMerge(expected, original)
        ///     .WithKey(q => q.Name)
        ///     .Field(q => q.MaxLimit)
        ///     .CreatePlan();
        /// Console.WriteLine(plan);
        /// if (plan.DeleteCount == 0)
        ///     plan.Apply();
        /// </code>
        /// </example>
        /// <returns>The plan.</returns>
        /// <exception cref="InvalidOperationException"><see cref="WithKey"/> has not been called, or the entity does
        /// not offer a verb the merge needs.</exception>
        /// <exception cref="TikUnknownFieldException">With <see cref="TikConnectionSetup.ValidateWrites"/>: an update or
        /// insert carries a field the router does not take.</exception>
        /// <remarks>
        /// Sends no write. It compares the two lists the merge was given and reads nothing from the router, except that
        /// <see cref="TikConnectionSetup.ValidateWrites"/> may read the menu's description once per connection. The
        /// operation filter is consulted here; the log callbacks are called when the plan is applied.
        /// </remarks>
        /// <seealso cref="CreatePlanAsync"/>
        public TikMergePlan<TEntity> CreatePlan()
        {
            var plan = Plan();
            plan.Describe();
            plan.Preflight();
            return plan;
        }

        /// <summary>
        /// Async <see cref="CreatePlan"/>: the read <see cref="TikConnectionSetup.ValidateWrites"/> may need does not hold
        /// the caller's thread. Without that option nothing is read, and the plan is ready at once.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token. A read that has started is finished.</param>
        /// <returns>The plan.</returns>
        /// <exception cref="InvalidOperationException"><see cref="WithKey"/> has not been called, or the entity does
        /// not offer a verb the merge needs.</exception>
        /// <exception cref="TikUnknownFieldException">With <see cref="TikConnectionSetup.ValidateWrites"/>: an update or
        /// insert carries a field the router does not take.</exception>
        /// <exception cref="OperationCanceledException">Cancelled before the read.</exception>
        public async Task<TikMergePlan<TEntity>> CreatePlanAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var plan = Plan();
            plan.Describe();
            await plan.PreflightAsync(cancellationToken).ConfigureAwait(false);
            return plan;
        }

        /// <summary>
        /// Calculate update operations on mikrotik router.
        /// Items which are present in 'expected' and are not present in 'original' will be counted as created.
        /// Items which are present in both 'expected' and 'original' will be compared and counted as updated (if are different - see <see cref="Field{TProperty}(Expression{Func{TEntity, TProperty}})"/>, <see cref="WithKey"/>).
        /// Items which are not present in 'expected' and are present in 'original' will be counted as deleted.
        /// </summary>
        /// <param name="insertCnt">Number of items to be created.</param>
        /// <param name="updateCnt">Number of items to be updated.</param>
        /// <param name="deleteCnt">Number of items to be deleted.</param>
        /// <param name="moveCnt">Number of <c>/move</c> commands <see cref="Save"/> will send (see the remarks on
        /// <see cref="Save"/> for how few). A created item is placed by its create (<c>place-before</c>) and is not
        /// counted here.</param>
        /// <returns>The rows <see cref="Save"/> would return. An updated row is a copy with its new values, so 'original'
        /// stays as it was, and a row to be inserted has no <c>.id</c> yet.</returns>
        /// <exception cref="InvalidOperationException"><see cref="WithKey"/> has not been called, or the entity does
        /// not offer a verb <see cref="Save"/> would need.</exception>
        /// <exception cref="TikUnknownFieldException">With <see cref="TikConnectionSetup.ValidateWrites"/>: an update or
        /// insert carries a field the router does not take, which <see cref="Save"/> would refuse.</exception>
        /// <remarks>Sends no write, and calls neither log callback; the operation filter is consulted as by
        /// <see cref="Save"/>. It refuses what <see cref="Save"/> would refuse before its first command; with
        /// <see cref="TikConnectionSetup.ValidateWrites"/> that may read the menu's description from the router once
        /// per connection.</remarks>
        /// <seealso cref="Save"/>
        public IEnumerable<TEntity> Simulate(out int insertCnt, out int updateCnt, out int deleteCnt, out int moveCnt)
            => SimulateInternal(out insertCnt, out updateCnt, out deleteCnt, out moveCnt);

        private List<TEntity> SimulateInternal(out int insertCnt, out int updateCnt, out int deleteCnt, out int moveCnt)
        {
            var plan = Plan();
            plan.Preflight();
            insertCnt = plan.InsertCount;
            updateCnt = plan.UpdateCount;
            deleteCnt = plan.DeleteCount;
            moveCnt = plan.MoveCount;
            return plan.SimulatedResult();
        }

        /// <summary>
        /// Calculate update operations on mikrotik router.
        /// Items which are present in 'expected' and are not present in 'original' will be counted as created.
        /// Items which are present in both 'expected' and 'original' will be compared and counted as updated (if are different - see <see cref="Field{TProperty}(Expression{Func{TEntity, TProperty}})"/>, <see cref="WithKey"/>).
        /// Items which are not present in 'expected' and are present in 'original' will be counted as deleted.
        /// </summary>
        /// <param name="insertCnt">Number of items to be created.</param>
        /// <param name="updateCnt">Number of items to be updated.</param>
        /// <param name="deleteCnt">Number of items to be deleted.</param>
        /// <returns>The rows <see cref="Save"/> would return (see <see cref="Simulate(out int, out int, out int, out int)"/>).</returns>
        /// <exception cref="InvalidOperationException"><see cref="WithKey"/> has not been called.</exception>
        /// <remarks>
        /// This overload hides the move count. On an ordered entity (<c>IsOrdered</c> — firewall filter, mangle,
        /// NAT…) <see cref="Save"/> still reorders the rows, so a run that only changes the ORDER reports 0/0/0
        /// here and is easily mistaken for "nothing to do". Prefer
        /// <see cref="Simulate(out int, out int, out int, out int)"/> for those entities.
        /// </remarks>
        /// <seealso cref="Save"/>
        public IEnumerable<TEntity> Simulate(out int insertCnt, out int updateCnt, out int deleteCnt)
            => SimulateInternal(out insertCnt, out updateCnt, out deleteCnt, out _);

        // What Save sends, decided before anything is - shared by Save, SaveAsync, Simulate and CreatePlan.
        private TikMergePlan<TEntity> Plan()
        {
            // The key is the only setup the merge cannot work without: it decides insert vs. update. No Field is a
            // legitimate merge (inserts and deletes only), so that is not refused.
            var keyExtractor = _keyExtractor
                ?? throw new InvalidOperationException(
                    "TikListMerge<" + typeof(TEntity).Name + ">: call WithKey(...) before Save, Simulate or CreatePlan — "
                    + "the key decides which router row and which expected row are the same row.");

            var plan = new TikMergePlan<TEntity>(_connection, _metadata, keyExtractor, _dmlLogCallback, _moveLogCallback,
                _fields.Select(f => f.Accessor), _justForInsertFields);

            // Materialized once: each is walked more than once, and a lazy source would read the router twice or hand back
            // fresh instances.
            var expected = _expected.ToList();
            var original = _original.ToList();
            Dictionary<string, TEntity> expectedByKey = expected.ToDictionaryEx(keyExtractor);
            Dictionary<string, TEntity> originalByKey = original.ToDictionaryEx(keyExtractor);

            //Delete — from the end of the list to the beginning (just for a better show in WinBox). A dynamic row is
            // not the merge's to delete: RouterOS refuses it ("cannot remove builtin").
            var kept = new List<TEntity>();
            foreach (var entity in Enumerable.Reverse(original))
            {
                string key = keyExtractor(entity);
                if (expectedByKey.ContainsKey(key))
                    continue;
                if (!TikListSync.IsDynamic(_metadata, entity) && _filterCallback(MergeOperation.Delete, entity, default(TEntity)))
                    plan.AddDelete(entity, key);
                else
                    kept.Insert(0, entity);
            }

            //Insert + Update, in expected order
            foreach (var expectedEntity in expected)
            {
                string key = keyExtractor(expectedEntity);
                if (originalByKey.TryGetValue(key, out var originalEntity))
                {
                    var changed = ChangedFields(originalEntity, expectedEntity);
                    if (changed.Count > 0 && !_filterCallback(MergeOperation.Update, originalEntity, expectedEntity))
                        changed.Clear();
                    plan.AddExisting(originalEntity, expectedEntity, key, changed);
                }
                else if (_filterCallback(MergeOperation.Insert, default(TEntity), expectedEntity))
                    plan.AddInsert(expectedEntity, key);
            }

            plan.Complete(kept, original);
            return plan;
        }
    }
}
