using Microsoft.Toolkit.Uwp.Notifications;

namespace AiUsageTray.Services;

public sealed class WindowsNotificationService : INotificationService
{
    public void ShowAlert(string title, string body)
    {
        new ToastContentBuilder()
            .AddText(title)
            .AddText(body)
            .Show();
    }
}
