using MultiPlanerSharedModels.Contracts.Notifications;

namespace MultiPlanerAPI.Models;

public sealed class Notification
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public NotificationCategory Category { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public int? RoomId { get; set; }
    public int? EntityId { get; set; }
    public string? ActionUrl { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class UserNotificationPreference : TrackedEntity
{
    public int UserId { get; set; }
    public bool EmailEnabled { get; set; } = true;
    public bool WebPushEnabled { get; set; } = true;
    public bool MobilePushEnabled { get; set; } = true;
    public bool DesktopNotificationsEnabled { get; set; } = true;
    public bool NotifyEvents { get; set; } = true;
    public bool NotifyEventReminders { get; set; } = true;
    public bool NotifyPolls { get; set; } = true;
    public bool NotifyMembership { get; set; } = true;
    public int EventReminderMinutesBefore { get; set; } = 15;
}

public sealed class PushSubscription : ITimestamped
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public PushPlatform Platform { get; set; }
    public string EndpointOrToken { get; set; } = string.Empty;
    public string? P256dh { get; set; }
    public string? Auth { get; set; }
    public string? DeviceName { get; set; }
    public DateTimeOffset LastUsedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class SentEventReminder
{
    public long Id { get; set; }
    public int EventId { get; set; }
    public int UserId { get; set; }
    public DateTimeOffset OccurrenceStartUtc { get; set; }
    public int LeadMinutes { get; set; }
    public DateTimeOffset SentAtUtc { get; set; }
}
