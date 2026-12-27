using System.Collections.Concurrent;
using System.IO.Compression;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Inventories;
using ManagedServer.Portals;
using ManagedServer.Worlds;
using Minecraft.Implementations.Storage;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;

namespace SurvivalServer.Features;

/// <summary>
/// Remembers a player across sessions: where they were, which dimension, their inventory, health,
/// food, experience and game mode. One gzipped NBT file per player, keyed as vanilla's
/// <c>ServerPlayer.addAdditionalSaveData</c> keys them, though only the fields named above are kept.
/// </summary>
/// <remarks>
/// A player's file is read at pre-login, because the dimension it names decides which world they join
/// and that has to be known before the join starts. Their position goes on as they enter the world so
/// the first chunks streamed are the ones around where they will stand, and the rest goes on at login.
/// </remarks>
public class PlayerDataFeature(string directory, Func<SpawnPoint> spawn) : ScopedFeature {
    private const int VanillaHotbarStart = 0;
    private const int VanillaMainStart = 9;

    private static readonly (string Key, int Slot)[] Equipment = [
        ("head", PlayerInventory.HelmetSlot),
        ("chest", PlayerInventory.ChestplateSlot),
        ("legs", PlayerInventory.LeggingsSlot),
        ("feet", PlayerInventory.BootsSlot),
        ("offhand", PlayerInventory.OffhandSlot)
    ];

    private readonly ConcurrentDictionary<Guid, CompoundTag> _loading = new();
    private readonly ConcurrentDictionary<Guid, bool> _positioned = new();

    public GameMode DefaultGameMode { get; init; } = GameMode.Survival;

    public override void Register() {
        Directory.CreateDirectory(directory);

        AddEventHandler<PlayerPreLoginEvent>(e => {
            e.GameMode = DefaultGameMode;

            if (Read(e.Uuid) is not { } data) {
                return;
            }

            _loading[e.Uuid] = data;
            e.GameMode = (GameMode)(data["playerGameType"]?.GetInteger() ?? (int)DefaultGameMode);

            if (data["Dimension"]?.GetString() is { } dimension
                && Scope.Server.Worlds.FirstOrDefault(w => w.DimensionId.ToString() == dimension) is { } world) {
                e.World = world;
            }
        });

        AddEventHandler<PlayerEnteringWorldEvent>(e => {
            if (!_positioned.TryAdd(e.Player.Uuid, true)) {
                return;
            }

            if (_loading.TryGetValue(e.Player.Uuid, out CompoundTag? data) && data["Pos"] is ListTag pos) {
                e.Player.Position = new Vec3<double>(
                    pos.Tags[0].GetDouble(), pos.Tags[1].GetDouble(), pos.Tags[2].GetDouble());
            } else {
                SpawnPoint at = spawn();
                e.Player.Position = new Vec3<double>(at.X + 0.5, at.Y, at.Z + 0.5);
            }
        });

        AddEventHandler<PlayerLoginEvent>(e => {
            Player player = e.Player;
            Angle? yaw = null, pitch = null;

            if (_loading.TryRemove(player.Uuid, out CompoundTag? data)) {
                Apply(player, data);

                if (data["Rotation"] is ListTag rotation) {
                    yaw = Angle.FromDegrees(rotation.Tags[0].GetFloat());
                    pitch = Angle.FromDegrees(rotation.Tags[1].GetFloat());
                }
            }

            player.Teleport(player.Position, yaw ?? Angle.Zero, pitch ?? Angle.Zero);
        });

        AddEventHandler<PlayerDisconnectEvent>(e => {
            _positioned.TryRemove(e.Player.Uuid, out _);
            Save(e.Player);
        });
    }

    public void SaveAll() {
        foreach (Player player in Scope.Server.Players) {
            Save(player);
        }
    }

    private string PathFor(Guid uuid) => Path.Join(directory, $"{uuid}.dat");

    private CompoundTag? Read(Guid uuid) {
        string path = PathFor(uuid);
        if (!File.Exists(path)) {
            return null;
        }

        try {
            using FileStream file = File.OpenRead(path);
            using GZipStream gzip = new(file, CompressionMode.Decompress);
            using MemoryStream bytes = new();
            gzip.CopyTo(bytes);
            return NbtRoot.Parse(bytes.ToArray());
        } catch (Exception error) when (error is IOException or InvalidDataException) {
            // Starting them fresh is better than refusing the join, and the file is left where it is
            // until their next save so it can still be recovered by hand.
            Scope.Server.LogAction($"Could not read player data {path}, starting them fresh: {error.Message}");
            return null;
        }
    }

    private void Save(Player player) {
        if (player.World is not { } world) {
            return;
        }

        try {
            byte[] nbt = NbtRoot.Serialise(Write(player, world));
            string path = PathFor(player.Uuid);
            string temporary = path + ".tmp";

            using (FileStream file = File.Create(temporary))
            using (GZipStream gzip = new(file, CompressionLevel.Optimal)) {
                gzip.Write(nbt);
            }

            File.Move(temporary, path, true);
        } catch (Exception error) {
            Scope.Server.LogAction($"Could not save player data for {player.Name}:");
            Scope.Server.HandleError(error);
        }
    }

