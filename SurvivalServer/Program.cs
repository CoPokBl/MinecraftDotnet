using System.Runtime.InteropServices;
using ManagedServer;
using ManagedServer.Features;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Impl;
using ManagedServer.Loot;
using ManagedServer.Portals;
using ManagedServer.Recipes;
using ManagedServer.Terrain;
using ManagedServer.Terrain.Data;
using ManagedServer.Worlds;
using Minecraft.Implementations.Storage;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using SurvivalServer;
using SurvivalServer.Features;

ServerConfig config = ServerConfig.Load(args.Length > 0 ? args[0] : "server.json");
IDatapackSource pack = await OpenDatapack(config.Datapack);
WorldDirectory directory = WorldDirectory.Open(config.World, config.Seed);
long seed = directory.Level.Seed;

Console.WriteLine($"World {Path.GetFullPath(directory.Root)}, seed {seed}.");

ManagedMinecraftServer server = new() { ViewDistance = config.ViewDistance };

DatapackCraftingRecipes recipes = DatapackCraftingRecipes.Load(pack, server.Registry);
server.AddFeatures(SurvivalFeatures.Server(config.OnlineMode, DatapackBlockLoot.Load(pack), recipes,
    DatapackEntityLoot.Load(pack, server.Registry)));
server.AddFeatures(ManagedMinecraftServer.HungerBundle(config.Difficulty));
server.AddFeatures(ManagedMinecraftServer.HostileMobsBundle(config.Difficulty, DatapackBlockLoot.Load(pack)));
server.AddFeatures(ManagedMinecraftServer.DurabilityBundle);
server.AddFeatures(ManagedMinecraftServer.ExplosivesBundle);
server.GameRules.MobGriefing = config.MobGriefing;
server.GameRules.TntExplodes = config.TntExplodes;
server.AddFeatures(ManagedMinecraftServer.FarmingBundle(pack));

(Identifier Id, VanillaTerrainGenerator Generator, bool FastLava)[] dimensions = [
    ("minecraft:overworld", VanillaTerrainGenerator.Overworld(pack, seed), false),
    // Vanilla's LavaFluid reads ultraWarm, which only the nether's dimension type sets.
    ("minecraft:the_nether", VanillaTerrainGenerator.Nether(pack, seed), true),
    ("minecraft:the_end", VanillaTerrainGenerator.End(pack, seed), false)
];

List<CodecTerrainStore> stores = [];
List<EntityChunkStore> entityStores = [];
Dictionary<Identifier, World> worlds = [];

foreach ((Identifier id, VanillaTerrainGenerator generator, bool fastLava) in dimensions) {
    generator.WithCarvers().WithFeatures().WithStructures();

    CodecTerrainStore store = directory.OpenDimension(id, server.Registry);
    stores.Add(store);

    World world = server.CreateWorld(new PersistentTerrainProvider(store, generator.AsProvider()), id);
    world.Time = (int)directory.Level.Time;
    world.Difficulty = config.Difficulty;
    world.BlockTicks.RandomTickSpeed = config.RandomTickSpeed;
    world.BlockTicks.SimulationDistance = config.SimulationDistance;

    // FlowingFluid.beforeDestroyingBlock drops what the flow washes away, so this is on.
    world.AddFeature(new LiquidsFeature(fastLava: fastLava, dropDestroyedBlocks: true));
    world.AddFeature(new WorldPersistenceFeature(store));
    world.AddFeature(new SaveOnShutdownFeature());

    // Mobs and dropped items in entities/ beside region/, and the animals a chunk is given when it is
    // first generated.
    EntityChunkStore entityStore = directory.OpenEntities(id);
    entityStores.Add(entityStore);
    world.AddFeature(new EntityPersistenceFeature(entityStore));
    world.AddFeature(new ChunkGenerationSpawnFeature(generator));

    // Ongoing spawning and despawning; the world spawn only holds spawns off in its own dimension.
    Identifier dimension = id;
    world.AddFeatures(ManagedMinecraftServer.NaturalSpawningBundle(generator, config.Difficulty,
        () => dimension == "minecraft:overworld" && directory.Level.Spawn is { } at ? new Vec3<int>(at.X, at.Y, at.Z) : null));

    worlds[id] = world;
}

