using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using MultiPlanerAPI.Models;
using MultiPlanerSharedModels.Contracts.Notifications;
using WebPush;

namespace MultiPlanerAPI.Modules.Notifications;

public sealed record PushPayload(
    long NotificationId,
    NotificationCategory Category,
    string Title,
    string Body,
    string? ActionUrl,
    int? RoomId);

public sealed record PushDeliveryResult(bool Succeeded, bool SubscriptionExpired = false);

public interface IPushChannel
{
    PushPlatform Platform { get; }
    bool IsConfigured { get; }
    Task<PushDeliveryResult> SendAsync(Models.PushSubscription subscription, PushPayload payload, CancellationToken ct);
}

public sealed class WebPushChannel(
    IConfiguration configuration,
    IHttpClientFactory httpClientFactory,
    ILogger<WebPushChannel> logger) : IPushChannel
{
    public PushPlatform Platform => PushPlatform.WebPush;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(configuration["Push:Vapid:PublicKey"]) &&
        !string.IsNullOrWhiteSpace(configuration["Push:Vapid:PrivateKey"]) &&
        !string.IsNullOrWhiteSpace(configuration["Push:Vapid:Subject"]);

    public async Task<PushDeliveryResult> SendAsync(
        Models.PushSubscription subscription, PushPayload payload, CancellationToken ct)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(subscription.P256dh) || string.IsNullOrWhiteSpace(subscription.Auth))
        {
            return new PushDeliveryResult(false);
        }

        try
        {
            var vapid = new VapidDetails(
                configuration["Push:Vapid:Subject"],
                configuration["Push:Vapid:PublicKey"],
                configuration["Push:Vapid:PrivateKey"]);
            var pushSub = new WebPush.PushSubscription(subscription.EndpointOrToken, subscription.P256dh, subscription.Auth);
            var json = JsonSerializer.Serialize(new
            {
                id = payload.NotificationId,
                category = payload.Category.ToString(),
                title = payload.Title,
                body = payload.Body,
                actionUrl = payload.ActionUrl ?? "/dashboard",
                roomId = payload.RoomId
            });

            var client = new WebPushClient(httpClientFactory.CreateClient("webpush"));
            await client.SendNotificationAsync(pushSub, json, vapid, ct);
            return new PushDeliveryResult(true);
        }
        catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            logger.LogInformation("Pruning expired WebPush subscription {Id} (HTTP {Status}).", subscription.Id, (int)ex.StatusCode);
            return new PushDeliveryResult(false, SubscriptionExpired: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "WebPush delivery failed for subscription {Id}.", subscription.Id);
            return new PushDeliveryResult(false);
        }
    }
}

public sealed class FcmPushChannel : IPushChannel
{
    private readonly ILogger<FcmPushChannel> _logger;
    private readonly FirebaseMessaging? _messaging;

    public PushPlatform Platform => PushPlatform.AndroidFcm;
    public bool IsConfigured => _messaging is not null;

    public FcmPushChannel(IConfiguration configuration, ILogger<FcmPushChannel> logger)
    {
        _logger = logger;
        var credentialsPath = configuration["Push:Firebase:CredentialsPath"];
        var credentialsJson = configuration["Push:Firebase:CredentialsJson"];
        if (string.IsNullOrWhiteSpace(credentialsPath) && string.IsNullOrWhiteSpace(credentialsJson))
        {
            return;
        }

        try
        {
            var app = FirebaseApp.DefaultInstance;
            if (app is null)
            {
                GoogleCredential credential = !string.IsNullOrWhiteSpace(credentialsJson)
                    ? GoogleCredential.FromJson(credentialsJson)
                    : GoogleCredential.FromFile(credentialsPath!);
                app = FirebaseApp.Create(new AppOptions { Credential = credential });
            }

            _messaging = FirebaseMessaging.GetMessaging(app);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Firebase Admin SDK could not be initialized. Android FCM push is disabled.");
        }
    }

