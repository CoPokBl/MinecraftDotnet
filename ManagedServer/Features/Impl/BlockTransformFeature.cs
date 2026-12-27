using System.Text.Json;
using System.Text.Json.Nodes;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Interaction;
using ManagedServer.Items;
using ManagedServer.Loot;
using ManagedServer.Terrain.Data;
using ManagedServer.Terrain.Features.Blocks;
using ManagedServer.Ticking.Rules;
using ManagedServer.Worlds;
using Minecraft.Data.BlockTransformer;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Data.Sounds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Placement;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;

namespace ManagedServer.Features.Impl;

/// <summary>
/// A tool turning the block it is used on into another, <c>BlockTransformer.transformBlock</c>: the hoe
/// tilling dirt into farmland, and by the same code the axe stripping and scraping and the shovel making
/// paths. Each tool names its transformer through its <c>block_transformer</c> component, and the
/// transformers are the synchronised registry the client predicts from.
/// </summary>
/// <remarks>
/// The tables an entry drops, rooted dirt's hanging roots, are read from <paramref name="loot"/>, and with
/// no pack given an entry drops nothing. The criteria trigger and the game event have nothing here to
/// listen to them.
/// </remarks>
public class BlockTransformFeature(IDatapackSource? loot = null) : ScopedFeature {
    /// <summary><c>transformBlock</c>'s literal 11.</summary>
    private const int Flags = BlockUpdateFlags.NeighborUpdates | BlockUpdateFlags.Clients | BlockUpdateFlags.Immediate;

    private readonly Dictionary<(MinecraftRegistry, INbtTag), Terrain.Features.Blocks.BlockStateProvider> _providers = [];
    private readonly Dictionary<Identifier, LootTable?> _tables = [];
    private readonly Lock _lock = new();

    public override void Register() {
        AddEventHandler<PlayerUseItemOnBlockEvent>(e => {
            if (e.Result.ConsumesAction || !e.Item.Has(DataComponent.BlockTransformer)) {
                return;
            }

            e.Result = TransformBlock(e);
        });
    }

    private InteractionResult TransformBlock(PlayerUseItemOnBlockEvent e) {
        Player player = e.Player;
        if (e.Hand == Hand.MainHand && player.GetItemInHand(Hand.OffHand).Has(DataComponent.BlocksAttacks)
            && !player.IsSecondaryUseActive) {
            return InteractionResult.Pass;
        }

        World world = e.World;
        MinecraftRegistry registry = world.Server.Registry;
        Identifier name = e.Item.Get(DataComponent.BlockTransformer);
        if (!registry.BlockTransformers.Contains(name)) {
            return InteractionResult.Pass;
        }

        Vec3<int> pos = e.Position;
        WorldFeatureLevel level = new(world);
        foreach (BlockTransformData data in registry.BlockTransformers[name].Transforms) {
            if (data.DisallowedFaces is { } disallowed && Array.IndexOf(disallowed, e.Face) >= 0) {
                continue;
            }

            if (ProviderFor(registry, data.BlockStateProvider)?.GetOptionalState(level, world.Random, pos.X, pos.Y, pos.Z)
                is not { } newState) {
                continue;
            }

            IBlock updated = data.UpdateFromNeighbors ? UpdateFromNeighbourShapes(world, newState, pos) : newState;
            IBlock old = world.GetBlock(pos);

            if (data.Loot is { } lootId && TableFor(lootId) is { } table) {
                DropLoot(world, pos, old, e, table, data.DropStrategy);
            }

            // A stackable item is consumed and an unstackable one worn, never both.
            if (e.Item.GetMaxStackSize() > 1) {
                if (data.ConsumeOnUse && player.GameMode != GameMode.Creative) {
                    player.SetItemInHand(e.Hand, e.Item.SubtractCount(1));
                }
            } else {
                player.HurtAndBreak(e.Hand, data.ItemDamagePerUse);
            }

            world.SetBlock(pos, updated, flags: Flags);

            if (SoundOf(data) is { } sound) {
                Interaction.Rules.OpenableInteractions.PlaySoundToOthers(world, player, pos, sound, 1.0F, 1.0F);
            }

            if (LevelEventOf(data.Particle) is { } levelEvent) {
                SendLevelEvent(world, player, pos, levelEvent);
            }

            return InteractionResult.Success;
        }

        return InteractionResult.Pass;
    }

