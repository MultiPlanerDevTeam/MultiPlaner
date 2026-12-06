using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MultiPlanerAPI.Models;

namespace MultiPlanerAPI.Database.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Body).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.ActionUrl).HasMaxLength(300);
        builder.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAtUtc })
            .HasDatabaseName("IX_Notifications_User_Read_Created");
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class UserNotificationPreferenceConfiguration : IEntityTypeConfiguration<UserNotificationPreference>
{
    public void Configure(EntityTypeBuilder<UserNotificationPreference> builder)
    {
        builder.ToTable("UserNotificationPreferences");
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.EventReminderMinutesBefore).HasDefaultValue(15);
        builder.HasOne<ApplicationUser>()
            .WithOne()
            .HasForeignKey<UserNotificationPreference>(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscription>
{
    public void Configure(EntityTypeBuilder<PushSubscription> builder)
    {
        builder.ToTable("PushSubscriptions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EndpointOrToken).HasMaxLength(1024).IsRequired();
        builder.Property(x => x.P256dh).HasMaxLength(256);
        builder.Property(x => x.Auth).HasMaxLength(128);
        builder.Property(x => x.DeviceName).HasMaxLength(128);
        builder.HasIndex(x => new { x.UserId, x.Platform })
            .HasDatabaseName("IX_PushSubscriptions_User_Platform");
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SentEventReminderConfiguration : IEntityTypeConfiguration<SentEventReminder>
{
    public void Configure(EntityTypeBuilder<SentEventReminder> builder)
    {
        builder.ToTable("SentEventReminders");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.EventId, x.UserId, x.OccurrenceStartUtc, x.LeadMinutes })
            .IsUnique()
            .HasDatabaseName("UQ_SentEventReminders_Dedup");
        builder.HasIndex(x => x.SentAtUtc)
            .HasDatabaseName("IX_SentEventReminders_SentAt");
        builder.HasOne<CalendarEvent>()
            .WithMany()
            .HasForeignKey(x => x.EventId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
