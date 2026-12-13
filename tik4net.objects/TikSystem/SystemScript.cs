using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Helpers;

namespace tik4net.Objects.TikSystem
{
    /// <summary>
    /// /system/script — script repository holding user-created scripts that can be executed
    /// automatically through events (scheduler, netwatch, VRRP), called by other scripts, or
    /// run manually via console or WinBox. Only scripts with equal or higher permission rights
    /// can execute other scripts.
    /// </summary>
    [TikEntity("/system/script")]
    public class SystemScript
    {
        /// <summary>
        /// .id — primary key of the row.
        /// </summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// name — identifier for the script. Default auto-assigned as "Script[num]".
        /// </summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>
        /// source — script source code content.
        /// <para>
        /// Marked <see cref="TikPropertyAttribute.IsFreeText"/>: RouterOS script source is built out of
        /// the very characters the CLI's unescaped <c>as-value</c> output uses as separators — <c>;</c>
        /// ends nearly every statement, <c>=</c> appears in assignments and comparisons — so on CLI
        /// transports the entity is read through <c>:serialize to=json</c> instead. Measured on 7.23.2, a
        /// source of <c>:local a 1;\n:local b "x=y;z"\n:put ($a . $b)</c> came back over as-value truncated
        /// at the first semicolon, with the remainder parsed as further fields.
        /// </para>
        /// </summary>
        [TikProperty("source", IsFreeText = true, WinboxLabel = "Source")]
        public TikField<string?> Source { get; set; }

        /// <summary>
        /// policy — the policies the script runs under (<c>read,write,test</c>); a new script gets all of them.
        /// The router keeps it as a set and prints it in its own order, so a list merge compares it by members.
        /// </summary>
        [TikProperty("policy", WinboxLabel = "Policy")]
        public TikField<TikValueList<SystemScriptPolicy>?> Policy { get; set; }

        /// <summary>
        /// dont-require-permissions — bypass the permissions check when the script executes;
        /// useful for services with limited permissions such as Netwatch. Default: no.
        /// WinBox: "Don't Require Permissions".
        /// </summary>
        // DefaultValue is the WIRE form ("no"/"yes"), not the C# literal — a bool serialises to "no"/"yes",
        // so DefaultValue="false" would never match and the field would be force-sent on every add/set
        // (which also makes the native WinBox M2 transport fail: it cannot resolve this field to an M2 key).
        [TikProperty("dont-require-permissions", DefaultValue = "no", WinboxLabel = "Don't Require Permissions")]
        public TikField<bool?> DontRequirePermissions { get; set; }

        /// <summary>
        /// comment — descriptive comment for the script.
        /// </summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>
        /// owner — user who created the script (read-only).
        /// </summary>
        [TikProperty("owner", IsReadOnly = true, WinboxLabel = "Owner")]
        public TikField<string?> Owner { get; private set; }

        /// <summary>
        /// run-count — total number of times the script has been executed (read-only).
        /// </summary>
        [TikProperty("run-count", IsReadOnly = true, WinboxLabel = "Run Count")]
        public TikField<int?> RunCount { get; private set; }

        /// <summary>
        /// last-started — date and time of the most recent script invocation (read-only).
        /// Only present after the script has been run at least once.
        /// Read from either spelling (7.x <c>2026-07-25 10:24:52</c>, 6.x <c>jul/25/2026 10:24:52</c>); no time zone is applied
        /// (<see cref="DateTimeKind.Unspecified"/>).
        /// </summary>
        [TikProperty("last-started", IsReadOnly = true)]
        public TikField<DateTime?> LastStarted { get; private set; }

        /// <summary>
        /// invalid — whether the script is in an invalid state (read-only, undocumented).
        /// </summary>
        [TikProperty("invalid", IsReadOnly = true)]
        public TikField<bool?> Invalid { get; private set; }

