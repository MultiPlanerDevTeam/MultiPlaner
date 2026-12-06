using MultiPlanerSharedModels.Contracts.Notifications;
using MultiPlanerSharedModels.Contracts.Realtime;

namespace MultiPlanerSharedUI.Services;

public sealed class NotificationClientService : IDisposable
{
    private readonly ApiClient _api;
    private readonly RealtimeService _realtime;
    private readonly IDeviceNotificationService _device;

    public int UnreadCount { get; private set; }
    public IReadOnlyList<NotificationResponse> RecentItems => _recentItems;
    private readonly List<NotificationResponse> _recentItems = [];
    private NotificationPreferencesResponse? _cachedPreferences;

    public event Action? OnStateChanged;

    public NotificationClientService(
        ApiClient api,
        RealtimeService realtime,
        IDeviceNotificationService device)
    {
        _api = api;
        _realtime = realtime;
        _device = device;

        _realtime.OnNotificationReceived += HandleNotificationReceived;
        _realtime.OnNotificationsRead += HandleNotificationsRead;
        _realtime.OnNotificationsDeleted += HandleNotificationsDeleted;
        _realtime.OnUserSynced += HandleUserSynced;
    }

    public async Task RefreshAsync(int page = 1, int pageSize = 20, bool unreadOnly = false, CancellationToken ct = default)
    {
        var response = await _api.GetAsync<NotificationListResponse>(
            $"api/me/notifications?page={page}&pageSize={pageSize}&unreadOnly={unreadOnly}", ct);
        if (response is null) return;

        UnreadCount = response.UnreadCount;
        if (page == 1 && !unreadOnly)
        {
            _recentItems.Clear();
            _recentItems.AddRange(response.Items);
        }

        OnStateChanged?.Invoke();
    }

    public async Task<NotificationListResponse?> ListAsync(int page = 1, int pageSize = 20, bool unreadOnly = false, CancellationToken ct = default)
    {
        return await _api.GetAsync<NotificationListResponse>(
            $"api/me/notifications?page={page}&pageSize={pageSize}&unreadOnly={unreadOnly}", ct);
    }

    public async Task MarkReadAsync(long id)
    {
        using var res = await _api.PostAsync($"api/me/notifications/{id}/read");
        await ApiClient.EnsureSuccessAsync(res);

        var idx = _recentItems.FindIndex(n => n.Id == id);
        if (idx >= 0 && !_recentItems[idx].IsRead)
        {
            _recentItems[idx] = _recentItems[idx] with { IsRead = true };
            UnreadCount = Math.Max(0, UnreadCount - 1);
            OnStateChanged?.Invoke();
        }
    }

    public async Task MarkAllReadAsync()
    {
        using var res = await _api.PostAsync("api/me/notifications/read-all");
        await ApiClient.EnsureSuccessAsync(res);

        for (var i = 0; i < _recentItems.Count; i++)
        {
            if (!_recentItems[i].IsRead)
            {
                _recentItems[i] = _recentItems[i] with { IsRead = true };
            }
        }

        UnreadCount = 0;
        OnStateChanged?.Invoke();
    }

    public async Task DeleteAsync(long id)
    {
        using var res = await _api.SendAsync(HttpMethod.Delete, $"api/me/notifications/{id}");
        await ApiClient.EnsureSuccessAsync(res);

        var idx = _recentItems.FindIndex(n => n.Id == id);
        if (idx >= 0)
        {
            if (!_recentItems[idx].IsRead)
            {
                UnreadCount = Math.Max(0, UnreadCount - 1);
            }

            _recentItems.RemoveAt(idx);
            OnStateChanged?.Invoke();
        }
    }

    public async Task DeleteAllAsync()
    {
        using var res = await _api.SendAsync(HttpMethod.Delete, "api/me/notifications");
        await ApiClient.EnsureSuccessAsync(res);

        _recentItems.Clear();
        UnreadCount = 0;
        OnStateChanged?.Invoke();
    }

    public async Task<NotificationPreferencesResponse?> GetPreferencesAsync(CancellationToken ct = default)
    {
        var prefs = await _api.GetAsync<NotificationPreferencesResponse>("api/me/notifications/preferences", ct);
        _cachedPreferences = prefs;
        return prefs;
    }

