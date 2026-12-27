using ManagedServer.Entities.Persistence;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Tags;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Items;
using NBT;
using NBT.Tags;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Spawning;

/// <summary>
/// Puts what the natural spawner decided into a world: an entity per <see cref="SpawnedMob"/>, its
/// companions first, each with what the framework's own classes keep applied and
/// <see cref="MobFinalizeSpawnEvent"/> raised before it enters the world.
/// </summary>
/// <remarks>
/// What no framework class keeps travels as <see cref="FinalizedData"/>, a compound of vanilla's keys
/// (<c>IsBaby</c>, <c>CanBreakDoors</c>, <c>Size</c>, <c>VillagerData</c> and the rest), saved and loaded with
/// the entity until a class modelling it takes it over from the event. Riding is not modelled by the
/// framework, so a jockey and its mount are two entities standing in one place; which rides which is in
/// <see cref="SpawnedMob.Riding"/>.
/// </remarks>
public static class NaturalSpawnApplier {
    /// <summary>The natural spawn's <c>finalizeSpawn</c> fields no framework class keeps, as vanilla's keys.</summary>
    public static readonly Tag<CompoundTag> FinalizedData = new("minecraftdotnet:spawning:natural");

    /// <summary>The keys <see cref="FinalizedData"/> carries.</summary>
    public static readonly string[] FinalizedKeys = [
        "IsBaby", "Age", "CanBreakDoors", "CanPickUpLoot", "Size", "VillagerData", "Variant", "type", "variant",
        "PatrolLeader", "Patrolling", "CanJoinRaid", "IsChickenJockey", "drop_chances"
    ];

    /// <summary>Marks a chicken a jockey was put on, so a later spawn does not pick it again.</summary>
    public static readonly Tag<bool> Ridden = new("minecraftdotnet:spawning:ridden");

    private static readonly Identifier RandomSpawnBonus = "minecraft:random_spawn_bonus";

    /// <summary>Spawns a mob and its companions in the order vanilla adds them, returning every entity made.</summary>
    public static List<Entity> Spawn(World world, SpawnedMob mob, EntityFactory factory) {
        Dictionary<SpawnedMob, Entity> made = new(ReferenceEqualityComparer.Instance);
        List<Entity> spawned = [];
        foreach (SpawnedMob next in NaturalSpawner.AddOrder(mob)) {
            if (SpawnOne(world, next, factory) is { } entity) {
                made[next] = entity;
                spawned.Add(entity);
            }
        }

        foreach ((SpawnedMob rider, Entity _) in made) {
            if (rider.Riding is { } vehicle && made.TryGetValue(vehicle, out Entity? mount)) {
                mount.SetTag(Ridden, true);
            }
        }

        return spawned;
    }

    private static Entity? SpawnOne(World world, SpawnedMob mob, EntityFactory factory) {
        if (mob.RidingExisting is WorldSpawnEntity { Entity: { } vehicle }) {
            vehicle.SetTag(Ridden, true);
            if (vehicle.Type.Identifier == EntityType.Chicken.Identifier) {
                Merge(vehicle, ("IsChickenJockey", new ByteTag(1)));
            }
        }

        Entity? entity = factory.Create(mob.Type);
        if (entity == null) {
            return null;
        }

        Apply(entity, mob, world);
        world.Events.CallEvent(new MobFinalizeSpawnEvent { Entity = entity, World = world, Spawn = mob });
        world.Spawn(entity);
        if (entity is LivingEntity living) {
            foreach (SpawnedEffect effect in mob.Effects) {
                if (world.Server.Registry.PotionEffectTypes.Contains(effect.Effect)) {
                    living.Effects.Add(world.Server.Registry.PotionEffectTypes[effect.Effect], effect.Amplifier, effect.Duration);
                }
            }
        }

        return entity;
    }

