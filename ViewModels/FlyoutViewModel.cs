using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using AiUsageTray.Models;

namespace AiUsageTray.ViewModels;

public sealed class FlyoutViewModel : INotifyPropertyChanged
{
    private string _lastUpdatedText = "Refreshing...";
    private bool _isRefreshing;

    public ObservableCollection<ProviderUsage> Providers { get; } = [];

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        set { _lastUpdatedText = value; OnPropertyChanged(); }
    }

    public bool IsRefreshing
    {
        get => _isRefreshing;
        set { _isRefreshing = value; OnPropertyChanged(); }
    }

    public void UpdateProviders(IReadOnlyList<ProviderUsage> usages)
    {
        Providers.Clear();
        foreach (var usage in usages)
        {
            Providers.Add(usage);
        }
        LastUpdatedText = $"Updated {DateTime.Now:HH:mm:ss}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