    public async Task<NotificationPreferencesResponse?> UpdatePreferencesAsync(UpdateNotificationPreferencesRequest request)
    {
        using var res = await _api.SendAsync(HttpMethod.Put, "api/me/notifications/preferences", request);
        await ApiClient.EnsureSuccessAsync(res);
        var updated = await System.Net.Http.Json.HttpContentJsonExtensions
            .ReadFromJsonAsync<NotificationPreferencesResponse>(res.Content);
        _cachedPreferences = updated;
        return updated;
    }

    public async Task<VapidPublicKeyResponse?> GetVapidPublicKeyAsync(CancellationToken ct = default)
    {
        return await _api.GetAsync<VapidPublicKeyResponse>("api/me/notifications/vapid-public-key", ct);
    }

    public async Task<bool> EnableDevicePushAsync(CancellationToken ct = default)
    {
        if (!await _device.IsSupportedAsync())
        {
            return false;
        }

        string? vapidKey = null;
        if (_device.SupportedPushPlatform == PushPlatform.WebPush)
        {
            var vapid = await GetVapidPublicKeyAsync(ct);
            if (vapid is not { Enabled: true } || string.IsNullOrWhiteSpace(vapid.PublicKey))
            {
                return false;
            }

            vapidKey = vapid.PublicKey;
        }

        var subscription = await _device.RequestPermissionAndSubscribeAsync(vapidKey, ct);
        if (subscription is null)
        {
            return false;
        }

        using var res = await _api.PostAsync("api/me/notifications/subscriptions", subscription);
        await ApiClient.EnsureSuccessAsync(res);
        return true;
    }

    public async Task DisableDevicePushAsync(CancellationToken ct = default)
    {
        var unsub = await _device.UnsubscribeAsync(ct);
        if (unsub is null) return;

        using var res = await _api.SendAsync(HttpMethod.Delete, "api/me/notifications/subscriptions", unsub);
        await ApiClient.EnsureSuccessAsync(res);
    }

    public async Task SendTestNotificationAsync()
    {
        using var res = await _api.PostAsync("api/me/notifications/test");
        await ApiClient.EnsureSuccessAsync(res);
    }

    public void Clear()
    {
        UnreadCount = 0;
        _recentItems.Clear();
        _cachedPreferences = null;
        OnStateChanged?.Invoke();
    }

    private void HandleNotificationReceived(NotificationReceivedEvent ev)
    {
        UnreadCount = ev.UnreadCount;
        _recentItems.RemoveAll(n => n.Id == ev.Notification.Id);
        _recentItems.Insert(0, ev.Notification);
        if (_recentItems.Count > 50)
        {
            _recentItems.RemoveAt(_recentItems.Count - 1);
        }

        OnStateChanged?.Invoke();

        if (_device.UsesLocalToastOnRealtime && (_cachedPreferences?.DesktopNotificationsEnabled ?? true))
        {
            _ = _device.ShowLocalNotificationAsync(ev.Notification.Title, ev.Notification.Body, ev.Notification.ActionUrl);
        }
    }

    private void HandleNotificationsRead(NotificationsReadEvent ev)
    {
        UnreadCount = ev.UnreadCount;
        if (ev.NotificationId is null)
        {
            for (var i = 0; i < _recentItems.Count; i++)
            {
                _recentItems[i] = _recentItems[i] with { IsRead = true };
            }
        }
        else
        {
            var idx = _recentItems.FindIndex(n => n.Id == ev.NotificationId.Value);
            if (idx >= 0)
            {
                _recentItems[idx] = _recentItems[idx] with { IsRead = true };
            }
        }

        OnStateChanged?.Invoke();
    }

    private void HandleNotificationsDeleted(NotificationsDeletedEvent ev)
    {
        UnreadCount = ev.UnreadCount;
        if (ev.NotificationId is null)
        {
            _recentItems.Clear();
        }
        else
        {
            _recentItems.RemoveAll(n => n.Id == ev.NotificationId.Value);
        }

        OnStateChanged?.Invoke();
    }

    private void HandleUserSynced(UserSyncEvent ev)
    {
        if (ev.Area == RealtimeUserSyncAreas.Preferences)
        {
            _ = GetPreferencesAsync();
        }
    }

    public void Dispose()
    {
        _realtime.OnNotificationReceived -= HandleNotificationReceived;
        _realtime.OnNotificationsRead -= HandleNotificationsRead;
        _realtime.OnNotificationsDeleted -= HandleNotificationsDeleted;
        _realtime.OnUserSynced -= HandleUserSynced;
    }
}
