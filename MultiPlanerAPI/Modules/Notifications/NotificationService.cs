using Microsoft.EntityFrameworkCore;
using MultiPlanerAPI.Data;
using MultiPlanerAPI.Infrastructure;
using MultiPlanerAPI.Models;
using MultiPlanerAPI.Modules.Realtime;
using MultiPlanerAPI.Modules.Users;
using MultiPlanerSharedModels.Contracts.Common;
using MultiPlanerSharedModels.Contracts.Notifications;
using MultiPlanerSharedModels.Contracts.Realtime;

namespace MultiPlanerAPI.Modules.Notifications;

public sealed class NotificationService(
    AppDbContext db,
    CurrentActor actor,
    IRealtimeBroadcaster realtime,
    INotificationPublisher publisher,
    IConfiguration configuration,
    TimeProvider clock)
{
    public async Task<NotificationListResponse> ListAsync(
        PageRequest pagination, bool unreadOnly, CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        var baseQuery = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        var unreadCount = await baseQuery.CountAsync(n => !n.IsRead, ct);

        var filtered = unreadOnly ? baseQuery.Where(n => !n.IsRead) : baseQuery;
        var total = await filtered.CountAsync(ct);
        if (!pagination.TryGetOffset(out var offset))
        {
            return new NotificationListResponse([], unreadCount, total);
        }

        var items = await filtered
            .OrderByDescending(n => n.CreatedAtUtc)
            .ThenByDescending(n => n.Id)
            .Skip(offset)
            .Take(pagination.PageSize)
            .Select(n => NotificationDispatcher.ToResponse(n))
            .ToListAsync(ct);

        return new NotificationListResponse(items, unreadCount, total);
    }

    public async Task MarkReadAsync(long notificationId, CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        var item = await db.Notifications
            .SingleOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct);
        if (item is null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "notification_not_found", "Notification not found.");
        }

        if (!item.IsRead)
        {
            item.IsRead = true;
            await db.SaveChangesAsync(ct);
        }

        var unread = await db.Notifications.AsNoTracking().CountAsync(n => n.UserId == userId && !n.IsRead, ct);
        await realtime.SendNotificationsReadAsync(userId, notificationId, unread, ct);
    }

    public async Task MarkAllReadAsync(CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        await db.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true), ct);

        await realtime.SendNotificationsReadAsync(userId, null, 0, ct);
    }

    public async Task DeleteAsync(long notificationId, CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        var item = await db.Notifications
            .SingleOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct);
        if (item is null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "notification_not_found", "Notification not found.");
        }

        db.Notifications.Remove(item);
        await db.SaveChangesAsync(ct);

        var unread = await db.Notifications.AsNoTracking().CountAsync(n => n.UserId == userId && !n.IsRead, ct);
        await realtime.SendNotificationsDeletedAsync(userId, notificationId, unread, ct);
    }

    public async Task DeleteAllAsync(CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        await db.Notifications
            .Where(n => n.UserId == userId)
            .ExecuteDeleteAsync(ct);

        await realtime.SendNotificationsDeletedAsync(userId, null, 0, ct);
    }

    public async Task<NotificationPreferencesResponse> GetPreferencesAsync(CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        var prefs = await db.UserNotificationPreferences.SingleOrDefaultAsync(p => p.UserId == userId, ct);
        if (prefs is null)
        {
            prefs = NotificationDispatcher.CreateDefaultPreferences(userId);
            db.UserNotificationPreferences.Add(prefs);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.Entry(prefs).State = EntityState.Detached;
                prefs = await db.UserNotificationPreferences.SingleAsync(p => p.UserId == userId, ct);
            }
        }

        return ToPrefsResponse(prefs);
    }

    public async Task<NotificationPreferencesResponse> UpdatePreferencesAsync(
        UpdateNotificationPreferencesRequest request, CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        var prefs = await db.UserNotificationPreferences.SingleOrDefaultAsync(p => p.UserId == userId, ct);
        if (prefs is null)
        {
            prefs = NotificationDispatcher.CreateDefaultPreferences(userId);
            db.UserNotificationPreferences.Add(prefs);
            await db.SaveChangesAsync(ct);
        }

        db.Entry(prefs).Property(p => p.RowVersion).OriginalValue = request.RowVersion;
        prefs.EmailEnabled = request.EmailEnabled;
        prefs.WebPushEnabled = request.WebPushEnabled;
        prefs.MobilePushEnabled = request.MobilePushEnabled;
        prefs.DesktopNotificationsEnabled = request.DesktopNotificationsEnabled;
        prefs.NotifyEvents = request.NotifyEvents;
        prefs.NotifyEventReminders = request.NotifyEventReminders;
        prefs.NotifyPolls = request.NotifyPolls;
        prefs.NotifyMembership = request.NotifyMembership;
        prefs.EventReminderMinutesBefore = request.EventReminderMinutesBefore;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ApiException(StatusCodes.Status409Conflict, "concurrency_conflict",
                "Notification preferences were updated by another session. Reload and try again.");
        }

        await realtime.NotifyUserSyncedAsync(userId, RealtimeUserSyncAreas.Preferences, ct);
        return ToPrefsResponse(prefs);
    }

    public async Task RegisterPushSubscriptionAsync(RegisterPushSubscriptionRequest request, CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        var endpoint = request.EndpointOrToken.Trim();
        if (request.Platform == PushPlatform.WebPush &&
            (string.IsNullOrWhiteSpace(request.P256dh) || string.IsNullOrWhiteSpace(request.Auth)))
        {
            throw ApiException.Validation("p256dh", "Web Push subscriptions require both p256dh and auth keys.");
        }

        var existing = await db.PushSubscriptions
            .Where(s => s.UserId == userId && s.Platform == request.Platform)
            .ToListAsync(ct);

        var match = existing.FirstOrDefault(s =>
            string.Equals(s.EndpointOrToken, endpoint, StringComparison.Ordinal));

        var now = clock.GetUtcNow();
        if (match is not null)
        {
            match.P256dh = request.P256dh?.Trim();
            match.Auth = request.Auth?.Trim();
            match.DeviceName = request.DeviceName?.Trim();
            match.LastUsedAtUtc = now;
        }
        else
        {
            db.PushSubscriptions.Add(new PushSubscription
            {
                UserId = userId,
                Platform = request.Platform,
                EndpointOrToken = endpoint,
                P256dh = request.P256dh?.Trim(),
                Auth = request.Auth?.Trim(),
                DeviceName = request.DeviceName?.Trim(),
                LastUsedAtUtc = now
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task UnregisterPushSubscriptionAsync(UnregisterPushSubscriptionRequest request, CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        var endpoint = request.EndpointOrToken.Trim();
        var matches = await db.PushSubscriptions
            .Where(s => s.UserId == userId && s.Platform == request.Platform && s.EndpointOrToken == endpoint)
            .ToListAsync(ct);

        if (matches.Count > 0)
        {
            db.PushSubscriptions.RemoveRange(matches);
            await db.SaveChangesAsync(ct);
        }
    }

    public VapidPublicKeyResponse GetVapidPublicKey()
    {
        var publicKey = configuration["Push:Vapid:PublicKey"] ?? string.Empty;
        var enabled = !string.IsNullOrWhiteSpace(publicKey) &&
                      !string.IsNullOrWhiteSpace(configuration["Push:Vapid:PrivateKey"]) &&
                      !string.IsNullOrWhiteSpace(configuration["Push:Vapid:Subject"]);
        return new VapidPublicKeyResponse(enabled ? publicKey : string.Empty, enabled);
    }

    public async Task SendTestNotificationAsync(CancellationToken ct)
    {
        var userId = actor.RequireUserId();
        await publisher.PublishToUserAsync(new DirectNotificationRequest(
            userId,
            NotificationCategory.Event,
            "Test notification",
            "MultiPlaner notifications are configured and working on this account.",
            ActionUrl: "/dashboard",
            BypassCategoryCheck: true), ct);
    }

    private static NotificationPreferencesResponse ToPrefsResponse(UserNotificationPreference p) => new(
        p.EmailEnabled,
        p.WebPushEnabled,
        p.MobilePushEnabled,
        p.DesktopNotificationsEnabled,
        p.NotifyEvents,
        p.NotifyEventReminders,
        p.NotifyPolls,
        p.NotifyMembership,
        p.EventReminderMinutesBefore,
        p.RowVersion);
}