    /// <summary>
    /// <c>Block.updateFromNeighbourShapes</c>, through the placement rules: each neighbour in
    /// <c>UPDATE_SHAPE_ORDER</c> has its say about the new state before it is written.
    /// </summary>
    private static IBlock UpdateFromNeighbourShapes(World world, IBlock state, Vec3<int> pos) {
        foreach (BlockFace face in Directions.UpdateShapeOrder) {
            if (world.Server.BlockPlacementRules.For(state, world) is not { } rule) {
                break;
            }

            Vec3<int> neighbourPos = pos.GetBlockTowards(face);
            state = rule.UpdateShape(state, world, pos, face, neighbourPos, world.GetBlockOr(neighbourPos, Block.Air));
        }

        return state;
    }

    private static ISoundType? SoundOf(BlockTransformData data) {
        return data.Sound switch {
            null => null,
            { IsValue1: true } named => named.Value1!.Identifier == BlockTransformData.EmptySound ? null : named.Value1,
            { } inline => inline.Value2!.Type
        };
    }

    /// <summary><c>TransformParticle</c>'s level events.</summary>
    private static int? LevelEventOf(TransformParticle particle) => particle switch {
        TransformParticle.Scrape => 3005,
        TransformParticle.WaxOn => 3003,
        TransformParticle.WaxOff => 3004,
        _ => null
    };

    /// <summary><c>TransformParticle.send</c>: to everyone but the player, who predicted it.</summary>
    private static void SendLevelEvent(World world, Player except, Vec3<int> pos, int levelEvent) {
        foreach (Player viewer in world.GetViewersOf(new Vec3<double>(pos.X + 0.5, pos.Y + 0.5, pos.Z + 0.5))) {
            if (!ReferenceEquals(viewer, except)) {
                viewer.SendPacket(new ClientBoundWorldEventPacket {
                    Event = levelEvent, Location = pos, Data = 0, DisableRelativeVolume = false
                });
            }
        }
    }

    /// <summary>
    /// <c>Block.dropFromBlockInteractLootTable</c>, popped from the middle or out of the clicked face.
    /// </summary>
    private static void DropLoot(World world, Vec3<int> pos, IBlock state, PlayerUseItemOnBlockEvent e, LootTable table,
        TransformDropStrategy strategy) {
        LootContext context = new(state, pos, world.Random, world.Server.Registry) {
            Tool = e.Item,
            HasBreaker = true,
            BlockAt = at => world.GetBlockOr(at, Block.Air)
        };

        foreach (ItemStack stack in table.GetRandomItems(context)) {
            if (strategy == TransformDropStrategy.ClickedFace) {
                PopResourceFromFace(world, pos, e.Face, stack);
            } else {
                BlockDropsFeature.PopResource(world, pos, stack);
            }
        }
    }

