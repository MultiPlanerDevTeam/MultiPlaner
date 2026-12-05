using System.ComponentModel.DataAnnotations;

namespace MultiPlanerSharedModels.Contracts.Notifications;

public enum NotificationCategory
{
    Event = 0,
    EventReminder = 1,
    Poll = 2,
    Membership = 3,
    Room = 4
}

public enum PushPlatform
{
    WebPush = 0,
    AndroidFcm = 1,
    WindowsWns = 2,
    IosApns = 3
}

public sealed record NotificationResponse(
    long Id,
    NotificationCategory Category,
    string Title,
    string Body,
    int? RoomId,
    int? EntityId,
    string? ActionUrl,
    bool IsRead,
    DateTimeOffset CreatedAtUtc);

public sealed record NotificationListResponse(
    IReadOnlyList<NotificationResponse> Items,
    int UnreadCount,
    int TotalCount);

public sealed record NotificationPreferencesResponse(
    bool EmailEnabled,
    bool WebPushEnabled,
    bool MobilePushEnabled,
    bool DesktopNotificationsEnabled,
    bool NotifyEvents,
    bool NotifyEventReminders,
    bool NotifyPolls,
    bool NotifyMembership,
    int EventReminderMinutesBefore,
    byte[] RowVersion);

public sealed class UpdateNotificationPreferencesRequest
{
    public bool EmailEnabled { get; init; } = true;
    public bool WebPushEnabled { get; init; } = true;
    public bool MobilePushEnabled { get; init; } = true;
    public bool DesktopNotificationsEnabled { get; init; } = true;
    public bool NotifyEvents { get; init; } = true;
    public bool NotifyEventReminders { get; init; } = true;
    public bool NotifyPolls { get; init; } = true;
    public bool NotifyMembership { get; init; } = true;

    /// <summary>0 disables event reminders; otherwise 1..10080 minutes (up to 7 days) before event start.</summary>
    [Range(0, 10080)]
    public int EventReminderMinutesBefore { get; init; } = 15;

    [Required]
    [MaxLength(8)]
    public byte[] RowVersion { get; init; } = [];
}

public sealed class RegisterPushSubscriptionRequest
{
    public PushPlatform Platform { get; init; }

    [Required]
    [StringLength(1024, MinimumLength = 1)]
    public string EndpointOrToken { get; init; } = string.Empty;

    [StringLength(256)]
    public string? P256dh { get; init; }

    [StringLength(128)]
    public string? Auth { get; init; }

    [StringLength(128)]
    public string? DeviceName { get; init; }
}

public sealed class UnregisterPushSubscriptionRequest
{
    public PushPlatform Platform { get; init; }

    [Required]
    [StringLength(1024, MinimumLength = 1)]
    public string EndpointOrToken { get; init; } = string.Empty;
}

public sealed record VapidPublicKeyResponse(string PublicKey, bool Enabled);
