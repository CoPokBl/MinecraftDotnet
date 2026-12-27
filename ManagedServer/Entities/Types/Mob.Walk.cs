using ManagedServer.Worlds;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Attributes;
using Attribute = Minecraft.Data.Generated.Attribute;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types;

public partial class Mob {
    /// <summary>
    /// <c>PathfinderMob.getWalkTargetValue</c>: how much the mob likes a block as somewhere to stroll to.
    /// The random position pickers keep the highest of ten candidates, so this is a preference rather than
    /// a filter. Zero for most mobs, which makes the first acceptable candidate win.
    /// </summary>
    public virtual float WalkTargetValue(Vec3<int> pos) {
        return 0.0f;
    }

    /// <summary>
    /// <c>LevelReader.getPathfindingCostFromLightLevels</c>: half less the brightness curve at the
    /// position, so darkness scores below zero. The brightness is the time-of-day darkened one.
    /// </summary>
    public static float PathfindingCostFromLightLevels(World world, Vec3<int> pos) {
        return Monsters.Monster.LevelLightLevelDependentMagicValue(world, pos) - 0.5f;
    }

    /// <summary>
    /// <c>finalizeSpawn</c> for a mob placed by an item or a command: <c>Mob</c>'s follow range bonus and
    /// handedness, drawn from the level's random, as vanilla's are. A subclass that decides a variant
    /// does so before calling this, in vanilla's order.
    /// </summary>
    public virtual void FinalizeSpawn(World world) {
        RandomSource random = world.Random;
        AddAttributeModifier(Attribute.FollowRange, new AttributeModifier(RandomSpawnBonusId,
            random.Triangle(0.0, 0.11485000000000001), AttributeOperation.AddMultipliedBase));
        LeftHanded = random.NextFloat() < 0.05f;
    }

    /// <summary><c>Mob.RANDOM_SPAWN_BONUS_ID</c>.</summary>
    public static readonly Identifier RandomSpawnBonusId = "minecraft:random_spawn_bonus";

    /// <summary>
    /// <c>Entity.setXRot</c>: the pitch is wrapped by 360 and clamped to straight up or down, so a control
    /// that turns past the vertical stops there.
    /// </summary>
    public void SetXRot(float xRot) {
        if (float.IsFinite(xRot)) {
            Pitch = Angle.FromDegrees(Math.Clamp(xRot % 360.0f, -90.0f, 90.0f));
        }
    }
}
