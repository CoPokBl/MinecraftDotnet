using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;
using ManagedServer.Features.Impl;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// <c>ExperienceOrb.award</c> at an exact position, for experience that is not a block's: a death or a
/// birth. The split into orbs is <see cref="BlockExperienceFeature.ExperienceValue"/>'s.
/// </summary>
public static class ExperienceOrbs {
    /// <summary>
    /// <c>ExperienceOrb.awardWithDirection</c> with no direction. <b>Divergence:</b> vanilla first tries
    /// to fold each orb into an existing one of the same value nearby (<c>tryMergeToExisting</c>, which
    /// bumps a count the orb carries). There is no orb count here, so every orb is its own entity; the
    /// player gets the same total. The <c>nextInt(40)</c> that picks the merge candidate is still drawn
    /// from the level's random so the draws after it line up.
    /// </summary>
    public static void Award(World world, Vec3<double> position, int amount) {
        while (amount > 0) {
            int value = BlockExperienceFeature.ExperienceValue(amount);
            amount -= value;
            world.Random.NextInt(40);
            Spawn(world, position, value);
        }
    }

    /// <summary>
    /// <c>ExperienceOrb</c>'s constructor with no direction: a random yaw and a scatter, from the orb's
    /// own random. The unstick step for an orb spawned inside a block is left out.
    /// </summary>
    public static Entity Spawn(World world, Vec3<double> position, int value) {
        Entity orb = new(EntityType.ExperienceOrb);
        RandomSource random = orb.Random;

        orb.Position = position;
        orb.Yaw = Angle.FromDegrees(random.NextFloat() * 360.0f);
        orb.Velocity = new Vec3<double>(
            (random.NextDouble() * 0.2 - 0.1) * 2.0,
            random.NextDouble() * 0.2 * 2.0,
            (random.NextDouble() * 0.2 - 0.1) * 2.0);

        world.Spawn(orb);
        orb.Meta = new ExperienceOrbMeta(value);
        return orb;
    }
}
