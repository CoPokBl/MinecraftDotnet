using System.Collections.Concurrent;
using ManagedServer.Entities.Persistence;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Spawning;
using ManagedServer.Terrain;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Registry;
using Minecraft.Implementations.Tags;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Gives each newly generated chunk the animals vanilla's spawn status gives it, through
/// <see cref="ChunkGenerationSpawner"/>. Only a chunk the terrain provider made is spawned in; one read
/// back from storage has its animals in the entity store already.
/// </summary>
/// <remarks>
/// World scoped, and handed the world's own <see cref="VanillaTerrainGenerator"/>, whose seed, region
/// random and datapack the spawner draws from.
/// <p/>
/// A chunk waits until the eight around it are loaded before it spawns, which is where vanilla's spawn
/// status sits: after its neighbours have decorated into it and its light is settled. A chunk whose
/// neighbourhood does not complete within <see cref="SettleMs"/>, one at the edge of what anybody has
/// loaded, spawns anyway with the terrain and light it has. One still waiting when the server stops is
/// never spawned, since nothing records that it was owed.
/// <p/>
/// The fields of a <see cref="SpawnedMob"/> no framework entity class keeps travel on the entity as a
/// compound of vanilla's keys (<see cref="FinalizedData"/>), saved and loaded through
/// <see cref="EntitySaveEvent"/> and <see cref="EntityLoadEvent"/>, so they outlive a restart until a
/// feature modelling them takes them over from <see cref="MobFinalizeSpawnEvent"/>. A key the entity's
/// own class already saved is never overwritten by that copy, which is stale once the animal grows up or
/// is shorn.
/// </remarks>
public class ChunkGenerationSpawnFeature(VanillaTerrainGenerator generator, EntityFactory? factory = null) : ScopedFeature {
    /// <summary>How long a chunk waits for its neighbours before spawning without them.</summary>
    public const int SettleMs = 5000;

    /// <summary>What <c>finalizeSpawn</c> decided that no entity class here keeps, as vanilla's keys.</summary>
    public static readonly Tag<CompoundTag> FinalizedData = new("minecraftdotnet:spawning:finalized");

    /// <summary>The keys <see cref="FinalizedData"/> carries, in vanilla's names.</summary>
    public static readonly string[] FinalizedKeys = [
        "Age", "Color", "variant", "sound_variant", "RabbitType", "Variant", "Strength", "Type",
        "MainGene", "HiddenGene", "IsScreamingGoat", "HasLeftHorn", "HasRightHorn"
    ];

    private readonly ConcurrentDictionary<Vec2<int>, long> _pending = new();
    private Action<Vec2<int>>? _onGenerated;

    public EntityFactory Factory { get; } = factory ?? EntityFactory.Default;

    public VanillaSpawnData Data => field ??= VanillaSpawnData.Load(generator.Datapack, generator.Registry);

    public override void Register() {
        World world = Scope as World ?? throw new InvalidOperationException(
            $"{nameof(ChunkGenerationSpawnFeature)} is world scoped: register it on a World, not on the server.");

        if (generator.Settings.DisableMobGeneration) {
            return;
        }

        _onGenerated = pos => _pending.TryAdd(pos, Environment.TickCount64 + SettleMs);
        world.ChunkGenerated += _onGenerated;

        AddEventHandler<ServerTickEvent>(_ => Drain(world));

        AddEventHandler<EntitySaveEvent>(e => {
            if (e.Entity.HasTag(FinalizedData)) {
                foreach ((string key, INbtTag value) in e.Entity.GetTag(FinalizedData).Children) {
                    e.Data.TryAdd(key, value);
                }
            }
        });

        AddEventHandler<EntityLoadEvent>(e => {
            List<(string, INbtTag)> kept = [];
            foreach (string key in FinalizedKeys) {
                if (e.Data[key] is { } value) {
                    kept.Add((key, value));
                }
            }

            if (kept.Count > 0) {
                e.Entity.SetTag(FinalizedData, new CompoundTag(kept.ToArray()));
            }
        });
    }

    public override void Unregister() {
        base.Unregister();

        if (_onGenerated != null && Scope is World world) {
            world.ChunkGenerated -= _onGenerated;
            _onGenerated = null;
        }
    }

    private void Drain(World world) {
        if (_pending.IsEmpty) {
            return;
        }

        long now = Environment.TickCount64;
        foreach ((Vec2<int> pos, long deadline) in _pending) {
            if (now < deadline && !NeighbourhoodLoaded(world, pos)) {
                continue;
            }

            if (_pending.TryRemove(pos, out _)) {
                SpawnIn(world, pos);
            }
        }
    }

