using MultiPlanerAPI.Modules.Notifications;
using MultiPlanerSharedModels.Contracts.Notifications;

namespace MultiPlanerAPI.UnitTests;

public sealed class NotificationsAndEmailTests
{
    [Fact]
    public void BuildPasswordReset_EncodesHtmlAndProvidesPlainTextFallback()
    {
        var url = "https://multiplaner.example/reset-password?email=a%2Bb@example.com&token=abc&x=<script>";
        var email = EmailTemplates.BuildPasswordReset("user@example.com", url);

        Assert.Equal("user@example.com", email.Recipient);
        Assert.Equal("MultiPlaner password reset", email.Subject);
        Assert.Contains(url, email.PlainTextBody);
        Assert.DoesNotContain("<script>", email.HtmlBody);
        Assert.Contains("&lt;script&gt;", email.HtmlBody);
        Assert.Contains("Reset Password", email.HtmlBody);
    }

    [Fact]
    public void BuildNotification_IncludesRoomBadgeActionLinkAndEscapesContent()
    {
        var email = EmailTemplates.BuildNotification(
            "member@example.com",
            "New event: <b>Standup</b>",
            "Alice created a meeting.\nLine 2",
            "https://multiplaner.example/calendar/42",
            "Team <Alpha>");

        Assert.Equal("MultiPlaner: New event: <b>Standup</b>", email.Subject);
        Assert.DoesNotContain("<b>Standup</b>", email.HtmlBody);
        Assert.Contains("&lt;b&gt;Standup&lt;/b&gt;", email.HtmlBody);
        Assert.Contains("Team &lt;Alpha&gt;", email.HtmlBody);
        Assert.Contains("Line 2", email.HtmlBody);
        Assert.Contains("https://multiplaner.example/calendar/42", email.HtmlBody);
        Assert.Contains("https://multiplaner.example/calendar/42", email.PlainTextBody);
    }

    [Fact]
    public void NotificationPreferences_DefaultValuesAndCategoryRouting()
    {
        var prefs = NotificationDispatcher.CreateDefaultPreferences(10);
        Assert.Equal(15, prefs.EventReminderMinutesBefore);
        Assert.True(NotificationDispatcher.IsCategoryEnabled(prefs, NotificationCategory.Event));
        Assert.True(NotificationDispatcher.IsCategoryEnabled(prefs, NotificationCategory.EventReminder));
        Assert.True(NotificationDispatcher.IsCategoryEnabled(prefs, NotificationCategory.Poll));
        Assert.True(NotificationDispatcher.IsCategoryEnabled(prefs, NotificationCategory.Membership));

        prefs.NotifyPolls = false;
        prefs.EmailEnabled = false;
        prefs.WebPushEnabled = false;
        Assert.False(NotificationDispatcher.IsCategoryEnabled(prefs, NotificationCategory.Poll));
        Assert.False(NotificationDispatcher.IsPlatformEnabled(prefs, PushPlatform.WebPush));
        Assert.True(NotificationDispatcher.IsPlatformEnabled(prefs, PushPlatform.AndroidFcm));
    }
}
