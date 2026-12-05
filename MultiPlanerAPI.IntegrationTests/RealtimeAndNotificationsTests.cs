using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using MultiPlanerSharedModels.Contracts.Events;
using MultiPlanerSharedModels.Contracts.Notifications;
using MultiPlanerSharedModels.Contracts.Realtime;
using MultiPlanerSharedModels.Contracts.Rooms;

namespace MultiPlanerAPI.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class RealtimeAndNotificationsTests(ApiFixture fixture)
{
    [Fact]
    public async Task NotificationPreferences_SupportsCustomReminderLeadTimeAndConcurrency()
    {
        var (client, _, _) = await fixture.RegisterAndLoginAsync();

        var initial = await client.GetFromJsonAsync<NotificationPreferencesResponse>("/api/me/notifications/preferences");
        Assert.NotNull(initial);
        Assert.Equal(15, initial.EventReminderMinutesBefore);
        Assert.True(initial.EmailEnabled);

        var update = await client.PutAsJsonAsync("/api/me/notifications/preferences", new UpdateNotificationPreferencesRequest
        {
            EmailEnabled = false,
            WebPushEnabled = true,
            MobilePushEnabled = true,
            DesktopNotificationsEnabled = true,
            NotifyEvents = true,
            NotifyEventReminders = true,
            NotifyPolls = false,
            NotifyMembership = true,
            EventReminderMinutesBefore = 45,
            RowVersion = initial.RowVersion
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var updated = await update.Content.ReadFromJsonAsync<NotificationPreferencesResponse>();
        Assert.NotNull(updated);
        Assert.Equal(45, updated.EventReminderMinutesBefore);
        Assert.False(updated.EmailEnabled);
        Assert.False(updated.NotifyPolls);

        // Stale RowVersion must return 409 Conflict
        var stale = await client.PutAsJsonAsync("/api/me/notifications/preferences", new UpdateNotificationPreferencesRequest
        {
            EventReminderMinutesBefore = 30,
            RowVersion = initial.RowVersion
        });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        // Out-of-range reminder minutes must return 400 BadRequest
        var invalid = await client.PutAsJsonAsync("/api/me/notifications/preferences", new UpdateNotificationPreferencesRequest
        {
            EventReminderMinutesBefore = 99999,
            RowVersion = updated.RowVersion
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task PushSubscriptions_RegisterAndUnregisterForWebAndAndroid()
    {
        var (client, _, _) = await fixture.RegisterAndLoginAsync();

        var vapid = await client.GetFromJsonAsync<VapidPublicKeyResponse>("/api/me/notifications/vapid-public-key");
        Assert.NotNull(vapid);
        Assert.True(vapid.Enabled);
        Assert.False(string.IsNullOrWhiteSpace(vapid.PublicKey));

        var webRes = await client.PostAsJsonAsync("/api/me/notifications/subscriptions", new RegisterPushSubscriptionRequest
        {
            Platform = PushPlatform.WebPush,
            EndpointOrToken = "https://push.example/sub/123",
            P256dh = "BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM",
            Auth = "tBHItJI5svbpez7KI4CCXg",
            DeviceName = "Test Browser"
        });
        Assert.Equal(HttpStatusCode.NoContent, webRes.StatusCode);

        var fcmRes = await client.PostAsJsonAsync("/api/me/notifications/subscriptions", new RegisterPushSubscriptionRequest
        {
            Platform = PushPlatform.AndroidFcm,
            EndpointOrToken = "fcm-token-abc-123",
            DeviceName = "Pixel 9"
        });
        Assert.Equal(HttpStatusCode.NoContent, fcmRes.StatusCode);

        using var delReq = new HttpRequestMessage(HttpMethod.Delete, "/api/me/notifications/subscriptions")
        {
            Content = JsonContent.Create(new UnregisterPushSubscriptionRequest
            {
                Platform = PushPlatform.AndroidFcm,
                EndpointOrToken = "fcm-token-abc-123"
            })
        };
        var delRes = await client.SendAsync(delReq);
        Assert.Equal(HttpStatusCode.NoContent, delRes.StatusCode);
    }

    [Fact]
    public async Task RealtimeHub_AndNotifications_DeliverOnEventCreation_AndRespectRoomMute()
    {
        var (ownerClient, _, _) = await fixture.RegisterAndLoginAsync();
        var (memberClient, _, memberCookie) = await fixture.RegisterAndLoginAsync();

        // Owner creates a room & invitation
        var roomRes = await ownerClient.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            Name = "Realtime Planning",
            TimeZoneId = "UTC"
        });
        Assert.Equal(HttpStatusCode.Created, roomRes.StatusCode);
        var room = (await roomRes.Content.ReadFromJsonAsync<RoomResponse>())!;

        var invRes = await ownerClient.PostAsJsonAsync($"/api/rooms/{room.Id}/invitations", new CreateRoomInvitationRequest());
        Assert.Equal(HttpStatusCode.Created, invRes.StatusCode);
        var inv = (await invRes.Content.ReadFromJsonAsync<RoomInvitationResponse>())!;

        var token = inv.JoinPath.Split('/').Last();

        // Member joins the room
        var joinRes = await memberClient.PostAsJsonAsync($"/api/invitations/{token}/join", new JoinInvitationRequest());
        Assert.Equal(HttpStatusCode.OK, joinRes.StatusCode);

        // Connect member to SignalR hub using TestServer handler + session cookie
        var roomChangedTcs = new TaskCompletionSource<RoomChangeEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var notifTcs = new TaskCompletionSource<NotificationReceivedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(fixture.Factory.Server.BaseAddress, "/hubs/multiplaner"), options =>
            {
                options.HttpMessageHandlerFactory = _ => new TestCookieHandler(memberCookie)
                {
                    InnerHandler = fixture.Factory.Server.CreateHandler()
                };
                options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
            })
            .Build();

        hub.On<RoomChangeEvent>(RealtimeEvents.RoomChanged, ev => roomChangedTcs.TrySetResult(ev));
        hub.On<NotificationReceivedEvent>(RealtimeEvents.NotificationReceived, ev => notifTcs.TrySetResult(ev));
        await hub.StartAsync();

        var eventTypes = await ownerClient.GetFromJsonAsync<List<EventTypeResponse>>($"/api/rooms/{room.Id}/event-types");
        var typeId = eventTypes![0].Id;
        var start = DateTimeOffset.UtcNow.AddHours(2);

        // Owner creates an event -> member should receive SignalR RoomChanged + NotificationReceived
        var createEvRes = await ownerClient.PostAsJsonAsync($"/api/rooms/{room.Id}/events", new CreateEventRequest
        {
            Title = "Sprint Kickoff",
            EventTypeId = typeId,
            Time = new EventTimeRequest
            {
                IsAllDay = false,
                StartsAtUtc = start,
                EndsAtUtc = start.AddHours(1)
            }
        });
        Assert.Equal(HttpStatusCode.Created, createEvRes.StatusCode);

        var roomEvent = await roomChangedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(room.Id, roomEvent.RoomId);
        Assert.Equal(RealtimeEntityTypes.Event, roomEvent.EntityType);
        Assert.Equal("created", roomEvent.Action);

        var receivedNotif = await notifTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(NotificationCategory.Event, receivedNotif.Notification.Category);
        Assert.Contains("Sprint Kickoff", receivedNotif.Notification.Title);
        Assert.True(receivedNotif.UnreadCount >= 1);

        // Mark all read -> unread count becomes 0
        var readAll = await memberClient.PostAsync("/api/me/notifications/read-all", null);
        Assert.Equal(HttpStatusCode.NoContent, readAll.StatusCode);

        var listAfterRead = await memberClient.GetFromJsonAsync<NotificationListResponse>("/api/me/notifications");
        Assert.NotNull(listAfterRead);
        Assert.Equal(0, listAfterRead.UnreadCount);

        // Member mutes notifications for this room -> subsequent event should NOT create a notification
        var membership = await memberClient.GetFromJsonAsync<RoomMembershipResponse>($"/api/rooms/{room.Id}/members/me");
        var muteRes = await memberClient.PatchAsJsonAsync($"/api/rooms/{room.Id}/members/me", new UpdateRoomMembershipRequest
        {
            NotificationsMuted = true,
            RowVersion = membership!.RowVersion
        });
        Assert.Equal(HttpStatusCode.OK, muteRes.StatusCode);

        var secondEvRes = await ownerClient.PostAsJsonAsync($"/api/rooms/{room.Id}/events", new CreateEventRequest
        {
            Title = "Muted Event",
            EventTypeId = typeId,
            Time = new EventTimeRequest
            {
                IsAllDay = false,
                StartsAtUtc = start.AddHours(3),
                EndsAtUtc = start.AddHours(4)
            }
        });
        Assert.Equal(HttpStatusCode.Created, secondEvRes.StatusCode);

        var listAfterMute = await memberClient.GetFromJsonAsync<NotificationListResponse>("/api/me/notifications");
        Assert.NotNull(listAfterMute);
        Assert.Equal(0, listAfterMute.UnreadCount);
        Assert.NotEmpty(listAfterMute.Items);

        // Delete single notification
        var firstId = listAfterMute.Items[0].Id;
        var delOne = await memberClient.DeleteAsync($"/api/me/notifications/{firstId}");
        Assert.Equal(HttpStatusCode.NoContent, delOne.StatusCode);

        // Send a test notification and then clear all
        var testRes = await memberClient.PostAsync("/api/me/notifications/test", null);
        Assert.Equal(HttpStatusCode.NoContent, testRes.StatusCode);

        var delAll = await memberClient.DeleteAsync("/api/me/notifications");
        Assert.Equal(HttpStatusCode.NoContent, delAll.StatusCode);

        var listAfterClear = await memberClient.GetFromJsonAsync<NotificationListResponse>("/api/me/notifications");
        Assert.NotNull(listAfterClear);
        Assert.Empty(listAfterClear.Items);
        Assert.Equal(0, listAfterClear.UnreadCount);
    }
}