    /// <summary>Everything a <see cref="SpawnedMob"/> holds that an entity of the framework can take.</summary>
    public static void Apply(Entity entity, SpawnedMob mob, World world) {
        MinecraftRegistry registry = world.Server.Registry;
        entity.Position = mob.Position;
        entity.Yaw = Angle.FromDegrees(mob.Yaw);
        entity.HeadYaw = entity.Yaw;

        // Before the spawner's own attribute bases, which agree with what setSize writes, so theirs land last.
        if (entity is Entities.Types.Monsters.AbstractCubeMob cube && mob.CubeSize is { } cubeSize) {
            cube.SetSize(cubeSize, true);
        }

        foreach ((Identifier id, double value) in mob.BaseAttributes) {
            entity.SetAttributeBaseValue(registry.Attributes[id], value);
        }

        entity.AddAttributeModifier(Attribute.FollowRange,
            new AttributeModifier(RandomSpawnBonus, mob.FollowRangeBonus, AttributeOperation.AddMultipliedBase));
        foreach (SpawnedModifier modifier in mob.Modifiers) {
            entity.AddAttributeModifier(registry.Attributes[modifier.Attribute],
                new AttributeModifier(modifier.Id, modifier.Amount, modifier.Operation));
        }

        if (entity is Mob mobEntity) {
            mobEntity.LeftHanded = mob.LeftHanded;
            mobEntity.PersistenceRequired = mob.PersistenceRequired;
            if (mob.CanPickUpLoot is { } loot) {
                mobEntity.CanPickUpLoot = loot;
            }

            foreach ((EquipmentSlot slot, float chance) in mob.DropChances) {
                mobEntity.SetDropChance(slot, chance);
            }
        }

        if (entity is Entities.Types.Monsters.Zombie zombie) {
            zombie.IsBaby = mob.Baby;
            if (mob.CanBreakDoors is { } doors) {
                zombie.CanBreakDoors = doors;
            }
        }

        if (entity is AgeableMob ageable && mob.Baby) {
            ageable.Age = SpawnedMob.BabyStartAge;
        }

        if (entity is LivingEntity living) {
            foreach ((EquipmentSlot slot, ItemStack item) in mob.Equipment) {
                living.SetEquipmentItem(slot, item);
            }

            if (mob.MainHandItem is { } held) {
                living.SetEquipmentItem(EquipmentSlot.MainHand, new ItemStack(registry.Items[held]));
            }

            // Every path that changes a maximum here (a slime's size, a leader's bonus) also heals to it.
            living.Health = (float)living.GetAttributeValue(Attribute.MaxHealth);
        }

        switch (entity) {
            case Sheep sheep when mob.SheepColor is { } colour:
                sheep.Color = colour;
                break;
            case Cow cow when mob.Variant is { } id && registry.CowVariants.Contains(id):
                cow.Variant = registry.CowVariants[id];
                break;
            case Pig pig when mob.Variant is { } id && registry.PigVariants.Contains(id):
                pig.Variant = registry.PigVariants[id];
                break;
            case Chicken chicken when mob.Variant is { } id && registry.ChickenVariants.Contains(id):
                chicken.Variant = registry.ChickenVariants[id];
                break;
        }

        // A creature's fields are the chunk generation spawner's, and travel the way its feature saves them.
        if (mob.Type.Category() == MobCategory.Creature && !mob.ChickenJockey) {
            CompoundTag creature = Features.Impl.ChunkGenerationSpawnFeature.FinalizedNbt(mob);
            PassiveMobData.ApplySpawn(entity, mob, creature, registry);
            if (creature.ChildCount > 0) {
                entity.SetTag(Features.Impl.ChunkGenerationSpawnFeature.FinalizedData, creature);
            }

            return;
        }

        CompoundTag finalized = FinalizedNbt(mob, entity);
        PassiveMobData.ApplySpawn(entity, mob, finalized, registry);
        if (finalized.ChildCount > 0) {
            entity.SetTag(FinalizedData, finalized);
        }
    }

