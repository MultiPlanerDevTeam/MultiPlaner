using Microsoft.EntityFrameworkCore;
using MultiPlanerAPI.Data;
using MultiPlanerAPI.Infrastructure;
using MultiPlanerAPI.Models;
using MultiPlanerAPI.Modules.Realtime;
using MultiPlanerSharedModels.Contracts.Notifications;

namespace MultiPlanerAPI.Modules.Notifications;

public sealed record RoomNotificationRequest(
    int RoomId,
    NotificationCategory Category,
    string Title,
    string Body,
    int? EntityId = null,
    string? ActionUrl = null,
    int? ExcludeUserId = null,
    string? RoomName = null);

public sealed record DirectNotificationRequest(
    int UserId,
    NotificationCategory Category,
    string Title,
    string Body,
    int? RoomId = null,
    int? EntityId = null,
    string? ActionUrl = null,
    string? RoomName = null,
    bool BypassCategoryCheck = false);

public interface INotificationPublisher
{
    Task PublishToRoomAsync(RoomNotificationRequest request, CancellationToken ct = default);
    Task PublishToUserAsync(DirectNotificationRequest request, CancellationToken ct = default);
    Task PublishToUsersAsync(IReadOnlyList<int> userIds, DirectNotificationRequest template, CancellationToken ct = default);
}

