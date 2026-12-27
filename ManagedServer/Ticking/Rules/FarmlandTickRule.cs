using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Physics;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking.Rules;

/// <summary>
/// <c>FarmlandBlock</c>: wet while water is within four blocks across and one up, drying a step per
/// random tick when it is not, and going back to dirt once dry with nothing growing on it, or straight
/// away when something solid is put on top. The trampling half is <c>FarmlandTrampleFeature</c>.
/// </summary>
/// <remarks>
/// <c>isRainingAt</c> is false everywhere: there is no weather.
/// </remarks>
public sealed class FarmlandTickRule : IBlockTickRule {
    private static readonly Identifier MaintainsFarmland = "minecraft:maintains_farmland";

    public BlockClass VanillaClass => BlockClass.FarmlandBlock;

    /// <summary>A scheduled tick comes from <c>updateShape</c> when the block above changed.</summary>
    public void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!Growth.CanSurvive(world, state, pos)) {
            TurnToBaseBlock(state, world, pos);
        }
    }

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (state is not IMoist farmland) {
            return;
        }

        int moisture = farmland.Moisture;
        if (!IsNearWater(world, pos)) {
            if (moisture > 0) {
                Growth.Set(world, pos, farmland.WithMoisture(moisture - 1), flags: BlockUpdateFlags.Clients);
            } else if (!ShouldMaintainFarmland(world, pos)) {
                TurnToBaseBlock(state, world, pos);
            }
        } else if (moisture < 7) {
            Growth.Set(world, pos, farmland.WithMoisture(7), flags: BlockUpdateFlags.Clients);
        }
    }

    /// <summary>
    /// <c>turnToBaseBlock</c>: dirt, after <c>pushEntitiesUp</c> lifts anything standing in the sixteenth
    /// the block grows by onto its new top.
    /// </summary>
    public static void TurnToBaseBlock(IBlock state, World world, Vec3<int> pos) {
        Box grown = new(pos.X, pos.Y + 15.0 / 16.0, pos.Z, pos.X + 1.0, pos.Y + 1.0, pos.Z + 1.0);
        foreach (Entity entity in world.Entities.GetEntitiesInBox(grown, _ => true)) {
            double top = pos.Y + 1.0;
            if (entity.Position.Y < top) {
                entity.Teleport(entity.Position.WithY(top));
            }
        }

        Growth.Set(world, pos, Block.Dirt);
    }

    private static bool ShouldMaintainFarmland(World world, Vec3<int> pos) {
        return Growth.InTag(world, MaintainsFarmland, Growth.At(world, pos.Above()));
    }

    /// <summary>
    /// <c>isNearWater</c>: any water, still or flowing, in the box four out and one up, which is
    /// <c>FluidTags.WATER</c> exactly.
    /// </summary>
    public static bool IsNearWater(World world, Vec3<int> pos) {
        return Growth.CountIn(world, pos.Offset(-4, 0, -4), pos.Offset(4, 1, 4),
            block => FluidState.Of(block).Kind == FluidKind.Water, 1) > 0;
    }
}
