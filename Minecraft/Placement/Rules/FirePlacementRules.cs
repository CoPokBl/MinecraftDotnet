using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Fluids;
using Minecraft.Placement.Helpers;
using Minecraft.Portals;
using Minecraft.Schemas;
using Minecraft.Schemas.Blocks.BlockEnums;
using Minecraft.Schemas.Vec;
using Axis = Minecraft.Data.Generated.BlockTypes.NetherPortalBlock.Axis;

namespace Minecraft.Placement.Rules;

/// <summary>
/// <c>BaseFireBlock</c>, shared by fire and soul fire: which of the two a lighter makes, and
/// <c>onPlace</c>, where fire written into an empty obsidian frame becomes a nether portal.
/// <p/>
/// <b><see cref="OpensPortals"/> is vanilla's <c>inPortalDimension</c></b>, which upstream is "this level
/// is the overworld or the nether". There is no such fixed pair here, so it means "a world
/// <c>NetherPortalFeature</c> links", and the rules in <see cref="VanillaPlacementRules"/> answer false:
/// fire is fire, and opening portals is the feature's to bring and to take away. It registers copies
/// answering true, scoped to its worlds.
/// <p/>
/// Fire never burns out, spreads or goes out in the rain, because all of that is <c>FireBlock.tick</c>
/// and nothing registers a tick rule for fire.
/// </summary>
public abstract class BaseFirePlacementRule : IBlockPlacementRule {
    public abstract BlockClass VanillaClass { get; }

    /// <summary>Whether fire placed in this world lights an empty frame. See the class summary.</summary>
    public bool OpensPortals { get; init; }

    /// <summary><c>BaseFireBlock.getStateForPlacement</c>: fire or soul fire by what is below.</summary>
    public virtual IBlock? GetStateForPlacement(IBlock block, IBlockPlaceContext context) {
        return GetState(context.World, context.PlacePos);
    }

    public virtual bool CanSurvive(IBlock block, IPlacementLevel world, Vec3<int> pos) => true;

    public virtual IBlock UpdateShape(IBlock block, IPlacementLevel world, Vec3<int> pos, BlockFace toNeighbour,
        Vec3<int> neighbourPos, IBlock neighbourState) => block;

    /// <summary>
    /// <c>BaseFireBlock.onPlace</c>. The portal is tried along X first whatever the lighter faced; it is
    /// <see cref="CanBePlacedAt"/> that prefers the player's axis, and only to decide whether fire may go
    /// there at all. A frame that opens is filled with portal blocks over the fire, and nothing else here
    /// runs. Otherwise fire that cannot stay where it was written is removed straight away.
    /// </summary>
    public virtual void OnPlace(IBlock state, IPlacementLevel world, Vec3<int> pos, IBlock oldState) {
        if (oldState.Identifier == state.Identifier) {
            return;
        }

        if (InPortalDimension(world)) {
            PortalShape? shape = PortalShape.FindEmptyPortalShape(world, pos, Axis.X);
            if (shape is not null) {
                shape.CreatePortalBlocks(world);
                return;
            }
        }

        IBlockPlacementRule? rule = world.PlacementRuleFor(state);
        if (rule is not null && !rule.CanSurvive(state, world, pos)) {
            // Level.removeBlock: what is left is the position's fluid, which for fire is none.
            world.SetBlock(pos, FluidState.Of(world.GetBlock(pos)).ToBlock());
        }
    }

    /// <summary>
    /// <c>BaseFireBlock.inPortalDimension</c>, asked of the world through the fire rule that speaks for
    /// it, since the answer is a registration rather than a fact about the world.
    /// </summary>
    public static bool InPortalDimension(IPlacementLevel world) {
        return world.PlacementRuleFor(Block.Fire) is BaseFirePlacementRule { OpensPortals: true };
    }

    /// <summary>
    /// <c>BaseFireBlock.getState</c>: soul fire over a soul fire base, otherwise fire as
    /// <c>FireBlock.getStateForPlacement(level, pos)</c> makes it.
    /// </summary>
    public static IBlock GetState(IPlacementLevel world, Vec3<int> pos) {
        IBlock below = world.GetBlock(pos.WithY(pos.Y - 1));
        return SoulFirePlacementRule.CanSurviveOnBlock(world, below)
            ? Block.SoulFire
            : FirePlacementRule.StateFor(world, pos);
    }

