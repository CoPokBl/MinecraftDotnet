using System.Buffers.Binary;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Storage;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Minecraft.Text;
using NBT;
using NBT.Tags;

namespace ManagedServer.Entities.Persistence;

/// <summary>
/// An entity to and from the compound vanilla's <c>Entity.saveWithoutId</c> writes, under vanilla's
/// keys, for the state the framework keeps on <see cref="Entity"/>, <see cref="LivingEntity"/>,
/// <see cref="Mob"/>, the animal classes, <see cref="Creeper"/>, <see cref="PrimedTnt"/>, <see cref="EndCrystal"/>,
/// <see cref="ItemEntity"/> and an experience orb.
/// </summary>
/// <remarks>
/// Anything else an entity carries is a feature's, and travels through <see cref="EntitySaveEvent"/> and
/// <see cref="EntityLoadEvent"/>. A key vanilla writes and nothing here models is left out rather than
/// written at a made up value; vanilla reads every one of them with a default.
/// <p/>
/// Players are never saved here: vanilla keeps them in the player data files, and so does a server
/// built on this. Nor is a type the <see cref="EntityFactory"/> cannot build, since it could not be
/// loaded back.
/// <p/>
/// Not carried: attribute modifiers, status effects and passengers, none of which the entity exposes
/// for reading in a form that would round trip, and an animal's <c>LoveCause</c>, which only an
/// advancement and a statistic read.
/// </remarks>
public sealed partial class EntitySerialiser(MinecraftRegistry registry, EntityFactory? factory = null) {
    public EntityFactory Factory { get; } = factory ?? EntityFactory.Default;

    public MinecraftRegistry Registry => registry;

    /// <summary>Whether an entity is one this saves.</summary>
    public bool Saves(Entity entity) {
        return entity is not Player && Factory.CanCreate(entity.Type);
    }

    /// <summary>The entity's compound, <c>id</c> included, or null for one this does not save.</summary>
    public CompoundTag? Save(Entity entity, World world) {
        if (!Saves(entity)) {
            return null;
        }

        Dictionary<string, INbtTag> data = new() {
            ["id"] = new StringTag(entity.Type.Identifier.ToString()),
            ["Pos"] = Doubles(entity.Position.X, entity.Position.Y, entity.Position.Z),
            ["Motion"] = Doubles(entity.Velocity.X, entity.Velocity.Y, entity.Velocity.Z),
            ["Rotation"] = new ListTag(new FloatTag(entity.Yaw.DegreesF), new FloatTag(entity.Pitch.DegreesF)),
            ["fall_distance"] = new DoubleTag(entity.FallDistance),
            ["OnGround"] = Flag(entity.OnGround),
            ["UUID"] = new ArrayTag<int>(UuidInts(entity.Uuid))
        };

        EntityMeta meta = entity.Meta;
        if (meta.AirTicks is { } air) {
            data["Air"] = new ShortTag((short)air);
        }

        if (meta.CustomName is { Present: true } name) {
            data["CustomName"] = name.Value.SerialiseToTag();
        }

        if (meta.CustomNameVisible == true) {
            data["CustomNameVisible"] = Flag(true);
        }

        if (meta.Silent == true) {
            data["Silent"] = Flag(true);
        }

        if (meta.NoGravity == true) {
            data["NoGravity"] = Flag(true);
        }

        if (((meta.Status ?? EntityStatus.None) & EntityStatus.Glowing) != 0) {
            data["Glowing"] = Flag(true);
        }

        if (entity is LivingEntity living) {
            data["Health"] = new FloatTag(living.Health);
            data["AbsorptionAmount"] = new FloatTag(living.Absorption);

            List<(string, INbtTag)> equipment = [];
            foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>()) {
                ItemStack item = living.GetEquipmentItem(slot);
                if (!item.IsAir()) {
                    equipment.Add((SlotName(slot), item.ToNbt(registry)));
                }
            }

            if (equipment.Count > 0) {
                data["equipment"] = new CompoundTag(equipment.ToArray());
            }
        }

        if (entity is Mob mob) {
            data["LeftHanded"] = Flag(mob.LeftHanded);
            data["PersistenceRequired"] = Flag(mob.PersistenceRequired);
            if (mob.NoAi) {
                data["NoAI"] = Flag(true);
            }
        }

        SaveAnimal(entity, data);
        SaveExplosive(entity, data);
        SaveUndead(entity, data);
        MonsterSaveData.Save(entity, data, registry);
        PassiveMobData.Save(entity, data);

