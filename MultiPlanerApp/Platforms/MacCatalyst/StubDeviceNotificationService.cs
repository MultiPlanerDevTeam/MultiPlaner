using MultiPlanerSharedModels.Contracts.Notifications;
using MultiPlanerSharedUI.Services;

namespace MultiPlanerApp.Platforms.MacCatalyst;

public sealed class StubDeviceNotificationService : IDeviceNotificationService
{
    public PushPlatform? SupportedPushPlatform => null;
    public bool UsesLocalToastOnRealtime => false;
    public Task<bool> IsSupportedAsync() => Task.FromResult(false);
    public Task<string> GetPermissionStatusAsync() => Task.FromResult("unsupported");
    public Task<RegisterPushSubscriptionRequest?> RequestPermissionAndSubscribeAsync(string? vapidPublicKey, CancellationToken ct = default) =>
        Task.FromResult<RegisterPushSubscriptionRequest?>(null);
    public Task<UnregisterPushSubscriptionRequest?> UnsubscribeAsync(CancellationToken ct = default) =>
        Task.FromResult<UnregisterPushSubscriptionRequest?>(null);
    public Task ShowLocalNotificationAsync(string title, string body, string? actionUrl = null) => Task.CompletedTask;
}
