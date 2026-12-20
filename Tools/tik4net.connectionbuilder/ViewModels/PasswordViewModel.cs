using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace tik4net.connectionbuilder.ViewModels;

/// <summary>Where a password is: the value itself, or a reference that <see cref="TikPassword"/> reads.</summary>
public enum PasswordSource
{
    /// <summary>The password itself, written into the string.</summary>
    Text,
    /// <summary><c>env:NAME</c>: an environment variable.</summary>
    Environment,
    /// <summary><c>file:PATH</c>: a one-line file.</summary>
    File,
    /// <summary><c>dpapi:BASE64</c>: encrypted with Windows DPAPI.</summary>
    Dpapi,
}

/// <summary>One password key of the string (<c>password</c> or <c>romon.password</c>) as the form edits it.</summary>
public sealed partial class PasswordViewModel : ObservableObject
{
    private static readonly string[] Prefixes = { "plain:", "dpapi:", "env:", "file:" };

    // The blob of the value last encrypted, or of a dpapi: value read from a string (whose password is not known).
    private string? _dpapiBlob;

    // Set while fields are written from a string or a decryption, so that no new blob is made from them.
    private bool _loading;

    /// <summary>The sources this platform offers: DPAPI only on Windows.</summary>
    public static IReadOnlyList<PasswordSource> AvailableSources { get; } = OperatingSystem.IsWindows()
        ? new[] { PasswordSource.Text, PasswordSource.Environment, PasswordSource.File, PasswordSource.Dpapi }
        : new[] { PasswordSource.Text, PasswordSource.Environment, PasswordSource.File };

