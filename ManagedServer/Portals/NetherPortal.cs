using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Physics;
using Minecraft.Portals;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using Axis = Minecraft.Data.Generated.BlockTypes.NetherPortalBlock.Axis;

namespace ManagedServer.Portals;

/// <summary>An overworld and the nether its portals lead to, and back.</summary>
public sealed record NetherPortalLink(World Overworld, World Nether);

/// <summary>
/// <c>NetherPortalBlock</c>'s portal half: <c>entityInside</c>, <c>getPortalTransitionTime</c> and
/// <c>getPortalDestination</c> with <c>getExitPortal</c> and <c>createDimensionTransition</c>.
/// <p/>
/// Vanilla's destination is "the nether if this is not the nether, otherwise the overworld". Here it is
/// the other world of whichever <see cref="NetherPortalLink"/> holds this one, and a portal in a world no
/// link holds goes nowhere, which is vanilla's answer when the other level does not exist.
/// </summary>
public sealed class NetherPortal : IPortal, IPortalBlock {
    private readonly IReadOnlyList<NetherPortalLink> _links;
    private readonly Func<World, NetherPortalPoi?> _poiOf;

    public NetherPortal(IReadOnlyList<NetherPortalLink> links, Func<World, NetherPortalPoi?> poiOf) {
        _links = links;
        _poiOf = poiOf;
    }

    /// <summary>The <c>players_nether_portal_default_delay</c> game rule.</summary>
    public int PlayerDelay { get; set; } = 80;

    /// <summary>The <c>players_nether_portal_creative_delay</c> game rule, for an invulnerable player.</summary>
    public int CreativePlayerDelay { get; set; }

    public Identifier BlockId => Minecraft.Data.Generated.Block.NetherPortal.Identifier;

    public Box? InsideShape => null;

    public void EntityInside(World world, Vec3<int> pos, IBlock state, Entity entity) {
        if (EntityPortals.CanUsePortal(entity)) {
            EntityPortals.SetAsInsidePortal(entity, this, pos);
        }
    }

    /// <summary>
    /// Zero for anything but a player, so a dropped item or a mob goes through the tick it touches the
    /// portal; a player waits the game rule, which <c>abilities.invulnerable</c> picks between.
    /// </summary>
    public int GetPortalTransitionTime(World world, Entity entity) {
        return entity is Player player
            ? Math.Max(0, player.GameMode is GameMode.Creative or GameMode.Spectator ? CreativePlayerDelay : PlayerDelay)
            : 0;
    }

    public World? Destination(World world, out bool toNether) {
        foreach (NetherPortalLink link in _links) {
            if (ReferenceEquals(link.Nether, world)) {
                toNether = false;
                return link.Overworld;
            }

            if (ReferenceEquals(link.Overworld, world)) {
                toNether = true;
                return link.Nether;
            }
        }

        toNether = false;
        return null;
    }

    public async Task<TeleportTransition?> GetPortalDestination(World currentWorld, Entity entity, Vec3<int> portalEntryPos) {
        World? newWorld = Destination(currentWorld, out bool toNether);
        if (newWorld is null || _poiOf(newWorld) is not { } poi) {
            return null;
        }

        // DimensionType.getTeleportationScale: eight going into the nether, an eighth coming out.
        double scale = currentWorld.Dimension.CoordinateScale / newWorld.Dimension.CoordinateScale;
        Vec3<int> approximateExitPos = WorldBorder.ClampToBounds(entity.Position.X * scale, entity.Position.Y,
            entity.Position.Z * scale);

        // What vanilla reads off the entry side, read now, on the tick the portal fired.
        IBlock entryState = currentWorld.GetBlockOr(portalEntryPos, Minecraft.Data.Generated.Block.Air);
        Axis sourcePortalAxis = entryState is NetherPortalBlock entryPortal ? entryPortal.AxisValue : Axis.X;
        (Axis Axis, Vec3<double> Offset) entry = EntryOffset(currentWorld, entity, portalEntryPos, entryState);
        bool spectator = entity is Player { GameMode: GameMode.Spectator };

        // findClosestPortalPosition reads only chunks that hold a known portal, so only those are loaded
        // before it runs; the ones a new portal needs are loaded if it comes to that. Until a load has to
        // be waited for this is still on the tick that fired, and runs straight through as vanilla does.
        List<Vec3<int>> candidates = poi.InSquare(approximateExitPos, PortalForcer.SearchRadius(toNether));
        Task loads = newWorld.LoadChunks(candidates.Select(p => new Vec2<int>(p.X >> 4, p.Z >> 4)).Distinct().ToArray());
        bool onTick = loads.IsCompleted;
        await loads;

        FoundRectangle? existing = await EntityPortals.OnTick(newWorld, onTick, () => {
            PortalForcer forcer = new(newWorld, poi, []);
            if (forcer.FindClosestPortalPosition(approximateExitPos, toNether) is not { } pos) {
                return (FoundRectangle?)null;
            }

            IBlock portalState = newWorld.GetBlock(pos);
            bool axisIsX = portalState is NetherPortalBlock { AxisValue: Axis.X };
            return BlockUtil.GetLargestRectangleAround(pos, axisIsX, 21, 21,
                p => newWorld.GetBlockOr(p, Minecraft.Data.Generated.Block.Air).StateId == portalState.StateId);
        });

        FoundRectangle exitPortal;
        if (existing is { } found) {
            exitPortal = found;
        } else {
            if (spectator) {
                return null;
            }

            Vec2<int>[] area = PortalForcer.CreationChunks(approximateExitPos).ToArray();
            Vec2<int>[] loadedBefore = area.Where(newWorld.IsChunkLoaded).ToArray();
            loads = newWorld.LoadChunks(area);
            onTick &= loads.IsCompleted;
            await loads;

            FoundRectangle? created = await EntityPortals.OnTick(newWorld, onTick,
                () => new PortalForcer(newWorld, poi, loadedBefore).CreatePortal(approximateExitPos, sourcePortalAxis));
            if (created is null) {
                newWorld.Server.LogAction("Unable to create a portal, likely target out of worldborder");
                return null;
            }

            exitPortal = created.Value;
        }

        return await EntityPortals.OnTick(newWorld, onTick,
            () => CreateDimensionTransition(newWorld, exitPortal, entry.Axis, entry.Offset, entity));
    }

