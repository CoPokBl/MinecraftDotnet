using ManagedServer.Entities.Types;
using ManagedServer.Fluids;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Physics;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Projectiles;

/// <summary>
/// What a projectile asks of the level while it moves: the block at a position, the entities in a box,
/// and whether it is in water. Separate from <see cref="World"/> so a conformance fixture can replay a
/// scene without standing a world up.
/// </summary>
public interface IProjectileLevel {
    FluidBlockData.Entry BlockAt(Vec3<int> pos);

    /// <summary>
    /// <c>Level.getEntities(except, box, predicate)</c>: every entity whose box intersects
    /// <paramref name="box"/>, except <paramref name="except"/>.
    /// </summary>
    IEnumerable<Entity> EntitiesIn(Entity except, Box box, Func<Entity, bool> predicate);

    /// <summary><c>Entity.isInWater</c> as <c>baseTick</c> last left it.</summary>
    bool IsInWater(Entity entity);
}

/// <summary>The live world as a projectile sees it.</summary>
public sealed class WorldProjectileLevel(World world) : IProjectileLevel {
    private static readonly uint AirState = Block.Air.StateId;

    public World World => world;

    public FluidBlockData.Entry BlockAt(Vec3<int> pos) {
        return FluidBlockData.Get(world.Server.Registry, world.GetBlockStateIdOr(pos.X, pos.Y, pos.Z, AirState));
    }

    public IEnumerable<Entity> EntitiesIn(Entity except, Box box, Func<Entity, bool> predicate) {
        return world.Entities.GetEntitiesInBox(box, entity => entity != except && predicate(entity));
    }

    public bool IsInWater(Entity entity) {
        return EntityFluids.IsIn(world, entity, FluidKind.Water);
    }
}