    /// <summary>Where the password is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSecret), nameof(IsDpapi), nameof(IsEnvironment), nameof(IsFile), nameof(ValueLabel),
        nameof(ValuePlaceholder), nameof(Written), nameof(Warning), nameof(HasWarning), nameof(ShowValue), nameof(SourceHint))]
    private PasswordSource _source;

    /// <summary>The password (<see cref="PasswordSource.Text"/>, <see cref="PasswordSource.Dpapi"/>), the variable's
    /// name or the file's path.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Written), nameof(Warning), nameof(HasWarning))]
    private string _value = string.Empty;

    /// <summary>DPAPI for the whole machine rather than this account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Written))]
    private bool _machineScope;

    /// <summary>The password shows in clear (the eye button).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowValue))]
    private bool _reveal;

    /// <summary>Why a kept DPAPI blob did not decrypt here; <c>null</c> when it did or was not tried.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Warning), nameof(HasWarning))]
    private string? _decryptProblem;

    /// <summary>The value is a password, so the field hides it unless revealed.</summary>
    public bool IsSecret => Source is PasswordSource.Text or PasswordSource.Dpapi;

    /// <summary>The field shows its text: not a password, or revealed.</summary>
    public bool ShowValue => !IsSecret || Reveal;

    /// <summary>DPAPI is chosen: the scope choice shows.</summary>
    public bool IsDpapi => Source == PasswordSource.Dpapi;

    /// <summary>An environment variable is chosen: the variable list shows.</summary>
    public bool IsEnvironment => Source == PasswordSource.Environment;

    /// <summary>A file is chosen: the file picker shows.</summary>
    public bool IsFile => Source == PasswordSource.File;

    /// <summary>What the value field asks for.</summary>
    public string ValueLabel => Source switch
    {
        PasswordSource.Environment => "Variable name",
        PasswordSource.File => "File path",
        _ => "Password",
    };

    /// <summary>The value field's placeholder.</summary>
    public string ValuePlaceholder => Source switch
    {
        PasswordSource.Environment => "ROUTER_PASSWORD",
        PasswordSource.File => "/run/secrets/router_password",
        PasswordSource.Dpapi => "typed here, written encrypted",
        _ => "empty for no password",
    };

    /// <summary>What the chosen source means.</summary>
    public string SourceHint => Source switch
    {
        PasswordSource.Environment => "env:NAME — read from the environment variable when the application parses the string. Suits CI and containers.",
        PasswordSource.File => "file:PATH — the first line of a file of at most 1 KiB, read when the application parses the string. Suits Docker and Kubernetes secrets.",
        PasswordSource.Dpapi => "dpapi:… — encrypted with Windows DPAPI as you type; only the same Windows account (or machine) decrypts it.",
        _ => "The password itself, written into the string.",
    };

    /// <summary>What to look out for with this source and value; <c>null</c> when nothing.</summary>
    public string? Warning => Source switch
    {
        PasswordSource.Text when Value.Length > 0 =>
            "The password is written in clear text: whoever reads the configuration reads it. Prefer env:, file: or dpapi:.",
        PasswordSource.Environment when Value.Length > 0 && Environment.GetEnvironmentVariable(Value) == null =>
            $"'{Value}' is not set here. That is fine if it is set where the application runs, but Test connection will fail.",
        PasswordSource.File when Value.Length > 0 && !File.Exists(Value) =>
            $"There is no file '{Value}' here (a relative path is taken against the application's current directory). "
            + "Fine if it exists where the application runs, but Test connection will fail.",
        PasswordSource.Dpapi when DecryptProblem != null => DecryptProblem,
        PasswordSource.Dpapi =>
            "Encrypt it on the machine and as the Windows account the application will run as: only that account "
            + "(or, ticked, any account on that machine) can decrypt it. For a service, run this tool as the service account.",
        _ => null,
    };

    /// <summary>There is a warning to show.</summary>
    public bool HasWarning => Warning != null;

    /// <summary>A dpapi: value was read from a string: it is kept until a password is typed.</summary>
    public bool HasKeptDpapiBlob => Source == PasswordSource.Dpapi && Value.Length == 0 && _dpapiBlob != null;

    /// <summary>The environment variables set for this process, for picking one.</summary>
    public IReadOnlyList<string> EnvironmentVariables => Environment.GetEnvironmentVariables().Keys.Cast<object>()
        .Select(k => k.ToString() ?? string.Empty).Where(k => k.Length > 0)
        .OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>A variable picked from <see cref="EnvironmentVariables"/>: it becomes the value.</summary>
    public string? PickedVariable
    {
        get => null;
        set
        {
            if (value != null)
                Value = value;
            OnPropertyChanged();
        }
    }

    /// <summary>The key's value as the string carries it, or <c>null</c> for no key.</summary>
    public string? Written => Source switch
    {
        PasswordSource.Environment => Value.Length == 0 ? null : "env:" + Value,
        PasswordSource.File => Value.Length == 0 ? null : "file:" + Value,
        PasswordSource.Dpapi => _dpapiBlob,
        _ => Value.Length == 0 ? null : HasPrefix(Value) ? TikPassword.Plain(Value) : Value,
    };

    /// <summary>Takes the key's value from a string: its source, and the value where it can be shown.</summary>
    public void Load(string? written)
    {
        written ??= string.Empty;
        if (StartsWith(written, "dpapi:"))
        {
            _dpapiBlob = written;
            SetFields(PasswordSource.Dpapi, string.Empty);
        }
        else if (StartsWith(written, "env:"))
            SetFields(PasswordSource.Environment, written.Substring(4));
        else if (StartsWith(written, "file:"))
            SetFields(PasswordSource.File, written.Substring(5));
        else if (StartsWith(written, "plain:"))
            SetFields(PasswordSource.Text, written.Substring(6));
        else
            SetFields(PasswordSource.Text, written);
    }

    /// <summary>No password: the text source, empty, hidden.</summary>
    public void Clear()
    {
        Load(null);
        MachineScope = false;
        Reveal = false;
    }

    /// <summary>
    /// Shows or hides the password. A DPAPI blob read from a string is decrypted for it — on this machine, as this
    /// account; the blob stays as it was until a new password is typed.
    /// </summary>
    [RelayCommand]
    private void ToggleReveal()
    {
        if (!Reveal && HasKeptDpapiBlob)
        {
            try
            {
                string password = TikPassword.Resolve(_dpapiBlob!);
                _loading = true;
                try { Value = password; }
                finally { _loading = false; }
                DecryptProblem = null;
                OnPropertyChanged(nameof(HasKeptDpapiBlob));
            }
            catch (Exception ex) when (ex is ArgumentException or PlatformNotSupportedException)
            {
                DecryptProblem = "It does not decrypt here: it was encrypted by another Windows account or on another machine.";
                return;
            }
        }
        Reveal = !Reveal;
    }

    private void SetFields(PasswordSource source, string value)
    {
        if (source != PasswordSource.Dpapi)
            _dpapiBlob = null;
        _loading = true;
        try
        {
            Source = source;
            Value = value;
            DecryptProblem = null;
        }
        finally { _loading = false; }
        OnPropertyChanged(nameof(HasKeptDpapiBlob));
        OnPropertyChanged(nameof(Written));
    }

    partial void OnValueChanged(string value) => Encrypt();

    partial void OnMachineScopeChanged(bool value) => Encrypt();

    partial void OnSourceChanged(PasswordSource value) => Encrypt();

    // A new blob each time the password or the scope changes (DPAPI output is never the same twice), and only then.
    private void Encrypt()
    {
        if (_loading || Source != PasswordSource.Dpapi)
            return;
        if (Value.Length > 0 && OperatingSystem.IsWindows())
        {
            _dpapiBlob = TikPassword.ProtectWithDpapi(Value, MachineScope);
            DecryptProblem = null;
        }
        else if (Value.Length > 0)
            _dpapiBlob = null;
        OnPropertyChanged(nameof(HasKeptDpapiBlob));
    }

    private static bool HasPrefix(string value) => Prefixes.Any(p => StartsWith(value, p));

    private static bool StartsWith(string value, string prefix) => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
}
