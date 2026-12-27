using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Spawning;

/// <summary>
/// <c>finalizeSpawn</c> for every type a biome's or a structure's table names, transcribed per class down
/// the chain to <c>Mob.finalizeSpawn</c>, drawing from the level random in the order vanilla does.
/// </summary>
/// <remarks>
/// <b>The order of the draws is the specification.</b> Every mob in a chunk draws from the one level
/// random, so a draw missing from one mob's finalizer moves every mob after it in the chunk.
/// <p/>
/// A type with no finalizer here ends the chunk's spawning, through <see cref="Result.Diverged"/>, rather
/// than carrying on with draws that would no longer be vanilla's.
/// </remarks>
public static partial class MobFinalizers {
    /// <summary><c>SpawnGroupData</c>: what one mob of a group hands the next.</summary>
    public class GroupData;

    /// <summary><c>AgeableMob.AgeableMobGroupData</c>.</summary>
    public class AgeableGroupData(bool shouldSpawnBaby, float babySpawnChance) : GroupData {
        public AgeableGroupData(bool shouldSpawnBaby) : this(shouldSpawnBaby, 0.05f) { }
        public AgeableGroupData(float babySpawnChance) : this(true, babySpawnChance) { }

        public int GroupSize { get; set; }
        public bool ShouldSpawnBaby => shouldSpawnBaby;
        public float BabySpawnChance => babySpawnChance;
    }

    private sealed class RabbitGroupData(int variant) : AgeableGroupData(1.0f) {
        public int Variant => variant;
    }

    private sealed class WolfPackData(Identifier variant) : AgeableGroupData(false) {
        public Identifier Variant => variant;
    }

    private sealed class FoxGroupData(string type) : AgeableGroupData(false) {
        public string Type => type;
    }

    private sealed class HorseGroupData(int variant) : AgeableGroupData(true) {
        public int Variant => variant;
    }

    private sealed class LlamaGroupData(int variant) : AgeableGroupData(true) {
        public int Variant => variant;
    }

    /// <summary>What a finalizer hands back: the group data for the next mob, or that it diverged.</summary>
    public readonly record struct Result(GroupData? Group, bool Diverged);

    /// <summary>
    /// What every finalizer reads: the level, the pack's data, the level random, and for a natural
    /// spawn the reason, the local difficulty and the mob's own random.
    /// </summary>
    public readonly record struct Context(ISpawnLevel Level, VanillaSpawnData Data, RandomSource Random) {
        public EntitySpawnReason Reason { get; init; } = EntitySpawnReason.ChunkGeneration;

        public DifficultyInstance Difficulty { get; init; }

        /// <summary>
        /// <c>Entity.random</c>, the mob's own, which a zombie's attributes, a piglin's weapon and a
        /// salmon's size are drawn from.
        /// </summary>
        public RandomSource? MobRandom { get; init; }

        /// <summary>Where a rider or a vehicle a finalizer builds gets its own random.</summary>
        public Func<RandomSource>? NewMobRandom { get; init; }

        /// <summary>The level as a natural spawn level, which every hostile finalizer needs.</summary>
        public INaturalSpawnLevel Natural => Level as INaturalSpawnLevel ?? throw new InvalidOperationException(
            "This finalizer reads the difficulty or nearby entities, which only a natural spawn level answers.");

        public RandomSource OwnRandom => MobRandom ?? throw new InvalidOperationException(
            "This finalizer draws from the mob's own random, which the caller has to supply.");

        /// <summary>The same context for a mob a finalizer is building alongside its own.</summary>
        public Context ForCompanion(EntitySpawnReason reason) => this with {
            Reason = reason, MobRandom = NewMobRandom?.Invoke() ?? LegacyRandomSource.Create()
        };
    }

    private delegate Result Finalizer(Context context, SpawnedMob mob, GroupData? group);