    /// <summary>
    /// <c>BaseFireBlock.canBePlacedAt</c>, what flint and steel and a fire charge ask before lighting.
    /// Only air takes fire. Then either the fire would survive there, or the position is inside an empty
    /// portal frame, which is how a frame floating in the air with nothing flammable around it lights.
    /// </summary>
    public static bool CanBePlacedAt(IPlacementLevel world, Vec3<int> pos, Direction forwardDirection) {
        IBlock state = world.GetBlock(pos);
        if (!state.Air) {
            return false;
        }

        IBlock fire = GetState(world, pos);
        IBlockPlacementRule? rule = world.PlacementRuleFor(fire);
        return rule is null || rule.CanSurvive(fire, world, pos) || IsPortal(world, pos, forwardDirection);
    }

    /// <summary>
    /// <c>BaseFireBlock.isPortal</c>. It answers for the <b>first</b> frame neighbour it finds in
    /// <c>Direction.values()</c> order and does not look at the rest. The preferred axis is the one
    /// across the player's facing, so a player looking straight at a frame lights it along its face.
    /// <p/>
    /// Upstream a vertical facing picks the axis at random; a lighter's facing is always horizontal, so
    /// that branch is unreachable from either item and is not ported.
    /// </summary>
    private static bool IsPortal(IPlacementLevel world, Vec3<int> pos, Direction forwardDirection) {
        if (!InPortalDimension(world)) {
            return false;
        }

        foreach (BlockFace face in Directions.All) {
            IBlock state = world.GetBlock(pos.GetBlockTowards(face));
            if (PortalShape.IsFrame(world, state)) {
                Direction across = forwardDirection.CounterClockWise();
                Axis preferredAxis = across is Direction.East or Direction.West ? Axis.X : Axis.Z;
                return PortalShape.FindEmptyPortalShape(world, pos, preferredAxis) is not null;
            }
        }

        return false;
    }
}

/// <summary>
/// <c>FireBlock</c>. Burns on a sturdy top face, or anywhere beside something flammable, in which case
/// it draws as clinging to the flammable sides.
/// </summary>
public sealed class FirePlacementRule : BaseFirePlacementRule {
    public override BlockClass VanillaClass => BlockClass.FireBlock;

    /// <summary>
    /// <c>FireBlock.getStateForPlacement(BlockPlaceContext)</c>, which overrides the base and so never
    /// makes soul fire.
    /// </summary>
    public override IBlock? GetStateForPlacement(IBlock block, IBlockPlaceContext context) {
        return StateFor(context.World, context.PlacePos);
    }

    /// <summary>
    /// <c>FireBlock.getStateForPlacement(BlockGetter, BlockPos)</c>. The side flags are set only when
    /// the block below neither burns nor holds the fire up; fire standing on a floor has none of them.
    /// </summary>
    public static IBlock StateFor(IPlacementLevel world, Vec3<int> pos) {
        Vec3<int> below = pos.WithY(pos.Y - 1);
        IBlock belowState = world.GetBlock(below);
        if (FireFlammability.CanBurn(belowState) || PlacementHelpers.FaceSturdy(world, below, BlockFace.PosY)) {
            return Block.Fire;
        }

        // PROPERTY_BY_DIRECTION over Direction.values(), which has no entry for down.
        return Block.Fire with {
            North = FireFlammability.CanBurn(world.GetBlock(pos.GetBlockTowards(BlockFace.NegZ))),
            South = FireFlammability.CanBurn(world.GetBlock(pos.GetBlockTowards(BlockFace.PosZ))),
            West = FireFlammability.CanBurn(world.GetBlock(pos.GetBlockTowards(BlockFace.NegX))),
            East = FireFlammability.CanBurn(world.GetBlock(pos.GetBlockTowards(BlockFace.PosX))),
            Up = FireFlammability.CanBurn(world.GetBlock(pos.GetBlockTowards(BlockFace.PosY)))
        };
    }

