using System.ComponentModel;
using System.Globalization;
using System.Security;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using tik4net.connectionbuilder.Services;

namespace tik4net.connectionbuilder.ViewModels;

/// <summary>
/// The form and the connection string it composes, kept in step both ways: a field changed rewrites the string, and a
/// string typed or pasted fills the fields. All the knowledge of keys, value forms and which key a transport uses comes
/// from <see cref="TikConnectionStringBuilder"/>.
/// </summary>
public sealed partial class ConnectionBuilderViewModel : ObservableObject
{
    // The form's fields: a change to any of them rewrites the string.
    private static readonly HashSet<string> FormFields = new(StringComparer.Ordinal)
    {
        nameof(SelectedTransport), nameof(Host), nameof(RouterMac), nameof(User), nameof(PortText),
        nameof(ConnectTimeoutText), nameof(ReceiveTimeoutText), nameof(SendTimeoutText), nameof(SelectedEncoding),
        nameof(AllowInvalidCertificate), nameof(CertificateFingerprint), nameof(SshHostKeyFingerprint),
        nameof(AllowLegacyWinboxLogin), nameof(SelectedCancellationMode), nameof(CliReadPageSizeText),
        nameof(NoCliFieldSeparator), nameof(CliFieldSeparator), nameof(NoCatalogCache), nameof(CatalogCachePath),
        nameof(ValidateWrites), nameof(DontSendTag), nameof(SelectedDebug), nameof(RomonEnabled), nameof(RomonHost),
        nameof(RomonUser), nameof(RomonPortText),
    };

    // Set while fields are written from a string, or the string from the fields, so that neither echoes the other.
    private bool _syncing;

    /// <summary>A form with the API transport chosen and nothing else, testing over the real network.</summary>
    public ConnectionBuilderViewModel()
        : this(new RouterProbe())
    {
    }

    /// <summary>A form with the API transport chosen and nothing else, testing through <paramref name="probe"/>.</summary>
    public ConnectionBuilderViewModel(IRouterProbe probe)
    {
        _probe = probe;
        Password.PropertyChanged += OnPasswordChanged;
        RomonPassword.PropertyChanged += OnPasswordChanged;
        _selectedTransport = Transports.First(t => t.Value == TikConnectionType.Api);
        _selectedEncoding = Encodings[0];
        _selectedCancellationMode = CancellationModes[0];
        _selectedDebug = DebugChoices[0];
        _selectedOutputFormat = OutputFormats[0];
        Rebuild();
    }

    // ── The choices ──────────────────────────────────────────────────────

    /// <summary>Every transport, and "none" for a string whose transport the code names.</summary>
    public IReadOnlyList<Option<TikConnectionType?>> Transports { get; } = BuildTransports();

    /// <summary>The encodings every .NET has without registering a code-page provider.</summary>
    public IReadOnlyList<Option<string?>> Encodings { get; } = new Option<string?>[]
    {
        new(null, "UTF-8 (default)"), new("us-ascii", "us-ascii"), new("iso-8859-1", "iso-8859-1"), new("utf-8", "utf-8 (written out)"),
    };

    /// <summary>The cancellation modes, and the default.</summary>
    public IReadOnlyList<Option<TikCancellationMode?>> CancellationModes { get; } =
        new[] { new Option<TikCancellationMode?>(null, "Default (Cooperative)") }
            .Concat(Enum.GetValues<TikCancellationMode>().Select(m => new Option<TikCancellationMode?>(m, m.ToString())))
            .ToArray();

    /// <summary>The debug trace: on, off, or the transport's default (on when a debugger is attached).</summary>
    public IReadOnlyList<Option<bool?>> DebugChoices { get; } = new Option<bool?>[]
    {
        new(null, "Default (when a debugger is attached)"), new(true, "On"), new(false, "Off"),
    };

    /// <summary>The password sources this platform offers.</summary>
    public IReadOnlyList<PasswordSource> PasswordSources => PasswordViewModel.AvailableSources;

    /// <summary>The output forms.</summary>
    public IReadOnlyList<Option<OutputFormat>> OutputFormats { get; } = new Option<OutputFormat>[]
    {
        new(OutputFormat.ConnectionString, "Connection string"), new(OutputFormat.AppSettingsJson, "appsettings.json"),
        new(OutputFormat.AppConfig, "App.config"), new(OutputFormat.CSharp, "C#"),
    };

    // ── The fields ───────────────────────────────────────────────────────