    /// <summary>
    /// <c>Block.popResourceFromFace</c>: half a block out of the clicked face plus the item's half size, and
    /// a quarter either way across it.
    /// </summary>
    private static void PopResourceFromFace(World world, Vec3<int> pos, BlockFace face, ItemStack stack) {
        if (stack.IsAir()) {
            return;
        }

        RandomSource random = world.Random;
        double halfHeight = EntityType.Item.Height / 2.0;
        double halfWidth = EntityType.Item.Width / 2.0;
        (int stepX, int stepY, int stepZ) = face switch {
            BlockFace.NegX => (-1, 0, 0), BlockFace.PosX => (1, 0, 0),
            BlockFace.NegY => (0, -1, 0), BlockFace.PosY => (0, 1, 0),
            BlockFace.NegZ => (0, 0, -1), _ => (0, 0, 1)
        };

        double x = stepX == 0 ? Mth.NextDouble(random, -0.25, 0.25) : stepX * (0.5 + halfWidth);
        double y = stepY == 0 ? Mth.NextDouble(random, -0.25, 0.25) : stepY * (0.5 + halfHeight);
        double z = stepZ == 0 ? Mth.NextDouble(random, -0.25, 0.25) : stepZ * (0.5 + halfWidth);
        double xa = stepX == 0 ? Mth.NextDouble(random, -0.1, 0.1) : stepX * 0.1;
        double ya = stepY == 0 ? Mth.NextDouble(random, 0.0, 0.1) : stepY * 0.1 + 0.1;
        double za = stepZ == 0 ? Mth.NextDouble(random, -0.1, 0.1) : stepZ * 0.1;

        ItemEntity item = world.DropItem(new Vec3<double>(pos.X + 0.5 + x, pos.Y + 0.5 + y - halfHeight, pos.Z + 0.5 + z), stack);
        item.Velocity = new Vec3<double>(xa, ya, za);
    }

    private LootTable? TableFor(Identifier id) {
        if (loot == null) {
            return null;
        }

        lock (_lock) {
            if (!_tables.TryGetValue(id, out LootTable? table)) {
                table = DatapackLootTables.Load(loot, id);
                _tables[id] = table;
            }

            return table;
        }
    }

    /// <summary>
    /// The entry's provider, read with the worldgen block parser so a transformer can use any predicate
    /// a feature can. Null for a provider named by id, which a transformer can do and none of vanilla's
    /// do.
    /// </summary>
    private Terrain.Features.Blocks.BlockStateProvider? ProviderFor(MinecraftRegistry registry, INbtTag provider) {
        if (provider is StringTag) {
            return null;
        }

        lock (_lock) {
            if (!_providers.TryGetValue((registry, provider), out Terrain.Features.Blocks.BlockStateProvider? parsed)) {
                using JsonDocument json = JsonDocument.Parse(ToJson(provider)!.ToJsonString());
                parsed = new BlockParser(registry).ParseProvider(json.RootElement);
                _providers[(registry, provider)] = parsed;
            }

            return parsed;
        }
    }

    /// <summary>The JSON a datapack would have written for an NBT value, as a registry element is read from.</summary>
    private static JsonNode? ToJson(INbtTag tag) {
        return tag switch {
            CompoundTag compound => new JsonObject(compound.Children
                .Select(child => KeyValuePair.Create(child.key, ToJson(child.child)))),
            ListTag list => new JsonArray(list.Tags.ToArray().Select(ToJson).ToArray()),
            ArrayTag<int> ints => new JsonArray(ints.Values.ToArray().Select(v => (JsonNode)JsonValue.Create(v)).ToArray()),
            ArrayTag<long> longs => new JsonArray(longs.Values.ToArray().Select(v => (JsonNode)JsonValue.Create(v)).ToArray()),
            ArrayTag<sbyte> bytes => new JsonArray(bytes.Values.ToArray().Select(v => (JsonNode)JsonValue.Create((int)v)).ToArray()),
            StringTag text => JsonValue.Create(text.Value),
            BooleanTag flag => JsonValue.Create(flag.Value),
            ByteTag b => JsonValue.Create((int)b.Value),
            ShortTag s => JsonValue.Create((int)s.Value),
            IntegerTag i => JsonValue.Create(i.Value),
            LongTag l => JsonValue.Create(l.Value),
            FloatTag f => JsonValue.Create(f.Value),
            DoubleTag d => JsonValue.Create(d.Value),
            _ => null
        };
    }
}
