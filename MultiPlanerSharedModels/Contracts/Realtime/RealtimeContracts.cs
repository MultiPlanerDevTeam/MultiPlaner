using MultiPlanerSharedModels.Contracts.Notifications;

namespace MultiPlanerSharedModels.Contracts.Realtime;

public static class RealtimeEvents
{
    public const string RoomChanged = "RoomChanged";
    public const string MemberRemoved = "MemberRemoved";
    public const string UserSynced = "UserSynced";
    public const string NotificationReceived = "NotificationReceived";
    public const string NotificationsRead = "NotificationsRead";
    public const string NotificationsDeleted = "NotificationsDeleted";
}

public static class RealtimeEntityTypes
{
    public const string Event = "event";
    public const string Poll = "poll";
    public const string Room = "room";
    public const string EventType = "eventType";
    public const string Member = "member";
}

public static class RealtimeUserSyncAreas
{
    public const string Profile = "profile";
    public const string Theme = "theme";
    public const string Folders = "folders";
    public const string Preferences = "preferences";
}

public sealed record RoomChangeEvent(
    int RoomId,
    string EntityType,
    string Action,
    int? EntityId,
    int? ActorMemberId,
    DateTimeOffset OccurredAtUtc);

public sealed record MemberRemovedEvent(
    int RoomId,
    int MemberId,
    string Reason);

public sealed record UserSyncEvent(
    string Area,
    DateTimeOffset OccurredAtUtc);

public sealed record NotificationReceivedEvent(
    NotificationResponse Notification,
    int UnreadCount);

public sealed record NotificationsReadEvent(
    long? NotificationId,
    int UnreadCount);

public sealed record NotificationsDeletedEvent(
    long? NotificationId,
    int UnreadCount);