    public async Task<PushDeliveryResult> SendAsync(
        Models.PushSubscription subscription, PushPayload payload, CancellationToken ct)
    {
        if (_messaging is null)
        {
            return new PushDeliveryResult(false);
        }

        try
        {
            var message = new Message
            {
                Token = subscription.EndpointOrToken,
                Notification = new FirebaseAdmin.Messaging.Notification
                {
                    Title = payload.Title,
                    Body = payload.Body
                },
                Android = new AndroidConfig
                {
                    Priority = Priority.High,
                    Notification = new AndroidNotification
                    {
                        ChannelId = "multiplaner_default",
                        ClickAction = "OPEN_MULTIPLANER"
                    }
                },
                Data = new Dictionary<string, string>
                {
                    ["notificationId"] = payload.NotificationId.ToString(),
                    ["category"] = payload.Category.ToString(),
                    ["actionUrl"] = payload.ActionUrl ?? "/dashboard",
                    ["roomId"] = payload.RoomId?.ToString() ?? string.Empty
                }
            };

            await _messaging.SendAsync(message, ct);
            return new PushDeliveryResult(true);
        }
        catch (FirebaseMessagingException ex) when (ex.MessagingErrorCode is MessagingErrorCode.Unregistered or MessagingErrorCode.InvalidArgument)
        {
            _logger.LogInformation("Pruning expired FCM token for subscription {Id} ({Code}).", subscription.Id, ex.MessagingErrorCode);
            return new PushDeliveryResult(false, SubscriptionExpired: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "FCM delivery failed for subscription {Id}.", subscription.Id);
            return new PushDeliveryResult(false);
        }
    }
}

/// <summary>
/// Optional Windows Notification Services (WNS) channel for MSIX-packaged Windows builds.
/// Unpackaged Windows builds receive native Action Center Toasts via SignalR.
/// </summary>
public sealed class WnsPushChannel(
    IConfiguration configuration,
    IHttpClientFactory httpClientFactory,
    ILogger<WnsPushChannel> logger) : IPushChannel
{
    public PushPlatform Platform => PushPlatform.WindowsWns;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(configuration["Push:Wns:ClientId"]) &&
        !string.IsNullOrWhiteSpace(configuration["Push:Wns:ClientSecret"]);

    public async Task<PushDeliveryResult> SendAsync(
        Models.PushSubscription subscription, PushPayload payload, CancellationToken ct)
    {
        if (!IsConfigured)
        {
            return new PushDeliveryResult(false);
        }

        try
        {
            var client = httpClientFactory.CreateClient("wns");
            using var tokenReq = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = configuration["Push:Wns:ClientId"]!,
                ["client_secret"] = configuration["Push:Wns:ClientSecret"]!,
                ["scope"] = "notify.windows.com"
            });

            using var tokenRes = await client.PostAsync("https://login.live.com/accesstoken.srf", tokenReq, ct);
            if (!tokenRes.IsSuccessStatusCode)
            {
                logger.LogWarning("WNS OAuth token request failed with HTTP {Status}.", (int)tokenRes.StatusCode);
                return new PushDeliveryResult(false);
            }

            using var tokenDoc = await JsonDocument.ParseAsync(await tokenRes.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var accessToken = tokenDoc.RootElement.GetProperty("access_token").GetString();
            if (string.IsNullOrWhiteSpace(accessToken))
            {
                return new PushDeliveryResult(false);
            }

            var xml = $"""
                       <toast launch="{WebUtility.HtmlEncode(payload.ActionUrl ?? "/dashboard")}">
                         <visual>
                           <binding template="ToastGeneric">
                             <text>{WebUtility.HtmlEncode(payload.Title)}</text>
                             <text>{WebUtility.HtmlEncode(payload.Body)}</text>
                           </binding>
                         </visual>
                       </toast>
                       """;

            using var req = new HttpRequestMessage(HttpMethod.Post, subscription.EndpointOrToken)
            {
                Content = new StringContent(xml, Encoding.UTF8, "text/xml")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            req.Headers.Add("X-WNS-Type", "wns/toast");

            using var res = await client.SendAsync(req, ct);
            if (res.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                return new PushDeliveryResult(false, SubscriptionExpired: true);
            }

            return new PushDeliveryResult(res.IsSuccessStatusCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "WNS delivery failed for subscription {Id}.", subscription.Id);
            return new PushDeliveryResult(false);
        }
    }
}
