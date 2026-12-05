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
        var active = usages.Where(u => u.Status != ProviderStatus.NotConfigured || !string.IsNullOrWhiteSpace(u.SetupHint)).ToList();
        foreach (var usage in active)
        {
            usage.ShowRemaining = showRemaining;
        }

        if (Providers.Count == active.Count)
        {
            for (int i = 0; i < active.Count; i++)
            {
                Providers[i] = active[i];
            }
        }
        else
        {
            Providers.Clear();
            foreach (var usage in active)
            {
                Providers.Add(usage);
            }
        }

        HasNoProviders = Providers.Count == 0;
        LastUpdatedText = $"Updated {DateTime.Now:HH:mm}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
