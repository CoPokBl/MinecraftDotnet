using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Ambient;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Equine;
using ManagedServer.Entities.Types.Tamable;
using ManagedServer.Entities.Types.Water;
using ManagedServer.Spawning;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;

namespace ManagedServer.Entities.Persistence;

/// <summary>
/// The <c>addAdditionalSaveData</c> and <c>readAdditionalSaveData</c> keys of the passive mob classes, under
/// vanilla's names. <see cref="EntitySerialiser"/> calls it for a save and a load, and
/// <c>ChunkGenerationSpawnFeature</c> applies a spawn's <c>finalizeSpawn</c> data through
/// <see cref="Load"/>, since that data is vanilla's saved keys too.
/// </summary>
public static class PassiveMobData {
    public static void Save(Entity entity, Dictionary<string, INbtTag> data) {
        if (entity is AbstractFish fish) {
            data["FromBucket"] = Flag(fish.FromBucket);
        }

        switch (entity) {
            case Salmon salmon:
                data["type"] = new StringTag(Salmon.NameOf(salmon.Variant));
                break;
            case TropicalFish tropical:
                data["Variant"] = new IntegerTag(tropical.PackedVariant);
                break;
            case Pufferfish puffer:
                data["PuffState"] = new IntegerTag(puffer.PuffState);
                break;
            case GlowSquid glow:
                data["DarkTicksRemaining"] = new IntegerTag(glow.DarkTicksRemaining);
                break;
            case Bat bat:
                data["BatFlags"] = new ByteTag(bat.Resting ? (sbyte)1 : (sbyte)0);
                break;
            case Rabbit rabbit:
                data["RabbitType"] = new IntegerTag((int)rabbit.Variant);
                data["MoreCarrotTicks"] = new IntegerTag(rabbit.MoreCarrotTicks);
                break;
            case Fox fox:
                data["Trusted"] = new ListTag(fox.TrustedUuids.Select(Uuid).ToArray<INbtTag>());
                data["Sleeping"] = Flag(fox.IsSleeping);
                data["Type"] = new StringTag(Fox.NameOf(fox.Variant));
                data["Sitting"] = Flag(fox.IsSitting);
                data["Crouching"] = Flag(fox.IsCrouching);
                break;
            case PolarBear bear:
                data["anger_end_time"] = new LongTag(bear.Anger.EndTime);
                if (bear.Anger.Target is { } bearAngryAt) {
                    data["angry_at"] = Uuid(bearAngryAt);
                }

                break;
            case MushroomCow mooshroom:
                data["Type"] = new StringTag(MushroomCow.NameOf(mooshroom.Colour));
                break;
            case Ocelot ocelot:
                data["Trusting"] = Flag(ocelot.Trusting);
                break;
            case Dolphin dolphin:
                data["GotFish"] = Flag(dolphin.GotFish);
                data["Moistness"] = new IntegerTag(dolphin.Moistness);
                break;
            case Turtle turtle:
                data["home_pos"] = new ArrayTag<int>([turtle.HomePos.X, turtle.HomePos.Y, turtle.HomePos.Z]);
                data["has_egg"] = Flag(turtle.HasEgg);
                break;
        }

        if (entity is TamableAnimal tamable) {
            if (tamable.OwnerUuid is { } owner) {
                data["Owner"] = Uuid(owner);
            }

            data["Sitting"] = Flag(tamable.OrderedToSit);
        }

        switch (entity) {
            case Parrot parrot:
                data["Variant"] = new IntegerTag((int)parrot.Variant);
                break;
            case Cat cat:
                data["variant"] = new StringTag(cat.Variant.Identifier.ToString());
                data["CollarColor"] = new ByteTag((sbyte)cat.CollarColor);
                data["sound_variant"] = new StringTag(cat.SoundVariant.Identifier.ToString());
                break;
            case Wolf wolf:
                data["CollarColor"] = new ByteTag((sbyte)wolf.CollarColor);
                data["variant"] = new StringTag(wolf.Variant.Identifier.ToString());
                data["anger_end_time"] = new LongTag(wolf.PersistentAngerEndTime);
                if (wolf.PersistentAngerTarget is { } angryAt) {
                    data["angry_at"] = Uuid(angryAt);
                }

                data["sound_variant"] = new StringTag(wolf.SoundVariant.Identifier.ToString());
                break;
        }

        if (entity is AbstractHorse horse) {
            data["EatingHaystack"] = Flag(horse.IsEating);
            data["Bred"] = Flag(horse.IsBred);
            data["Temper"] = new IntegerTag(horse.Temper);
            data["Tame"] = Flag(horse.IsTamed);
            if (horse.OwnerUuid is { } owner) {
                data["Owner"] = Uuid(owner);
            }
        }

        if (entity is AbstractChestedHorse chested) {
            data["ChestedHorse"] = Flag(chested.HasChest);
        }

        switch (entity) {
            case Horse h:
                data["Variant"] = new IntegerTag(h.PackedVariant);
                break;
            case Llama llama:
                data["Variant"] = new IntegerTag((int)llama.Variant);
                data["Strength"] = new IntegerTag(llama.Strength);
                break;
        }
    }