World overworld = worlds["minecraft:overworld"];

if (directory.Level.Spawn == null) {
    Console.WriteLine("Looking for a spawn point...");
    directory.Level.Spawn = await SpawnFinder.Find(overworld, dimensions[0].Generator.SeaLevel + 1);
    directory.SaveLevel();
}

SpawnPoint spawn = directory.Level.Spawn;
Console.WriteLine($"Spawn is {spawn.X}, {spawn.Y}, {spawn.Z}.");

DaylightCycleFeature daylight = new(directory.Level.Time);
PlayerDataFeature players = new(directory.PlayerDataDirectory, () => spawn) {
    DefaultGameMode = config.DefaultGameMode
};
AutosaveFeature autosave = new(TimeSpan.FromSeconds(config.AutosaveSeconds));

server.AddFeature(daylight);
server.AddFeature(players);
server.AddFeature(new WorldSpawnFeature(overworld, () => spawn));

// Nether portals between the overworld and the nether, end portals into the end, and out of the end to
// the same spawn WorldSpawnFeature respawns players at.
server.AddFeatures(ManagedMinecraftServer.PortalsBundle(overworld, worlds["minecraft:the_nether"],
    worlds["minecraft:the_end"], () => new WorldSpawn(overworld, new Vec3<int>(spawn.X, spawn.Y, spawn.Z))));
server.AddFeature(autosave);

// Players that are not named by a file join the overworld. PlayerDataFeature runs first and moves
// anyone whose file names another dimension.
server.Events.AddListener<ManagedServer.Events.PlayerPreLoginEvent>(e => e.World ??= overworld);

// Once per autosave, which reports once per world, so the overworld's is the one acted on.
autosave.Saved += (world, report) => {
    if (!report.Success) {
        Console.WriteLine($"Autosave of {world.DimensionId} failed: {report}");
    }

    if (ReferenceEquals(world, overworld)) {
        players.SaveAll();
        SaveLevel();
    }
};

int stopping = 0;
TaskCompletionSource shutdownComplete = new(TaskCreationOptions.RunContinuationsAsynchronously);
void Shutdown() {
    if (Interlocked.Exchange(ref stopping, 1) == 1) {
        return;
    }

    Console.WriteLine("Stopping...");
    players.SaveAll();
    SaveLevel();

    // Worlds save from SaveOnShutdownFeature, inside Stop.
    server.Stop();

    foreach (CodecTerrainStore store in stores) {
        store.Dispose();
    }

    foreach (EntityChunkStore store in entityStores) {
        store.Dispose();
    }

    shutdownComplete.TrySetResult();
}

void SaveLevel() {
    directory.Level.Time = daylight.Time;
    directory.SaveLevel();
}

// SIGTERM as well as Ctrl+C, because that is what a service manager or container runtime stops with.
using PosixSignalRegistration interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, OnSignal);
using PosixSignalRegistration terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSignal);

void OnSignal(PosixSignalContext context) {
    context.Cancel = true;
    Shutdown();
}

server.Start();
_ = server.ListenTcp(config.Port);
Console.WriteLine($"Listening on {config.Port}. Type \"stop\" or press Ctrl+C to save and exit.");

_ = Task.Run(() => {
    while (Console.ReadLine() is { } line) {
        if (line.Trim().Equals("stop", StringComparison.OrdinalIgnoreCase)) {
            Shutdown();
            return;
        }
    }
});

await server.WaitForExitAsync();

// The tick thread ends as Stop begins, before the worlds have saved, so returning here would end the
// process part way through the save.
if (Volatile.Read(ref stopping) == 1) {
    await shutdownComplete.Task;
}

return 0;

static async Task<IDatapackSource> OpenDatapack(string? path) {
    if (path == null) {
        Console.WriteLine("Reading worldgen, loot tables and recipes from the vanilla server jar, "
                          + "which is downloaded and cached if it is not already.");
        return await VanillaDatapack.Download();
    }

    return Directory.Exists(path) ? new DirectoryDatapack(path) : new ZipDatapack(path);
}
