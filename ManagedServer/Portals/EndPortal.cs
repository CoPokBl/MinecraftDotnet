using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Implementations.Tags;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;
using Block = Minecraft.Data.Generated.Block;

namespace ManagedServer.Portals;

/// <summary>
/// vanilla's <c>LevelData.RespawnData</c>: the world spawn, which is where the end's exit portal sends
/// anything that is not a player and, unless something says otherwise, every player too.
/// </summary>
public sealed record WorldSpawn(World World, Vec3<int> Position, float Yaw = 0f, float Pitch = 0f);

/// <summary>
/// <c>EndPortalBlock</c>'s portal half. Into the end it goes to the arrival platform at 100 49 0, which it
/// builds first; out of the end it goes to the world spawn, and a player's first exit plays the credits
/// on the way.
/// <p/>
/// The end is a world given to it, as the nether is to <see cref="NetherPortal"/>: an end portal in that
/// world leads out, and one anywhere else it is registered leads in.
/// </summary>
public sealed class EndPortal : IPortal, IPortalBlock {
    /// <summary><c>ServerLevel.END_SPAWN_POINT</c>.</summary>
    public static readonly Vec3<int> EndSpawnPoint = new(100, 50, 0);

    /// <summary>
    /// <c>ServerPlayer.seenCredits</c>, which vanilla saves with the player. A consumer that persists
    /// players saves this too, or every player sees the credits again after a restart.
    /// </summary>
    public static readonly Tag<bool> SeenCreditsTag = new("minecraftdotnet:seen_credits");

    /// <summary><c>ServerPlayer.wonGame</c>: in the credits, and out of every world until the client asks back.</summary>
    internal static readonly Tag<bool> WonGameTag = new("minecraftdotnet:won_game");

    private readonly World _end;
    private readonly Func<WorldSpawn> _worldSpawn;
    private readonly Func<Player, TeleportTransition> _playerRespawn;

    /// <param name="playerRespawn">
    /// <c>ServerPlayer.findRespawnPositionAndUseSpawnBlock</c>: where a player leaving the end goes. Null
    /// for the world spawn, as a player with no bed or anchor gets it.
    /// </param>
    public EndPortal(World end, Func<WorldSpawn> worldSpawn, Func<Player, TeleportTransition>? playerRespawn = null) {
        _end = end;
        _worldSpawn = worldSpawn;
        _playerRespawn = playerRespawn ?? DefaultRespawn;
    }

    public Identifier BlockId => Block.EndPortal.Identifier;

    /// <summary><c>Block.column(16, 6, 12)</c>, the slab an entity has to reach into.</summary>
    public Box? InsideShape { get; } = new Box(0.0, 6.0 / 16.0, 0.0, 1.0, 12.0 / 16.0, 1.0);

    /// <summary>
    /// <c>EndPortalBlock.entityInside</c>. A player in the end who has not seen the credits is not sent
    /// through the portal at all: the credits play, and the trip happens when the client asks to respawn.
    /// </summary>
    public void EntityInside(World world, Vec3<int> pos, IBlock state, Entity entity) {
        if (!EntityPortals.CanUsePortal(entity) || IsInCredits(entity)) {
            return;
        }

        if (ReferenceEquals(world, _end) && entity is Player player && !SeenCredits(player)) {
            ShowEndCredits(player);
        } else {
            EntityPortals.SetAsInsidePortal(entity, this, pos);
        }
    }

    public static bool SeenCredits(Player player) => player.HasTag(SeenCreditsTag) && player.GetTag(SeenCreditsTag);

    public static bool IsInCredits(Entity entity) => entity.HasTag(WonGameTag) && entity.GetTag(WonGameTag);

    /// <summary>
    /// <c>ServerPlayer.showEndCredits</c>. Vanilla takes the player out of the level outright; here the
    /// player stays in the end, hidden from everyone else and ignored by every portal, because their
    /// connection's events are routed through the world they are in and the respawn request has to be
    /// heard.
    /// </summary>
    public static void ShowEndCredits(Player player) {
        if (IsInCredits(player)) {
            return;
        }

        player.SetTag(WonGameTag, true);
        player.ViewableRule = _ => false;
        player.SendPacket(new ClientBoundGameEventPacket { Event = GameEvent.WinGame, Value = 0f });
        player.SetTag(SeenCreditsTag, true);
    }

    /// <summary>
    /// The won game half of <c>handleClientCommand</c>'s respawn: <c>PlayerList.respawn</c> keeping all of
    /// the player's data, to wherever the player would respawn. Returns false for a player who was not in
    /// the credits.
    /// </summary>
    public bool RespawnAfterCredits(Player player) {
        if (!IsInCredits(player)) {
            return false;
        }

        player.SetTag(WonGameTag, false);
        player.ViewableRule = _ => true;
        TeleportTransition respawn = _playerRespawn(player);
        EntityPortals.MovePlayer(player, respawn.NewWorld, respawn.Position, respawn.YRot, respawn.XRot,
            ClientBoundRespawnPacket.DataKeptTypes.Attributes, alwaysRespawn: true);

        // Health goes out again however the respawn went, setHealth(getHealth()).
        player.Health = player.Health;
        return true;
    }

