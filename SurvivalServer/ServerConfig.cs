using System.Text.Json;
using System.Text.Json.Serialization;
using Minecraft.Data.GameTests;
using Minecraft.Schemas;

namespace SurvivalServer;

/// <summary>
/// <c>server.json</c>. Written out with every default on the first run, so the file always shows
/// every setting there is.
/// </summary>
public sealed class ServerConfig {
    private static readonly JsonSerializerOptions Json = new() {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public int Port { get; set; } = 25565;

    /// <summary>Mojang authentication and encryption. Off lets anyone in under any name.</summary>
    public bool OnlineMode { get; set; } = true;

    public int ViewDistance { get; set; } = 10;

    /// <summary>Directory holding the world, every dimension of it.</summary>
    public string World { get; set; } = "world";

    /// <summary>
    /// Only read when the world is created. After that the seed belongs to the world and lives in its
    /// level file, so editing this cannot put a seam through terrain that is already saved.
    /// </summary>
    public long? Seed { get; set; }

    public GameMode DefaultGameMode { get; set; } = GameMode.Survival;

    public int AutosaveSeconds { get; set; } = 300;

    /// <summary>How hard hunger is: peaceful never starves anyone and hard starves them to death.</summary>
    public Difficulty Difficulty { get; set; } = Difficulty.Normal;

    /// <summary>
    /// The vanilla data the terrain, loot tables and recipes come from: a server jar, or an unpacked
    /// datapack directory. Left null, the matching server jar is downloaded once and cached.
    /// </summary>
    public string? Datapack { get; set; }

    /// <summary>The <c>random_tick_speed</c> game rule: how fast crops, saplings and grass grow. Vanilla's is 3.</summary>
    public int RandomTickSpeed { get; set; } = 3;

    /// <summary>How many chunks out from a player blocks tick. Vanilla's <c>simulation-distance</c> is 10.</summary>
    public int SimulationDistance { get; set; } = 10;

    /// <summary>The <c>mob_griefing</c> game rule: whether a creeper's explosion breaks blocks.</summary>
    public bool MobGriefing { get; set; } = true;

    /// <summary>The <c>tnt_explodes</c> game rule: whether TNT can be lit at all.</summary>
    public bool TntExplodes { get; set; } = true;

    public static ServerConfig Load(string path) {
        if (!File.Exists(path)) {
            ServerConfig fresh = new();
            File.WriteAllText(path, JsonSerializer.Serialize(fresh, Json));
            Console.WriteLine($"Wrote a default {path}.");
            return fresh;
        }

        return JsonSerializer.Deserialize<ServerConfig>(File.ReadAllText(path), Json)
               ?? throw new InvalidDataException($"{path} is empty.");
    }
}