    private static readonly Dictionary<Identifier, Finalizer> Finalizers = WithHostile(new() {
        [EntityType.Sheep.Identifier] = Sheep,
        [EntityType.Cow.Identifier] = (c, m, g) => RegistryVariant(c, m, g, "cow_variant", "cow_sound_variant"),
        [EntityType.Pig.Identifier] = (c, m, g) => RegistryVariant(c, m, g, "pig_variant", "pig_sound_variant"),
        [EntityType.Chicken.Identifier] = (c, m, g) => RegistryVariant(c, m, g, "chicken_variant", "chicken_sound_variant"),
        [EntityType.Rabbit.Identifier] = Rabbit,
        [EntityType.Wolf.Identifier] = Wolf,
        [EntityType.Fox.Identifier] = Fox,
        [EntityType.Horse.Identifier] = Horse,
        [EntityType.Donkey.Identifier] = AbstractHorse,
        [EntityType.Mule.Identifier] = AbstractHorse,
        [EntityType.Llama.Identifier] = Llama,
        [EntityType.PolarBear.Identifier] = (c, m, g) => Ageable(c, m, g ?? new AgeableGroupData(1.0f)),
        [EntityType.Panda.Identifier] = Panda,
        [EntityType.Parrot.Identifier] = (c, m, g) => {
            m.VariantId = c.Random.NextInt(ParrotVariants);
            return Ageable(c, m, g ?? new AgeableGroupData(false));
        },
        [EntityType.Turtle.Identifier] = (c, m, g) => {
            m.HomePos = BlockPosition(m);
            return Ageable(c, m, g);
        },
        [EntityType.Goat.Identifier] = Goat,
        [EntityType.Frog.Identifier] = Frog,
        [EntityType.Armadillo.Identifier] = Ageable,
        [EntityType.Camel.Identifier] = Ageable,
        [EntityType.Mooshroom.Identifier] = Ageable,
        [EntityType.Strider.Identifier] = Strider,
        [EntityType.Cat.Identifier] = Cat
    });

    /// <summary>Whether a type's <c>finalizeSpawn</c> is transcribed.</summary>
    public static bool IsTranscribed(IEntityType type) => Finalizers.ContainsKey(type.Identifier);

    public static Result Finalize(Context context, SpawnedMob mob, GroupData? group) {
        return Finalizers.TryGetValue(mob.Type.Identifier, out Finalizer? finalizer)
            ? finalizer(context, mob, group)
            : new Result(group, true);
    }

    /// <summary><c>Mob.finalizeSpawn</c>.</summary>
    private static Result Mob(Context context, SpawnedMob mob, GroupData? group) {
        mob.FollowRangeBonus = context.Random.Triangle(0.0, 0.11485000000000001);
        mob.LeftHanded = context.Random.NextFloat() < 0.05f;
        return new Result(group, false);
    }

    /// <summary><c>AgeableMob.finalizeSpawn</c>.</summary>
    private static Result Ageable(Context context, SpawnedMob mob, GroupData? group) {
        group ??= new AgeableGroupData(true);
        AgeableGroupData ageable = (AgeableGroupData)group;

        if (ageable.ShouldSpawnBaby && ageable.GroupSize > 0 && context.Random.NextFloat() <= ageable.BabySpawnChance) {
            mob.Baby = CanBeABaby(mob.Type);
        }

        ageable.GroupSize++;
        return Mob(context, mob, group);
    }

    /// <summary><c>AgeableMob.canBeABaby</c>, which a frog and a parrot override to false.</summary>
    private static bool CanBeABaby(IEntityType type) {
        return type.Identifier != EntityType.Frog.Identifier && type.Identifier != EntityType.Parrot.Identifier;
    }

    private static Vec3<int> BlockPosition(SpawnedMob mob) {
        return new Vec3<int>((int)Math.Floor(mob.Position.X), (int)Math.Floor(mob.Position.Y), (int)Math.Floor(mob.Position.Z));
    }

    private static Identifier BiomeAt(Context context, SpawnedMob mob) {
        Vec3<int> pos = BlockPosition(mob);
        return context.Level.GetBiome(pos.X, pos.Y, pos.Z);
    }

    /// <summary>
    /// <c>Sheep.finalizeSpawn</c>: <c>SheepColorSpawnRules.getSheepColor</c> for the biome at the sheep.
    /// </summary>
    private static Result Sheep(Context context, SpawnedMob mob, GroupData? group) {
        Identifier biome = BiomeAt(context, mob);
        mob.SheepColor = SheepColors.Pick(context.Data, biome, context.Random);
        return Ageable(context, mob, group);
    }

