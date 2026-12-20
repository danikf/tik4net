using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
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
}
