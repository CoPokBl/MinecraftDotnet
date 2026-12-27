using ManagedServer.Worlds;

namespace ManagedServer.Physics;

/// <summary>
/// The part of a mob's own <c>tick</c> override that vanilla runs before calling <c>super.tick()</c>, and
/// so before <c>LivingEntity.aiStep</c>. <see cref="EntityPhysics.Tick"/> runs that aiStep, so this is
/// called from there, ahead of it; an entity's own <c>Tick</c> runs after the physics pass and would
/// read what the goals decided this tick rather than last tick.
/// </summary>
public interface IPreLivingTick {
    /// <summary>An entity that takes itself out of the world here is not stepped any further.</summary>
    public void PreLivingTick(World world);
}
