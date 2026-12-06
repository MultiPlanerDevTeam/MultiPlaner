using Android;
using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;
using Firebase;
using Firebase.Messaging;
using Android.Gms.Extensions;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;
using MultiPlanerSharedModels.Contracts.Notifications;
using MultiPlanerSharedUI.Services;

namespace MultiPlanerApp.Platforms.Android;

public sealed class AndroidDeviceNotificationService : IDeviceNotificationService
{
    public const string ChannelId = "multiplaner_default";
    private const string ChannelName = "MultiPlaner Notifications";
    private static int _nextNotificationId = 1000;
    private static string? _lastToken;

    public PushPlatform? SupportedPushPlatform => PushPlatform.AndroidFcm;

    // If FCM is not configured (no google-services.json yet), display local Android notifications on SignalR events.
    public bool UsesLocalToastOnRealtime => !IsFirebaseInitialized();

    public AndroidDeviceNotificationService()
    {
        EnsureNotificationChannel(global::Android.App.Application.Context);
    }

    public Task<bool> IsSupportedAsync() => Task.FromResult(true);

    public async Task<string> GetPermissionStatusAsync()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu)
        {
            return "granted";
        }

        var status = await Permissions.CheckStatusAsync<PostNotificationsPermission>();
        return status switch
        {
            PermissionStatus.Granted => "granted",
            PermissionStatus.Denied => "denied",
            _ => "default"
        };
    }

    public async Task<RegisterPushSubscriptionRequest?> RequestPermissionAndSubscribeAsync(
        string? vapidPublicKey, CancellationToken ct = default)
    {
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
        {
            var status = await Permissions.RequestAsync<PostNotificationsPermission>();
            if (status != PermissionStatus.Granted)
            {
                return null;
            }
        }

        var token = await TryGetFcmTokenAsync();
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        _lastToken = token;
        return new RegisterPushSubscriptionRequest
        {
            Platform = PushPlatform.AndroidFcm,
            EndpointOrToken = token,
            DeviceName = $"{DeviceInfo.Manufacturer} {DeviceInfo.Model}".Trim()
        };
    }

    public async Task<UnregisterPushSubscriptionRequest?> UnsubscribeAsync(CancellationToken ct = default)
    {
        var token = _lastToken ?? await TryGetFcmTokenAsync();
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        _lastToken = null;
        return new UnregisterPushSubscriptionRequest
        {
            Platform = PushPlatform.AndroidFcm,
            EndpointOrToken = token
        };
    }

    public Task ShowLocalNotificationAsync(string title, string body, string? actionUrl = null)
    {
        ShowAndroidNotification(global::Android.App.Application.Context, title, body, actionUrl);
        return Task.CompletedTask;
    }

    internal static void UpdateCachedToken(string token) => _lastToken = token;

    internal static void EnsureNotificationChannel(Context context)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O)
        {
            return;
        }

        var manager = context.GetSystemService(Context.NotificationService) as NotificationManager;
        if (manager is null || manager.GetNotificationChannel(ChannelId) is not null)
        {
            return;
        }

        var channel = new NotificationChannel(ChannelId, ChannelName, NotificationImportance.High)
        {
            Description = "Events, reminders, polls, and room updates from MultiPlaner"
        };
        manager.CreateNotificationChannel(channel);
    }

    internal static void ShowAndroidNotification(Context context, string title, string body, string? actionUrl)
    {
        EnsureNotificationChannel(context);

        var intent = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? string.Empty);
        if (intent is not null)
        {
            intent.AddFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop);
            if (!string.IsNullOrWhiteSpace(actionUrl))
            {
                intent.PutExtra("actionUrl", actionUrl);
            }
        }

        var pendingFlags = PendingIntentFlags.UpdateCurrent |
                           (Build.VERSION.SdkInt >= BuildVersionCodes.M ? PendingIntentFlags.Immutable : 0);
        var pendingIntent = intent is not null
            ? PendingIntent.GetActivity(context, 0, intent, pendingFlags)
            : null;

        var builder = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(global::Android.Resource.Drawable.IcDialogInfo)
            .SetContentTitle(title)
            .SetContentText(body)
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(body))
            .SetPriority(NotificationCompat.PriorityHigh)
            .SetAutoCancel(true);

        if (pendingIntent is not null)
        {
            builder.SetContentIntent(pendingIntent);
        }

        var id = Interlocked.Increment(ref _nextNotificationId);
        NotificationManagerCompat.From(context).Notify(id, builder.Build());
    }

    private static bool IsFirebaseInitialized()
    {
        try
        {
            return FirebaseApp.GetApps(global::Android.App.Application.Context).Count > 0;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<string?> TryGetFcmTokenAsync()
    {
        if (!IsFirebaseInitialized())
        {
            return null;
        }

        try
        {
            var tokenObj = await FirebaseMessaging.Instance.GetToken();
            return tokenObj?.ToString();
        }
        catch
        {
            return null;
        }
    }

    private sealed class PostNotificationsPermission : Permissions.BasePlatformPermission
    {
        public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
            Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
                ? [(Manifest.Permission.PostNotifications, true)]
                : [];
    }
}
