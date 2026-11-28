using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Connection;

namespace tik4net.Cli
{
    /// <summary>
    /// What the CLI connection's collaborators (<see cref="CliRouterKnowledge"/>, …) need from the connection that
    /// runs them, the polling engine's host (<see cref="IPollingMonitorHost"/>) among it: what the connection alone
    /// owns — the terminal and its lock, running a command, the row events, its settings and what it has learnt.
    /// The collaborators reach each other directly, built in one direction (knowledge, the paged reader, the flag
    /// supplier and the monitor driver, the print driver), so nothing here leads back into one of them.
    /// <see cref="CliConnectionBase"/> implements it explicitly, so none of it shows on the connection.
    /// </summary>
    internal interface ICliCommandHost : IPollingMonitorHost
    {
        /// <summary>Where the menu grammar is cached (<see cref="CliConnectionBase.CatalogCachePath"/>).</summary>
        string? CatalogCachePath { get; }

        /// <summary>The DSV field separator (<see cref="CliConnectionBase.CliFieldSeparator"/>).</summary>
        string? CliFieldSeparator { get; }

        /// <summary>Runs one CLI command under the command lock and returns its cleaned answer.</summary>
        string Execute(string cliText);

        /// <summary>Async counterpart of <see cref="Execute"/>.</summary>
        Task<string> ExecuteAsync(string cliText, CancellationToken ct);

        /// <summary>
        /// As <see cref="ExecuteAsync"/>, for a read: under <see cref="TikCancellationMode.Cooperative"/> a cancel interrupts it
        /// with Ctrl-C. Never a write, whose outcome the key would make unknown.
        /// </summary>
        Task<string> ExecuteReadAsync(string cliText, CancellationToken ct);

        /// <summary>Describes a menu by asking the router (<c>/console/inspect</c>, else Tab completion).</summary>
        TikMenuSchema DescribeMenuLive(string path);

        /// <summary>The connection's per-open menu-schema cache.</summary>
        TikMenuSchemaCache MenuSchemas { get; }

        /// <summary>The open console; <c>null</c> while the connection is closed.</summary>
        ICliTerminal? Terminal { get; }

        /// <summary>Throws the not-open exception when the connection is closed.</summary>
        void EnsureOpened();

        /// <summary>The transport's name in messages ("Telnet", "WinBox CLI", …).</summary>
        string TransportName { get; }

        /// <summary>The connection's text encoding.</summary>
        System.Text.Encoding Encoding { get; }

        /// <summary>The lock a command holds while it owns the terminal.</summary>
        SemaphoreSlim CommandLock { get; }

        /// <summary>Reports a row written to the router (<c>OnWriteRow</c>).</summary>
        void FireWriteRow(string row);

        /// <summary>Reports a row read from the router (<c>OnReadRow</c>).</summary>
        void FireReadRow(string row);

        /// <summary>Sends keystrokes with no line end and reads to the next prompt.</summary>
        Task<string> SendRawAndReadAsync(byte[] raw, CancellationToken ct);

        /// <summary>What the connection has learnt about its router in this open.</summary>
        CliRouterKnowledge Knowledge { get; }

        /// <summary>The command an exception carries for <paramref name="descriptor"/>.</summary>
        ITikCommand CommandFor(TikCommandDescriptor descriptor);

        /// <summary>Rows per window of a paged read; 0 reads a table in one command.</summary>
        int CliReadPageSize { get; }

        /// <summary>Whether the terminal can report a command's output line by line as it arrives.</summary>
        bool SupportsStreamingRead { get; }

        /// <summary>
        /// Runs a command, reporting each completed output line to <paramref name="onLine"/>. When
        /// <paramref name="interrupt"/> is cancelled the command is interrupted with Ctrl-C, and the read ends at the
        /// prompt that follows, so the console is left in step.
        /// </summary>
        string ExecuteStreaming(string cliText, Action<string> onLine, System.Threading.CancellationToken interrupt);
    }
}
