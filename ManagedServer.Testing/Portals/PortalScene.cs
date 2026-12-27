using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Implementations.Server.Connections;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Packets;
using Minecraft.Schemas;
using Minecraft.Schemas.Blocks.BlockEnums;
using Minecraft.Schemas.Vec;
using Axis = Minecraft.Data.Generated.BlockTypes.NetherPortalBlock.Axis;

namespace ManagedServer.Testing.Portals;

/// <summary>
/// An overworld, a nether and an end, each a flat floor of one block with air above, for the portal
/// fixtures. The overworld's floor top is y 0, the nether's y 64 and the end's y 40.
/// </summary>
internal sealed class PortalScene {
    public const int OverworldFloor = 0;
    public const int NetherFloor = 64;
    public const int EndFloor = 40;

    private sealed class Floor(int minY, int floorTop, uint state) : PerBlockTerrainProvider {
        public override uint GetBlock(int x, int y, int z) => y + minY <= floorTop ? state : Block.Air.StateId;
    }

    private sealed class Empty : PerBlockTerrainProvider {
        public override uint GetBlock(int x, int y, int z) => Block.Air.StateId;
    }

    public sealed class RecordingConnection : PlayerConnection {
        public readonly List<MinecraftPacket> Sent = [];

        protected override void SendPacketInternal(MinecraftPacket packet) {
            lock (Sent) {
                Sent.Add(packet);
            }
        }

        public override void InitialiseEncryption() { }
        public override Task HandlePackets() => Task.CompletedTask;
        public override void Disconnect() { }
    }

    public readonly ManagedMinecraftServer Server;
    public readonly World Overworld;
    public readonly World Nether;
    public readonly World End;

    public PortalScene(bool emptyNether = false, params ScopedFeature[] features) {
        Server = ManagedMinecraftServer.New();
        Server.LogAction = _ => { };

        Overworld = Server.CreateWorld(new Floor(-64, OverworldFloor, Block.Stone.StateId), "minecraft:overworld",
            new FullBrightLightingProvider());
        Nether = Server.CreateWorld(
            emptyNether ? new Empty() : new Floor(0, NetherFloor, Block.Netherrack.StateId),
            "minecraft:the_nether", new FullBrightLightingProvider());
        End = Server.CreateWorld(new Floor(0, EndFloor, Block.EndStone.StateId), "minecraft:the_end",
            new FullBrightLightingProvider());

        foreach (ScopedFeature feature in features) {
            Server.FeatureHandler.AddFeature(feature);
        }

        Load(Overworld, -1, 1);
    }

    public static void Load(World world, int from, int to) {
        for (int x = from; x <= to; x++) {
            for (int z = from; z <= to; z++) {
                world.LoadChunk(new Vec2<int>(x, z)).Wait(TimeSpan.FromSeconds(30));
            }
        }
    }

    /// <summary>One server tick: the scheduler, every entity, and the portal pass.</summary>
    public void Tick() {
        Server.Events.CallEvent(new ServerTickEvent {
            Delta = TimeSpan.Zero,
            TargetDelta = TimeSpan.FromMilliseconds(50),
            Server = Server
        });
    }

    /// <summary>Ticks until the condition holds, giving chunk loads off the tick time to land.</summary>
    public bool TickUntil(Func<bool> done, int maxTicks = 400) {
        for (int i = 0; i < maxTicks; i++) {
            if (done()) {
                return true;
            }

            Tick();
            Thread.Sleep(5);
        }

        return done();
    }

    /// <summary>
    /// An obsidian frame standing on <paramref name="floorTop"/> with an interior of
    /// <paramref name="width"/> by <paramref name="height"/> whose bottom corner of least x or z is
    /// <paramref name="interiorMin"/>. Corners included unless asked not to.
    /// </summary>
    public static void BuildFrame(World world, Vec3<int> interiorMin, Axis axis, int width, int height,
        bool corners = true) {
        for (int i = -1; i <= width; i++) {
            for (int j = -1; j <= height; j++) {
                bool edge = i == -1 || i == width || j == -1 || j == height;
                bool corner = (i == -1 || i == width) && (j == -1 || j == height);
                if (!edge || (corner && !corners)) {
                    continue;
                }

                world.SetBlock(Along(interiorMin, axis, i, j), Block.Obsidian);
            }
        }
    }

    public static Vec3<int> Along(Vec3<int> interiorMin, Axis axis, int across, int up) {
        return axis == Axis.X
            ? new Vec3<int>(interiorMin.X + across, interiorMin.Y + up, interiorMin.Z)
            : new Vec3<int>(interiorMin.X, interiorMin.Y + up, interiorMin.Z + across);
    }

    public static int CountPortalBlocks(World world, Vec3<int> min, Vec3<int> max, Identifier block) {
        int count = 0;
        for (int x = min.X; x <= max.X; x++) {
            for (int y = min.Y; y <= max.Y; y++) {
                for (int z = min.Z; z <= max.Z; z++) {
                    if (world.GetBlockOr(new Vec3<int>(x, y, z), Block.Air).Identifier == block) {
                        count++;
                    }
                }
            }
        }

        return count;
    }

    public Player NewPlayer(World world, Vec3<double> at, out RecordingConnection connection) {
        connection = new RecordingConnection();
        Player player = new(Server, connection, "tester") {
            GameMode = GameMode.Survival,
            Position = at
        };
        player.SetWorld(world);
        return player;
    }

    /// <summary>The twelve frames of a stronghold portal room around a three by three interior.</summary>
    public static List<(Vec3<int> Pos, EndPortalFrameBlock Frame)> EndFrameRing(Vec3<int> interiorMin) {
        List<(Vec3<int>, EndPortalFrameBlock)> ring = [];
        for (int i = 0; i < 3; i++) {
            ring.Add((new Vec3<int>(interiorMin.X + i, interiorMin.Y, interiorMin.Z - 1),
                Block.EndPortalFrame with { Facing = Direction.South }));
            ring.Add((new Vec3<int>(interiorMin.X + i, interiorMin.Y, interiorMin.Z + 3),
                Block.EndPortalFrame with { Facing = Direction.North }));
            ring.Add((new Vec3<int>(interiorMin.X - 1, interiorMin.Y, interiorMin.Z + i),
                Block.EndPortalFrame with { Facing = Direction.East }));
            ring.Add((new Vec3<int>(interiorMin.X + 3, interiorMin.Y, interiorMin.Z + i),
                Block.EndPortalFrame with { Facing = Direction.West }));
        }

        return ring;
    }

    public static IBlock At(World world, Vec3<int> pos) => world.GetBlock(pos);
}
