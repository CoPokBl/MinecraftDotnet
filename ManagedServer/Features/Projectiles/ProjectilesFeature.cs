using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Projectiles;
using ManagedServer.Events;
using ManagedServer.Projectiles;
using ManagedServer.Worlds;
using Minecraft;
using Minecraft.Implementations.Tags;

namespace ManagedServer.Features.Projectiles;

/// <summary>
/// Runs every <see cref="Projectile"/>: its own tick, then its <see cref="ProjectileTracker"/>, once a
/// server tick, which is <c>ServerLevel.tick</c>'s entity loop followed by <c>ChunkMap</c>'s
/// <c>sendChanges</c>. Without it a projectile hangs where it was spawned; <c>PhysicsFeature</c> leaves
/// projectiles to this.
/// </summary>
/// <remarks>
/// A projectile is not ticked on the tick it was spawned, as vanilla's entity list does not visit an
/// entity added part way through the loop. It also counts down the arrows stuck in living entities,
/// which is <c>LivingEntity.tick</c>'s, since it is arrows that put them there.
/// </remarks>
public class ProjectilesFeature : ScopedFeature {
    private static readonly Tag<int> RemoveArrowTimeTag = new("managedserver:projectiles:remove_arrow_time");

    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in e.Server.Worlds) {
                Tick(world, e.Server.CurrentTick);
            }
        });
    }

    private static void Tick(World world, ulong currentTick) {
        WorldProjectileLevel level = new(world);
        Entity[] entities = world.Entities.GetEntities();

        foreach (Entity entity in entities) {
            if (entity is Projectile projectile && projectile.SpawnTick < currentTick && !projectile.IsRemoved
                && world.IsChunkLoaded(World.GetChunkPos(projectile.Position))) {
                projectile.RunTick(level);
            }
            else if (entity is LivingEntity living) {
                TickArrowCount(living);
            }
        }

        foreach (Entity entity in world.Entities.GetEntities()) {
            if (entity is Projectile { IsRemoved: false } projectile) {
                projectile.Tracker.SendChanges();
            }
        }
    }

    /// <summary>
    /// <c>LivingEntity.tick</c>'s arrow count: one falls out every thirty seconds less a second for each
    /// arrow still in.
    /// </summary>
    private static void TickArrowCount(LivingEntity living) {
        int count = living.Meta.ArrowsInEntity ?? 0;
        if (count <= 0) {
            return;
        }

        int removeArrowTime = living.GetTagOrDefault(RemoveArrowTimeTag, 0);
        if (removeArrowTime <= 0) {
            removeArrowTime = 20 * (30 - count);
        }

        removeArrowTime--;
        living.SetTag(RemoveArrowTimeTag, removeArrowTime);
        if (removeArrowTime <= 0) {
            living.Meta = living.Meta with { ArrowsInEntity = count - 1 };
        }
    }
}
