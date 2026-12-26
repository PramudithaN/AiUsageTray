using System.Security;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace AiUsageTray.Services;

public sealed class WindowsNotificationService : INotificationService
{
    private const string AppUserModelId = "Pramuditha.AiUsageTray";

    public void ShowAlert(string title, string body) => ShowToast(title, body);

    public static void ShowToast(string title, string body)
    {
        try
        {
            string xml = $"""
                <toast>
                  <visual>
                    <binding template="ToastGeneric">
                      <text>{SecurityElement.Escape(title)}</text>
                      <text>{SecurityElement.Escape(body)}</text>
                    </binding>
                  </visual>
                </toast>
                """;
            var doc = new XmlDocument();
            doc.LoadXml(xml);
            var toast = new ToastNotification(doc);
            ToastNotificationManager.CreateToastNotifier(AppUserModelId).Show(toast);
        }
        catch
        {
            // Ignore toast failures when notifications are disabled or AUMI is unavailable
        }
    }
}