public sealed class NotificationDispatcher(
    AppDbContext db,
    IEmailSender emailSender,
    IEnumerable<IPushChannel> pushChannels,
    IRealtimeBroadcaster realtime,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<NotificationDispatcher> logger) : INotificationPublisher
{
    private readonly Dictionary<PushPlatform, IPushChannel> _channels =
        pushChannels.ToDictionary(c => c.Platform);

    public async Task PublishToRoomAsync(RoomNotificationRequest request, CancellationToken ct = default)
    {
        var recipientIds = await db.RoomMembers.AsNoTracking()
            .Where(m => m.RoomId == request.RoomId &&
                        m.LeftAtUtc == null &&
                        !m.NotificationsMuted &&
                        m.UserId != null &&
                        (request.ExcludeUserId == null || m.UserId != request.ExcludeUserId))
            .Select(m => m.UserId!.Value)
            .Distinct()
            .ToListAsync(ct);

        if (recipientIds.Count == 0)
        {
            return;
        }

        var roomName = request.RoomName ?? await db.Rooms.AsNoTracking()
            .Where(r => r.Id == request.RoomId)
            .Select(r => r.Name)
            .SingleOrDefaultAsync(ct);

        await DeliverToUsersAsync(
            recipientIds,
            request.Category,
            request.Title,
            request.Body,
            request.RoomId,
            request.EntityId,
            request.ActionUrl ?? $"/calendar/{request.RoomId}",
            roomName,
            bypassCategoryCheck: false,
            ct);
    }

    public Task PublishToUserAsync(DirectNotificationRequest request, CancellationToken ct = default) =>
        PublishToUsersAsync([request.UserId], request, ct);

    public Task PublishToUsersAsync(
        IReadOnlyList<int> userIds, DirectNotificationRequest template, CancellationToken ct = default) =>
        userIds.Count == 0
            ? Task.CompletedTask
            : DeliverToUsersAsync(
                userIds,
                template.Category,
                template.Title,
                template.Body,
                template.RoomId,
                template.EntityId,
                template.ActionUrl ?? (template.RoomId is { } rid ? $"/calendar/{rid}" : "/dashboard"),
                template.RoomName,
                template.BypassCategoryCheck,
                ct);

    private async Task DeliverToUsersAsync(
        IReadOnlyList<int> userIds,
        NotificationCategory category,
        string title,
        string body,
        int? roomId,
        int? entityId,
        string? actionUrl,
        string? roomName,
        bool bypassCategoryCheck,
        CancellationToken ct)
    {
        var users = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email })
            .ToListAsync(ct);
        if (users.Count == 0)
        {
            return;
        }

        var prefsByUser = await db.UserNotificationPreferences.AsNoTracking()
            .Where(p => userIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, ct);

        var subsByUser = (await db.PushSubscriptions
                .Where(s => userIds.Contains(s.UserId))
                .ToListAsync(ct))
            .GroupBy(s => s.UserId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var now = clock.GetUtcNow();
        var eligible = new List<(int UserId, string? Email, UserNotificationPreference Prefs)>();
        foreach (var user in users)
        {
            var prefs = prefsByUser.GetValueOrDefault(user.Id) ?? CreateDefaultPreferences(user.Id);
            if (!bypassCategoryCheck && !IsCategoryEnabled(prefs, category))
            {
                continue;
            }

            eligible.Add((user.Id, user.Email, prefs));
        }

        if (eligible.Count == 0)
        {
            return;
        }

        var rows = eligible.Select(x => new Models.Notification
        {
            UserId = x.UserId,
            Category = category,
            Title = Truncate(title, 200),
            Body = Truncate(body, 1000),
            RoomId = roomId,
            EntityId = entityId,
            ActionUrl = actionUrl is null ? null : Truncate(actionUrl, 300),
            IsRead = false,
            CreatedAtUtc = now
        }).ToList();

        db.Notifications.AddRange(rows);
        await db.SaveChangesAsync(ct);

        var unreadCounts = await db.Notifications.AsNoTracking()
            .Where(n => userIds.Contains(n.UserId) && !n.IsRead)
            .GroupBy(n => n.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        var expiredSubs = new List<Models.PushSubscription>();
        var webBase = TryGetPublicWebBaseUrl();
        var absoluteUrl = !string.IsNullOrWhiteSpace(webBase) && !string.IsNullOrWhiteSpace(actionUrl)
            ? $"{webBase}{(actionUrl.StartsWith('/') ? actionUrl : "/" + actionUrl)}"
            : null;

        for (var i = 0; i < eligible.Count; i++)
        {
            var (userId, email, prefs) = eligible[i];
            var row = rows[i];
            var dto = ToResponse(row);
            var unread = unreadCounts.GetValueOrDefault(userId, 1);

            // 1. SignalR in-app / desktop Toast delivery
            await realtime.SendNotificationAsync(userId, dto, unread, ct);

            // 2. Push channels (Web Push VAPID, Android FCM, optional Windows WNS)
            if (subsByUser.TryGetValue(userId, out var userSubs))
            {
                var payload = new PushPayload(row.Id, row.Category, row.Title, row.Body, row.ActionUrl, row.RoomId);
                foreach (var sub in userSubs)
                {
                    if (!IsPlatformEnabled(prefs, sub.Platform))
                    {
                        continue;
                    }

                    if (!_channels.TryGetValue(sub.Platform, out var channel) || !channel.IsConfigured)
                    {
                        continue;
                    }

                    var result = await channel.SendAsync(sub, payload, ct);
                    if (result.SubscriptionExpired)
                    {
                        expiredSubs.Add(sub);
                    }
                    else if (result.Succeeded)
                    {
                        sub.LastUsedAtUtc = now;
                    }
                }
            }

            // 3. Email delivery
            if (prefs.EmailEnabled && !string.IsNullOrWhiteSpace(email))
            {
                try
                {
                    var mail = EmailTemplates.BuildNotification(email, row.Title, row.Body, absoluteUrl, roomName);
                    await emailSender.SendAsync(mail, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Email notification delivery failed for user {UserId}.", userId);
                }
            }
        }

        if (expiredSubs.Count > 0)
        {
            db.PushSubscriptions.RemoveRange(expiredSubs);
        }

        if (expiredSubs.Count > 0 || db.ChangeTracker.HasChanges())
        {
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Failed to persist push subscription updates.");
            }
        }
    }

    internal static bool IsCategoryEnabled(UserNotificationPreference prefs, NotificationCategory category) =>
        category switch
        {
            NotificationCategory.Event => prefs.NotifyEvents,
            NotificationCategory.EventReminder => prefs.NotifyEventReminders,
            NotificationCategory.Poll => prefs.NotifyPolls,
            NotificationCategory.Membership => prefs.NotifyMembership,
            NotificationCategory.Room => prefs.NotifyMembership,
            _ => true
        };

    internal static bool IsPlatformEnabled(UserNotificationPreference prefs, PushPlatform platform) =>
        platform switch
        {
            PushPlatform.WebPush => prefs.WebPushEnabled,
            PushPlatform.AndroidFcm => prefs.MobilePushEnabled,
            PushPlatform.IosApns => prefs.MobilePushEnabled,
            PushPlatform.WindowsWns => prefs.DesktopNotificationsEnabled,
            _ => false
        };

    internal static UserNotificationPreference CreateDefaultPreferences(int userId) => new()
    {
        UserId = userId,
        EmailEnabled = true,
        WebPushEnabled = true,
        MobilePushEnabled = true,
        DesktopNotificationsEnabled = true,
        NotifyEvents = true,
        NotifyEventReminders = true,
        NotifyPolls = true,
        NotifyMembership = true,
        EventReminderMinutesBefore = 15
    };

    internal static NotificationResponse ToResponse(Models.Notification n) => new(
        n.Id,
        n.Category,
        n.Title,
        n.Body,
        n.RoomId,
        n.EntityId,
        n.ActionUrl,
        n.IsRead,
        n.CreatedAtUtc);

    private string? TryGetPublicWebBaseUrl() =>
        PublicWebUrl.TryGetBase(
            configuration,
            "Notifications:PublicWebBaseUrl",
            "PasswordReset:PublicWebBaseUrl",
            "Invitations:PublicWebBaseUrl");

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
