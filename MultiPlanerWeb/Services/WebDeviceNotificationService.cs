using Microsoft.JSInterop;
using MultiPlanerSharedModels.Contracts.Notifications;
using MultiPlanerSharedUI.Services;

namespace MultiPlanerWeb.Services;

public sealed class WebDeviceNotificationService(IJSRuntime js) : IDeviceNotificationService, IAsyncDisposable
{
    private IJSObjectReference? _module;

    public PushPlatform? SupportedPushPlatform => PushPlatform.WebPush;
    // Web Push Service Worker already displays OS notifications; avoid duplicate popups on SignalR.
    public bool UsesLocalToastOnRealtime => false;

    private async ValueTask<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "/js/notifications.js");

    public async Task<bool> IsSupportedAsync()
    {
        try
        {
            var mod = await ModuleAsync();
            return await mod.InvokeAsync<bool>("isSupported");
        }
        catch
        {
            return false;
        }
    }

    public async Task<string> GetPermissionStatusAsync()
    {
        try
        {
            var mod = await ModuleAsync();
            return await mod.InvokeAsync<string>("getPermission");
        }
        catch
        {
            return "unsupported";
        }
    }

    public async Task<RegisterPushSubscriptionRequest?> RequestPermissionAndSubscribeAsync(
        string? vapidPublicKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(vapidPublicKey))
        {
            return null;
        }

        var mod = await ModuleAsync();
        var sub = await mod.InvokeAsync<JsPushSubscription?>("subscribe", ct, vapidPublicKey);
        if (sub is null || string.IsNullOrWhiteSpace(sub.Endpoint))
        {
            return null;
        }

        return new RegisterPushSubscriptionRequest
        {
            Platform = PushPlatform.WebPush,
            EndpointOrToken = sub.Endpoint,
            P256dh = sub.P256dh,
            Auth = sub.Auth,
            DeviceName = sub.DeviceName
        };
    }

    public async Task<UnregisterPushSubscriptionRequest?> UnsubscribeAsync(CancellationToken ct = default)
    {
        var mod = await ModuleAsync();
        var endpoint = await mod.InvokeAsync<string?>("unsubscribe", ct);
        return string.IsNullOrWhiteSpace(endpoint)
            ? null
            : new UnregisterPushSubscriptionRequest
            {
                Platform = PushPlatform.WebPush,
                EndpointOrToken = endpoint
            };
    }

    public async Task ShowLocalNotificationAsync(string title, string body, string? actionUrl = null)
    {
        try
        {
            var mod = await ModuleAsync();
            await mod.InvokeVoidAsync("showLocal", title, body, actionUrl);
        }
        catch
        {
            // Ignore browser permission or disposal errors.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.DisposeAsync();
            }
            catch
            {
                // Ignore JS runtime disposal errors.
            }
        }
    }

    private sealed record JsPushSubscription(string Endpoint, string P256dh, string Auth, string? DeviceName);
}