    /// <summary>
    /// <c>getDimensionTransitionFromExit</c>'s first half: where in the entry portal the entity stands. An
    /// entry block that is no longer a portal answers the middle of an X axis portal.
    /// </summary>
    private static (Axis, Vec3<double>) EntryOffset(World world, Entity entity, Vec3<int> portalEntryPos, IBlock blockState) {
        if (blockState is not NetherPortalBlock portal) {
            return (Axis.X, new Vec3<double>(0.5, 0.0, 0.0));
        }

        Axis axis = portal.AxisValue;
        FoundRectangle portalArea = BlockUtil.GetLargestRectangleAround(portalEntryPos, axis == Axis.X, 21, 21,
            pos => world.GetBlockOr(pos, Minecraft.Data.Generated.Block.Air).StateId == blockState.StateId);
        (float width, float height) = Dimensions(entity);
        return (axis, PortalShape.GetRelativePosition(portalArea, axis, entity.Position, width, height));
    }

    /// <summary>
    /// <c>createDimensionTransition</c>: the same place in the exit as in the entry, scaled to the exit's
    /// size, then lifted clear of anything solid. Arriving through a portal that stands across the one
    /// left turns the entity a quarter.
    /// </summary>
    private static TeleportTransition CreateDimensionTransition(World newWorld, FoundRectangle foundRectangle,
        Axis portalAxis, Vec3<double> offset, Entity entity) {
        Vec3<int> bottomLeft = foundRectangle.MinCorner;
        IBlock blockState = newWorld.GetBlockOr(bottomLeft, Minecraft.Data.Generated.Block.Air);
        Axis axis = blockState is NetherPortalBlock portal ? portal.AxisValue : Axis.X;
        double width = foundRectangle.Axis1Size;
        double height = foundRectangle.Axis2Size;
        (float entityWidth, float entityHeight) = Dimensions(entity);
        int outputRotation = portalAxis == axis ? 0 : 90;
        double offsetRight = entityWidth / 2.0 + (width - entityWidth) * offset.X;
        double offsetUp = (height - entityHeight) * offset.Y;
        double offsetForward = 0.5 + offset.Z;
        bool xAligned = axis == Axis.X;
        Vec3<double> targetPos = new(
            bottomLeft.X + (xAligned ? offsetRight : offsetForward),
            bottomLeft.Y + offsetUp,
            bottomLeft.Z + (xAligned ? offsetForward : offsetRight));
        Vec3<double> collisionFreePos = FreePosition.FindCollisionFreePosition(newWorld, targetPos, entityWidth, entityHeight);
        return new TeleportTransition(newWorld, collisionFreePos, Vec3<double>.Zero, outputRotation, 0.0F,
            TeleportTransition.DeltaAndRotation, TeleportTransition.PlayPortalSound);
    }

    /// <summary>
    /// <c>getDimensions(getPose())</c> as far as the poses here go: standing, or a crouching player's
    /// shorter box. Swimming, gliding and sleeping are poses no entity here takes.
    /// </summary>
    private static (float Width, float Height) Dimensions(Entity entity) {
        return entity is Player { Crouching: true } ? (entity.BbWidth, 1.5f) : (entity.BbWidth, entity.BbHeight);
    }
}