    /// <summary>The transport.</summary>
    [ObservableProperty] private Option<TikConnectionType?> _selectedTransport;
    /// <summary>The router's host name or IP address; through RoMON, the target's RoMON id.</summary>
    [ObservableProperty] private string _host = string.Empty;
    /// <summary>The router's MAC address (MAC-layer transports).</summary>
    [ObservableProperty] private string _routerMac = string.Empty;
    /// <summary>The RouterOS user.</summary>
    [ObservableProperty] private string _user = string.Empty;
    /// <summary>The port; empty for the transport's default.</summary>
    [ObservableProperty] private string _portText = string.Empty;
    /// <summary>Seconds, a TimeSpan, or <c>infinite</c>; empty for the default.</summary>
    [ObservableProperty] private string _connectTimeoutText = string.Empty;
    /// <summary>As <see cref="ConnectTimeoutText"/>.</summary>
    [ObservableProperty] private string _receiveTimeoutText = string.Empty;
    /// <summary>As <see cref="ConnectTimeoutText"/>.</summary>
    [ObservableProperty] private string _sendTimeoutText = string.Empty;
    /// <summary>The encoding.</summary>
    [ObservableProperty] private Option<string?> _selectedEncoding;
    /// <summary>Accept a certificate that does not validate.</summary>
    [ObservableProperty] private bool _allowInvalidCertificate;
    /// <summary>The certificate's SHA-256 pin.</summary>
    [ObservableProperty] private string _certificateFingerprint = string.Empty;
    /// <summary>The SSH host key's pin.</summary>
    [ObservableProperty] private string _sshHostKeyFingerprint = string.Empty;
    /// <summary>Allow the pre-6.43 WinBox login.</summary>
    [ObservableProperty] private bool _allowLegacyWinboxLogin;
    /// <summary>The cancellation mode.</summary>
    [ObservableProperty] private Option<TikCancellationMode?> _selectedCancellationMode;
    /// <summary>Rows per CLI read slice; empty for the transport's default.</summary>
    [ObservableProperty] private string _cliReadPageSizeText = string.Empty;
    /// <summary>Read as-value only, with no field separator.</summary>
    [ObservableProperty] private bool _noCliFieldSeparator;
    /// <summary>The CLI field separator; empty for the default.</summary>
    [ObservableProperty] private string _cliFieldSeparator = string.Empty;
    /// <summary>Keep nothing about the router's menus on disk.</summary>
    [ObservableProperty] private bool _noCatalogCache;
    /// <summary>Where to keep it; empty for the default.</summary>
    [ObservableProperty] private string _catalogCachePath = string.Empty;
    /// <summary>Check writes against the router's menu schema.</summary>
    [ObservableProperty] private bool _validateWrites;
    /// <summary>Send no <c>.tag</c> with synchronous API commands.</summary>
    [ObservableProperty] private bool _dontSendTag;
    /// <summary>The debug trace.</summary>
    [ObservableProperty] private Option<bool?> _selectedDebug;
    /// <summary>Reach the router through a RoMON agent.</summary>
    [ObservableProperty] private bool _romonEnabled;
    /// <summary>The agent's host, IP or MAC.</summary>
    [ObservableProperty] private string _romonHost = string.Empty;
    /// <summary>The user on the agent.</summary>
    [ObservableProperty] private string _romonUser = string.Empty;
    /// <summary>The agent's port; empty for the default.</summary>
    [ObservableProperty] private string _romonPortText = string.Empty;

    /// <summary>The router's password.</summary>
    public PasswordViewModel Password { get; } = new();

    /// <summary>The RoMON agent's password.</summary>
    public PasswordViewModel RomonPassword { get; } = new();

    // ── The output ───────────────────────────────────────────────────────

    /// <summary>The connection string: written from the fields, and read into them when edited.</summary>
    [ObservableProperty] private string _connectionString = string.Empty;

    /// <summary>Why the string cannot be read, or would be refused; <c>null</c> when it is fine.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    /// <summary>Fields whose text is not a value of their kind, as "field: why" lines; <c>null</c> when none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFieldErrors))]
    private string? _fieldErrors;

    /// <summary>The output form.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Output))]
    private Option<OutputFormat> _selectedOutputFormat;

    /// <summary>There is a problem to show.</summary>
    public bool HasProblem => Problem != null;

    /// <summary>There are field errors to show.</summary>
    public bool HasFieldErrors => FieldErrors != null;

    /// <summary>The string in the chosen form.</summary>
    public string Output => Format(ConnectionString, SelectedOutputFormat.Value);

    // ── Which fields the transport uses ──────────────────────────────────

    private TikConnectionType? Transport => SelectedTransport.Value;

    private bool Applies(string key) => Transport is not TikConnectionType t || TikConnectionStringBuilder.AppliesTo(t, key);

