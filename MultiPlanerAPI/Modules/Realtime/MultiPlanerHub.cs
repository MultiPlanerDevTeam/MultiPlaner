using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MultiPlanerAPI.Data;
using MultiPlanerAPI.Modules.Users;

namespace MultiPlanerAPI.Modules.Realtime;

[Authorize]
public sealed class MultiPlanerHub(AppDbContext db) : Hub
{
    public static string UserGroup(int userId) => $"user:{userId}";
    public static string GuestGroup(Guid guestSessionId) => $"guest:{guestSessionId:N}";
    public static string RoomGroup(int roomId) => $"room:{roomId}";

    public override async Task OnConnectedAsync()
    {
        var (userId, guestId) = ResolveActor(Context.User);
        if (userId is { } uid)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(uid), Context.ConnectionAborted);
        }
        else if (guestId is { } gid)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GuestGroup(gid), Context.ConnectionAborted);
        }

        if (userId is not null || guestId is not null)
        {
            var roomIds = await db.RoomMembers.AsNoTracking()
                .Where(m => m.LeftAtUtc == null &&
                            ((userId != null && m.UserId == userId) ||
                             (guestId != null && m.GuestSessionId == guestId)))
                .Select(m => m.RoomId)
                .Distinct()
                .ToListAsync(Context.ConnectionAborted);

            foreach (var roomId in roomIds)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, RoomGroup(roomId), Context.ConnectionAborted);
            }
        }

        await base.OnConnectedAsync();
    }

    public async Task JoinRoomGroup(int roomId)
    {
        var (userId, guestId) = ResolveActor(Context.User);
        if (userId is null && guestId is null)
        {
            return;
        }

        var isMember = await db.RoomMembers.AsNoTracking()
            .AnyAsync(m => m.RoomId == roomId && m.LeftAtUtc == null &&
                           ((userId != null && m.UserId == userId) ||
                            (guestId != null && m.GuestSessionId == guestId)),
                Context.ConnectionAborted);

        if (isMember)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, RoomGroup(roomId), Context.ConnectionAborted);
        }
    }

    public Task LeaveRoomGroup(int roomId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, RoomGroup(roomId), Context.ConnectionAborted);

    private static (int? UserId, Guid? GuestSessionId) ResolveActor(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return (null, null);
        }

        var guestClaim = principal.FindFirstValue(SessionAuthentication.GuestIdClaim);
        if (Guid.TryParse(guestClaim, out var guestId))
        {
            return (null, guestId);
        }

        var userClaim = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(userClaim, out var userId) ? (userId, null) : (null, null);
    }
}