    private static void Merge(Entity entity, params (string, INbtTag)[] keys) {
        List<(string, INbtTag)> merged = entity.HasTag(FinalizedData)
            ? entity.GetTag(FinalizedData).Children.Select(c => (c.key, c.child)).ToList()
            : [];
        foreach ((string key, INbtTag value) in keys) {
            merged.RemoveAll(c => c.Item1 == key);
            merged.Add((key, value));
        }

        entity.SetTag(FinalizedData, new CompoundTag(merged.ToArray()));
    }

    private static ByteTag Flag(bool value) => new(value ? (sbyte)1 : (sbyte)0);

    /// <summary>What <paramref name="mob"/> holds beyond the framework's classes, under vanilla's keys.</summary>
    public static CompoundTag FinalizedNbt(SpawnedMob mob, Entity entity) {
        List<(string, INbtTag)> keys = [];
        if (mob.Baby && entity is not AgeableMob and not Entities.Types.Monsters.Zombie) {
            bool ageable = EntityClasses.Is(mob.Type.Identifier, EntityClass.AgeableMob);
            keys.Add(ageable ? ("Age", new IntegerTag(SpawnedMob.BabyStartAge)) : ("IsBaby", Flag(true)));
        }

        if (mob.CanBreakDoors is { } doors && entity is not Entities.Types.Monsters.Zombie) {
            keys.Add(("CanBreakDoors", Flag(doors)));
        }

        if (mob.CanPickUpLoot is { } loot && entity is not Mob) {
            keys.Add(("CanPickUpLoot", Flag(loot)));
        }

        if (mob.CubeSize is { } size && entity is not Entities.Types.Monsters.AbstractCubeMob) {
            keys.Add(("Size", new IntegerTag(size - 1)));
        }

        if (mob.VillagerType is { } villagerType) {
            List<(string, INbtTag)> data = [("type", new StringTag(villagerType.ToString())), ("level", new IntegerTag(1))];
            if (mob.VillagerProfession is { } profession) {
                data.Add(("profession", new StringTag(profession.ToString())));
            }

            keys.Add(("VillagerData", new CompoundTag(data.ToArray())));
        }

        if (mob.VariantId is { } variant) {
            keys.Add(("Variant", new IntegerTag(variant)));
        }

        if (mob.SalmonType is { } salmon) {
            keys.Add(("type", new StringTag(salmon)));
        }

        if (mob.Variant is { } registryVariant && entity is not Chicken) {
            keys.Add(("variant", new StringTag(registryVariant.ToString())));
        }

        if (mob.PatrolLeader is { } leader) {
            keys.Add(("PatrolLeader", Flag(leader)));
        }

        if (mob.Patrolling is { } patrolling) {
            keys.Add(("Patrolling", Flag(patrolling)));
        }

        if (mob.CanJoinRaid is { } raid) {
            keys.Add(("CanJoinRaid", Flag(raid)));
        }

        if (mob.ChickenJockey) {
            keys.Add(("IsChickenJockey", Flag(true)));
        }

        if (mob.DropChances.Count > 0 && entity is not Mob) {
            keys.Add(("drop_chances", new CompoundTag(mob.DropChances
                .Select(pair => (SlotName(pair.Key), (INbtTag)new FloatTag(pair.Value))).ToArray())));
        }

        return new CompoundTag(keys.ToArray());
    }

    /// <summary><c>EquipmentSlot.getSerializedName</c>.</summary>
    public static string SlotName(EquipmentSlot slot) => slot switch {
        EquipmentSlot.MainHand => "mainhand",
        EquipmentSlot.OffHand => "offhand",
        EquipmentSlot.Boots => "feet",
        EquipmentSlot.Leggings => "legs",
        EquipmentSlot.Chestplate => "chest",
        EquipmentSlot.Helmet => "head",
        EquipmentSlot.Body => "body",
        EquipmentSlot.Saddle => "saddle",
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, null)
    };
}
