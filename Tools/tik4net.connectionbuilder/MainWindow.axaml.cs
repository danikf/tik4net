using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using tik4net.connectionbuilder.ViewModels;

namespace tik4net.connectionbuilder;

public sealed partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionBuilderViewModel vm && Clipboard is { } clipboard)
            await clipboard.SetTextAsync(vm.Output);
    }

    // The file picker is the window's: the view model of the password it fills is the button's data context.
    private async void OnPickFileClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: PasswordViewModel password })
            return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "The file that holds the password",
            AllowMultiple = false,
        });
        if (files.Count == 1 && files[0].TryGetLocalPath() is string path)
            password.Value = path;
    }
}