    /// <summary>What the chosen transport is.</summary>
    public string TransportDescription => SelectedTransport.Description;

    /// <summary>The port's placeholder: the transport's default.</summary>
    public string PortPlaceholder => Transport is TikConnectionType t ? $"{t.DefaultPort()} (default)" : "the transport's default";

    /// <summary>The MAC field shows (a MAC-layer transport, not through RoMON).</summary>
    public bool ShowRouterMac => Applies("routerMac") && !UseRomon;
    /// <summary>The port field shows (not through RoMON, where the agent's port is dialled).</summary>
    public bool ShowPort => !UseRomon;
    /// <summary>The certificate options show (a TLS transport).</summary>
    public bool ShowTls => Applies("certificateFingerprint");
    /// <summary>The SSH host key pin shows.</summary>
    public bool ShowSshHostKey => Applies("sshHostKeyFingerprint");
    /// <summary>The legacy WinBox login shows.</summary>
    public bool ShowLegacyWinboxLogin => Applies("allowLegacyWinboxLogin");
    /// <summary>The terminal options show (cancellation mode, paging, field separator).</summary>
    public bool ShowCliOptions => Applies("cliReadPageSize");
    /// <summary>The catalog cache shows.</summary>
    public bool ShowCatalogCache => Applies("catalogCachePath");
    /// <summary>The tag option shows (the binary API).</summary>
    public bool ShowSendTag => Applies("sendTagWithSyncCommand");
    /// <summary>The transport can reach a router through a RoMON agent.</summary>
    public bool CanRomon => Applies("romon.host");
    /// <summary>The connection goes through a RoMON agent.</summary>
    public bool UseRomon => RomonEnabled && CanRomon;
    /// <summary>What the host field asks for.</summary>
    public string HostLabel => UseRomon ? "Target's RoMON id" : "Host";
    /// <summary>Why the RoMON choice is greyed out, or <c>null</c> when the transport can relay.</summary>
    public string? RomonUnavailableHint => CanRomon ? null
        : "Only the command-line and WinBox transports (Telnet, SSH, MAC-Telnet, WinBox CLI, WinBox native and their MAC "
          + "forms) can reach a router through a RoMON agent; the API and REST cannot.";

    /// <summary>Empties the form: the API transport and nothing else, as it opened.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void Clear()
    {
        Load(string.Empty);
        Password.Clear();
        RomonPassword.Clear();
        _syncing = true;
        try { SelectedTransport = Transports.First(t => t.Value == TikConnectionType.Api); }
        finally { _syncing = false; }
        Routers.Clear();
        SelectedRouter = null;
        DiscoveryStatus = null;
        OnPropertyChanged(nameof(HasRouters));
        Rebuild();
        TestResult = null;
    }

