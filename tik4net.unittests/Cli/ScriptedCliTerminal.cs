#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using tik4net.Cli;

namespace tik4net.unittests.Cli
{
    /// <summary>
    /// A console the test scripts: each member answers through a delegate. The settle (Tab, F1, resync) and streaming
    /// drivers are optional, and <see cref="SupportsQuietRead"/> / <see cref="SupportsLineStreaming"/> say whether
    /// each was given, so a fake without them takes the paths a terminal without them would.
    /// </summary>
    internal sealed class ScriptedCliTerminal : ICliTerminal
    {
        private readonly Func<string, CancellationToken, Task<string>> _send;
        private readonly Func<byte[], CancellationToken, Task<string>> _sendRaw;
        private readonly Action _close;
        private readonly Func<byte[], int, CancellationToken, Task<string>>? _settle;
        private readonly Func<string, Action<string>, CancellationToken, Task<string>>? _streaming;

        /// <param name="send">Answers a command.</param>
        /// <param name="sendRaw">Answers keystrokes read to the next prompt.</param>
        /// <param name="close">Runs when the console is ended or disposed.</param>
        /// <param name="settle">Answers keystrokes read until quiet; none = no Tab completion, F1 or resync.</param>
        /// <param name="streaming">Answers a command line by line; none = no streaming read.</param>
        internal ScriptedCliTerminal(Func<string, CancellationToken, Task<string>> send,
            Func<byte[], CancellationToken, Task<string>> sendRaw, Action close,
            Func<byte[], int, CancellationToken, Task<string>>? settle = null,
            Func<string, Action<string>, CancellationToken, Task<string>>? streaming = null)
        {
            _send = send;
            _sendRaw = sendRaw;
            _close = close;
            _settle = settle;
            _streaming = streaming;
        }

        public Task<string> SendCommandAndReadAsync(string command, Action<string>? onLine, CancellationToken ct)
            => onLine == null ? _send(command, ct)
             : (_streaming ?? throw new NotSupportedException("no streaming driver"))(command, onLine, ct);

        /// <summary>A confirmed command (reboot) is answered as an ordinary command would be: the scripted reply, unasked.
        /// Its question is played by <c>CliConfirmedCommandTests</c> on the real console.</summary>
        public async Task<CliConfirmedAnswer> SendConfirmedCommandAsync(string command, string answerKey, CancellationToken ct)
            => CliConfirmedAnswer.NotAsked(await _send(command, ct).ConfigureAwait(false));

        public Task<string> SendRawAndReadAsync(byte[] raw, CancellationToken ct) => _sendRaw(raw, ct);

        /// <summary>How many times a read was asked to send Ctrl-C.</summary>
        internal int InterruptRequests { get; private set; }

        /// <summary>Runs when a read is asked to send Ctrl-C.</summary>
        internal Action? OnInterrupt { get; set; }

        public void RequestInterrupt()
        {
            InterruptRequests++;
            OnInterrupt?.Invoke();
        }

        public Task<string> SendRawAndReadUntilQuietAsync(byte[] raw, int quietMs, CancellationToken ct)
            => (_settle ?? throw new NotSupportedException("no settle driver"))(raw, quietMs, ct);

        public bool SupportsQuietRead => _settle != null;

        public bool SupportsLineStreaming => _streaming != null;

        public void End(bool answerSafeModeQuestion) => _close();

        public void Dispose() => _close();
    }

    /// <summary>The base of the unit tests' fake CLI connections: they open over a <see cref="ScriptedCliTerminal"/>.</summary>
    internal abstract class ScriptedCliConnectionBase : CliConnectionBase
    {
        /// <param name="connectionType">The transport the double stands in for, where a test needs one (a RoMON relay
        /// reports it as the agent's); <c>null</c> otherwise.</param>
        /// <remarks>No persistent grammar cache: a CLI connection with one asks the router for its build the first time a
        /// menu is described (one command more than a test scripts) and writes under the machine's own cache directory. The
        /// cache's own tests set a directory of their own.</remarks>
        private protected ScriptedCliConnectionBase(TikConnectionType? connectionType = null) : base(connectionType)
            => CatalogCachePath = null;

        /// <summary>Opens over a scripted console, through the open every CLI transport takes.</summary>
        private protected void OpenScripted(ScriptedCliTerminal terminal, Func<CancellationToken, Task>? login = null)
            => OpenTerminal(() => new CliTerminalOpen(terminal, login ?? (_ => Task.FromResult(0))), retryRefusedLogin: false);

        /// <summary>As <see cref="OpenScripted(ScriptedCliTerminal, Func{CancellationToken, Task})"/>, the console given
        /// by its delegates.</summary>
        private protected void OpenScripted(Func<CancellationToken, Task> login,
            Func<string, CancellationToken, Task<string>> send,
            Func<byte[], CancellationToken, Task<string>> sendRaw, Action close,
            Func<byte[], int, CancellationToken, Task<string>>? settle = null,
            Func<string, Action<string>, CancellationToken, Task<string>>? streaming = null)
            => OpenScripted(new ScriptedCliTerminal(send, sendRaw, close, settle, streaming), login);
    }
}