    public override bool CanSurvive(IBlock block, IPlacementLevel world, Vec3<int> pos) {
        return PlacementHelpers.FaceSturdy(world, pos.WithY(pos.Y - 1), BlockFace.PosY)
               || IsValidFireLocation(world, pos);
    }

    /// <summary>
    /// Any neighbour at all, recomputed in full. <c>getStateWithAge</c> goes through
    /// <c>BaseFireBlock.getState</c>, so fire whose floor becomes soul sand turns into soul fire, and the
    /// age is carried only while it stays fire.
    /// </summary>
    public override IBlock UpdateShape(IBlock block, IPlacementLevel world, Vec3<int> pos, BlockFace toNeighbour,
        Vec3<int> neighbourPos, IBlock neighbourState) {
        if (!CanSurvive(block, world, pos)) {
            return Block.Air;
        }

        IBlock state = GetState(world, pos);
        return state is FireBlock fire && block is IAged aged ? fire with { Age = aged.Age } : state;
    }

    /// <summary><c>FireBlock.isValidFireLocation</c>: something flammable on any of the six sides.</summary>
    private static bool IsValidFireLocation(IPlacementLevel world, Vec3<int> pos) {
        foreach (BlockFace face in Directions.All) {
            if (FireFlammability.CanBurn(world.GetBlock(pos.GetBlockTowards(face)))) {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// <c>SoulFireBlock</c>. Burns only over a soul fire base, and on anything else goes out the moment a
/// neighbour changes, rather than waiting for a tick.
/// </summary>
public sealed class SoulFirePlacementRule : BaseFirePlacementRule {
    private static readonly Identifier SoulFireBaseBlocks = "minecraft:soul_fire_base_blocks";

    public override BlockClass VanillaClass => BlockClass.SoulFireBlock;

    public override bool CanSurvive(IBlock block, IPlacementLevel world, Vec3<int> pos) {
        return CanSurviveOnBlock(world, world.GetBlock(pos.WithY(pos.Y - 1)));
    }

    public override IBlock UpdateShape(IBlock block, IPlacementLevel world, Vec3<int> pos, BlockFace toNeighbour,
        Vec3<int> neighbourPos, IBlock neighbourState) {
        return CanSurvive(block, world, pos) ? Block.SoulFire : Block.Air;
    }

    /// <summary><c>SoulFireBlock.canSurviveOnBlock</c>, a tag test.</summary>
    public static bool CanSurviveOnBlock(IPlacementLevel world, IBlock state) {
        return world.IsInBlockTag(SoulFireBaseBlocks, state.Identifier);
    }
}

/// <summary>
/// <c>NetherPortalBlock</c>. A portal block breaks when the frame stops being a complete portal, which
/// it learns through the shape cascade: one obsidian block mined is one portal block told, and the air it
/// becomes tells the next, until the whole sheet is gone.
/// <p/>
/// A change across the portal's own plane is ignored outright, which is what lets a player stand in it
/// or a block be placed against its face; so is a neighbour that is itself portal, which is why the
/// collapse runs from the broken edge rather than every block searching at once.
/// </summary>
public sealed class NetherPortalPlacementRule : IBlockPlacementRule {
    public BlockClass VanillaClass => BlockClass.NetherPortalBlock;

    public IBlock UpdateShape(IBlock block, IPlacementLevel world, Vec3<int> pos, BlockFace toNeighbour,
        Vec3<int> neighbourPos, IBlock neighbourState) {
        if (block is not NetherPortalBlock portal) {
            return block;
        }

        Axis axis = portal.AxisValue;
        bool updateIsX = toNeighbour is BlockFace.NegX or BlockFace.PosX;
        bool updateIsZ = toNeighbour is BlockFace.NegZ or BlockFace.PosZ;
        bool wrongAxis = (axis == Axis.X && updateIsZ) || (axis == Axis.Z && updateIsX);

        return !wrongAxis && neighbourState.Identifier != Block.NetherPortal.Identifier
                          && !PortalShape.FindAnyShape(world, pos, axis).IsComplete()
            ? Block.Air
            : block;
    }
}