    /// <summary>
    /// <c>Cow</c>, <c>Pig</c> and <c>Chicken.finalizeSpawn</c>: a variant by spawn condition, then a
    /// sound variant at random.
    /// </summary>
    private static Result RegistryVariant(Context context, SpawnedMob mob, GroupData? group, string variants, string sounds) {
        if (SelectVariantToSpawn(context, mob, variants) is { } variant) {
            mob.Variant = variant;
            mob.VariantRegistry = variants;
        }

        PickSoundVariant(context, mob, sounds);
        return Ageable(context, mob, group);
    }

    private static void PickSoundVariant(Context context, SpawnedMob mob, string registry) {
        IReadOnlyList<Identifier> all = context.Data.SoundVariants(registry);
        if (all.Count == 0) {
            return;
        }

        mob.SoundVariant = all[context.Random.NextInt(all.Count)];
        mob.SoundVariantRegistry = registry;
    }

    /// <summary>
    /// <c>VariantUtils.selectVariantToSpawn</c>, which is <c>PriorityProvider.pick</c>: every selector of
    /// every element, highest priority first in a stable sort, keeping the ones that match at the highest
    /// priority any matched, then one of those at random. One survivor is still a draw.
    /// </summary>
    private static Identifier? SelectVariantToSpawn(Context context, SpawnedMob mob, string registry) {
        Vec3<int> at = BlockPosition(mob);
        SpawnContext spawnContext = new(context.Data, BiomeAt(context, mob));
        if (context.Level is INaturalSpawnLevel natural) {
            spawnContext = spawnContext with {
                MoonBrightness = natural.MoonBrightness(at.X, at.Y, at.Z),
                InStructure = ids => natural.StructureStartsAt(at.X, at.Z).Any(start =>
                    ids.Contains(start.Structure) && start.Pieces.Any(piece => piece.IsInside(at.X, at.Y, at.Z)))
            };
        }

        List<(Identifier Id, int Priority, SpawnCondition? Condition)> unpacked = [];
        foreach (SpawnVariant variant in context.Data.Variants(registry)) {
            foreach (SpawnVariant.Selector selector in variant.Selectors) {
                unpacked.Add((variant.Id, selector.Priority, selector.Condition));
            }
        }

        // List.sort is a stable merge sort, and LINQ's OrderBy is stable too.
        List<(Identifier Id, int Priority, SpawnCondition? Condition)> sorted = unpacked.OrderByDescending(e => e.Priority).ToList();
        List<Identifier> selected = [];
        int highestMatchedPriority = int.MinValue;
        foreach ((Identifier id, int priority, SpawnCondition? condition) in sorted) {
            if (priority < highestMatchedPriority) {
                continue;
            }

            if (condition == null || condition.Test(spawnContext)) {
                highestMatchedPriority = priority;
                selected.Add(id);
            }
        }

        return selected.Count == 0 ? (Identifier?)null : selected[context.Random.NextInt(selected.Count)];
    }

    /// <summary><c>Rabbit.finalizeSpawn</c> and <c>getRandomRabbitVariant</c>.</summary>
    private static Result Rabbit(Context context, SpawnedMob mob, GroupData? group) {
        Identifier biome = BiomeAt(context, mob);
        int randomVal = context.Random.NextInt(100);
        int variant;
        if (context.Data.BiomeIn(SpawnsWhiteRabbits, biome)) {
            variant = randomVal < 80 ? RabbitWhite : RabbitWhiteSplotched;
        } else if (context.Data.BiomeIn(SpawnsGoldRabbits, biome)) {
            variant = RabbitGold;
        } else {
            variant = randomVal < 50 ? RabbitBrown : randomVal < 90 ? RabbitSalt : RabbitBlack;
        }

        if (group is RabbitGroupData rabbits) {
            variant = rabbits.Variant;
        } else {
            group = new RabbitGroupData(variant);
        }

        mob.VariantId = variant;
        return Ageable(context, mob, group);
    }

    private const int RabbitBrown = 0, RabbitWhite = 1, RabbitBlack = 2, RabbitWhiteSplotched = 3, RabbitGold = 4, RabbitSalt = 5;