    private static bool NeighbourhoodLoaded(World world, Vec2<int> pos) {
        for (int dz = -1; dz <= 1; dz++) {
            for (int dx = -1; dx <= 1; dx++) {
                if (!world.IsChunkLoaded(new Vec2<int>(pos.X + dx, pos.Y + dz))) {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Runs the spawner over one chunk and puts what it placed into the world.</summary>
    public IReadOnlyList<Entity> SpawnIn(World world, Vec2<int> chunk) {
        WorldSpawnLevel level = new(world, generator.BiomeZoom) { SeaLevel = generator.SeaLevel };
        ChunkGenerationSpawner.Outcome outcome = ChunkGenerationSpawner.SpawnOriginalMobs(level, Data,
            generator.RegionRandom(chunk.X, chunk.Y), generator.Seed, chunk.X, chunk.Y);

        List<Entity> spawned = [];
        foreach (SpawnedMob mob in outcome.Mobs) {
            Entity? entity = Factory.Create(mob.Type);
            if (entity == null) {
                continue;
            }

            Apply(entity, mob, world);
            world.Events.CallEvent(new MobFinalizeSpawnEvent { Entity = entity, World = world, Spawn = mob });
            world.Spawn(entity);
            spawned.Add(entity);
        }

        return spawned;
    }

    private static void Apply(Entity entity, SpawnedMob mob, World world) {
        entity.Position = mob.Position;
        entity.Yaw = Angle.FromDegrees(mob.Yaw);
        entity.HeadYaw = entity.Yaw;

        foreach ((Identifier id, double value) in mob.BaseAttributes) {
            entity.SetAttributeBaseValue(world.Server.Registry.Attributes[id], value);
        }

        entity.AddAttributeModifier(Attribute.FollowRange,
            new AttributeModifier(RandomSpawnBonus, mob.FollowRangeBonus, AttributeOperation.AddMultipliedBase));

        if (entity is Mob mobEntity) {
            mobEntity.LeftHanded = mob.LeftHanded;
        }

        if (entity is AgeableMob ageable && mob.Baby) {
            ageable.Age = SpawnedMob.BabyStartAge;
        }

        MinecraftRegistry registry = world.Server.Registry;
        switch (entity) {
            case Sheep sheep when mob.SheepColor is { } colour:
                sheep.Color = colour;
                break;
            case Cow cow when cow is not MushroomCow && mob.Variant is { } id && registry.CowVariants.Contains(id):
                cow.Variant = registry.CowVariants[id];
                break;
            case Pig pig when mob.Variant is { } id && registry.PigVariants.Contains(id):
                pig.Variant = registry.PigVariants[id];
                break;
            case Chicken chicken when mob.Variant is { } id && registry.ChickenVariants.Contains(id):
                chicken.Variant = registry.ChickenVariants[id];
                break;
        }

        if (entity is LivingEntity living && mob.MainHandItem is { } held) {
            living.SetEquipmentItem(EquipmentSlot.MainHand, new ItemStack(world.Server.Registry.Items[held]));
        }

        CompoundTag finalized = FinalizedNbt(mob);
        PassiveMobData.ApplySpawn(entity, mob, finalized, registry);
        if (finalized.ChildCount > 0) {
            entity.SetTag(FinalizedData, finalized);
        }
    }

    private static readonly Identifier RandomSpawnBonus = "minecraft:random_spawn_bonus";

    /// <summary>What a <see cref="SpawnedMob"/> holds beyond the framework's own fields, as vanilla saves it.</summary>
    public static CompoundTag FinalizedNbt(SpawnedMob mob) {
        List<(string, INbtTag)> keys = [];
        if (mob.Baby) {
            keys.Add(("Age", new IntegerTag(SpawnedMob.BabyStartAge)));
        }

        if (mob.SheepColor is { } color) {
            keys.Add(("Color", new ByteTag((sbyte)color)));
        }

        if (mob.Variant is { } variant) {
            keys.Add(("variant", new StringTag(variant.ToString())));
        }

        if (mob.SoundVariant is { } sound) {
            keys.Add(("sound_variant", new StringTag(sound.ToString())));
        }

        if (mob.VariantId is { } id) {
            keys.Add((mob.Type.Identifier == EntityType.Rabbit.Identifier ? "RabbitType" : "Variant", new IntegerTag(id)));
        }

        if (mob.LlamaStrength is { } strength) {
            keys.Add(("Strength", new IntegerTag(strength)));
        }

        if (mob.FoxType is { } fox) {
            keys.Add(("Type", new StringTag(fox)));
        }

        if (mob.MainGene is { } main) {
            keys.Add(("MainGene", new StringTag(main)));
            keys.Add(("HiddenGene", new StringTag(mob.HiddenGene!)));
        }

        if (mob.ScreamingGoat is { } screaming) {
            keys.Add(("IsScreamingGoat", new ByteTag(screaming ? (sbyte)1 : (sbyte)0)));
            keys.Add(("HasLeftHorn", new ByteTag(mob.LeftHorn == true ? (sbyte)1 : (sbyte)0)));
            keys.Add(("HasRightHorn", new ByteTag(mob.RightHorn == true ? (sbyte)1 : (sbyte)0)));
        }

        return new CompoundTag(keys.ToArray());
    }
}
