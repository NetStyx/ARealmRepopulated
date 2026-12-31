using Dalamud.Interface.ImGuiNotification;
using Dalamud.Plugin.Services;

namespace ARealmRepopulated.Core.Notifications;

public static class DalamudNotificationExtensions {
    public static void Warning(this INotificationManager notificationManager, string content, TimeSpan? duration = null)
        => notificationManager.AddNotification(new Notification { Content = content, Type = NotificationType.Warning, InitialDuration = duration ?? Notification.DefaultDuration });
}
