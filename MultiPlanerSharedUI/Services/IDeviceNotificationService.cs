using MultiPlanerSharedModels.Contracts.Notifications;

namespace MultiPlanerSharedUI.Services;

public interface IDeviceNotificationService
{
    PushPlatform? SupportedPushPlatform { get; }
    bool UsesLocalToastOnRealtime { get; }
    Task<bool> IsSupportedAsync();
    Task<string> GetPermissionStatusAsync();
    Task<RegisterPushSubscriptionRequest?> RequestPermissionAndSubscribeAsync(string? vapidPublicKey, CancellationToken ct = default);
    Task<UnregisterPushSubscriptionRequest?> UnsubscribeAsync(CancellationToken ct = default);
    Task ShowLocalNotificationAsync(string title, string body, string? actionUrl = null);
}