    // ── Keeping the two sides in step ────────────────────────────────────

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(SelectedTransport) or nameof(RomonEnabled))
            OnPropertyChanged(string.Empty);    // every Show*, the labels and the placeholder
        if (!_syncing && e.PropertyName != null && FormFields.Contains(e.PropertyName))
            Rebuild();
        if (e.PropertyName == nameof(ConnectionString))
        {
            OnPropertyChanged(nameof(Output));
            TestResult = null;      // it was about another string
        }
        if (e.PropertyName is nameof(Problem) or nameof(FieldErrors) or nameof(IsBusy))
            TestConnectionCommand.NotifyCanExecuteChanged();
    }

    private void OnPasswordChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_syncing && e.PropertyName == nameof(PasswordViewModel.Written))
            Rebuild();
    }

    partial void OnConnectionStringChanged(string value)
    {
        if (!_syncing)
            Load(value);
    }

    /// <summary>The fields into the string. A field whose text is not a value is left out and reported.</summary>
    private void Rebuild()
    {
        var errors = new List<string>();
        var builder = new TikConnectionStringBuilder
        {
            Transport = Transport,
            Host = NullIfEmpty(Host),
            User = NullIfEmpty(User),
            Password = Password.Written,
        };
        if (ShowRouterMac)
            builder.RouterMac = NullIfEmpty(RouterMac);
        if (ShowPort)
            builder.Port = ReadInt("Port", PortText, errors);
        builder.ConnectTimeout = ReadTimeout("Connect timeout", ConnectTimeoutText, errors);
        builder.ReceiveTimeout = ReadTimeout("Receive timeout", ReceiveTimeoutText, errors);
        builder.SendTimeout = ReadTimeout("Send timeout", SendTimeoutText, errors);
        builder.Encoding = SelectedEncoding.Value is string name ? Encoding.GetEncoding(name) : null;
        if (ShowTls)
        {
            builder.AllowInvalidCertificate = AllowInvalidCertificate ? true : null;
            builder.CertificateFingerprint = NullIfEmpty(CertificateFingerprint);
        }
        if (ShowSshHostKey)
            builder.SshHostKeyFingerprint = NullIfEmpty(SshHostKeyFingerprint);
        if (ShowLegacyWinboxLogin)
            builder.AllowLegacyWinboxLogin = AllowLegacyWinboxLogin ? true : null;
        if (ShowCliOptions)
        {
            builder.CancellationMode = SelectedCancellationMode.Value;
            builder.CliReadPageSize = ReadInt("CLI read page size", CliReadPageSizeText, errors);
            builder.CliFieldSeparator = NoCliFieldSeparator ? string.Empty : NullIfEmpty(CliFieldSeparator);
        }
        if (ShowCatalogCache)
            builder.CatalogCachePath = NoCatalogCache ? string.Empty : NullIfEmpty(CatalogCachePath);
        builder.ValidateWrites = ValidateWrites ? true : null;
        if (ShowSendTag)
            builder.SendTagWithSyncCommand = DontSendTag ? false : null;
        builder.DebugEnabled = SelectedDebug.Value;
        if (UseRomon)
        {
            builder.RomonHost = NullIfEmpty(RomonHost);
            builder.RomonUser = NullIfEmpty(RomonUser);
            builder.RomonPassword = RomonPassword.Written;
            builder.RomonPort = ReadInt("RoMON port", RomonPortText, errors);
        }

        _syncing = true;
        try { ConnectionString = builder.ConnectionString; }
        finally { _syncing = false; }
        FieldErrors = errors.Count == 0 ? null : string.Join(Environment.NewLine, errors);
        Problem = ValidationProblem(builder);
    }

    /// <summary>A string into the fields; one that cannot be read leaves them and says why.</summary>
    private void Load(string text)
    {
        TikConnectionStringBuilder builder;
        try { builder = new TikConnectionStringBuilder(text); }
        catch (ArgumentException ex)
        {
            Problem = MessageOf(ex);
            return;
        }

        _syncing = true;
        try
        {
            SelectedTransport = Transports.First(t => t.Value == builder.Transport);
            Host = builder.Host ?? string.Empty;
            RouterMac = builder.RouterMac ?? string.Empty;
            User = builder.User ?? string.Empty;
            Password.Load(builder.Password);
            PortText = IntText(builder.Port);
            ConnectTimeoutText = TimeoutText(builder.ConnectTimeout);
            ReceiveTimeoutText = TimeoutText(builder.ReceiveTimeout);
            SendTimeoutText = TimeoutText(builder.SendTimeout);
            SelectedEncoding = EncodingOption(builder.Encoding);
            AllowInvalidCertificate = builder.AllowInvalidCertificate == true;
            CertificateFingerprint = builder.CertificateFingerprint ?? string.Empty;
            SshHostKeyFingerprint = builder.SshHostKeyFingerprint ?? string.Empty;
            AllowLegacyWinboxLogin = builder.AllowLegacyWinboxLogin == true;
            SelectedCancellationMode = CancellationModes.First(m => m.Value == builder.CancellationMode);
            CliReadPageSizeText = IntText(builder.CliReadPageSize);
            NoCliFieldSeparator = builder.CliFieldSeparator?.Length == 0;
            CliFieldSeparator = builder.CliFieldSeparator ?? string.Empty;
            NoCatalogCache = builder.CatalogCachePath?.Length == 0;
            CatalogCachePath = builder.CatalogCachePath ?? string.Empty;
            ValidateWrites = builder.ValidateWrites == true;
            DontSendTag = builder.SendTagWithSyncCommand == false;
            SelectedDebug = DebugChoices.First(d => d.Value == builder.DebugEnabled);
            RomonEnabled = builder.RomonHost != null;
            RomonHost = builder.RomonHost ?? string.Empty;
            RomonUser = builder.RomonUser ?? string.Empty;
            RomonPassword.Load(builder.RomonPassword);
            RomonPortText = IntText(builder.RomonPort);
        }
        finally { _syncing = false; }
        FieldErrors = null;
        Problem = ValidationProblem(builder);
    }

    // TryValidate, not Validate: this runs after every change, and a thrown-and-caught exception per keystroke stops a
    // debugger set to break on thrown exceptions.
    private static string? ValidationProblem(TikConnectionStringBuilder builder)
        => builder.TryValidate(out string? problem) ? null : problem;

    // The message without .NET's " (Parameter 'connectionString')": the reader knows which string is meant.
    private static string MessageOf(ArgumentException ex)
        => ex.ParamName is string name ? ex.Message.Replace($" (Parameter '{name}')", string.Empty, StringComparison.Ordinal) : ex.Message;

    // ── Field text ───────────────────────────────────────────────────────

    private static string? NullIfEmpty(string text) => text.Trim().Length == 0 ? null : text.Trim();

    private static int? ReadInt(string field, string text, List<string> errors)
    {
        if (NullIfEmpty(text) is not string value)
            return null;
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 0)
            return n;
        errors.Add($"{field}: '{value}' is not a whole number.");
        return null;
    }

    private static TimeSpan? ReadTimeout(string field, string text, List<string> errors)
    {
        if (NullIfEmpty(text) is not string value)
            return null;
        TimeSpan? span = string.Equals(value, "infinite", StringComparison.OrdinalIgnoreCase) ? Timeout.InfiniteTimeSpan
            : double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) && seconds > 0
              && seconds * 1000 <= int.MaxValue ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out TimeSpan parsed) ? parsed
            : null;
        if (span is TimeSpan t && (t == Timeout.InfiniteTimeSpan || (t > TimeSpan.Zero && t.TotalMilliseconds <= int.MaxValue)))
            return t;
        errors.Add($"{field}: '{value}' is not seconds, a TimeSpan (00:00:15) or 'infinite'.");
        return null;
    }

    private static string IntText(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    // The string's own spelling of a timeout: the builder writes "15", "2.5" or "infinite".
    private static string TimeoutText(TimeSpan? value)
    {
        if (value is not TimeSpan t)
            return string.Empty;
        string written = new TikConnectionStringBuilder { ConnectTimeout = t }.ConnectionString;
        return written.Substring(written.IndexOf('=') + 1);
    }

    private Option<string?> EncodingOption(Encoding? encoding)
    {
        if (encoding == null)
            return Encodings[0];
        return Encodings.FirstOrDefault(e => e.Value != null && string.Equals(e.Value, encoding.WebName, StringComparison.OrdinalIgnoreCase))
            ?? new Option<string?>(encoding.WebName, encoding.WebName);
    }

    // ── The output forms ─────────────────────────────────────────────────

    /// <summary><paramref name="connectionString"/> as <paramref name="format"/> writes it.</summary>
    public static string Format(string connectionString, OutputFormat format) => format switch
    {
        OutputFormat.AppSettingsJson =>
            "\"ConnectionStrings\": {" + Environment.NewLine
            + "  \"Router\": " + JsonSerializer.Serialize(connectionString) + Environment.NewLine + "}",
        OutputFormat.AppConfig =>
            "<connectionStrings>" + Environment.NewLine
            + "  <add name=\"Router\" connectionString=\"" + SecurityElement.Escape(connectionString) + "\" />" + Environment.NewLine
            + "</connectionStrings>",
        OutputFormat.CSharp =>
            "var setup = TikConnectionSetup.FromConnectionString(" + Environment.NewLine
            + "    @\"" + connectionString.Replace("\"", "\"\"") + "\");" + Environment.NewLine
            + "using ITikConnection connection = setup.Create();",
        _ => connectionString,
    };

    private static Option<TikConnectionType?>[] BuildTransports()
    {
        static Option<TikConnectionType?> T(TikConnectionType type, string what)
            => new(type, type.ToString(), $"{what} Default port {type.DefaultPort()}.");

        return new[]
        {
            new Option<TikConnectionType?>(null, "(named in code)",
                "The string names no transport: the code chooses it, with Create(TikConnectionType)."),
            T(TikConnectionType.Api, "The RouterOS API, over TCP."),
            T(TikConnectionType.ApiSsl, "The RouterOS API over TLS (api-ssl)."),
            T(TikConnectionType.Rest, "The REST API over HTTP (RouterOS 7)."),
            T(TikConnectionType.RestSsl, "The REST API over HTTPS (RouterOS 7)."),
            T(TikConnectionType.Telnet, "The command line over Telnet."),
            T(TikConnectionType.Ssh, "The command line over SSH; the application references tik4net.ssh."),
            T(TikConnectionType.MacTelnet, "The command line over MAC-Telnet: layer 2, no IP address needed."),
            T(TikConnectionType.WinboxCli, "The command line over the WinBox protocol."),
            T(TikConnectionType.WinboxCliMac, "The command line over WinBox on layer 2: no IP address needed."),
            T(TikConnectionType.WinboxNative, "WinBox's own structured protocol."),
            T(TikConnectionType.WinboxNativeMac, "WinBox's own structured protocol on layer 2: no IP address needed."),
        };
    }
}
