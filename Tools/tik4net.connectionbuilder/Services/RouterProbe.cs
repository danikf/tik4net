using System.Diagnostics;
using System.Globalization;
using System.Text;
using tik4net.Mndp;

namespace tik4net.connectionbuilder.Services;

/// <summary>A router MNDP found on the local segment.</summary>
public sealed record DiscoveredRouter(string Identity, string Mac, string? IPv4, string BoardName, string Version, string InterfaceName)
{
    /// <summary>One line for the list.</summary>
    public string Label => $"{Identity}  —  {IPv4 ?? "no IPv4"}  —  {Mac}  —  {BoardName}, RouterOS {Version}";

    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>What the app asks of a real network: a test connection and an MNDP scan. An interface so that the form
/// can be tested without either.</summary>
public interface IRouterProbe
{
    /// <summary>Opens <paramref name="connectionString"/>, reads the router's identity and version, and closes it.</summary>
    /// <returns>One line saying what answered.</returns>
    /// <exception cref="Exception">Whatever the open or the read raised.</exception>
    Task<string> TestAsync(string connectionString, CancellationToken ct);

    /// <summary>The routers announcing themselves on the local segment within <paramref name="timeout"/>.</summary>
    Task<IReadOnlyList<DiscoveredRouter>> DiscoverAsync(TimeSpan timeout, CancellationToken ct);
}

/// <summary>The real network, through tik4net.</summary>
public sealed class RouterProbe : IRouterProbe
{
    /// <inheritdoc />
    public async Task<string> TestAsync(string connectionString, CancellationToken ct)
    {
        var setup = TikConnectionSetup.FromConnectionString(connectionString);
        TikConnectionType transport = setup.ConnectionType
            ?? throw new InvalidOperationException("Choose a transport to test: the string names none.");
        var watch = Stopwatch.StartNew();
        using ITikConnection connection = await setup.CreateAsync(ct).ConfigureAwait(false);
        // The reads are synchronous; a cancel closes the connection under them.
        using var closeOnCancel = ct.Register(() => connection.Dispose());
        return await Task.Run(() =>
        {
            string identity = connection.CreateCommand("/system/identity/print").ExecuteScalar("name");
            ITikReSentence resource = connection.CreateCommand("/system/resource/print").ExecuteSingleRow();
            string version = resource.GetResponseFieldOrDefault("version", null) ?? "?";
            string board = resource.GetResponseFieldOrDefault("board-name", null) ?? "?";
            return string.Format(CultureInfo.InvariantCulture, "Connected over {0} to {1}: RouterOS {2}, {3} ({4:0.0} s).",
                transport, identity, version, board, watch.Elapsed.TotalSeconds);
        }, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DiscoveredRouter>> DiscoverAsync(TimeSpan timeout, CancellationToken ct)
        => Task.Run<IReadOnlyList<DiscoveredRouter>>(() => MndpHelper.Discover(timeout, Encoding.UTF8)
            .Select(d => new DiscoveredRouter(d.Identity, d.Mac, d.IPv4?.ToString(), d.BoardName, d.Version, d.InterfaceName))
            // A router announces itself from each interface, each with that interface's MAC and address: one line per
            // announcement, the repeats of one (an announcement heard more than once) dropped.
            .DistinctBy(r => (r.Mac.ToUpperInvariant(), r.IPv4))
            .OrderBy(r => r.Identity, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.IPv4, StringComparer.Ordinal)
            .ToList(), ct);
}
