using System;
using System.Collections.Generic;
using System.Text;

namespace tik4net.Objects
{
    /// <summary>What one <see cref="TikMergeChange{TEntity}"/> does to the router.</summary>
    public enum TikMergeChangeKind
    {
        /// <summary>Creates a row; on an ordered menu in its place (<see cref="TikMergeChange{TEntity}.BeforeKey"/>).</summary>
        Insert,

        /// <summary>Changes fields of an existing row.</summary>
        Update,

        /// <summary>Deletes a row.</summary>
        Delete,

        /// <summary>Moves an existing row of an ordered menu.</summary>
        Move,
    }

    /// <summary>One field a <see cref="TikMergeChange{TEntity}"/> changes, with its old and new value.</summary>
    /// <remarks>
    /// The values are the text the router is sent (<c>yes</c>, <c>10.0.0.0/8</c>), and <c>null</c> where the row has no value:
    /// a <c>null</c> <see cref="NewValue"/> of an update clears the field.
    /// </remarks>
    public sealed class TikMergeFieldChange
    {
        internal TikMergeFieldChange(TikEntityPropertyAccessor accessor, string? oldValue, string? newValue)
        {
            FieldName = accessor.FieldName;
            PropertyName = accessor.PropertyName;
            IsSensitive = accessor.IsSensitive;
            OldValue = oldValue;
            NewValue = newValue;
        }

        /// <summary>The router's name of the field (<c>max-limit</c>).</summary>
        public string FieldName { get; }

        /// <summary>The entity's property (<c>MaxLimit</c>).</summary>
        public string PropertyName { get; }

        /// <summary>The value the row has now; <c>null</c> when it has none, and for an insert.</summary>
        public string? OldValue { get; }

        /// <summary>The value the row gets; <c>null</c> when the field is cleared, and for a delete.</summary>
        public string? NewValue { get; }

        /// <summary>
        /// Whether the field is a secret (<see cref="TikPropertyAttribute.IsSensitive"/>). <see cref="ToString"/> prints it as
        /// <c>***</c>; <see cref="OldValue"/> and <see cref="NewValue"/> hold it as it is, so mask it in a log of your own.
        /// </summary>
        public bool IsSensitive { get; }

        /// <summary>The change as text: <c>comment: "old" -&gt; "new"</c>, a cleared field as <c>(unset)</c>, a secret as <c>***</c>.</summary>
        public override string ToString() => FieldName + ": " + Show(OldValue) + " -> " + Show(NewValue);

        // An insert's or a delete's field: the one value there is.
        internal string ToStringOneSided() => FieldName + ": " + Show(NewValue ?? OldValue);

        private string Show(string? value) => Show(value, IsSensitive);

        internal static string Show(string? value, bool isSensitive)
            => value == null ? "(unset)" : isSensitive && value.Length > 0 ? "***" : Quote(value);

        // On one line whatever it holds: a script's source or a comment may have line breaks.
        internal static string Quote(string value)
            => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";
    }

    /// <summary>One change of a <see cref="TikMergePlan{TEntity}"/>: a row to insert, update, delete or move.</summary>
    /// <typeparam name="TEntity">Type of the merged entity.</typeparam>
    /// <remarks>A row that is both changed and moved has two changes, because it takes two commands.</remarks>
    public sealed class TikMergeChange<TEntity>
    {
        internal TikMergeChange(TikMergeChangeKind kind, string key, string? id, TEntity? original, TEntity? expected,
            IReadOnlyList<TikMergeFieldChange> fields, string? beforeKey = null)
        {
            Kind = kind;
            Key = key;
            Id = id;
            Original = original;
            Expected = expected;
            Fields = fields;
            BeforeKey = beforeKey;
        }

        /// <summary>What happens to the row.</summary>
        public TikMergeChangeKind Kind { get; }

        /// <summary>The row's key, as <see cref="TikListMerge{TEntity}.WithKey"/> made it.</summary>
        public string Key { get; }

        /// <summary>The row's <c>.id</c>; <c>null</c> for an insert.</summary>
        public string? Id { get; }

        /// <summary>The row of the merge's 'original' list; <c>null</c> for an insert. Applying the plan writes the new
        /// values of an update onto it.</summary>
        public TEntity? Original { get; }

        /// <summary>The row of the merge's 'expected' list; <c>null</c> for a delete. Applying the plan writes the new
        /// <c>.id</c> of an insert onto it.</summary>
        public TEntity? Expected { get; }

        /// <summary>
        /// The fields that change. For an update the ones that differ, which are the ones sent; for an insert the ones
        /// the row is created with; for a delete the merged fields the row has. Empty for a move.
        /// </summary>
        public IReadOnlyList<TikMergeFieldChange> Fields { get; }

        /// <summary>
        /// On an ordered menu, the key of the row an insert or a move goes in front of; <c>null</c> when it goes to the end of
        /// the table, and for every other change.
        /// </summary>
        public string? BeforeKey { get; }

        /// <summary>The change as text: a line for the row and an indented line for each field.</summary>
        public override string ToString()
        {
            var text = new StringBuilder();
            text.Append(Kind == TikMergeChangeKind.Insert ? "+ insert "
                : Kind == TikMergeChangeKind.Update ? "~ update "
                : Kind == TikMergeChangeKind.Delete ? "- delete " : "> move ");
            text.Append(TikMergeFieldChange.Quote(Key));
            if (!string.IsNullOrEmpty(Id))
                text.Append(" (").Append(Id).Append(')');
            if (BeforeKey != null)
                text.Append(" before ").Append(TikMergeFieldChange.Quote(BeforeKey));
            foreach (var field in Fields)
                text.Append(Environment.NewLine).Append("    ")
                    .Append(Kind == TikMergeChangeKind.Update ? field.ToString() : field.ToStringOneSided());
            return text.ToString();
        }
    }

    /// <summary>
    /// The router no longer holds what a <see cref="TikMergePlan{TEntity}"/> was made from, found by
    /// <see cref="TikMergePlan{TEntity}.Apply(bool)"/> before its first command: nothing was sent. Load the rows again and
    /// make a new plan.
    /// </summary>
    public class TikMergeConflictException : InvalidOperationException
    {
        internal TikMergeConflictException(string entityPath, IReadOnlyList<string> conflicts)
            : base(entityPath + " changed since the merge plan was made; nothing was sent. " + string.Join("; ", conflicts))
        {
            Conflicts = conflicts;
        }

        /// <summary>What differs, one text for each difference. Secrets are masked.</summary>
        public IReadOnlyList<string> Conflicts { get; }
    }
}
