using Microsoft.EntityFrameworkCore;
using MultiPlanerAPI.Data;
using MultiPlanerAPI.Infrastructure;
using MultiPlanerAPI.Models;
using MultiPlanerAPI.Modules.Realtime;
using MultiPlanerAPI.Modules.Users;
using MultiPlanerSharedModels.Contracts.Realtime;

namespace MultiPlanerAPI.Modules.Rooms;

public sealed class RoomMembershipService(
    RoomMutationService mutations,
    CurrentActor actor,
    TimeProvider clock,
    IRealtimeBroadcaster realtime)
{
    public async Task LeaveAsync(int roomId, CancellationToken ct)
    {
        var leftMemberId = await mutations.ExecuteAsync(roomId, async (db, room) =>
        {
            var userId = actor.UserId;
            var guestId = actor.GuestSessionId;
            var member = await db.RoomMembers.SingleOrDefaultAsync(
                             m => m.RoomId == roomId &&
                                  ((userId != null && m.UserId == userId) ||
                                   (guestId != null && m.GuestSessionId == guestId)),
                             ct)
                         ?? throw new ApiException(404, "room_not_found", "Room not found.");

            if (room.OwnerUserId == userId)
            {
                throw new ApiException(409, "owner_cannot_leave", "The owner cannot leave their room.");
            }

            if (member.LeftAtUtc is not null)
            {
                return (int?)null;
            }

            await DeactivateMemberAsync(db, member, clock.GetUtcNow(), ct);
            await db.SaveChangesAsync(ct);
            return (int?)member.Id;
        }, ct);

        if (leftMemberId is { } memberId)
        {
            await realtime.NotifyRoomChangedAsync(roomId, RealtimeEntityTypes.Member, "left", memberId, memberId, ct);
        }
    }

    internal static async Task DeactivateMemberAsync(
        AppDbContext db, RoomMember member, DateTimeOffset now, CancellationToken ct)
    {
        member.LeftAtUtc = now;
        member.IsAdmin = false;
        member.IsFavourite = false;
        if (member.UserId is { } userId)
        {
            await db.UserFolderRooms
                .Where(a => a.OwnerUserId == userId && a.RoomId == member.RoomId)
                .ExecuteDeleteAsync(ct);
        }
    }
}
