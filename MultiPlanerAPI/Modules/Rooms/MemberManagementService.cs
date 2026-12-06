using Microsoft.EntityFrameworkCore;
using MultiPlanerAPI.Infrastructure;
using MultiPlanerAPI.Modules.Notifications;
using MultiPlanerAPI.Modules.Realtime;
using MultiPlanerAPI.Modules.Users;
using MultiPlanerSharedModels.Contracts.Notifications;
using MultiPlanerSharedModels.Contracts.Realtime;
using MultiPlanerSharedModels.Contracts.Rooms;

namespace MultiPlanerAPI.Modules.Rooms;

public sealed class MemberManagementService(
    RoomMutationService mutations,
    CurrentActor actor,
    TimeProvider clock,
    IRealtimeBroadcaster realtime,
    INotificationPublisher notifications)
{
    public Task ChangeRoleAsync(int roomId, int memberId, ChangeMemberRoleRequest request, CancellationToken ct)
    {
        return MutateAsync(roomId, memberId, request.RowVersion, false, request.IsAdmin, ct);
    }

    public Task RemoveAsync(int roomId, int memberId, RemoveMemberRequest request, CancellationToken ct)
    {
        return MutateAsync(roomId, memberId, request.RowVersion, true, false, ct);
    }

    private async Task MutateAsync(int roomId, int memberId, byte[] version, bool remove, bool admin, CancellationToken ct)
    {
        var result = await mutations.ExecuteAsManagerAsync(roomId, async (db, room, manager) =>
        {
            var member = await db.RoomMembers.SingleOrDefaultAsync(
                             m => m.RoomId == roomId && m.Id == memberId && m.LeftAtUtc == null, ct)
                         ?? throw new ApiException(404, "member_not_found", "Active member not found.");
            if (member.UserId == room.OwnerUserId)
            {
                throw new ApiException(403, "owner_protected", "The owner cannot be removed or demoted.");
            }

            if (member.IsAdmin && room.OwnerUserId != actor.UserId)
            {
                throw new ApiException(403, "room_owner_required", "Only the owner may manage administrators.");
            }

            ApiException.RequireVersion(member.RowVersion, version, "Member changed. Reload and retry.");

            if (!remove && admin && member.UserId is null)
            {
                throw new ApiException(400, "guest_cannot_be_admin", "Guests cannot become administrators.");
            }

            if (remove)
            {
                await RoomMembershipService.DeactivateMemberAsync(db, member, clock.GetUtcNow(), ct);
            }
            else
            {
                member.IsAdmin = admin;
            }

            db.Entry(member).Property(m => m.UpdatedAtUtc).IsModified = true;
            await db.SaveChangesAsync(ct);
            return (RoomName: room.Name, ManagerId: manager.Id, TargetUserId: member.UserId, TargetGuestId: member.GuestSessionId, TargetMuted: member.NotificationsMuted);
        }, ct);

        await realtime.NotifyRoomChangedAsync(
            roomId, RealtimeEntityTypes.Member, remove ? "removed" : "roleChanged", memberId, result.ManagerId, ct);

        if (remove)
        {
            await realtime.NotifyMemberRemovedAsync(
                roomId, memberId, result.TargetUserId, result.TargetGuestId, "removed_by_manager", ct);

            if (result.TargetUserId is { } targetUserId)
            {
                await notifications.PublishToUserAsync(new DirectNotificationRequest(
                    targetUserId,
                    NotificationCategory.Membership,
                    $"Removed from {result.RoomName}",
                    $"You were removed from \"{result.RoomName}\".",
                    ActionUrl: "/rooms",
                    RoomName: result.RoomName), ct);
            }
        }
        else if (result.TargetUserId is { } targetUserId && !result.TargetMuted)
        {
            var roleText = admin ? "an administrator" : "a regular member";
            await notifications.PublishToUserAsync(new DirectNotificationRequest(
                targetUserId,
                NotificationCategory.Membership,
                $"Role updated in {result.RoomName}",
                $"You are now {roleText} in \"{result.RoomName}\".",
                RoomId: roomId,
                ActionUrl: $"/calendar/{roomId}",
                RoomName: result.RoomName), ct);
        }
    }
}