        /// <inheritdoc/>
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} (owner={1}, run-count={2})", Name, Owner, RunCount);
        }
    }

    /// <summary>Connection extension methods for <see cref="SystemScript"/>: running a script.</summary>
    /// <remarks>
    /// A script is run by its <c>.id</c>, the one address every transport takes for <c>/system/script/run</c>; by name, the
    /// row is found first. What the script prints is not returned: over the binary API the router answers a row per
    /// command the script runs, over a terminal nothing, so the run is a non-query on every transport. To see what a
    /// script did, have it log a line and read <c>/log</c>.
    /// </remarks>
    public static class SystemScriptConnectionExtensions
    {
        private const string RunCommand = "/system/script/run";

        /// <summary>Runs <paramref name="script"/> (<c>/system/script/run</c>), addressed by its <c>.id</c>.</summary>
        /// <remarks>Returns once the router has started the script; it does not wait for the script to end.</remarks>
        /// <param name="connection">An open connection.</param>
        /// <param name="script">A script loaded from the router, so it carries its <c>.id</c>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="script"/> is
        /// <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="script"/> has no <c>.id</c>: it was never saved or loaded.
        /// Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">The router has no script with that <c>.id</c> any more.</exception>
        public static void Run(this ITikConnection connection, SystemScript script)
            => RunInternal(connection, script);

        /// <summary>Runs <paramref name="script"/>; see <see cref="Run"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="script">A script loaded from the router, so it carries its <c>.id</c>.</param>
        /// <param name="cancellationToken">Cancels the command.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="script"/> is
        /// <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="script"/> has no <c>.id</c>. Nothing is sent.</exception>
        public static Task RunAsync(this ITikConnection connection, SystemScript script,
            CancellationToken cancellationToken = default(CancellationToken))
            => BuildRunCommand(connection, script).ExecuteNonQueryAsync(cancellationToken);

        /// <summary>
        /// Runs the script named <paramref name="name"/>: finds its row (<see cref="TikConnectionExtensions.LoadByName{TEntity}"/>),
        /// then runs it by its <c>.id</c> (<see cref="Run"/>).
        /// </summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The script's name.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">No script has that name; nothing is run.</exception>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public static void RunScript(this ITikConnection connection, string name)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(name, nameof(name));
            RunInternal(connection, connection.LoadByName<SystemScript>(name));
        }

        /// <summary>Runs the script named <paramref name="name"/>; see <see cref="RunScript"/>.</summary>
        /// <param name="connection">An open connection.</param>
        /// <param name="name">The script's name.</param>
        /// <param name="cancellationToken">Cancels the read and the run.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty. Nothing is sent.</exception>
        /// <exception cref="TikNoSuchItemException">No script has that name; nothing is run.</exception>
        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        public static Task RunScriptAsync(this ITikConnection connection, string name,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNullOrEmptyString(name, nameof(name));
            return RunScriptInternalAsync(connection, name, cancellationToken);
        }

        [RequiresUnreferencedCode(TikTrimming.MapperMessage)]
        [RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]
        private static async Task RunScriptInternalAsync(ITikConnection connection, string name, CancellationToken cancellationToken)
        {
            var script = await connection.LoadByNameAsync<SystemScript>(name, cancellationToken).ConfigureAwait(false);
            await BuildRunCommand(connection, script).ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static void RunInternal(ITikConnection connection, SystemScript script)
            => BuildRunCommand(connection, script).ExecuteNonQuery();

        private static ITikCommand BuildRunCommand(ITikConnection connection, SystemScript script)
        {
            Guard.ArgumentNotNull(connection, nameof(connection));
            Guard.ArgumentNotNull(script, nameof(script));
            if (string.IsNullOrEmpty(script.Id))
                throw new ArgumentException("The script has no .id: load it from the router (or save it) before running it.",
                    nameof(script));
            return connection.CreateCommandAndParameters(RunCommand, TikCommandParameterFormat.NameValue, TikSpecialProperties.Id, script.Id!);
        }
    }
}