    /// <summary>A key that is absent keeps the class's default, as each vanilla reader's <c>orElse</c> does.</summary>
    public static void Load(Entity entity, CompoundTag tag, MinecraftRegistry registry) {
        if (entity is AbstractFish fish && tag["FromBucket"] is { } fromBucket) {
            fish.FromBucket = IsSet(fromBucket);
        }

        switch (entity) {
            case Salmon salmon when tag["type"] is StringTag { Value: { } size } && Salmon.Parse(size) is { } parsed:
                salmon.Variant = parsed;
                break;
            case TropicalFish tropical when tag["Variant"] is { } variant:
                tropical.PackedVariant = variant.GetInteger();
                break;
            case Pufferfish puffer when tag["PuffState"] is { } puff:
                puffer.PuffState = Math.Min(puff.GetInteger(), 2);
                break;
            case GlowSquid glow when tag["DarkTicksRemaining"] is { } dark:
                glow.DarkTicksRemaining = dark.GetInteger();
                break;
            case Bat bat when tag["BatFlags"] is { } flags:
                bat.Resting = (flags.GetByte() & 1) != 0;
                break;
            case Rabbit rabbit:
                if (tag["RabbitType"] is { } type) {
                    rabbit.Variant = Rabbit.ById(type.GetInteger());
                }

                rabbit.MoreCarrotTicks = tag["MoreCarrotTicks"]?.GetInteger() ?? rabbit.MoreCarrotTicks;
                break;
            case Fox fox:
                if (tag["Trusted"] is ListTag trusted) {
                    foreach (INbtTag id in trusted.Tags) {
                        if (id is ArrayTag<int> { Values.Length: 4 } ints) {
                            fox.AddTrusted(EntitySerialiser.UuidFrom(ints.Values));
                        }
                    }
                }

                fox.IsSleeping = IsSet(tag["Sleeping"]);
                if (tag["Type"] is StringTag { Value: { } foxType } && Fox.Parse(foxType) is { } foxVariant) {
                    fox.Variant = foxVariant;
                }

                fox.IsSitting = IsSet(tag["Sitting"]);
                fox.IsCrouching = IsSet(tag["Crouching"]);
                break;
            case PolarBear bear:
                bear.Anger.EndTime = tag["anger_end_time"] is LongTag bearEnd ? bearEnd.Value : NeutralMobAnger.NoAngerEndTime;
                if (tag["angry_at"] is ArrayTag<int> { Values.Length: 4 } bearAngry) {
                    bear.Anger.Target = EntitySerialiser.UuidFrom(bearAngry.Values);
                }

                break;
            case MushroomCow mooshroom when tag["Type"] is StringTag { Value: { } colour } && MushroomCow.Parse(colour) is { } parsedColour:
                mooshroom.Colour = parsedColour;
                break;
            case Ocelot ocelot:
                ocelot.Trusting = IsSet(tag["Trusting"]);
                break;
            case Dolphin dolphin:
                dolphin.GotFish = IsSet(tag["GotFish"]);
                dolphin.Moistness = tag["Moistness"]?.GetInteger() ?? Dolphin.TotalMoisture;
                break;
            case Turtle turtle:
                if (tag["home_pos"] is ArrayTag<int> { Values.Length: 3 } home) {
                    turtle.HomePos = new Vec3<int>(home.Values[0], home.Values[1], home.Values[2]);
                }

                turtle.HasEgg = IsSet(tag["has_egg"]);
                break;
        }

        if (entity is TamableAnimal tamable) {
            if (tag["Owner"] is ArrayTag<int> { Values.Length: 4 } owner) {
                tamable.OwnerUuid = EntitySerialiser.UuidFrom(owner.Values);
                tamable.SetTame(true, false);
            }

            tamable.OrderedToSit = IsSet(tag["Sitting"]);
            tamable.InSittingPose = tamable.OrderedToSit;

            // Attributes are not saved here, so a tame wolf's forty health has to be put back by hand.
            if (tamable is Wolf { IsTame: true }) {
                tamable.SetAttributeBaseValue(Minecraft.Data.Generated.Attribute.MaxHealth, Wolf.TameHealth);
            }
        }

        switch (entity) {
            case Parrot parrot when tag["Variant"] is { } parrotVariant:
                parrot.Variant = (Parrot.ParrotVariant)Math.Clamp(parrotVariant.GetInteger(), 0, 4);
                break;
            case Cat cat:
                if (tag["variant"] is StringTag { Value: { } catVariant } && registry.CatVariants.Contains(Identifier.Parse(catVariant))) {
                    cat.Variant = registry.CatVariants[Identifier.Parse(catVariant)];
                }

                if (tag["CollarColor"] is { } catCollar) {
                    cat.CollarColor = (DyeColor)(catCollar.GetByte() & 15);
                }

                if (tag["sound_variant"] is StringTag { Value: { } catSound } && registry.CatSoundVariants.Contains(Identifier.Parse(catSound))) {
                    cat.SoundVariant = registry.CatSoundVariants[Identifier.Parse(catSound)];
                }

                break;
            case Wolf wolf:
                if (tag["variant"] is StringTag { Value: { } wolfVariant } && registry.WolfVariants.Contains(Identifier.Parse(wolfVariant))) {
                    wolf.Variant = registry.WolfVariants[Identifier.Parse(wolfVariant)];
                }

                if (tag["CollarColor"] is { } collar) {
                    wolf.CollarColor = (DyeColor)(collar.GetByte() & 15);
                }

                wolf.PersistentAngerEndTime = tag["anger_end_time"] is LongTag end ? end.Value : -1L;
                if (tag["angry_at"] is ArrayTag<int> { Values.Length: 4 } angry) {
                    wolf.PersistentAngerTarget = EntitySerialiser.UuidFrom(angry.Values);
                }

                if (tag["sound_variant"] is StringTag { Value: { } sound } && registry.WolfSoundVariants.Contains(Identifier.Parse(sound))) {
                    wolf.SoundVariant = registry.WolfSoundVariants[Identifier.Parse(sound)];
                }

                break;
        }

        if (entity is AbstractHorse horse) {
            horse.IsEating = IsSet(tag["EatingHaystack"]);
            horse.IsBred = IsSet(tag["Bred"]);
            horse.Temper = tag["Temper"]?.GetInteger() ?? 0;
            horse.IsTamed = IsSet(tag["Tame"]);
            if (tag["Owner"] is ArrayTag<int> { Values.Length: 4 } owner) {
                horse.OwnerUuid = EntitySerialiser.UuidFrom(owner.Values);
            }
        }

        if (entity is AbstractChestedHorse chested) {
            chested.HasChest = IsSet(tag["ChestedHorse"]);
        }

        switch (entity) {
            case Horse h when tag["Variant"] is { } packed:
                h.PackedVariant = packed.GetInteger();
                break;
            case Llama llama:
                if (tag["Strength"] is { } strength) {
                    llama.Strength = strength.GetInteger();
                }

                if (tag["Variant"] is { } llamaVariant) {
                    llama.Variant = (Llama.LlamaVariant)Math.Clamp(llamaVariant.GetInteger(), 0, 3);
                }

                break;
        }
    }

    /// <summary>
    /// What a chunk generation spawn decided, applied as a load of the keys vanilla would have saved, plus
    /// the turtle's home, which <c>finalizeSpawn</c> sets and the spawner carries on its own.
    /// </summary>
    public static void ApplySpawn(Entity entity, SpawnedMob mob, CompoundTag finalized, MinecraftRegistry registry) {
        Load(entity, finalized, registry);
        if (entity is Turtle turtle && mob.HomePos is { } home) {
            turtle.HomePos = home;
        }
    }

    private static ArrayTag<int> Uuid(Guid id) => new(EntitySerialiser.UuidInts(id));

    private static ByteTag Flag(bool value) => new(value ? (sbyte)1 : (sbyte)0);

    private static bool IsSet(INbtTag? tag) => tag is ByteTag { Value: not 0 };
}
