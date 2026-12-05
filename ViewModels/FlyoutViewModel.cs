using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using AiUsageTray.Models;

namespace AiUsageTray.ViewModels;

public sealed class FlyoutViewModel : INotifyPropertyChanged
{
    private string _lastUpdatedText = "Refreshing...";
    private bool _isRefreshing;
    private bool _hasNoProviders;

    public ObservableCollection<ProviderUsage> Providers { get; } = [];

    public bool HasNoProviders
    {
        get => _hasNoProviders;
        private set { _hasNoProviders = value; OnPropertyChanged(); }
    }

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

    public void UpdateProviders(IReadOnlyList<ProviderUsage> usages, bool showRemaining = false)
    {
        Providers.Clear();
        foreach (var usage in usages.Where(u => u.Status != ProviderStatus.NotConfigured))
        {
            usage.ShowRemaining = showRemaining;
            Providers.Add(usage);
        }
        HasNoProviders = Providers.Count == 0;
        LastUpdatedText = $"Updated {DateTime.Now:HH:mm:ss}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
