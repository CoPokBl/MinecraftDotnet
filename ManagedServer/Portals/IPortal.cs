using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Portals;

/// <summary>
/// Vanilla's <c>Portal</c> interface: what a portal block answers once an entity has stood in it long
/// enough. One instance stands for one kind of portal, and <see cref="PortalProcessor.IsSamePortal"/>
/// compares instances, as vanilla compares block instances.
/// </summary>
public interface IPortal {
    /// <summary><c>getPortalTransitionTime</c>: how many ticks inside before it fires. Zero by default.</summary>
    public int GetPortalTransitionTime(World world, Entity entity) => 0;

    /// <summary>
    /// <c>getPortalDestination</c>, or null to go nowhere. Asynchronous where vanilla is not, because
    /// finding or building an exit loads chunks and a chunk here is loaded off the tick. Whatever it
    /// reads or writes in a world it does on the tick, after the loads; the entity stays where it is
    /// until the task completes.
    /// </summary>
    public Task<TeleportTransition?> GetPortalDestination(World world, Entity entity, Vec3<int> portalEntryPos);
}

/// <summary>
/// The <c>entityInside</c> of a portal block: what an entity found inside one of its cells does.
/// Registered on <see cref="PortalBlocks"/>, which is what finds the cells an entity is in.
/// </summary>
public interface IPortalBlock {
    /// <summary>The block this speaks for.</summary>
    public Identifier BlockId { get; }

    /// <summary>
    /// <c>getEntityInsideCollisionShape</c> in block local coordinates, or null for the whole cell, which
    /// is <c>Shapes.block()</c> and needs no shape test. An end portal answers its own slab of a shape,
    /// so an entity has to reach down into it rather than merely touch the top of the cell.
    /// </summary>
    public Box? InsideShape { get; }

    public void EntityInside(World world, Vec3<int> pos, IBlock state, Entity entity);
}