    private static readonly Identifier SpawnsWhiteRabbits = "minecraft:spawns_white_rabbits";
    private static readonly Identifier SpawnsGoldRabbits = "minecraft:spawns_gold_rabbits";
    private static readonly Identifier SpawnsSnowFoxes = "minecraft:spawns_snow_foxes";

    /// <summary><c>Wolf.finalizeSpawn</c>: one variant for the whole pack, from the first wolf's biome.</summary>
    private static Result Wolf(Context context, SpawnedMob mob, GroupData? group) {
        if (group is WolfPackData pack) {
            mob.Variant = pack.Variant;
            mob.VariantRegistry = "wolf_variant";
        } else if (SelectVariantToSpawn(context, mob, "wolf_variant") is { } selected) {
            mob.Variant = selected;
            mob.VariantRegistry = "wolf_variant";
            group = new WolfPackData(selected);
        }

        PickSoundVariant(context, mob, "wolf_sound_variant");
        return Ageable(context, mob, group);
    }

    /// <summary>
    /// <c>Fox.finalizeSpawn</c>. The third fox of a group on is a baby, which is the group size rather
    /// than a draw, and then <c>populateDefaultEquipmentSlots</c> may put something in its mouth.
    /// </summary>
    private static Result Fox(Context context, SpawnedMob mob, GroupData? group) {
        string type = context.Data.BiomeIn(SpawnsSnowFoxes, BiomeAt(context, mob)) ? "snow" : "red";
        bool baby = false;
        if (group is FoxGroupData foxes) {
            type = foxes.Type;
            if (foxes.GroupSize >= 2) {
                baby = true;
            }
        } else {
            group = new FoxGroupData(type);
        }

        mob.FoxType = type;
        if (baby) {
            mob.Baby = true;
        }

        RandomSource random = context.Random;
        if (random.NextFloat() < 0.2f) {
            float odds = random.NextFloat();
            Identifier held;
            if (odds < 0.05f) {
                held = Item.Emerald.Identifier;
            } else if (odds < 0.2f) {
                held = Item.Egg.Identifier;
            } else if (odds < 0.4f) {
                held = random.NextBoolean() ? Item.RabbitFoot.Identifier : Item.RabbitHide.Identifier;
            } else if (odds < 0.6f) {
                held = Item.Wheat.Identifier;
            } else if (odds < 0.8f) {
                held = Item.Leather.Identifier;
            } else {
                held = Item.Feather.Identifier;
            }

            mob.MainHandItem = held;
        }

        return Ageable(context, mob, group);
    }

    /// <summary>
    /// <c>AbstractHorse.finalizeSpawn</c> and <c>randomizeAttributes</c>: a horse rolls all three of its
    /// attributes, anything with a chest (a donkey, a mule, a llama) only its health.
    /// </summary>
    private static Result AbstractHorse(Context context, SpawnedMob mob, GroupData? group) {
        group ??= new AgeableGroupData(0.2f);
        RandomSource random = context.Random;

        if (EntityClasses.Is(mob.Type.Identifier, EntityClass.AbstractChestedHorse)) {
            mob.BaseAttributes[Attribute.MaxHealth.Identifier] = 15.0f + random.NextInt(8) + random.NextInt(9);
        } else if (mob.Type.Identifier == EntityType.Horse.Identifier) {
            mob.BaseAttributes[Attribute.MaxHealth.Identifier] = 15.0f + random.NextInt(8) + random.NextInt(9);
            mob.BaseAttributes[Attribute.MovementSpeed.Identifier] =
                ((double)0.45f + random.NextDouble() * 0.3 + random.NextDouble() * 0.3 + random.NextDouble() * 0.3) * 0.25;
            mob.BaseAttributes[Attribute.JumpStrength.Identifier] =
                (double)0.4f + random.NextDouble() * 0.2 + random.NextDouble() * 0.2 + random.NextDouble() * 0.2;
        }

        return Ageable(context, mob, group);
    }

    /// <summary><c>Horse.finalizeSpawn</c>: one coat for the herd, markings per horse.</summary>
    private static Result Horse(Context context, SpawnedMob mob, GroupData? group) {
        int variant;
        if (group is HorseGroupData herd) {
            variant = herd.Variant;
        } else {
            variant = context.Random.NextInt(HorseVariants);
            group = new HorseGroupData(variant);
        }

        int markings = context.Random.NextInt(HorseMarkings);
        mob.VariantId = (variant & 0xFF) | ((markings << 8) & 0xFF00);
        return AbstractHorse(context, mob, group);
    }

