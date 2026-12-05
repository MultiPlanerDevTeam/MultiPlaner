using Microsoft.EntityFrameworkCore;
using MultiPlanerAPI.Data;
using MultiPlanerAPI.Models;
using MultiPlanerAPI.Modules.Events;
using MultiPlanerSharedModels.Contracts.Events;
using MultiPlanerSharedModels.Contracts.Notifications;

namespace MultiPlanerAPI.Modules.Notifications;

public sealed class EventReminderWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    IConfiguration configuration,
    ILogger<EventReminderWorker> logger) : BackgroundService
{
    private const int DefaultLeadMinutes = 15;
    private const int MaxLookaheadMinutes = 10080; // 7 days
    private DateTimeOffset _lastPrunedAtUtc = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Notifications:RemindersEnabled", true))
        {
            return;
        }

        var pollSeconds = Math.Clamp(configuration.GetValue("Notifications:ReminderPollSeconds", 60), 10, 600);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(pollSeconds));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessDueRemindersAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Event reminder sweep failed.");
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task<int> ProcessDueRemindersAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<INotificationPublisher>();

        var now = clock.GetUtcNow();

        var maxConfiguredLead = await db.UserNotificationPreferences.AsNoTracking()
            .Where(p => p.NotifyEventReminders && p.EventReminderMinutesBefore > 0)
            .Select(p => (int?)p.EventReminderMinutesBefore)
            .MaxAsync(ct) ?? DefaultLeadMinutes;

        var lookaheadMinutes = Math.Clamp(Math.Max(maxConfiguredLead, DefaultLeadMinutes), 1, MaxLookaheadMinutes);
        var windowEnd = now.AddMinutes(lookaheadMinutes);
        var fromDay = DateOnly.FromDateTime(now.AddDays(-1).UtcDateTime);

        var candidateEvents = await (
            from ev in db.CalendarEvents.AsNoTracking()
            join room in db.Rooms.AsNoTracking() on ev.RoomId equals room.Id
            where room.ArchivedAtUtc == null && room.ExpiresAtUtc > now &&
                  ((ev.Recurrence == RecurrenceFrequency.None && ev.StartsAtUtc > now && ev.StartsAtUtc <= windowEnd) ||
                   (ev.Recurrence != RecurrenceFrequency.None && ev.StartsAtUtc <= windowEnd &&
                    (ev.RecurrenceUntil == null || ev.RecurrenceUntil >= fromDay)))
            select new { Event = ev, RoomName = room.Name, RoomTimeZoneId = room.TimeZoneId }
        ).ToListAsync(ct);

        if (candidateEvents.Count == 0)
        {
            return 0;
        }

        var recurringIds = candidateEvents
            .Where(x => x.Event.Recurrence != RecurrenceFrequency.None)
            .Select(x => x.Event.Id)
            .ToList();

        var exceptionsByEvent = recurringIds.Count == 0
            ? new Dictionary<int, HashSet<DateOnly>>()
            : (await db.EventOccurrenceExceptions.AsNoTracking()
                    .Where(e => recurringIds.Contains(e.EventId))
                    .ToListAsync(ct))
                .GroupBy(e => e.EventId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.OccurrenceDate).ToHashSet());

        var roomIds = candidateEvents.Select(x => x.Event.RoomId).Distinct().ToList();
        var membersByRoom = (await db.RoomMembers.AsNoTracking()
                .Where(m => roomIds.Contains(m.RoomId) && m.LeftAtUtc == null && !m.NotificationsMuted && m.UserId != null)
                .Select(m => new { m.RoomId, UserId = m.UserId!.Value })
                .ToListAsync(ct))
            .GroupBy(m => m.RoomId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.UserId).Distinct().ToList());

        var allUserIds = membersByRoom.Values.SelectMany(x => x).Distinct().ToList();
        if (allUserIds.Count == 0)
        {
            return 0;
        }

        var prefsByUser = await db.UserNotificationPreferences.AsNoTracking()
            .Where(p => allUserIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, ct);

        var eventIds = candidateEvents.Select(x => x.Event.Id).Distinct().ToList();
        var alreadySent = (await db.SentEventReminders.AsNoTracking()
                .Where(s => eventIds.Contains(s.EventId) && s.OccurrenceStartUtc >= now.AddMinutes(-5))
                .Select(s => new { s.EventId, s.UserId, s.OccurrenceStartUtc, s.LeadMinutes })
                .ToListAsync(ct))
            .Select(s => (s.EventId, s.UserId, s.OccurrenceStartUtc, s.LeadMinutes))
            .ToHashSet();

        var sentCount = 0;

        foreach (var item in candidateEvents)
        {
            if (!membersByRoom.TryGetValue(item.Event.RoomId, out var userIds) || userIds.Count == 0)
            {
                continue;
            }

            var occurrences = GetUpcomingOccurrences(item.Event, item.RoomTimeZoneId, now, windowEnd, exceptionsByEvent);
            foreach (var startUtc in occurrences)
            {
                foreach (var userId in userIds)
                {
                    var prefs = prefsByUser.GetValueOrDefault(userId);
                    var enabled = prefs?.NotifyEventReminders ?? true;
                    var leadMinutes = prefs?.EventReminderMinutesBefore ?? DefaultLeadMinutes;
                    if (!enabled || leadMinutes <= 0)
                    {
                        continue;
                    }

                    var reminderDueAt = startUtc.AddMinutes(-leadMinutes);
                    if (now < reminderDueAt || now >= startUtc)
                    {
                        continue;
                    }

                    var key = (item.Event.Id, userId, startUtc, leadMinutes);
                    if (alreadySent.Contains(key))
                    {
                        continue;
                    }

                    db.SentEventReminders.Add(new SentEventReminder
                    {
                        EventId = item.Event.Id,
                        UserId = userId,
                        OccurrenceStartUtc = startUtc,
                        LeadMinutes = leadMinutes,
                        SentAtUtc = now
                    });

                    try
                    {
                        await db.SaveChangesAsync(ct);
                        alreadySent.Add(key);
                    }
                    catch (DbUpdateException)
                    {
                        db.ChangeTracker.Clear();
                        continue;
                    }

                    var minutesRemaining = Math.Max(1, (int)Math.Ceiling((startUtc - now).TotalMinutes));
                    var timeLabel = FormatLeadTime(minutesRemaining);
                    await publisher.PublishToUserAsync(new DirectNotificationRequest(
                        userId,
                        NotificationCategory.EventReminder,
                        $"Upcoming event: {item.Event.Title}",
                        $"Starts in {timeLabel} in {item.RoomName}.",
                        RoomId: item.Event.RoomId,
                        EntityId: item.Event.Id,
                        ActionUrl: $"/calendar/{item.Event.RoomId}",
                        RoomName: item.RoomName), ct);

                    sentCount++;
                }
            }
        }

        // Prune old dedupe rows (> 30 days) at most once per hour
        if (now - _lastPrunedAtUtc >= TimeSpan.FromHours(1))
        {
            var cutoff = now.AddDays(-30);
            await db.SentEventReminders.Where(s => s.SentAtUtc < cutoff).ExecuteDeleteAsync(ct);
            _lastPrunedAtUtc = now;
        }

        return sentCount;
    }

    private static List<DateTimeOffset> GetUpcomingOccurrences(
        CalendarEvent ev,
        string roomTimeZoneId,
        DateTimeOffset now,
        DateTimeOffset windowEnd,
        Dictionary<int, HashSet<DateOnly>> exceptionsByEvent)
    {
        if (ev.Recurrence == RecurrenceFrequency.None)
        {
            return ev.StartsAtUtc > now && ev.StartsAtUtc <= windowEnd ? [ev.StartsAtUtc] : [];
        }

        var timeZoneId = string.IsNullOrWhiteSpace(ev.TimeZoneId) ? roomTimeZoneId : ev.TimeZoneId;
        TimeZoneInfo tz;
        try
        {
            tz = string.IsNullOrWhiteSpace(timeZoneId)
                ? TimeZoneInfo.Utc
                : TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            tz = TimeZoneInfo.Utc;
        }

        exceptionsByEvent.TryGetValue(ev.Id, out var skipped);
        var list = new List<DateTimeOffset>();
        foreach (var occ in RecurrenceExpander.Expand(ev, tz, now, windowEnd, 64))
        {
            if (skipped is not null && skipped.Contains(occ.Date))
            {
                continue;
            }

            if (occ.StartsAtUtc > now && occ.StartsAtUtc <= windowEnd)
            {
                list.Add(occ.StartsAtUtc);
            }
        }

        return list;
    }

    private static string FormatLeadTime(int minutes)
    {
        if (minutes < 60)
        {
            return minutes == 1 ? "1 minute" : $"{minutes} minutes";
        }

        if (minutes % 1440 == 0)
        {
            var days = minutes / 1440;
            return days == 1 ? "1 day" : $"{days} days";
        }

        if (minutes % 60 == 0)
        {
            var hours = minutes / 60;
            return hours == 1 ? "1 hour" : $"{hours} hours";
        }

        var h = minutes / 60;
        var m = minutes % 60;
        return $"{h}h {m}m";
    }
}
