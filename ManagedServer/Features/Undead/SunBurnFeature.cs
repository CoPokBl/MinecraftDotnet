using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Fluids;
using ManagedServer.Items;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using EnvironmentAttribute = Minecraft.Data.Generated.EnvironmentAttribute;

namespace ManagedServer.Features.Undead;

/// <summary>
/// The undead burn by day, <c>Mob.burnUndead</c>: every mob in <c>minecraft:burn_in_daylight</c>, each
/// tick it is in bright light under open sky while the world's timeline says monsters burn, is set alight
/// for eight seconds; a helmet takes the sun instead and wears for it. The burning itself is fire like
/// any other and hurts through <c>LavaDamageFeature</c>.
/// </summary>
/// <remarks>
/// Vanilla runs it at the end of <c>Mob.aiStep</c>; it runs here once a tick for every mob, which is the
/// same tick and a different place in it. There is no weather, so rain never stops it.
/// </remarks>
public class SunBurnFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is Mob mob && BurnsInDaylight(world.Server.Registry, mob)) {
                        BurnUndead(world, mob);
                    }
                }
            }
        });
    }

    public static bool BurnsInDaylight(MinecraftRegistry registry, Mob mob) {
        return registry.EntityTypes.Tags.Contains(registry, MonsterTags.BurnInDaylight, mob.Type.Identifier);
    }

    /// <summary><c>burnUndead</c>.</summary>
    public static void BurnUndead(World world, Mob mob) {
        if (!mob.IsAlive || !IsSunBurnTick(world, mob)) {
            return;
        }

        ItemStack sunBlocker = mob.GetEquipmentItem(EquipmentSlot.Helmet);
        if (!sunBlocker.IsAir()) {
            if (sunBlocker.IsDamageableItem()) {
                mob.HurtAndBreak(EquipmentSlot.Helmet, mob.Random.NextInt(2));
            }

            return;
        }

        EntityFluids.IgniteForTicks(mob, Mth.Floor(8.0f * 20.0f));
    }

    /// <summary>
    /// <c>isSunBurnTick</c>: the random draw is only made when the light is worth more than half, so a mob
    /// in the shade draws nothing.
    /// </summary>
    public static bool IsSunBurnTick(World world, Mob mob) {
        if (!world.EnvironmentValue(EnvironmentAttribute.GameplayMonstersBurn, mob.Position)) {
            return false;
        }

        Vec3<int> roundedPos = new(Mth.Floor(mob.Position.X), Mth.Floor(mob.Position.Y + (float)mob.Type.EyeHeight),
            Mth.Floor(mob.Position.Z));
        float br = world.IsBlockLoaded(roundedPos) ? Monster.LevelLightLevelDependentMagicValue(world, roundedPos) : 0.0f;
        bool inNonBurnableBlock = EntityFluids.IsIn(world, mob, FluidKind.Water) || InPowderSnow(world, mob);
        return SunBurnDecision(br, mob.Random, inNonBurnableBlock, () => world.CanSeeSky(roundedPos));
    }

    /// <summary>
    /// The condition at the end of <c>isSunBurnTick</c>, in its order: the light, then the draw, then
    /// the block, then the sky, each asked only if what came before passed.
    /// </summary>
    public static bool SunBurnDecision(float br, RandomSource random, bool inNonBurnableBlock, Func<bool> canSeeSky) {
        return br > 0.5f && random.NextFloat() * 30.0f < (br - 0.4f) * 2.0f && !inNonBurnableBlock && canSeeSky();
    }

    /// <summary>
    /// <c>isInPowderSnow || wasInPowderSnow</c>, read off the blocks the box is in now. Vanilla keeps the
    /// flag from the last time the entity's block effects ran, so this agrees except on the tick a mob
    /// steps out.
    /// </summary>
    private static bool InPowderSnow(World world, Mob mob) {
        Minecraft.Physics.Box box = new Minecraft.Physics.Box(mob.BoundingBox).Translate(mob.Position);
        for (int x = Mth.Floor(box.MinX); x <= Mth.Floor(box.MaxX); x++) {
            for (int y = Mth.Floor(box.MinY); y <= Mth.Floor(box.MaxY); y++) {
                for (int z = Mth.Floor(box.MinZ); z <= Mth.Floor(box.MaxZ); z++) {
                    if (world.GetBlockOr(new Vec3<int>(x, y, z), Block.Air).Identifier == Block.PowderSnow.Identifier) {
                        return true;
                    }
                }
            }
        }

        return false;
    }
}
