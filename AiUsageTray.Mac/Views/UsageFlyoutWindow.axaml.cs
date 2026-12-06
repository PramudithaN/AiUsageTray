using AiUsageTray.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AiUsageTray.Mac.Views;

public partial class UsageFlyoutWindow : Window
{
    public event Action? RefreshRequested;
    public event Action? SettingsRequested;

    public UsageFlyoutWindow(FlyoutViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Deactivated += (_, _) => Hide();
    }

    private void RefreshButton_Click(object? sender, RoutedEventArgs e) =>
        RefreshRequested?.Invoke();

    private void SettingsButton_Click(object? sender, RoutedEventArgs e)
    {
        Hide();
        SettingsRequested?.Invoke();
    }
}
