using CommunityToolkit.Mvvm.ComponentModel;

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

    /// <summary>The sources this platform offers: DPAPI only on Windows.</summary>
    public static IReadOnlyList<PasswordSource> AvailableSources { get; } = OperatingSystem.IsWindows()
        ? new[] { PasswordSource.Text, PasswordSource.Environment, PasswordSource.File, PasswordSource.Dpapi }
        : new[] { PasswordSource.Text, PasswordSource.Environment, PasswordSource.File };

    /// <summary>Where the password is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSecret), nameof(IsDpapi), nameof(ValueLabel), nameof(Written))]
    private PasswordSource _source;

    /// <summary>The password (<see cref="PasswordSource.Text"/>, <see cref="PasswordSource.Dpapi"/>), the variable's
    /// name or the file's path.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Written))]
    private string _value = string.Empty;

    /// <summary>DPAPI for the whole machine rather than this account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Written))]
    private bool _machineScope;

    /// <summary>The value is a password, so the field hides it.</summary>
    public bool IsSecret => Source is PasswordSource.Text or PasswordSource.Dpapi;

    /// <summary>DPAPI is chosen: the scope choice and its warning show.</summary>
    public bool IsDpapi => Source == PasswordSource.Dpapi;

    /// <summary>What the value field asks for.</summary>
    public string ValueLabel => Source switch
    {
        PasswordSource.Environment => "Variable name",
        PasswordSource.File => "File path",
        PasswordSource.Dpapi => "Password (encrypted as you type)",
        _ => "Password",
    };

    /// <summary>A dpapi: value was read from a string: it is kept until a password is typed.</summary>
    public bool HasKeptDpapiBlob => Source == PasswordSource.Dpapi && Value.Length == 0 && _dpapiBlob != null;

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

    private void SetFields(PasswordSource source, string value)
    {
        if (source != PasswordSource.Dpapi)
            _dpapiBlob = null;
        _loading = true;
        try
        {
            Source = source;
            Value = value;
        }
        finally { _loading = false; }
        OnPropertyChanged(nameof(HasKeptDpapiBlob));
        OnPropertyChanged(nameof(Written));
    }

    private bool _loading;

    partial void OnValueChanged(string value) => Encrypt();

    partial void OnMachineScopeChanged(bool value) => Encrypt();

    partial void OnSourceChanged(PasswordSource value) => Encrypt();

    // A new blob each time the password or the scope changes (DPAPI output is never the same twice), and only then.
    private void Encrypt()
    {
        if (_loading || Source != PasswordSource.Dpapi)
            return;
        if (Value.Length > 0 && OperatingSystem.IsWindows())
            _dpapiBlob = TikPassword.ProtectWithDpapi(Value, MachineScope);
        else if (Value.Length > 0)
            _dpapiBlob = null;
        OnPropertyChanged(nameof(HasKeptDpapiBlob));
    }

    private static bool HasPrefix(string value) => Prefixes.Any(p => StartsWith(value, p));

    private static bool StartsWith(string value, string prefix) => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
}
