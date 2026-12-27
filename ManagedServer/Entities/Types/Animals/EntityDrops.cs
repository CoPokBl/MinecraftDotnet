using ManagedServer.Worlds;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Animals;

public static class EntityDrops {
    /// <summary>
    /// <c>Entity.spawnAtLocation</c>: a stack at the entity's feet, raised by <paramref name="offsetY"/>,
    /// with <c>ItemEntity</c>'s constructor push drawn from the level's random.
    /// </summary>
    public static ItemEntity? SpawnAtLocation(World world, Entity entity, ItemStack stack, float offsetY = 0.0f) {
        return SpawnAtLocation(world, entity.Position, stack, offsetY);
    }

    public static ItemEntity? SpawnAtLocation(World world, Vec3<double> position, ItemStack stack, float offsetY = 0.0f) {
        if (stack.IsAir()) {
            return null;
        }

        ItemEntity item = world.DropItem(position + new Vec3<double>(0.0, offsetY, 0.0), stack);
        item.Velocity = new Vec3<double>(
            world.Random.NextDouble() * 0.2 - 0.1,
            0.2,
            world.Random.NextDouble() * 0.2 - 0.1);
        return item;
    }
}
