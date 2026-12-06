using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MultiPlanerAPI.Modules.Notifications;
using MultiPlanerAPI.Modules.Users;
using MultiPlanerSharedModels.Contracts.Common;
using MultiPlanerSharedModels.Contracts.Notifications;

namespace MultiPlanerAPI.Controllers;

[ApiController]
[Route("api/me/notifications")]
[Authorize(Policy = SessionAuthentication.RegisteredUserPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NotificationsController(NotificationService notifications) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<NotificationListResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NotificationListResponse>> List(
        [FromQuery] PageRequest pagination,
        [FromQuery] bool unreadOnly = false,
        CancellationToken ct = default)
    {
        return Ok(await notifications.ListAsync(pagination, unreadOnly, ct));
    }

    [HttpPost("{id:long}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkRead(long id, CancellationToken ct)
    {
        await notifications.MarkReadAsync(id, ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        await notifications.MarkAllReadAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        await notifications.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteAll(CancellationToken ct)
    {
        await notifications.DeleteAllAsync(ct);
        return NoContent();
    }

    [HttpGet("preferences")]
    [ProducesResponseType<NotificationPreferencesResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NotificationPreferencesResponse>> GetPreferences(CancellationToken ct)
    {
        return Ok(await notifications.GetPreferencesAsync(ct));
    }

    [HttpPut("preferences")]
    [ProducesResponseType<NotificationPreferencesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<NotificationPreferencesResponse>> UpdatePreferences(
        UpdateNotificationPreferencesRequest request, CancellationToken ct)
    {
        return Ok(await notifications.UpdatePreferencesAsync(request, ct));
    }

    [HttpGet("vapid-public-key")]
    [ProducesResponseType<VapidPublicKeyResponse>(StatusCodes.Status200OK)]
    public ActionResult<VapidPublicKeyResponse> VapidPublicKey()
    {
        return Ok(notifications.GetVapidPublicKey());
    }

    [HttpPost("subscriptions")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RegisterSubscription(
        RegisterPushSubscriptionRequest request, CancellationToken ct)
    {
        await notifications.RegisterPushSubscriptionAsync(request, ct);
        return NoContent();
    }

    [HttpDelete("subscriptions")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UnregisterSubscription(
        [FromBody] UnregisterPushSubscriptionRequest request, CancellationToken ct)
    {
        await notifications.UnregisterPushSubscriptionAsync(request, ct);
        return NoContent();
    }

    [HttpPost("test")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SendTest(CancellationToken ct)
    {
        await notifications.SendTestNotificationAsync(ct);
        return NoContent();
    }
}
