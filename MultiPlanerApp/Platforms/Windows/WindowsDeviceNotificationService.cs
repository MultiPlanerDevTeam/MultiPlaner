using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using MultiPlanerSharedModels.Contracts.Notifications;
using MultiPlanerSharedUI.Services;

namespace MultiPlanerApp.Platforms.Windows;

/// <summary>
/// Native Windows Action Center Toast notifications for unpackaged WinUI 3 MAUI apps (WindowsPackageType=None).
/// Triggered via SignalR while the app is running (including minimized).
/// </summary>
public sealed class WindowsDeviceNotificationService : IDeviceNotificationService
{
    private bool _registered;

    public PushPlatform? SupportedPushPlatform => null;
    public bool UsesLocalToastOnRealtime => true;

    public Task<bool> IsSupportedAsync() => Task.FromResult(AppNotificationManager.IsSupported());

    public Task<string> GetPermissionStatusAsync() =>
        Task.FromResult(AppNotificationManager.IsSupported() ? "granted" : "unsupported");

    public Task<RegisterPushSubscriptionRequest?> RequestPermissionAndSubscribeAsync(
        string? vapidPublicKey, CancellationToken ct = default)
    {
        EnsureRegistered();
        return Task.FromResult<RegisterPushSubscriptionRequest?>(null);
    }

    public Task<UnregisterPushSubscriptionRequest?> UnsubscribeAsync(CancellationToken ct = default) =>
        Task.FromResult<UnregisterPushSubscriptionRequest?>(null);

    public Task ShowLocalNotificationAsync(string title, string body, string? actionUrl = null)
    {
        if (!AppNotificationManager.IsSupported())
        {
            return Task.CompletedTask;
        }

        try
        {
            EnsureRegistered();
            var builder = new AppNotificationBuilder()
                .AddText(title)
                .AddText(body);

            if (!string.IsNullOrWhiteSpace(actionUrl))
            {
                builder.AddArgument("actionUrl", actionUrl);
            }

            AppNotificationManager.Default.Show(builder.BuildNotification());
        }
        catch
        {
            // Ignore toast errors when OS notifications are muted/unavailable.
        }

        return Task.CompletedTask;
    }

    private void EnsureRegistered()
    {
        if (_registered) return;
        AppNotificationManager.Default.Register();
        _registered = true;
    }
}