    private CompoundTag Write(Player player, World world) {
        List<INbtTag> inventory = [];

        for (int i = 0; i < 9; i++) {
            AddSlot(inventory, player.Inventory[PlayerInventory.HotbarSlot1 + i], VanillaHotbarStart + i, world);
        }

        for (int slot = PlayerInventory.RegularInventoryStartIndex; slot < PlayerInventory.HotbarSlot1; slot++) {
            AddSlot(inventory, player.Inventory[slot], VanillaMainStart + slot - PlayerInventory.RegularInventoryStartIndex, world);
        }

        List<(string, INbtTag)> equipment = [];
        foreach ((string key, int slot) in Equipment) {
            ItemStack item = player.Inventory[slot];
            if (!item.IsAir()) {
                equipment.Add((key, item.ToNbt(world.Server.Registry)));
            }
        }

        return new CompoundTag(
            ("Pos", new ListTag(new DoubleTag(player.Position.X), new DoubleTag(player.Position.Y),
                new DoubleTag(player.Position.Z))),
            ("Rotation", new ListTag(new FloatTag(player.Yaw.DegreesF), new FloatTag(player.Pitch.DegreesF))),
            ("Dimension", new StringTag(world.DimensionId.ToString())),
            ("Health", new FloatTag(player.Health)),
            ("foodLevel", new IntegerTag(player.Food)),
            ("foodSaturationLevel", new FloatTag(player.Saturation)),
            ("foodExhaustionLevel", new FloatTag(player.FoodData.ExhaustionLevel)),
            ("foodTickTimer", new IntegerTag(player.FoodData.TickTimer)),
            ("XpLevel", new IntegerTag(player.Level)),
            ("XpP", new FloatTag(player.ExperienceProgress)),
            ("XpTotal", new IntegerTag(player.TotalExperience)),
            ("playerGameType", new IntegerTag((int)player.GameMode)),
            ("SelectedItemSlot", new IntegerTag(player.ActiveHotbarSlot)),
            ("Inventory", new ListTag(inventory)),
            ("equipment", new CompoundTag(equipment.ToArray())),
            ("seenCredits", new ByteTag((sbyte)(EndPortal.SeenCredits(player) ? 1 : 0))));
    }

    private static void AddSlot(List<INbtTag> inventory, ItemStack item, int vanillaSlot, World world) {
        if (item.IsAir()) {
            return;
        }

        CompoundTag stack = item.ToNbt(world.Server.Registry);
        inventory.Add(new CompoundTag([("Slot", new ByteTag((sbyte)vanillaSlot)), ..stack.Children]));
    }

    private void Apply(Player player, CompoundTag data) {
        if (data["Inventory"] is ListTag inventory) {
            foreach (INbtTag entry in inventory.Tags) {
                int slot = entry.GetCompound()["Slot"].GetByte();
                int ours = slot < VanillaMainStart
                    ? PlayerInventory.HotbarSlot1 + slot
                    : PlayerInventory.RegularInventoryStartIndex + slot - VanillaMainStart;

                if (ReadItem(entry, player) is { } item && ours < PlayerInventory.HotbarSlot1 + 9) {
                    player.Inventory[ours] = item;
                }
            }
        }

        if (data["equipment"] is CompoundTag equipment) {
            foreach ((string key, int slot) in Equipment) {
                if (equipment[key] is { } entry && ReadItem(entry, player) is { } item) {
                    player.Inventory[slot] = item;
                }
            }
        }

        player.Health = data["Health"]?.GetFloat() ?? player.Health;
        player.Food = data["foodLevel"]?.GetInteger() ?? player.Food;
        player.Saturation = data["foodSaturationLevel"]?.GetFloat() ?? player.Saturation;
        player.FoodData.ExhaustionLevel = data["foodExhaustionLevel"]?.GetFloat() ?? 0f;
        player.FoodData.TickTimer = data["foodTickTimer"]?.GetInteger() ?? 0;
        player.Level = data["XpLevel"]?.GetInteger() ?? 0;
        player.ExperienceProgress = data["XpP"]?.GetFloat() ?? 0f;
        player.TotalExperience = data["XpTotal"]?.GetInteger() ?? 0;
        player.ActiveHotbarSlot = Math.Clamp(data["SelectedItemSlot"]?.GetInteger() ?? 0, 0, 8);
        player.SetTag(EndPortal.SeenCreditsTag, (data["seenCredits"]?.GetByte() ?? 0) != 0);
    }

    /// <summary>
    /// One stack that will not read, an item or component this build does not know, costs that stack
    /// and not the rest of the inventory.
    /// </summary>
    private ItemStack? ReadItem(INbtTag entry, Player player) {
        try {
            return ItemStack.FromNbt(entry, Scope.Server.Registry);
        } catch (Exception error) {
            Scope.Server.LogAction($"Dropped an unreadable item from {player.Name}'s saved inventory: {error.Message}");
            return null;
        }
    }
}
