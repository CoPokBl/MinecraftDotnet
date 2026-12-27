using System.Text.Json;
using Minecraft.Implementations.AnvilWorld;
using Minecraft.Implementations.Storage;
using Minecraft.Registry;
using Minecraft.Schemas;

namespace SurvivalServer;

/// <summary>
/// One directory for the whole world, laid out as vanilla lays one out:
/// <code>
/// world/
///   level.json
///   dimensions/minecraft/overworld/region/r.0.0.mca
///   dimensions/minecraft/overworld/entities/r.0.0.mca
///   dimensions/minecraft/the_nether/region/
///   dimensions/minecraft/the_end/region/
///   players/data/&lt;uuid&gt;.dat
/// </code>
/// Chunks are Anvil region files of vanilla chunk NBT and player files are gzipped NBT under vanilla's
/// key names. <c>level.json</c> stands in for <c>level.dat</c>, which nothing here can write, so a
/// vanilla server will not open the directory as a world even though it can read every region in it.
/// </summary>
public sealed class WorldDirectory {
    private static readonly JsonSerializerOptions Json = new() {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public string Root { get; }
    public LevelData Level { get; }

    private string LevelPath => Path.Join(Root, "level.json");

    public string PlayerDataDirectory => Path.Join(Root, "players", "data");

    private WorldDirectory(string root, LevelData level) {
        Root = root;
        Level = level;
    }

    public static WorldDirectory Open(string root, long? seed) {
        Directory.CreateDirectory(root);
        string levelPath = Path.Join(root, "level.json");

        LevelData level;
        if (File.Exists(levelPath)) {
            level = JsonSerializer.Deserialize<LevelData>(File.ReadAllText(levelPath), Json)
                    ?? throw new InvalidDataException($"{levelPath} is empty.");
        } else {
            level = new LevelData { Seed = seed ?? Random.Shared.NextInt64() };
        }

        WorldDirectory directory = new(root, level);
        directory.SaveLevel();
        return directory;
    }

    /// <summary>The chunk store for one dimension: vanilla chunk NBT in its region directory.</summary>
    public CodecTerrainStore OpenDimension(Identifier dimension, MinecraftRegistry registry) {
        string regions = Path.Join(Root, "dimensions", dimension.Namespace, dimension.Key, "region");
        return new CodecTerrainStore(new AnvilChunkCodec(registry), new AnvilRegionBlobStore(regions));
    }

    /// <summary>The entity store for one dimension: vanilla's entity chunks, in <c>entities/</c> beside <c>region/</c>.</summary>
    public EntityChunkStore OpenEntities(Identifier dimension) {
        string entities = Path.Join(Root, "dimensions", dimension.Namespace, dimension.Key, "entities");
        return new EntityChunkStore(new AnvilRegionBlobStore(entities));
    }

    /// <summary>Written to a temporary file and moved, so a crash mid write keeps the previous one.</summary>
    public void SaveLevel() {
        string temporary = LevelPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(Level, Json));
        File.Move(temporary, LevelPath, true);
    }
}

public sealed class LevelData {
    public long Seed { get; set; }

    /// <summary>Null until the first start has looked for somewhere to stand.</summary>
    public SpawnPoint? Spawn { get; set; }

    /// <summary>Vanilla's game time, which this server also uses as the time of day.</summary>
    public long Time { get; set; }
}

public sealed record SpawnPoint(int X, int Y, int Z);
