using System.Security.Claims;
using MultiPlanerAPI.Infrastructure;

namespace MultiPlanerAPI.Modules.Users;

public sealed class CurrentActor(IHttpContextAccessor accessor)
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public int? UserId => Extract(Principal).UserId;
    public Guid? GuestSessionId => Extract(Principal).GuestSessionId;

    public int RequireUserId()
    {
        return UserId ??
               throw new ApiException(StatusCodes.Status403Forbidden, "registered_user_required",
                   "A registered account is required.");
    }

    internal static (int? UserId, Guid? GuestSessionId) Extract(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return (null, null);
        }

        if (Guid.TryParse(principal.FindFirstValue(SessionAuthentication.GuestIdClaim), out var guestId))
        {
            return (null, guestId);
        }

        return int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? (userId, null)
            : (null, null);
    }
}
