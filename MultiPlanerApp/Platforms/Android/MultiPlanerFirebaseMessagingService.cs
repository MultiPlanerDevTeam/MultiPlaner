using Android.App;
using Firebase.Messaging;

namespace MultiPlanerApp.Platforms.Android;

[Service(Exported = false)]
[IntentFilter(["com.google.firebase.MESSAGING_EVENT"])]
public sealed class MultiPlanerFirebaseMessagingService : FirebaseMessagingService
{
    public override void OnNewToken(string token)
    {
        base.OnNewToken(token);
        AndroidDeviceNotificationService.UpdateCachedToken(token);
    }

    public override void OnMessageReceived(RemoteMessage message)
    {
        base.OnMessageReceived(message);

        var notification = message.GetNotification();
        var title = notification?.Title ?? "MultiPlaner";
        var body = notification?.Body ?? "You have a new notification.";
        message.Data.TryGetValue("actionUrl", out var actionUrl);

        AndroidDeviceNotificationService.ShowAndroidNotification(ApplicationContext!, title, body, actionUrl);
    }
}