    private TeleportTransition DefaultRespawn(Player player) {
        WorldSpawn spawn = _worldSpawn();
        return new TeleportTransition(spawn.World,
            new Vec3<double>(spawn.Position.X + 0.5, spawn.Position.Y, spawn.Position.Z + 0.5),
            Vec3<double>.Zero, spawn.Yaw, spawn.Pitch, TeleportFlags.None);
    }

    public async Task<TeleportTransition?> GetPortalDestination(World currentWorld, Entity entity, Vec3<int> portalEntryPos) {
        bool fromEnd = ReferenceEquals(currentWorld, _end);

        if (!fromEnd) {
            Vec3<int> origin = EndSpawnPoint.WithY(EndSpawnPoint.Y - 1);
            Task loads = _end.LoadChunks(PlatformChunks(origin).ToArray());
            bool onTick = loads.IsCompleted;
            await loads;

            return await EntityPortals.OnTick(_end, onTick, () => {
                CreateEndPlatform(_end, origin, dropResources: true);

                // A player arrives a block lower than anything else, standing on the obsidian rather than
                // a block above it.
                Vec3<double> spawnPos = new(EndSpawnPoint.X + 0.5, EndSpawnPoint.Y, EndSpawnPoint.Z + 0.5);
                if (entity is Player) {
                    spawnPos = spawnPos.WithY(spawnPos.Y - 1.0);
                }

                // Direction.WEST.toYRot(), and the pitch kept.
                return new TeleportTransition(_end, spawnPos, Vec3<double>.Zero, 90.0f, 0.0f,
                    TeleportFlags.RelativeVelocity | TeleportFlags.RelativePitch, TeleportTransition.PlayPortalSound);
            });
        }

        if (entity is Player player) {
            return _playerRespawn(player);
        }

        WorldSpawn spawn = _worldSpawn();
        Task spawnLoad = spawn.World.LoadChunk(new Vec2<int>(spawn.Position.X >> 4, spawn.Position.Z >> 4));
        bool spawnOnTick = spawnLoad.IsCompleted;
        await spawnLoad;

        return await EntityPortals.OnTick(spawn.World, spawnOnTick, () => {
            // Entity.adjustSpawnLocation: on top of the column at the world spawn, ignoring leaves.
            int height = MotionBlockingNoLeavesHeight(spawn.World, spawn.Position.X, spawn.Position.Z);
            Vec3<double> spawnPos = new(spawn.Position.X + 0.5, height, spawn.Position.Z + 0.5);
            return new TeleportTransition(spawn.World, spawnPos, Vec3<double>.Zero, spawn.Yaw, spawn.Pitch,
                TeleportTransition.DeltaAndRotation, TeleportTransition.PlayPortalSound);
        });
    }

    /// <summary>
    /// <c>EndPlatformFeature.createEndPlatform</c>: five by five of obsidian under three layers of air,
    /// writing only where the block is not already right. Called from a portal it drops what it clears,
    /// so a player who built on the platform gets their blocks back.
    /// </summary>
    public static void CreateEndPlatform(World world, Vec3<int> origin, bool dropResources) {
        for (int dz = -2; dz <= 2; dz++) {
            for (int dx = -2; dx <= 2; dx++) {
                for (int dy = -1; dy < 3; dy++) {
                    Vec3<int> pos = new(origin.X + dx, origin.Y + dy, origin.Z + dz);
                    IBlock block = dy == -1 ? Block.Obsidian : Block.Air;
                    if (world.GetBlock(pos).Identifier == block.Identifier) {
                        continue;
                    }

                    if (dropResources) {
                        world.DestroyBlock(pos, true);
                    }

                    world.SetBlock(pos, block);
                }
            }
        }
    }

    private static IEnumerable<Vec2<int>> PlatformChunks(Vec3<int> origin) {
        for (int cz = (origin.Z - 2) >> 4; cz <= (origin.Z + 2) >> 4; cz++) {
            for (int cx = (origin.X - 2) >> 4; cx <= (origin.X + 2) >> 4; cx++) {
                yield return new Vec2<int>(cx, cz);
            }
        }
    }

    private static int MotionBlockingNoLeavesHeight(World world, int x, int z) {
        for (int y = world.MaxY - 1; y >= world.MinY; y--) {
            uint state = world.GetBlockStateIdOr(x, y, z, Block.Air.StateId);
            if ((HeightmapStates.FlagsOf(state, world.Server.Registry) & HeightmapStates.MotionBlockingNoLeaves) != 0) {
                return y + 1;
            }
        }

        return world.MinY;
    }
}