        if (entity is ItemEntity itemEntity) {
            if (itemEntity.Item is { } stack && !stack.IsAir()) {
                data["Item"] = stack.ToNbt(registry);
            }

            data["Health"] = new ShortTag((short)itemEntity.Health);
            data["Age"] = new ShortTag((short)itemEntity.Age);
            data["PickupDelay"] = new ShortTag((short)itemEntity.PickupDelay);
        }

        if (entity.Type.Identifier == EntityType.ExperienceOrb.Identifier && meta is ExperienceOrbMeta { Experience: { } value }) {
            data["Value"] = new ShortTag((short)value);
            data["Count"] = new IntegerTag(1);
            data["Age"] = new ShortTag((short)entity.TickCount);
        }

        world.Events.CallEvent(new EntitySaveEvent {
            Entity = entity,
            World = world,
            Data = data
        });

        return new CompoundTag(data);
    }

    /// <summary>
    /// The entity a compound describes, with every key this owns applied and <see cref="EntityLoadEvent"/>
    /// raised, ready to be spawned into <paramref name="world"/>. Null for a type this cannot build.
    /// </summary>
    public Entity? Load(CompoundTag tag, World world) {
        if (tag["id"] is not StringTag { Value: { } id } || !registry.EntityTypes.Contains(Identifier.Parse(id))) {
            return null;
        }

        Entity? entity = Factory.Create(registry.EntityTypes[Identifier.Parse(id)]);
        if (entity == null) {
            return null;
        }

        if (tag["Pos"] is ListTag pos && pos.Tags.Length == 3) {
            entity.Position = new Vec3<double>(pos.Tags[0].GetDouble(), pos.Tags[1].GetDouble(), pos.Tags[2].GetDouble());
        }

        // Entity.load zeroes any component of a saved motion over ten blocks a tick.
        if (tag["Motion"] is ListTag motion && motion.Tags.Length == 3) {
            entity.Velocity = new Vec3<double>(Sane(motion.Tags[0].GetDouble()), Sane(motion.Tags[1].GetDouble()),
                Sane(motion.Tags[2].GetDouble()));
        }

        if (tag["Rotation"] is ListTag rotation && rotation.Tags.Length == 2) {
            entity.Yaw = Angle.FromDegrees(rotation.Tags[0].GetFloat());
            entity.Pitch = Angle.FromDegrees(rotation.Tags[1].GetFloat());
            entity.HeadYaw = entity.Yaw;
        }

        if (tag["fall_distance"] is DoubleTag fall) {
            entity.FallDistance = fall.Value;
        }

        entity.OnGround = IsSet(tag["OnGround"]);

        if (tag["UUID"] is ArrayTag<int> uuid && uuid.Values.Length == 4) {
            entity.Uuid = UuidFrom(uuid.Values);
        }

        EntityMeta meta = entity.Meta;
        if (tag["Air"] is { } air) {
            meta = meta with { AirTicks = air.GetShort() };
        }

        if (tag["CustomName"] is { } customName) {
            meta = meta with { CustomName = new Optional<TextComponent>(true, TextComponent.FromTag(customName)) };
        }

        if (IsSet(tag["CustomNameVisible"])) {
            meta = meta with { CustomNameVisible = true };
        }

        if (IsSet(tag["Silent"])) {
            meta = meta with { Silent = true };
        }

        if (IsSet(tag["NoGravity"])) {
            meta = meta with { NoGravity = true };
        }

        if (IsSet(tag["Glowing"])) {
            meta = meta with { Status = (meta.Status ?? EntityStatus.None) | EntityStatus.Glowing };
        }

        if (entity.Type.Identifier == EntityType.ExperienceOrb.Identifier && tag["Value"] is { } value) {
            meta = new ExperienceOrbMeta(value.GetShort()) with {
                AirTicks = meta.AirTicks, CustomName = meta.CustomName, CustomNameVisible = meta.CustomNameVisible,
                Silent = meta.Silent, NoGravity = meta.NoGravity, Status = meta.Status
            };
            entity.TickCount = tag["Age"]?.GetShort() ?? 0;
        }

        entity.Meta = meta;

        if (entity is LivingEntity living) {
            if (tag["Health"] is FloatTag health) {
                living.Health = health.Value;
            }

            if (tag["AbsorptionAmount"] is FloatTag absorption) {
                living.Absorption = absorption.Value;
            }

            if (tag["equipment"] is CompoundTag equipment) {
                foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>()) {
                    if (equipment[SlotName(slot)] is { } item) {
                        living.SetEquipmentItem(slot, ItemStack.FromNbt(item, registry));
                    }
                }
            }
        }

        if (entity is Mob mob) {
            mob.LeftHanded = IsSet(tag["LeftHanded"]);
            mob.PersistenceRequired = IsSet(tag["PersistenceRequired"]);
            mob.NoAi = IsSet(tag["NoAI"]);
        }

        LoadAnimal(entity, tag);
        LoadExplosive(entity, tag, world);
        LoadUndead(entity, tag);
        MonsterSaveData.Load(entity, tag, registry);
        PassiveMobData.Load(entity, tag, registry);

        if (entity is ItemEntity itemEntity) {
            if (tag["Item"] is { } item) {
                itemEntity.Item = ItemStack.FromNbt(item, registry);
            }

            itemEntity.Health = tag["Health"]?.GetShort() ?? 5;
            itemEntity.Age = tag["Age"]?.GetShort() ?? 0;
            itemEntity.PickupDelay = tag["PickupDelay"]?.GetShort() ?? 0;
        }

        world.Events.CallEvent(new EntityLoadEvent {
            Entity = entity,
            World = world,
            Data = tag
        });

        return entity;
    }

    /// <summary>
    /// <c>addAdditionalSaveData</c> of <c>AgeableMob</c>, <c>Animal</c>, <c>Sheep</c>, <c>Chicken</c> and the
    /// three temperature variant animals.
    /// </summary>
    private static void SaveAnimal(Entity entity, Dictionary<string, INbtTag> data) {
        if (entity is AgeableMob ageable) {
            data["Age"] = new IntegerTag(ageable.Age);
            data["ForcedAge"] = new IntegerTag(ageable.ForcedAge);
            data["AgeLocked"] = Flag(ageable.AgeLocked);
        }

        if (entity is Animal animal) {
            data["InLove"] = new IntegerTag(animal.InLove);
        }

        switch (entity) {
            case Sheep sheep:
                data["Sheared"] = Flag(sheep.Sheared);
                data["Color"] = new ByteTag((sbyte)sheep.Color);
                break;
            case Cow cow when cow is not MushroomCow:
                data["variant"] = new StringTag(cow.Variant.Identifier.ToString());
                break;
            case Pig pig:
                data["variant"] = new StringTag(pig.Variant.Identifier.ToString());
                break;
            case Chicken chicken:
                data["EggLayTime"] = new IntegerTag(chicken.EggTime);
                data["variant"] = new StringTag(chicken.Variant.Identifier.ToString());
                break;
        }
    }

    private void LoadAnimal(Entity entity, CompoundTag tag) {
        if (entity is AgeableMob ageable) {
            ageable.Age = tag["Age"]?.GetInteger() ?? 0;
            ageable.ForcedAge = tag["ForcedAge"]?.GetInteger() ?? 0;
            ageable.AgeLocked = IsSet(tag["AgeLocked"]);
        }

        if (entity is Animal animal) {
            animal.InLove = tag["InLove"]?.GetInteger() ?? 0;
        }

        // An unknown variant keeps the class's default, as VariantUtils.readVariant does.
        Identifier? variant = tag["variant"] is StringTag { Value: { } name } ? Identifier.Parse(name) : default(Identifier?);

        switch (entity) {
            case Sheep sheep:
                sheep.Sheared = IsSet(tag["Sheared"]);
                sheep.Color = (DyeColor)((tag["Color"]?.GetByte() ?? 0) & 15);
                break;
            case Cow cow when cow is not MushroomCow && variant is { } id && registry.CowVariants.Contains(id):
                cow.Variant = registry.CowVariants[id];
                break;
            case Pig pig when variant is { } id && registry.PigVariants.Contains(id):
                pig.Variant = registry.PigVariants[id];
                break;
            case Chicken chicken:
                chicken.EggTime = tag["EggLayTime"]?.GetInteger() ?? chicken.EggTime;
                if (variant is { } chickenVariant && registry.ChickenVariants.Contains(chickenVariant)) {
                    chicken.Variant = registry.ChickenVariants[chickenVariant];
                }

                break;
        }
    }

    /// <summary><c>addAdditionalSaveData</c> of <c>Creeper</c>, <c>PrimedTnt</c> and <c>EndCrystal</c>.</summary>
    private void SaveExplosive(Entity entity, Dictionary<string, INbtTag> data) {
        switch (entity) {
            case Creeper creeper:
                data["powered"] = Flag(creeper.Powered);
                data["Fuse"] = new ShortTag((short)creeper.MaxSwell);
                data["ExplosionRadius"] = new ByteTag((sbyte)creeper.ExplosionRadius);
                data["ignited"] = Flag(creeper.Ignited);
                break;
            case PrimedTnt tnt:
                data["fuse"] = new ShortTag((short)tnt.Fuse);
                data["block_state"] = BlockStateNames.ToPaletteTag(tnt.BlockState.StateId, registry);
                if (tnt.ExplosionPower != PrimedTnt.DefaultExplosionPower) {
                    data["explosion_power"] = new FloatTag(tnt.ExplosionPower);
                }

                if (tnt.Owner is { } owner) {
                    data["owner"] = new ArrayTag<int>(UuidInts(owner.Uuid));
                }

                break;
            case EndCrystal crystal:
                if (crystal.BeamTarget is { } beam) {
                    data["beam_target"] = new ArrayTag<int>([beam.X, beam.Y, beam.Z]);
                }

                data["ShowBottom"] = Flag(crystal.ShowBottom);
                break;
        }
    }

    /// <summary>
    /// <c>readAdditionalSaveData</c> of the same three. A TNT's owner is found in the world it loads into,
    /// as <c>EntityReference</c> resolves it, and only if that entity is already there.
    /// </summary>
    private void LoadExplosive(Entity entity, CompoundTag tag, World world) {
        switch (entity) {
            case Creeper creeper:
                creeper.Powered = IsSet(tag["powered"]);
                creeper.MaxSwell = tag["Fuse"]?.GetShort() ?? Creeper.DefaultMaxSwell;
                creeper.ExplosionRadius = tag["ExplosionRadius"]?.GetByte() ?? (sbyte)Creeper.DefaultExplosionRadius;
                if (IsSet(tag["ignited"])) {
                    creeper.Ignite();
                }

                break;
            case PrimedTnt tnt:
                tnt.Fuse = tag["fuse"]?.GetShort() ?? PrimedTnt.DefaultFuseTime;
                if (tag["block_state"] is { } state) {
                    tnt.BlockState = registry.Blocks.GetByStateId(BlockStateNames.FromPaletteTag(state, registry));
                }

                tnt.ExplosionPower = Math.Clamp(tag["explosion_power"]?.GetFloat() ?? PrimedTnt.DefaultExplosionPower, 0.0f, 128.0f);
                if (tag["owner"] is ArrayTag<int> { Values.Length: 4 } owner) {
                    Guid id = UuidFrom(owner.Values);
                    tnt.Owner = world.Entities.GetEntities().OfType<LivingEntity>().FirstOrDefault(e => e.Uuid == id);
                }

                break;
            case EndCrystal crystal:
                crystal.BeamTarget = tag["beam_target"] is ArrayTag<int> { Values.Length: 3 } beam
                    ? new Vec3<int>(beam.Values[0], beam.Values[1], beam.Values[2])
                    : null;
                crystal.ShowBottom = tag["ShowBottom"] is not ByteTag { Value: 0 };
                break;
        }
    }

    private static double Sane(double component) => Math.Abs(component) > 10.0 ? 0.0 : component;

    /// <summary><c>EquipmentSlot.getSerializedName</c>, the keys of <c>EntityEquipment.CODEC</c>.</summary>
    private static string SlotName(EquipmentSlot slot) => slot switch {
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

    private static ListTag Doubles(double x, double y, double z) {
        return new ListTag(new DoubleTag(x), new DoubleTag(y), new DoubleTag(z));
    }

    private static ByteTag Flag(bool value) => new(value ? (sbyte)1 : (sbyte)0);

    private static bool IsSet(INbtTag? tag) => tag is ByteTag { Value: not 0 };

    /// <summary><c>UUIDUtil.CODEC</c>: the most significant long's two halves, then the least's.</summary>
    public static int[] UuidInts(Guid id) {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes, bigEndian: true, out _);
        return [
            BinaryPrimitives.ReadInt32BigEndian(bytes[..4]),
            BinaryPrimitives.ReadInt32BigEndian(bytes[4..8]),
            BinaryPrimitives.ReadInt32BigEndian(bytes[8..12]),
            BinaryPrimitives.ReadInt32BigEndian(bytes[12..])
        ];
    }

    public static Guid UuidFrom(ReadOnlySpan<int> ints) {
        Span<byte> bytes = stackalloc byte[16];
        for (int i = 0; i < 4; i++) {
            BinaryPrimitives.WriteInt32BigEndian(bytes[(i * 4)..], ints[i]);
        }

        return new Guid(bytes, bigEndian: true);
    }
}
