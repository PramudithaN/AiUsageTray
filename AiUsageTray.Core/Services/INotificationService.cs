namespace AiUsageTray.Services;

public interface INotificationService
{
    void ShowAlert(string title, string body);
}

public sealed class NullNotificationService : INotificationService
{
    public static readonly NullNotificationService Instance = new();
    public void ShowAlert(string title, string body) { }
}
