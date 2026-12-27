using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Portals;

/// <summary>
/// <c>PortalProcessor</c>: one entity's time inside one kind of portal.
/// <p/>
/// The count goes up one a tick while the entity stays inside and comes down <b>four</b> a tick once it
/// steps out, so stepping out briefly costs little and the processor is only dropped once the count is
/// back at zero. The comparison is a post increment, so a transition time of 80 fires on the 81st tick
/// inside, and a time of zero fires on the first.
/// </summary>
public sealed class PortalProcessor(IPortal portal, Vec3<int> portalEntryPosition) {
    public Vec3<int> EntryPosition { get; private set; } = portalEntryPosition;
    public int PortalTime { get; private set; }
    public bool InsidePortalThisTick { get; set; } = true;

    public bool ProcessPortalTeleportation(World world, Entity entity, bool allowedToTeleport) {
        if (!InsidePortalThisTick) {
            DecayTick();
            return false;
        }

        InsidePortalThisTick = false;
        return allowedToTeleport && PortalTime++ >= portal.GetPortalTransitionTime(world, entity);
    }

    public Task<TeleportTransition?> GetPortalDestination(World world, Entity entity) {
        return portal.GetPortalDestination(world, entity, EntryPosition);
    }

    private void DecayTick() {
        PortalTime = Math.Max(PortalTime - 4, 0);
    }

    public bool HasExpired => PortalTime <= 0;

    public void UpdateEntryPosition(Vec3<int> entryPosition) {
        EntryPosition = entryPosition;
    }

    public bool IsSamePortal(IPortal other) => ReferenceEquals(portal, other);
}
