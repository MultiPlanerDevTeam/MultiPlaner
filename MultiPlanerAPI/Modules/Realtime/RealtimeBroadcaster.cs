using Microsoft.AspNetCore.SignalR;
using MultiPlanerSharedModels.Contracts.Notifications;
using MultiPlanerSharedModels.Contracts.Realtime;

namespace MultiPlanerAPI.Modules.Realtime;

public interface IRealtimeBroadcaster
{
    Task NotifyRoomChangedAsync(
        int roomId,
        string entityType,
        string action,
        int? entityId = null,
        int? actorMemberId = null,
        CancellationToken ct = default);

    Task NotifyMemberRemovedAsync(
        int roomId,
        int memberId,
        int? targetUserId,
        Guid? targetGuestId,
        string reason,
        CancellationToken ct = default);

    Task NotifyUserSyncedAsync(int userId, string area, CancellationToken ct = default);

    Task SendNotificationAsync(
        int userId,
        NotificationResponse notification,
        int unreadCount,
        CancellationToken ct = default);

    Task SendNotificationsReadAsync(
        int userId,
        long? notificationId,
        int unreadCount,
        CancellationToken ct = default);

    Task SendNotificationsDeletedAsync(
        int userId,
        long? notificationId,
        int unreadCount,
        CancellationToken ct = default);
}

public sealed class RealtimeBroadcaster(
    IHubContext<MultiPlanerHub> hub,
    TimeProvider clock,
    ILogger<RealtimeBroadcaster> logger) : IRealtimeBroadcaster
{
    public async Task NotifyRoomChangedAsync(
        int roomId,
        string entityType,
        string action,
        int? entityId = null,
        int? actorMemberId = null,
        CancellationToken ct = default)
    {
        try
        {
            var payload = new RoomChangeEvent(roomId, entityType, action, entityId, actorMemberId, clock.GetUtcNow());
            await hub.Clients.Group(MultiPlanerHub.RoomGroup(roomId))
                .SendAsync(RealtimeEvents.RoomChanged, payload, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to broadcast room change for room {RoomId}.", roomId);
        }
    }

    public async Task NotifyMemberRemovedAsync(
        int roomId,
        int memberId,
        int? targetUserId,
        Guid? targetGuestId,
        string reason,
        CancellationToken ct = default)
    {
        try
        {
            var payload = new MemberRemovedEvent(roomId, memberId, reason);
            if (targetUserId is { } uid)
            {
                await hub.Clients.Group(MultiPlanerHub.UserGroup(uid))
                    .SendAsync(RealtimeEvents.MemberRemoved, payload, ct);
            }
            else if (targetGuestId is { } gid)
            {
                await hub.Clients.Group(MultiPlanerHub.GuestGroup(gid))
                    .SendAsync(RealtimeEvents.MemberRemoved, payload, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to notify removed member {MemberId} in room {RoomId}.", memberId, roomId);
        }
    }

    public async Task NotifyUserSyncedAsync(int userId, string area, CancellationToken ct = default)
    {
        try
        {
            var payload = new UserSyncEvent(area, clock.GetUtcNow());
            await hub.Clients.Group(MultiPlanerHub.UserGroup(userId))
                .SendAsync(RealtimeEvents.UserSynced, payload, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to broadcast user sync '{Area}' for user {UserId}.", area, userId);
        }
    }

    public async Task SendNotificationAsync(
        int userId,
        NotificationResponse notification,
        int unreadCount,
        CancellationToken ct = default)
    {
        try
        {
            var payload = new NotificationReceivedEvent(notification, unreadCount);
            await hub.Clients.Group(MultiPlanerHub.UserGroup(userId))
                .SendAsync(RealtimeEvents.NotificationReceived, payload, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to push realtime notification to user {UserId}.", userId);
        }
    }

    public async Task SendNotificationsReadAsync(
        int userId,
        long? notificationId,
        int unreadCount,
        CancellationToken ct = default)
    {
        try
        {
            var payload = new NotificationsReadEvent(notificationId, unreadCount);
            await hub.Clients.Group(MultiPlanerHub.UserGroup(userId))
                .SendAsync(RealtimeEvents.NotificationsRead, payload, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to broadcast notifications read state to user {UserId}.", userId);
        }
    }

    public async Task SendNotificationsDeletedAsync(
        int userId,
        long? notificationId,
        int unreadCount,
        CancellationToken ct = default)
    {
        try
        {
            var payload = new NotificationsDeletedEvent(notificationId, unreadCount);
            await hub.Clients.Group(MultiPlanerHub.UserGroup(userId))
                .SendAsync(RealtimeEvents.NotificationsDeleted, payload, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to broadcast notifications deleted state to user {UserId}.", userId);
        }
    }
}
