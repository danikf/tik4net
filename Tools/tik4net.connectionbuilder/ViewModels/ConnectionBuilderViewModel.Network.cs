using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using tik4net.connectionbuilder.Services;

namespace tik4net.connectionbuilder.ViewModels;

// The two things the form does on the network: test the string, and find routers by MNDP.
public sealed partial class ConnectionBuilderViewModel
{
    /// <summary>How long an MNDP scan listens: at 3 s a lab router that answered at 6 s was missed.</summary>
    public static readonly TimeSpan DiscoveryTime = TimeSpan.FromSeconds(6);

    private readonly IRouterProbe _probe;

    /// <summary>A test or a scan is running.</summary>
    [ObservableProperty] private bool _isBusy;

    /// <summary>What the last test said; <c>null</c> before one, and once the string has changed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTestResult), nameof(TestFailed))]
    private string? _testResult;

    /// <summary>The last test connected.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TestFailed))]
    private bool _testSucceeded;

    /// <summary>The last test ended and did not connect (not while one runs).</summary>
    public bool TestFailed => TestResult != null && !TestSucceeded && !IsBusy;

    /// <summary>What the last scan said, when it found nothing or failed.</summary>
    [ObservableProperty] private string? _discoveryStatus;

    /// <summary>The router picked from the scan; picking one fills the host and the MAC.</summary>
    [ObservableProperty] private DiscoveredRouter? _selectedRouter;

    /// <summary>There is a test result to show.</summary>
    public bool HasTestResult => TestResult != null;

    /// <summary>The routers the last scan found.</summary>
    public ObservableCollection<DiscoveredRouter> Routers { get; } = new();

    /// <summary>The scan found routers to pick from.</summary>
    public bool HasRouters => Routers.Count > 0;

    private bool CanTestConnection() => !IsBusy && Problem == null && FieldErrors == null;

    /// <summary>Opens the string, reads the router's identity and version, and closes it. Passwords given by
    /// reference (<c>env:</c>, <c>file:</c>, <c>dpapi:</c>) are read here, on this machine.</summary>
    [RelayCommand(CanExecute = nameof(CanTestConnection), IncludeCancelCommand = true)]
    private async Task TestConnectionAsync(CancellationToken ct)
    {
        IsBusy = true;
        TestResult = "Connecting…";
        TestSucceeded = false;
        string tested = ConnectionString;
        try
        {
            string result = await _probe.TestAsync(tested, ct);
            SetTestResult(tested, result, succeeded: true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            SetTestResult(tested, "Cancelled.", succeeded: false);
        }
        catch (Exception ex)
        {
            Exception inner = ex is AggregateException { InnerExceptions.Count: 1 } aggregate ? aggregate.InnerExceptions[0] : ex;
            SetTestResult(tested, $"{inner.GetType().Name}: {inner.Message}", succeeded: false);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Only while the string is still the one tested: an answer about an earlier string would mislead.
    private void SetTestResult(string tested, string result, bool succeeded)
    {
        if (tested != ConnectionString)
            return;
        TestResult = result;
        TestSucceeded = succeeded;
    }

    /// <summary>Listens for MNDP announcements on the local segment and lists the routers heard.</summary>
    [RelayCommand(CanExecute = nameof(CanDiscover))]
    private async Task DiscoverAsync(CancellationToken ct)
    {
        IsBusy = true;
        DiscoveryStatus = $"Listening for {DiscoveryTime.TotalSeconds:0} s…";
        Routers.Clear();
        try
        {
            var found = await _probe.DiscoverAsync(DiscoveryTime, ct);
            foreach (var router in found)
                Routers.Add(router);
            DiscoveryStatus = found.Count == 0
                ? "No router answered. MNDP reaches only this segment, and the router's discovery must be on for its interface."
                : null;
        }
        catch (Exception ex)
        {
            DiscoveryStatus = $"{ex.GetType().Name}: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(HasRouters));
        }
    }

    private bool CanDiscover() => !IsBusy;

    partial void OnIsBusyChanged(bool value)
    {
        DiscoverCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(TestFailed));
    }

    // The router's host and MAC both: the transport decides which of them the string carries.
    partial void OnSelectedRouterChanged(DiscoveredRouter? value)
    {
        if (value == null)
            return;
        _syncing = true;
        try
        {
            Host = value.IPv4 ?? string.Empty;
            RouterMac = value.Mac;
        }
        finally { _syncing = false; }
        Rebuild();
    }
}
