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
    public Task NotifyRoomChangedAsync(
        int roomId,
        string entityType,
        string action,
        int? entityId = null,
        int? actorMemberId = null,
        CancellationToken ct = default) =>
        SendToGroupAsync(
            MultiPlanerHub.RoomGroup(roomId),
            RealtimeEvents.RoomChanged,
            new RoomChangeEvent(roomId, entityType, action, entityId, actorMemberId, clock.GetUtcNow()),
            ct);

    public Task NotifyMemberRemovedAsync(
        int roomId,
        int memberId,
        int? targetUserId,
        Guid? targetGuestId,
        string reason,
        CancellationToken ct = default)
    {
        var group = targetUserId is { } uid ? MultiPlanerHub.UserGroup(uid)
            : targetGuestId is { } gid ? MultiPlanerHub.GuestGroup(gid)
            : null;
        return group is null
            ? Task.CompletedTask
            : SendToGroupAsync(group, RealtimeEvents.MemberRemoved, new MemberRemovedEvent(roomId, memberId, reason), ct);
    }

    public Task NotifyUserSyncedAsync(int userId, string area, CancellationToken ct = default) =>
        SendToGroupAsync(
            MultiPlanerHub.UserGroup(userId),
            RealtimeEvents.UserSynced,
            new UserSyncEvent(area, clock.GetUtcNow()),
            ct);

    public Task SendNotificationAsync(
        int userId, NotificationResponse notification, int unreadCount, CancellationToken ct = default) =>
        SendToGroupAsync(
            MultiPlanerHub.UserGroup(userId),
            RealtimeEvents.NotificationReceived,
            new NotificationReceivedEvent(notification, unreadCount),
            ct);

    public Task SendNotificationsReadAsync(
        int userId, long? notificationId, int unreadCount, CancellationToken ct = default) =>
        SendToGroupAsync(
            MultiPlanerHub.UserGroup(userId),
            RealtimeEvents.NotificationsRead,
            new NotificationsReadEvent(notificationId, unreadCount),
            ct);

    public Task SendNotificationsDeletedAsync(
        int userId, long? notificationId, int unreadCount, CancellationToken ct = default) =>
        SendToGroupAsync(
            MultiPlanerHub.UserGroup(userId),
            RealtimeEvents.NotificationsDeleted,
            new NotificationsDeletedEvent(notificationId, unreadCount),
            ct);

    private async Task SendToGroupAsync(string group, string method, object payload, CancellationToken ct)
    {
        try
        {
            await hub.Clients.Group(group).SendAsync(method, payload, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "SignalR broadcast '{Method}' to group '{Group}' failed.", method, group);
        }
    }
}