    private const int HorseVariants = 7, HorseMarkings = 5, LlamaVariants = 4, ParrotVariants = 5;

    /// <summary><c>Llama.finalizeSpawn</c>.</summary>
    private static Result Llama(Context context, SpawnedMob mob, GroupData? group) {
        RandomSource random = context.Random;
        int maxStrength = random.NextFloat() < 0.04f ? 5 : 3;
        mob.LlamaStrength = 1 + random.NextInt(maxStrength);

        int variant;
        if (group is LlamaGroupData herd) {
            variant = herd.Variant;
        } else {
            variant = random.NextInt(LlamaVariants);
            group = new LlamaGroupData(variant);
        }

        mob.VariantId = variant;
        return AbstractHorse(context, mob, group);
    }

    private static readonly string[] PandaGenes = ["normal", "lazy", "worried", "playful", "brown", "weak", "aggressive"];

    /// <summary><c>Panda.Gene.getRandom</c>, as an index into <see cref="PandaGenes"/>.</summary>
    private static int RandomGene(RandomSource random) {
        int nextInt = random.NextInt(16);
        if (nextInt == 0) {
            return 1;
        }

        if (nextInt == 1) {
            return 2;
        }

        if (nextInt == 2) {
            return 3;
        }

        if (nextInt == 4) {
            return 6;
        }

        if (nextInt < 9) {
            return 5;
        }

        return nextInt < 11 ? 4 : 0;
    }

    /// <summary><c>Panda.finalizeSpawn</c> and <c>setAttributes</c>.</summary>
    private static Result Panda(Context context, SpawnedMob mob, GroupData? group) {
        int main = RandomGene(context.Random);
        int hidden = RandomGene(context.Random);
        mob.MainGene = PandaGenes[main];
        mob.HiddenGene = PandaGenes[hidden];

        // getVariantFromGenes: a recessive main gene shows only when the hidden one matches it.
        bool recessive = main is 4 or 5;
        int shown = recessive ? main == hidden ? main : 0 : main;
        if (shown == 5) {
            mob.BaseAttributes[Attribute.MaxHealth.Identifier] = 10.0;
        }

        if (shown == 1) {
            mob.BaseAttributes[Attribute.MovementSpeed.Identifier] = 0.07f;
        }

        return Ageable(context, mob, group ?? new AgeableGroupData(0.2f));
    }

    /// <summary><c>Goat.finalizeSpawn</c>, which rolls its horns before <c>AgeableMob</c> can make it a baby.</summary>
    private static Result Goat(Context context, SpawnedMob mob, GroupData? group) {
        RandomSource random = context.Random;
        mob.Memories[LongJumpCoolingDown] = random.NextIntBetweenInclusive(600, 1200);
        mob.Memories[RamCooldownTicks] = random.NextIntBetweenInclusive(600, 6000);
        mob.ScreamingGoat = random.NextDouble() < 0.02;
        mob.LeftHorn = true;
        mob.RightHorn = true;
        if (random.NextFloat() < 0.1f) {
            if (random.NextBoolean()) {
                mob.LeftHorn = false;
            } else {
                mob.RightHorn = false;
            }
        }

        return Ageable(context, mob, group);
    }

    private static readonly Identifier LongJumpCoolingDown = "minecraft:long_jump_cooling_down";
    private static readonly Identifier RamCooldownTicks = "minecraft:ram_cooldown_ticks";

    /// <summary><c>Frog.finalizeSpawn</c> and <c>FrogAi.initMemories</c>.</summary>
    private static Result Frog(Context context, SpawnedMob mob, GroupData? group) {
        if (SelectVariantToSpawn(context, mob, "frog_variant") is { } variant) {
            mob.Variant = variant;
            mob.VariantRegistry = "frog_variant";
        }

        mob.Memories[LongJumpCoolingDown] = context.Random.NextIntBetweenInclusive(100, 140);
        return Ageable(context, mob, group);
    }

