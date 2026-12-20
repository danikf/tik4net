using Avalonia;
using tik4net.Ssh;

namespace tik4net.connectionbuilder;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Tik4NetSsh.Register();      // so that "Test connection" can open the Ssh transport
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Also what the XAML previewer calls.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
