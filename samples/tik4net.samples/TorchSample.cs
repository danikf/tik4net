using tik4net.Objects;
using tik4net.Objects.Tool;

namespace tik4net.Samples;

/// <summary>
/// Live traffic monitor over <c>/tool/torch</c> — a read that never ends on its own.
/// </summary>
/// <remarks>
/// The descendant of the old <c>tik4net.torch</c> demo, and the shape worth studying: rows arrive on a
/// background thread through a callback, the caller ends the read by cancelling its token, and the returned
/// task ends once the read has stopped. Anything that streams — torch, sniffer, scan, a <c>listen</c> monitor —
/// works this way.
/// </remarks>
public static class TorchSample
{
    /// <summary>Streams torch rows until a key is pressed.</summary>
    public static async Task RunAsync(SampleOptions options)
    {
        using ITikConnection connection = options.Open();

        // Not every transport can stream: the binary API can, and a terminal cannot. Asking first turns
        // an obscure mid-read failure into a sentence that says what to do about it.
        if (!connection.Supports(TikConnectionCapability.Streaming))
        {
            Console.Error.WriteLine(
                $"{options.Transport} cannot stream — try --transport Api or WinboxNative.");
            return;
        }

        Console.WriteLine($"Torching {options.InterfaceName} on {options.Host}. Press [ENTER] to stop.");
        Console.WriteLine();

        using var stop = new CancellationTokenSource();
        var torch = connection.LoadWithCallbackAsync<ToolTorch>(
            OnRow,
            stop.Token,
            connection.CreateParameter("interface", options.InterfaceName),
            connection.CreateParameter("port", "any"),
            connection.CreateParameter("src-address", "0.0.0.0/0"),
            connection.CreateParameter("dst-address", "0.0.0.0/0"));

        Console.ReadLine();
        stop.Cancel();
        try
        {
            await torch;
        }
        catch (OperationCanceledException)
        {
            // the read we stopped ourselves
        }
        catch (TikCommandException ex)
        {
            Console.Error.WriteLine(ex.ToString());   // the router refused it, or the connection was lost
        }
    }

    private static void OnRow(ToolTorch row)
        => Console.WriteLine("{0}{1} -> {2} ({3}/{4})",
            (row.IpProtocol.Value ?? "").PadRight(8),
            Address(row.SrcAddress.Value, row.SrcPort.Value),
            Address(row.DstAddress.Value, row.DstPort.Value),
            row.Tx, row.Rx);

    // A port the router knows comes with its name, "8291 (winbox)" (TikServicePort); the number alone is printed here.
    private static string Address(string? ip, TikServicePort? port) => $"{ip}:{port?.Number}".PadRight(21);
}