    /// <summary><c>Cat.finalizeSpawn</c>: an animal's first, then a variant by spawn condition and a sound variant.</summary>
    private static Result Cat(Context context, SpawnedMob mob, GroupData? group) {
        Result result = Ageable(context, mob, group);
        if (SelectVariantToSpawn(context, mob, "cat_variant") is { } variant) {
            mob.Variant = variant;
            mob.VariantRegistry = "cat_variant";
        }

        PickSoundVariant(context, mob, "cat_sound_variant");
        return result;
    }

    /// <summary>
    /// <c>Strider.finalizeSpawn</c>: an adult may carry a zombified piglin holding a warped fungus on a
    /// stick, and then wears a saddle, or carry a baby strider.
    /// </summary>
    private static Result Strider(Context context, SpawnedMob mob, GroupData? group) {
        if (mob.Baby) {
            return Ageable(context, mob, group);
        }

        RandomSource random = context.Random;
        if (random.NextInt(30) == 0) {
            SpawnedMob jockey = Companion(mob, EntityType.ZombifiedPiglin);
            Result rider = Finalize(context.ForCompanion(EntitySpawnReason.Jockey), jockey,
                new ZombieGroupData(Zombie.SpawnAsBabyOdds(random), false));
            jockey.Equipment[EquipmentSlot.MainHand] = new ItemStack(Item.WarpedFungusOnAStick);
            jockey.Riding = mob;
            mob.Equipment[EquipmentSlot.Saddle] = new ItemStack(Item.Saddle);
            mob.DropChances[EquipmentSlot.Saddle] = GuaranteedDrop;
            if (rider.Diverged) {
                return rider;
            }

            group = new AgeableGroupData(0.0f);
        } else if (random.NextInt(10) == 0) {
            SpawnedMob jockey = Companion(mob, EntityType.Strider);
            jockey.Baby = true;
            Result rider = Finalize(context.ForCompanion(EntitySpawnReason.Jockey), jockey, null);
            jockey.Riding = mob;
            if (rider.Diverged) {
                return rider;
            }

            group = new AgeableGroupData(0.0f);
        } else {
            group = new AgeableGroupData(0.5f);
        }

        return Ageable(context, mob, group);
    }
}

/// <summary><c>SheepColorSpawnRules</c>: a colour table per climate, each a weighted list of providers.</summary>
public static class SheepColors {
    private static readonly Identifier SpawnsWarmVariantFarmAnimals = "minecraft:spawns_warm_variant_farm_animals";
    private static readonly Identifier SpawnsColdVariantFarmAnimals = "minecraft:spawns_cold_variant_farm_animals";

    /// <summary>
    /// One configuration: four single colours and a common one, whose provider is itself a weighted
    /// choice between that colour and pink, so picking it draws twice.
    /// </summary>
    private sealed record Configuration((DyeColor Color, int Weight)[] Singles, DyeColor Common);

    private static readonly Configuration Temperate = new(
        [(DyeColor.Black, 5), (DyeColor.Gray, 5), (DyeColor.LightGray, 5), (DyeColor.Brown, 3)], DyeColor.White);

    private static readonly Configuration Warm = new(
        [(DyeColor.Gray, 5), (DyeColor.LightGray, 5), (DyeColor.White, 5), (DyeColor.Black, 3)], DyeColor.Brown);

    private static readonly Configuration Cold = new(
        [(DyeColor.LightGray, 5), (DyeColor.Gray, 5), (DyeColor.White, 5), (DyeColor.Brown, 3)], DyeColor.Black);

    private const int CommonWeight = 82;

    public static DyeColor Pick(VanillaSpawnData data, Identifier biome, RandomSource random) {
        Configuration configuration = data.BiomeIn(SpawnsWarmVariantFarmAnimals, biome) ? Warm
            : data.BiomeIn(SpawnsColdVariantFarmAnimals, biome) ? Cold
            : Temperate;

        int total = configuration.Singles.Sum(s => s.Weight) + CommonWeight;
        int selection = random.NextInt(total);
        foreach ((DyeColor color, int weight) in configuration.Singles) {
            selection -= weight;
            if (selection < 0) {
                return color;
            }
        }

        return random.NextInt(500) < 499 ? configuration.Common : DyeColor.Pink;
    }
}
