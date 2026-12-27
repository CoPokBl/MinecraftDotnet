using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Features.Basic;
using Minecraft.Implementations.Server.Connections;
using Minecraft.Packets;
using ManagedServer.Terrain.Data;
using ManagedServer.Ticking;
using ManagedServer.Ticking.Rules;
using ManagedServer.Worlds;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Lighting;
using Minecraft.Placement;
using Minecraft.Registry;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;
using System.Collections;

namespace ManagedServer.Testing.Ticking;

/// <summary>
/// The same light everywhere, settable between calls, which is what the growth harness stubs
/// <c>getRawBrightness</c> with.
/// </summary>
internal sealed class ConstantLightingProvider : ILightingProvider {
    public int Sky { get; set; } = 15;
    public int Block { get; set; }

    public LightData GetLighting(Vec2<int> chunkPos, ChunkData chunk, Func<Vec2<int>, ChunkData?>? neighborLookup,
        MinecraftRegistry registry, bool hasSkyLight) {
        int sections = chunk.Sections.Length + 2;
        BitArray all = new(sections, true);
        return new LightData {
            SkyLightMask = all,
            BlockLightMask = all,
            EmptySkyLightMask = new BitArray(sections),
            EmptyBlockLightMask = new BitArray(sections),
            SkyLight = Filled(sections, Sky),
            BlockLight = Filled(sections, Block)
        };
    }

    private static byte[][] Filled(int sections, int level) {
        byte[][] arrays = new byte[sections][];
        for (int i = 0; i < sections; i++) {
            arrays[i] = new byte[2048];
            Array.Fill(arrays[i], (byte)(level | level << 4));
        }

        return arrays;
    }

    public void Invalidate(Vec2<int> chunkPos) { }
}

/// <summary>A pack with nothing in it, for rules that are never asked to place a feature.</summary>
internal sealed class EmptyDatapack : IDatapackSource {
    public IEnumerable<DatapackEntry> Entries(string registryPath, string extension = ".json") => [];

    public Stream Open(string path) => throw new FileNotFoundException(path);

    public string Describe() => "empty";
}

/// <summary>
/// A void world with every vanilla placement, tick and bone meal rule, a constant light level, and the
/// chunks around the origin loaded.
/// </summary>
internal sealed class GrowthScene {
    /// <summary>Where the growth harness puts the block it ticks.</summary>
    public static readonly Vec3<int> Origin = new(8, 64, 8);

    public readonly ManagedMinecraftServer Server;
    public readonly World World;
    public readonly ConstantLightingProvider Light = new();

    public GrowthScene(IDatapackSource? pack = null, ILightingProvider? lighting = null) {
        GrowthFeatures features = new(pack ?? new EmptyDatapack());
        Server = ManagedMinecraftServer.New();
        Server.LogAction = _ => { };
        Server.FeatureHandler.AddFeature(new VanillaPlacementRulesFeature());
        Server.FeatureHandler.AddFeature(new VanillaBlockTicksFeature(VanillaBlockTicks.All(features)));
        Server.FeatureHandler.AddFeature(new VanillaBonemealRulesFeature(VanillaBonemealRules.All(features)));
        World = Server.CreateWorld(new VoidProvider(), "minecraft:overworld", lighting ?? Light);

        for (int x = -1; x <= 1; x++) {
            for (int z = -1; z <= 1; z++) {
                World.LoadChunk(new Vec2<int>(x, z)).Wait(TimeSpan.FromSeconds(30));
            }
        }
    }

    /// <summary>Writes a state exactly, with no shape cascade and no <c>onPlace</c>.</summary>
    public void Put(Vec3<int> pos, Minecraft.Data.Blocks.IBlock block) {
        World.SetBlock(pos, block, flags: BlockUpdateFlags.KnownShape | BlockUpdateFlags.SkipOnPlace);
    }

    public IBlockTickRule? TickRule(Minecraft.Data.Blocks.IBlock block) => Server.BlockTickRules.For(block, World);

    public IBonemealableRule? BonemealRule(Minecraft.Data.Blocks.IBlock block) => Server.BonemealRules.For(block, World);

    private sealed class SilentConnection : PlayerConnection {
        protected override void SendPacketInternal(MinecraftPacket packet) { }
        public override void InitialiseEncryption() { }
        public override Task HandlePackets() => Task.CompletedTask;
        public override void Disconnect() { }
    }

    /// <summary>A player standing over the origin, which is what makes the chunks around it tick.</summary>
    public Player AddPlayer() {
        Player player = new(Server, new SilentConnection(), "farmer") {
            Position = new Vec3<double>(Origin.X + 0.5, Origin.Y + 1, Origin.Z + 0.5),
            OnGround = true
        };
        player.SetWorld(World);
        return player;
    }

    /// <summary>One server tick, with the game time moved on first.</summary>
    public void Tick() {
        typeof(ManagedMinecraftServer).GetProperty(nameof(ManagedMinecraftServer.CurrentTick))!
            .SetValue(Server, Server.CurrentTick + 1);
        Server.Events.CallEvent(new ServerTickEvent {
            Delta = TimeSpan.Zero, TargetDelta = TimeSpan.FromMilliseconds(50), Server = Server
        });
    }
}

internal static class TestPositions {
    public static Vec3<int> Offset(this Vec3<int> pos, int x, int y, int z) => new(pos.X + x, pos.Y + y, pos.Z + z);

    public static Vec3<int> Above(this Vec3<int> pos, int by = 1) => new(pos.X, pos.Y + by, pos.Z);

    public static Vec3<int> Below(this Vec3<int> pos, int by = 1) => new(pos.X, pos.Y - by, pos.Z);
}
