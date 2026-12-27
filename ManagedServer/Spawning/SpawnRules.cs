using Minecraft.Data.Blocks;
using Minecraft.Data.Entities;
using ManagedServer.Worlds;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Placement.Helpers;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;
using NBT.Tags;

namespace ManagedServer.Spawning;

/// <summary><c>SpawnPlacementTypes</c>.</summary>
public enum SpawnPlacementType {
    NoRestrictions,
    InWater,
    InLava,
    OnGround
}

/// <summary>
/// <c>SpawnPlacements</c> for every type vanilla registers, and the block rules under them:
/// <c>isSpawnPositionOk</c>, <c>isValidEmptySpawnBlock</c>, <c>BlockState.isValidSpawn</c> and
/// <c>EntityType.isBlockDangerous</c>, plus each type's <c>getWalkTargetValue</c>, which
/// <c>PathfinderMob.checkSpawnRules</c> is.
/// </summary>
/// <remarks>
/// A predicate that reads light layers, the difficulty or the world seed needs an
/// <see cref="INaturalSpawnLevel"/>; a chunk generation level never reaches one, since every type a
/// biome's creature table names reads only blocks, the raw brightness and the biome.
/// </remarks>
public static class SpawnRules {
    /// <summary>One <c>SpawnPlacements.Data</c>.</summary>
    public sealed record Placement(SpawnPlacementType Type, HeightmapType Heightmap, SpawnPredicate Predicate);

    /// <summary><c>SpawnPlacements.SpawnPredicate</c>, with the level random every rule draws from.</summary>
    public delegate bool SpawnPredicate(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random);

    private static readonly Identifier AnimalsSpawnableOn = "minecraft:animals_spawnable_on";
    private static readonly Identifier ArmadilloSpawnableOn = "minecraft:armadillo_spawnable_on";
    private static readonly Identifier AxolotlsSpawnableOn = "minecraft:axolotls_spawnable_on";
    private static readonly Identifier BatsSpawnableOn = "minecraft:bats_spawnable_on";
    private static readonly Identifier CamelsSpawnableOn = "minecraft:camels_spawnable_on";
    private static readonly Identifier FrogsSpawnableOn = "minecraft:frogs_spawnable_on";
    private static readonly Identifier GoatsSpawnableOn = "minecraft:goats_spawnable_on";
    private static readonly Identifier MooshroomsSpawnableOn = "minecraft:mooshrooms_spawnable_on";
    private static readonly Identifier ParrotsSpawnableOn = "minecraft:parrots_spawnable_on";
    private static readonly Identifier PolarBearsSpawnableOnAlternate = "minecraft:polar_bears_spawnable_on_alternate";
    private static readonly Identifier RabbitsSpawnableOn = "minecraft:rabbits_spawnable_on";
    private static readonly Identifier WolvesSpawnableOn = "minecraft:wolves_spawnable_on";
    private static readonly Identifier FoxesSpawnableOn = "minecraft:foxes_spawnable_on";
    private static readonly Identifier Sand = "minecraft:sand";
    private static readonly Identifier PreventMobSpawningInside = "minecraft:prevent_mob_spawning_inside";
    private static readonly Identifier Fire = "minecraft:fire";
    private static readonly Identifier DefaultImmuneTo = "minecraft:default_immune_to";
    private static readonly Identifier PolarBearsSpawnOnAlternateBlocks = "minecraft:polar_bears_spawn_on_alternate_blocks";
    private static readonly Identifier MoreFrequentDrownedSpawns = "minecraft:more_frequent_drowned_spawns";
    private static readonly Identifier AllowsTropicalFishSpawnsAtAnyHeight = "minecraft:allows_tropical_fish_spawns_at_any_height";
    private static readonly Identifier AllowsSurfaceSlimeSpawns = "minecraft:allows_surface_slime_spawns";

    private static readonly Dictionary<Identifier, Placement> Placements = new() {
        [EntityType.Axolotl.Identifier] = Water((l, _, _, p, _) => BlockIn(l, AxolotlsSpawnableOn, p.X, p.Y - 1, p.Z)),
        [EntityType.Cod.Identifier] = Water(CheckSurfaceWaterAnimalSpawnRules),
        [EntityType.Dolphin.Identifier] = Water(CheckSurfaceWaterAnimalSpawnRules),
        [EntityType.Drowned.Identifier] = Water(CheckDrownedSpawnRules),
        [EntityType.Guardian.Identifier] = Water(CheckGuardianSpawnRules),
        [EntityType.Pufferfish.Identifier] = Water(CheckSurfaceWaterAnimalSpawnRules),
        [EntityType.Salmon.Identifier] = Water(CheckSurfaceWaterAnimalSpawnRules),
        [EntityType.Squid.Identifier] = Water(CheckSurfaceWaterAnimalSpawnRules),
        [EntityType.TropicalFish.Identifier] = Water(CheckTropicalFishSpawnRules),
        [EntityType.Armadillo.Identifier] = Ground(TagAndLight(ArmadilloSpawnableOn)),
        [EntityType.Bat.Identifier] = Ground(CheckBatSpawnRules),
        [EntityType.Blaze.Identifier] = Ground(CheckAnyLightMonsterSpawnRules),
        [EntityType.Bogged.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Breeze.Identifier] = Ground(CheckAnyLightMonsterSpawnRules),
        [EntityType.Camel.Identifier] = Ground(TagAndLight(CamelsSpawnableOn)),
        [EntityType.CamelHusk.Identifier] = Ground(CheckSurfaceMonstersSpawnRules),
        [EntityType.CaveSpider.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Chicken.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.Cow.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.Creeper.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Donkey.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.Enderman.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Endermite.Identifier] = Ground(CheckEndermiteSpawnRules),
        [EntityType.EnderDragon.Identifier] = Ground(CheckMobSpawnRules),
        [EntityType.Frog.Identifier] = Ground(TagAndLight(FrogsSpawnableOn)),
        [EntityType.Ghast.Identifier] = Ground(CheckGhastSpawnRules),
        [EntityType.HappyGhast.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.Giant.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.GlowSquid.Identifier] = Water(CheckGlowSquidSpawnRules),
        [EntityType.Goat.Identifier] = Ground(TagAndLight(GoatsSpawnableOn)),
        [EntityType.Horse.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.Husk.Identifier] = Ground(CheckSurfaceMonstersSpawnRules),
        [EntityType.IronGolem.Identifier] = Ground(CheckMobSpawnRules),
        [EntityType.Llama.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.MagmaCube.Identifier] = Ground((l, _, _, _, _) => Natural(l).Difficulty != Difficulty.Peaceful),
        [EntityType.SulfurCube.Identifier] = Ground((_, _, _, _, _) => true),
        [EntityType.Mooshroom.Identifier] = Ground(TagAndLight(MooshroomsSpawnableOn)),
        [EntityType.Mule.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.Nautilus.Identifier] = Water(CheckNautilusSpawnRules),
        [EntityType.Ocelot.Identifier] = new(SpawnPlacementType.OnGround, HeightmapType.MotionBlocking, (_, _, _, _, r) => r.NextInt(3) != 0),
        [EntityType.Parrot.Identifier] = new(SpawnPlacementType.OnGround, HeightmapType.MotionBlocking, TagAndLight(ParrotsSpawnableOn)),
        [EntityType.Pig.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.Hoglin.Identifier] = Ground(NotOnNetherWart),
        [EntityType.Piglin.Identifier] = Ground(NotOnNetherWart),
        [EntityType.Pillager.Identifier] = Ground(CheckPatrollingMonsterSpawnRules),
        [EntityType.PolarBear.Identifier] = Ground(CheckPolarBearSpawnRules),
        [EntityType.Rabbit.Identifier] = Ground(TagAndLight(RabbitsSpawnableOn)),
        [EntityType.Sheep.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.Silverfish.Identifier] = Ground(CheckEndermiteSpawnRules),
        [EntityType.Skeleton.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.SkeletonHorse.Identifier] = Ground(CheckSkeletonHorseSpawnRules),
        [EntityType.Slime.Identifier] = Ground(CheckSlimeSpawnRules),
        [EntityType.SnowGolem.Identifier] = Ground(CheckMobSpawnRules),
        [EntityType.Spider.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Stray.Identifier] = Ground(CheckStraySpawnRules),
        [EntityType.Parched.Identifier] = Ground(CheckSurfaceMonstersSpawnRules),
        [EntityType.Strider.Identifier] = new(SpawnPlacementType.InLava, HeightmapType.MotionBlockingNoLeaves, CheckStriderSpawnRules),
        [EntityType.Turtle.Identifier] = Ground(CheckTurtleSpawnRules),
        [EntityType.Villager.Identifier] = Ground(CheckMobSpawnRules),
        [EntityType.Witch.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Wither.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.WitherSkeleton.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Wolf.Identifier] = Ground(TagAndLight(WolvesSpawnableOn)),
        [EntityType.Zoglin.Identifier] = Ground(CheckAnyLightMonsterSpawnRules),
        [EntityType.Creaking.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Zombie.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.ZombieHorse.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.ZombifiedPiglin.Identifier] = Ground(CheckZombifiedPiglinSpawnRules),
        [EntityType.ZombieVillager.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Cat.Identifier] = Ground(CheckAnimalSpawnRules),
        [EntityType.ElderGuardian.Identifier] = Water(CheckGuardianSpawnRules),
        [EntityType.Evoker.Identifier] = Free(CheckMonsterSpawnRules),
        [EntityType.Fox.Identifier] = Free(TagAndLight(FoxesSpawnableOn)),
        [EntityType.Illusioner.Identifier] = Free(CheckMonsterSpawnRules),
        [EntityType.Panda.Identifier] = Free(CheckAnimalSpawnRules),
        [EntityType.Phantom.Identifier] = Free(CheckMobSpawnRules),
        [EntityType.Ravager.Identifier] = Ground(CheckMonsterSpawnRules),
        [EntityType.Shulker.Identifier] = Free(CheckMobSpawnRules),
        [EntityType.TraderLlama.Identifier] = Free(CheckAnimalSpawnRules),
        [EntityType.Vex.Identifier] = Free(CheckMonsterSpawnRules),
        [EntityType.Vindicator.Identifier] = Free(CheckMonsterSpawnRules),
        [EntityType.WanderingTrader.Identifier] = Ground(CheckMobSpawnRules),
        [EntityType.Warden.Identifier] = Free(CheckMonsterSpawnRules)
    };

    private static Placement Ground(SpawnPredicate predicate) {
        return new Placement(SpawnPlacementType.OnGround, HeightmapType.MotionBlockingNoLeaves, predicate);
    }

    private static Placement Water(SpawnPredicate predicate) {
        return new Placement(SpawnPlacementType.InWater, HeightmapType.MotionBlockingNoLeaves, predicate);
    }

    private static Placement Free(SpawnPredicate predicate) {
        return new Placement(SpawnPlacementType.NoRestrictions, HeightmapType.MotionBlockingNoLeaves, predicate);
    }

    /// <summary>
    /// The registration for a type. A type with none is <c>NO_RESTRICTIONS</c> over
    /// <c>MOTION_BLOCKING_NO_LEAVES</c> with a predicate that always passes, as vanilla answers for one.
    /// </summary>
    public static Placement For(IEntityType type) {
        return Placements.GetValueOrDefault(type.Identifier)
               ?? new Placement(SpawnPlacementType.NoRestrictions, HeightmapType.MotionBlockingNoLeaves, (_, _, _, _, _) => true);
    }

    /// <summary>Whether a type has a registration here, as opposed to the fallback.</summary>
    public static bool IsRegistered(IEntityType type) => Placements.ContainsKey(type.Identifier);

    /// <summary>
    /// <c>SpawnPlacements.checkSpawnRules</c>: the type's predicate, after a type not allowed on peaceful
    /// is refused there.
    /// </summary>
    public static bool CheckSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        if (!type.IsAllowedInPeaceful() && level is INaturalSpawnLevel { Difficulty: Difficulty.Peaceful }) {
            return false;
        }

        return For(type).Predicate(level, type, reason, pos, random);
    }

    private static INaturalSpawnLevel Natural(ISpawnLevel level) {
        return level as INaturalSpawnLevel ?? throw new InvalidOperationException(
            "This spawn rule reads light layers, the difficulty or the seed, which only a natural spawn level answers.");
    }

    private static SpawnPredicate TagAndLight(Identifier tag) {
        return (level, _, _, pos, _) => BlockIn(level, tag, pos.X, pos.Y - 1, pos.Z) && IsBrightEnoughToSpawn(level, pos);
    }

    /// <summary><c>Animal.checkAnimalSpawnRules</c>. Chunk generation is not a reason that ignores light.</summary>
    private static bool CheckAnimalSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        bool brightEnough = reason.IgnoresLightRequirements() || IsBrightEnoughToSpawn(level, pos);
        return BlockIn(level, AnimalsSpawnableOn, pos.X, pos.Y - 1, pos.Z) && brightEnough;
    }

    /// <summary><c>Animal.isBrightEnoughToSpawn</c>.</summary>
    public static bool IsBrightEnoughToSpawn(ISpawnLevel level, Vec3<int> pos) {
        return level.GetRawBrightness(pos.X, pos.Y, pos.Z) > 8;
    }

    /// <summary><c>Mob.checkMobSpawnRules</c>: a block below that lets this type stand on it.</summary>
    public static bool CheckMobSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return reason.IsSpawner() || IsValidSpawn(Block(level, pos.X, pos.Y - 1, pos.Z), type);
    }

    /// <summary>
    /// <c>Monster.isDarkEnoughToSpawn</c>. The sky test draws first and alone, so a lit surface takes one
    /// draw and refuses; the block light limit is read before the combined brightness, whose limit is the
    /// dimension's <c>monster_spawn_light_level</c>, drawn last.
    /// </summary>
    public static bool IsDarkEnoughToSpawn(ISpawnLevel spawnLevel, Vec3<int> pos, RandomSource random) {
        INaturalSpawnLevel level = Natural(spawnLevel);
        if (level.GetBrightness(LightLayer.Sky, pos.X, pos.Y, pos.Z) > random.NextInt(32)) {
            return false;
        }

        int blockLightLimit = level.MonsterSpawnBlockLightLimit;
        if (blockLightLimit < 15 && level.GetBrightness(LightLayer.Block, pos.X, pos.Y, pos.Z) > blockLightLimit) {
            return false;
        }

        int brightness = level.IsThundering ? MaxLocalRawBrightness(level, pos, 10) : MaxLocalRawBrightness(level, pos);
        return brightness <= level.MonsterSpawnLightLevel.Sample(random);
    }

    /// <summary><c>Monster.checkMonsterSpawnRules</c>.</summary>
    private static bool CheckMonsterSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return (reason.IgnoresLightRequirements() || IsDarkEnoughToSpawn(level, pos, random))
               && CheckMobSpawnRules(level, type, reason, pos, random);
    }

    /// <summary>
    /// <c>Monster.checkAnyLightMonsterSpawnRules</c>. Neither monster rule asks the difficulty: a type
    /// not allowed on peaceful is refused before its predicate, and peaceful spawns no monster category.
    /// </summary>
    private static bool CheckAnyLightMonsterSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return CheckMobSpawnRules(level, type, reason, pos, random);
    }

    /// <summary><c>Monster.checkSurfaceMonstersSpawnRules</c>: a monster that also has to see the sky.</summary>
    private static bool CheckSurfaceMonstersSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return CheckMonsterSpawnRules(level, type, reason, pos, random) && (reason.IsSpawner() || CanSeeSky(Natural(level), pos));
    }

    /// <summary><c>PatrollingMonster.checkPatrollingMonsterSpawnRules</c>.</summary>
    private static bool CheckPatrollingMonsterSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return Natural(level).GetBrightness(LightLayer.Block, pos.X, pos.Y, pos.Z) <= 8
               && CheckAnyLightMonsterSpawnRules(level, type, reason, pos, random);
    }

    /// <summary><c>Endermite</c>'s and <c>Silverfish.checkSilverfishSpawnRules</c>: never within five blocks of a player.</summary>
    private static bool CheckEndermiteSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        if (!CheckAnyLightMonsterSpawnRules(level, type, reason, pos, random)) {
            return false;
        }

        if (reason.IsSpawner()) {
            return true;
        }

        return Natural(level).NearestPlayer(pos.X + 0.5, pos.Y + 0.5, pos.Z + 0.5, 5.0, excludeCreative: true) == null;
    }

    /// <summary><c>Stray.checkStraySpawnRules</c>: the sky above any powder snow it stands in.</summary>
    private static bool CheckStraySpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        int y = pos.Y;
        do {
            y++;
        } while (Block(level, pos.X, y, pos.Z).Identifier == Minecraft.Data.Generated.Block.PowderSnow.Identifier);

        return CheckMonsterSpawnRules(level, type, reason, pos, random)
               && (reason.IsSpawner() || CanSeeSky(Natural(level), new Vec3<int>(pos.X, y - 1, pos.Z)));
    }

    /// <summary><c>Ghast.checkGhastSpawnRules</c>.</summary>
    private static bool CheckGhastSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return Natural(level).Difficulty != Difficulty.Peaceful && random.NextInt(20) == 0 && CheckMobSpawnRules(level, type, reason, pos, random);
    }

    /// <summary><c>Hoglin</c>'s and <c>Piglin.checkPiglinSpawnRules</c>.</summary>
    private static bool NotOnNetherWart(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return Block(level, pos.X, pos.Y - 1, pos.Z).Identifier != Minecraft.Data.Generated.Block.NetherWartBlock.Identifier;
    }

    /// <summary><c>ZombifiedPiglin.checkZombifiedPiglinSpawnRules</c>.</summary>
    private static bool CheckZombifiedPiglinSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return Natural(level).Difficulty != Difficulty.Peaceful && NotOnNetherWart(level, type, reason, pos, random);
    }

    /// <summary><c>SkeletonHorse.checkSkeletonHorseSpawnRules</c>.</summary>
    private static bool CheckSkeletonHorseSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return !reason.IsSpawner()
            ? CheckAnimalSpawnRules(level, type, reason, pos, random)
            : reason.IgnoresLightRequirements() || IsBrightEnoughToSpawn(level, pos);
    }

    /// <summary>
    /// <c>Slime.checkSlimeSpawnRules</c>: a swamp's surface by the moon, or under y 40 in a slime chunk.
    /// The surface branch draws only inside its biome and height band, and the slime chunk's draw comes
    /// before the chunk is asked.
    /// </summary>
    private static bool CheckSlimeSpawnRules(ISpawnLevel spawnLevel, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        INaturalSpawnLevel level = Natural(spawnLevel);
        if (level.Difficulty == Difficulty.Peaceful) {
            return false;
        }

        if (reason.IsSpawner()) {
            return CheckMobSpawnRules(level, type, reason, pos, random);
        }

        if (level.BiomeIn(AllowsSurfaceSlimeSpawns, level.GetBiome(pos.X, pos.Y, pos.Z)) && pos.Y > 50 && pos.Y < 70) {
            float chance = level.SurfaceSlimeSpawnChance(pos.X, pos.Y, pos.Z);
            if (random.NextFloat() < chance && MaxLocalRawBrightness(level, pos) <= random.NextInt(8)) {
                return CheckMobSpawnRules(level, type, reason, pos, random);
            }
        }

        bool slimeChunk = IsSlimeChunk(level.Seed, pos.X >> 4, pos.Z >> 4);
        if (random.NextInt(10) == 0 && slimeChunk && pos.Y < 40) {
            return CheckMobSpawnRules(level, type, reason, pos, random);
        }

        return false;
    }

    /// <summary><c>WorldgenRandom.seedSlimeChunk(x, z, seed, 987234911L).nextInt(10) == 0</c>.</summary>
    public static bool IsSlimeChunk(long seed, int chunkX, int chunkZ) {
        long slimeSeed = seed + chunkX * chunkX * 4987142 + chunkX * 5947611 + chunkZ * chunkZ * 4392871L + chunkZ * 389711 ^ 987234911L;
        return new LegacyRandomSource(slimeSeed).NextInt(10) == 0;
    }

    /// <summary><c>Drowned.checkDrownedSpawnRules</c>. Both of the final draws are taken before the rest is tested.</summary>
    private static bool CheckDrownedSpawnRules(ISpawnLevel spawnLevel, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        INaturalSpawnLevel level = Natural(spawnLevel);
        if (!IsWaterFluid(Block(level, pos.X, pos.Y - 1, pos.Z)) && !reason.IsSpawner()) {
            return false;
        }

        Identifier biome = level.GetBiome(pos.X, pos.Y, pos.Z);
        bool canMonsterSpawn = level.Difficulty != Difficulty.Peaceful
                               && (reason.IgnoresLightRequirements() || IsDarkEnoughToSpawn(level, pos, random))
                               && (reason.IsSpawner() || IsWaterFluid(Block(level, pos.X, pos.Y, pos.Z)));
        if (!canMonsterSpawn || !reason.IsSpawner() && reason != EntitySpawnReason.Reinforcement) {
            return level.BiomeIn(MoreFrequentDrownedSpawns, biome)
                ? random.NextInt(15) == 0 && canMonsterSpawn
                : random.NextInt(40) == 0 && pos.Y < level.SeaLevel - 5 && canMonsterSpawn;
        }

        return true;
    }

    /// <summary><c>Guardian.checkGuardianSpawnRules</c>.</summary>
    private static bool CheckGuardianSpawnRules(ISpawnLevel spawnLevel, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        INaturalSpawnLevel level = Natural(spawnLevel);
        return (random.NextInt(20) == 0 || !CanSeeSkyFromBelowWater(level, pos))
               && level.Difficulty != Difficulty.Peaceful
               && (reason.IsSpawner() || IsWaterFluid(Block(level, pos.X, pos.Y, pos.Z)))
               && IsWaterFluid(Block(level, pos.X, pos.Y - 1, pos.Z));
    }

    /// <summary>
    /// <c>WaterAnimal.checkSurfaceWaterAnimalSpawnRules</c>, which
    /// <c>AgeableWaterCreature.checkSurfaceAgeableWaterCreatureSpawnRules</c> repeats word for word.
    /// </summary>
    private static bool CheckSurfaceWaterAnimalSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        int seaLevel = level.SeaLevel;
        int minSpawnLevel = seaLevel - 13;
        return pos.Y >= minSpawnLevel && pos.Y <= seaLevel
               && IsWaterFluid(Block(level, pos.X, pos.Y - 1, pos.Z))
               && IsWaterBlock(Block(level, pos.X, pos.Y + 1, pos.Z));
    }

    /// <summary><c>TropicalFish.checkTropicalFishSpawnRules</c>.</summary>
    private static bool CheckTropicalFishSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return IsWaterFluid(Block(level, pos.X, pos.Y - 1, pos.Z))
               && IsWaterBlock(Block(level, pos.X, pos.Y + 1, pos.Z))
               && (Natural(level).BiomeIn(AllowsTropicalFishSpawnsAtAnyHeight, level.GetBiome(pos.X, pos.Y, pos.Z))
                   || CheckSurfaceWaterAnimalSpawnRules(level, type, reason, pos, random));
    }

    /// <summary><c>AbstractNautilus.checkNautilusSpawnRules</c>.</summary>
    private static bool CheckNautilusSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        int seaLevel = level.SeaLevel;
        int minSpawnLevel = seaLevel - 25;
        return pos.Y >= minSpawnLevel && pos.Y <= seaLevel - 5
               && IsWaterFluid(Block(level, pos.X, pos.Y - 1, pos.Z))
               && IsWaterBlock(Block(level, pos.X, pos.Y + 1, pos.Z));
    }

    /// <summary><c>GlowSquid.checkGlowSquidSpawnRules</c>: deep, pitch dark water, the sky's light undarkened.</summary>
    private static bool CheckGlowSquidSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return pos.Y <= level.SeaLevel - 33 && level.GetRawBrightness(pos.X, pos.Y, pos.Z) == 0
               && IsWaterBlock(Block(level, pos.X, pos.Y, pos.Z));
    }

    /// <summary>
    /// <c>Bat.checkBatSpawnRules</c>: below the world surface, half the time, in the dark. The height is
    /// the <c>WORLD_SURFACE</c> heightmap's, which counts any block that is not air.
    /// </summary>
    private static bool CheckBatSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        if (pos.Y >= level.GetHeight(HeightmapType.WorldSurface, pos.X, pos.Z)) {
            return false;
        }

        if (random.NextBoolean()) {
            return false;
        }

        if (MaxLocalRawBrightness(level, pos) > random.NextInt(4)) {
            return false;
        }

        return BlockIn(level, BatsSpawnableOn, pos.X, pos.Y - 1, pos.Z) && CheckMobSpawnRules(level, type, reason, pos, random);
    }

    /// <summary><c>PolarBear.checkPolarBearSpawnRules</c>.</summary>
    private static bool CheckPolarBearSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        Identifier biome = level.GetBiome(pos.X, pos.Y, pos.Z);
        return !TagSets.Of(level.Registry, level.Registry.Biomes.Tags, PolarBearsSpawnOnAlternateBlocks).Contains(biome)
            ? CheckAnimalSpawnRules(level, type, reason, pos, random)
            : IsBrightEnoughToSpawn(level, pos) && BlockIn(level, PolarBearsSpawnableOnAlternate, pos.X, pos.Y - 1, pos.Z);
    }

    /// <summary><c>Turtle.checkTurtleSpawnRules</c>.</summary>
    private static bool CheckTurtleSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        return pos.Y < level.SeaLevel + 4 && OnSand(level, pos) && IsBrightEnoughToSpawn(level, pos);
    }

    /// <summary><c>TurtleEggBlock.onSand</c>, which asks about the block below.</summary>
    private static bool OnSand(ISpawnLevel level, Vec3<int> pos) {
        return BlockIn(level, Sand, pos.X, pos.Y - 1, pos.Z);
    }

    /// <summary><c>Strider.checkStriderSpawnRules</c>: air above the lava it is in.</summary>
    private static bool CheckStriderSpawnRules(ISpawnLevel level, IEntityType type, EntitySpawnReason reason, Vec3<int> pos, RandomSource random) {
        int y = pos.Y;
        do {
            y++;
        } while (IsLava(level.Registry.Blocks.GetByStateId(level.GetState(pos.X, y, pos.Z))));

        return level.Registry.Blocks.GetByStateId(level.GetState(pos.X, y, pos.Z)).Air;
    }

    /// <summary><c>BlockAndLightGetter.canSeeSky</c>: full sky light, undarkened.</summary>
    public static bool CanSeeSky(INaturalSpawnLevel level, Vec3<int> pos) {
        return level.GetBrightness(LightLayer.Sky, pos.X, pos.Y, pos.Z) >= 15;
    }

    /// <summary>
    /// <c>LevelReader.canSeeSkyFromBelowWater</c>: the sky from sea level, and nothing but liquid or
    /// clear blocks between there and the position.
    /// </summary>
    public static bool CanSeeSkyFromBelowWater(INaturalSpawnLevel level, Vec3<int> pos) {
        if (pos.Y >= level.SeaLevel) {
            return CanSeeSky(level, pos);
        }

        Vec3<int> scanPoint = new(pos.X, level.SeaLevel, pos.Z);
        if (!CanSeeSky(level, scanPoint)) {
            return false;
        }

        for (int y = scanPoint.Y - 1; y > pos.Y; y--) {
            IBlock state = Block(level, pos.X, y, pos.Z);
            if (state.LightDampening > 0 && !state.Liquid) {
                return false;
            }
        }

        return true;
    }

    /// <summary><c>LevelReader.getMaxLocalRawBrightness</c>, darkened by the level's own sky darkening.</summary>
    public static int MaxLocalRawBrightness(ISpawnLevel level, Vec3<int> pos) {
        return MaxLocalRawBrightness(level, pos, level is INaturalSpawnLevel natural ? natural.SkyDarken : 0);
    }

    /// <summary><c>LevelReader.getMaxLocalRawBrightness(pos, skyDarkening)</c>: past the thirty million mark, fifteen.</summary>
    public static int MaxLocalRawBrightness(ISpawnLevel level, Vec3<int> pos, int skyDarkening) {
        if (pos.X < -30000000 || pos.Z < -30000000 || pos.X >= 30000000 || pos.Z >= 30000000) {
            return 15;
        }

        if (level is not INaturalSpawnLevel natural) {
            return level.GetRawBrightness(pos.X, pos.Y, pos.Z);
        }

        int sky = natural.GetBrightness(LightLayer.Sky, pos.X, pos.Y, pos.Z) - skyDarkening;
        int block = natural.GetBrightness(LightLayer.Block, pos.X, pos.Y, pos.Z);
        return Math.Max(block, sky);
    }

    /// <summary>
    /// <c>getWalkTargetValue</c> as each type overrides it, at the mob's own block position, which is what
    /// <c>PathfinderMob.checkSpawnRules</c> compares against zero. A fresh mob is never going home, in
    /// lava, or near a remembered repellent, so those branches of a turtle, a strider and a hoglin read
    /// as their fresh answers.
    /// </summary>
    public static float WalkTargetValue(ISpawnLevel level, IEntityType type, Vec3<int> pos) {
        IBlock below = Block(level, pos.X, pos.Y - 1, pos.Z);
        Identifier id = type.Identifier;

        if (id == EntityType.Mooshroom.Identifier) {
            return below.Identifier == Minecraft.Data.Generated.Block.Mycelium.Identifier ? 10.0f : PathfindingCostFromLightLevels(level, pos);
        }

        if (id == EntityType.Turtle.Identifier) {
            if (IsWaterFluid(Block(level, pos.X, pos.Y, pos.Z))) {
                return 10.0f;
            }

            return OnSand(level, pos) ? 10.0f : PathfindingCostFromLightLevels(level, pos);
        }

        // Strider.isInLava reads fluid heights a tick has not yet worked out, so it is false here.
        if (id == EntityType.Strider.Identifier) {
            return IsLava(Block(level, pos.X, pos.Y, pos.Z)) ? 10.0f : 0.0f;
        }

        if (id == EntityType.Hoglin.Identifier) {
            return below.Identifier == Minecraft.Data.Generated.Block.CrimsonNylium.Identifier ? 10.0f : 0.0f;
        }

        if (id == EntityType.Guardian.Identifier || id == EntityType.ElderGuardian.Identifier) {
            return IsWaterFluid(Block(level, pos.X, pos.Y, pos.Z))
                ? 10.0f + PathfindingCostFromLightLevels(level, pos)
                : -PathfindingCostFromLightLevels(level, pos);
        }

        if (id == EntityType.Bee.Identifier) {
            return Block(level, pos.X, pos.Y, pos.Z).Air ? 10.0f : 0.0f;
        }

        if (id == EntityType.Axolotl.Identifier || EntityClasses.Is(id, EntityClass.AbstractNautilus)
            || id == EntityType.Enderman.Identifier || id == EntityType.Pillager.Identifier
            || id == EntityType.Creaking.Identifier || id == EntityType.Warden.Identifier) {
            return 0.0f;
        }

        if (id == EntityType.Giant.Identifier) {
            return PathfindingCostFromLightLevels(level, pos);
        }

        if (id == EntityType.HappyGhast.Identifier) {
            if (!Block(level, pos.X, pos.Y, pos.Z).Air) {
                return 0.0f;
            }

            return Block(level, pos.X, pos.Y - 1, pos.Z).Air && !Block(level, pos.X, pos.Y - 2, pos.Z).Air ? 10.0f : 5.0f;
        }

        // A silverfish's preference for its host blocks is left out: nothing spawns one by placement.
        if (EntityClasses.Is(id, EntityClass.Monster)) {
            return -PathfindingCostFromLightLevels(level, pos);
        }

        if (EntityClasses.Is(id, EntityClass.Animal)) {
            return below.Identifier == Minecraft.Data.Generated.Block.GrassBlock.Identifier ? 10.0f : PathfindingCostFromLightLevels(level, pos);
        }

        return 0.0f;
    }

    /// <summary>
    /// <c>Mob.checkSpawnRules</c>, which only a <c>PathfinderMob</c> overrides.
    /// </summary>
    public static bool CheckMobSpawnRules(ISpawnLevel level, IEntityType type, Vec3<int> pos) {
        return !EntityClasses.Is(type.Identifier, EntityClass.PathfinderMob) || WalkTargetValue(level, type, pos) >= 0.0f;
    }

    /// <summary>
    /// <c>LevelReader.getPathfindingCostFromLightLevels</c>, over the darkened brightness. All float, as
    /// vanilla's is: the threshold it decides sits at a brightness of twelve, where a double evaluation
    /// rounds the other way.
    /// </summary>
    private static float PathfindingCostFromLightLevels(ISpawnLevel level, Vec3<int> pos) {
        float v = MaxLocalRawBrightness(level, pos) / 15.0f;
        float curved = v / (4.0f - 3.0f * v);
        float magic = curved + level.AmbientLight * (1.0f - curved);
        return magic - 0.5f;
    }

    /// <summary><c>SpawnPlacementType.isSpawnPositionOk</c>. The world border is never in the way.</summary>
    public static bool IsSpawnPositionOk(ISpawnLevel level, IEntityType type, Vec3<int> pos) {
        switch (For(type).Type) {
            case SpawnPlacementType.NoRestrictions:
                return true;
            case SpawnPlacementType.InWater:
                return IsWater(Block(level, pos.X, pos.Y, pos.Z)) && !Block(level, pos.X, pos.Y + 1, pos.Z).RedstoneConductor;
            case SpawnPlacementType.InLava:
                return IsLava(Block(level, pos.X, pos.Y, pos.Z));
            default:
                IBlock below = Block(level, pos.X, pos.Y - 1, pos.Z);
                return IsValidSpawn(below, type)
                       && IsValidEmptySpawnBlock(level, Block(level, pos.X, pos.Y, pos.Z), type)
                       && IsValidEmptySpawnBlock(level, Block(level, pos.X, pos.Y + 1, pos.Z), type);
        }
    }

    /// <summary><c>SpawnPlacementType.adjustSpawnPosition</c>: only <c>ON_GROUND</c> moves it.</summary>
    public static Vec3<int> AdjustSpawnPosition(ISpawnLevel level, IEntityType type, Vec3<int> candidate) {
        if (For(type).Type != SpawnPlacementType.OnGround) {
            return candidate;
        }

        return Block(level, candidate.X, candidate.Y - 1, candidate.Z).PathfindableLand
            ? new Vec3<int>(candidate.X, candidate.Y - 1, candidate.Z)
            : candidate;
    }

    /// <summary>
    /// <c>BlockBehaviour.Properties.isValidSpawn</c>: a block's own predicate, or the default of a sturdy
    /// top face that is not too bright.
    /// </summary>
    /// <remarks>
    /// The blocks whose predicate is not the default are the ones <c>Blocks</c> registers with one that
    /// gives a different answer somewhere. Each group is a block class here where every member of the
    /// class, and nothing else, carries that predicate; a block whose predicate agrees with the default
    /// everywhere (soul sand, mud, a carved pumpkin) is left to the default.
    /// </remarks>
    public static bool IsValidSpawn(IBlock block, IEntityType type) {
        Identifier id = block.Identifier;

        if (id == Minecraft.Data.Generated.Block.Bedrock.Identifier || id == Minecraft.Data.Generated.Block.Barrier.Identifier
            || id == Minecraft.Data.Generated.Block.Scaffolding.Identifier
            || BlockClasses.Is(id, BlockClass.TransparentBlock) || BlockClasses.Is(id, BlockClass.TrapDoorBlock)) {
            return false;
        }

        if (id == Minecraft.Data.Generated.Block.RedstoneLamp.Identifier || id == Minecraft.Data.Generated.Block.JackOLantern.Identifier) {
            return true;
        }

        if (BlockClasses.Is(id, BlockClass.LeavesBlock)) {
            return type.Identifier == EntityType.Ocelot.Identifier || type.Identifier == EntityType.Parrot.Identifier;
        }

        if (id == Minecraft.Data.Generated.Block.Ice.Identifier || id == Minecraft.Data.Generated.Block.FrostedIce.Identifier) {
            return type.Identifier == EntityType.PolarBear.Identifier;
        }

        if (id == Minecraft.Data.Generated.Block.MagmaBlock.Identifier) {
            return type.FireImmune;
        }

        return ShapeSupport.IsFaceSturdy(block, BlockFace.PosY) && block.LightEmission < 14;
    }

    /// <summary><c>NaturalSpawner.isValidEmptySpawnBlock</c>.</summary>
    public static bool IsValidEmptySpawnBlock(ISpawnLevel level, IBlock block, IEntityType type) {
        if (ShapeSupport.IsShapeFullBlock(block.CollisionShape)) {
            return false;
        }

        if (block.SignalSource) {
            return false;
        }

        if (block.Fluid is not null) {
            return false;
        }

        return !InTag(level.Registry, PreventMobSpawningInside, block) && !IsBlockDangerous(level.Registry, type, block);
    }

    /// <summary>
    /// <c>EntityType.isBlockDangerous</c>. A type is immune to the blocks of its builder's <c>immuneTo</c>
    /// tag, which is empty for every type that does not name one.
    /// </summary>
    public static bool IsBlockDangerous(MinecraftRegistry registry, IEntityType type, IBlock block) {
        if (InTag(registry, ImmuneTo(type), block)) {
            return false;
        }

        Identifier id = block.Identifier;
        if (!type.FireImmune && IsBurningBlock(registry, block)) {
            return true;
        }

        return id == Minecraft.Data.Generated.Block.WitherRose.Identifier || id == Minecraft.Data.Generated.Block.SweetBerryBush.Identifier
               || id == Minecraft.Data.Generated.Block.Cactus.Identifier || id == Minecraft.Data.Generated.Block.PowderSnow.Identifier;
    }

    /// <summary>The <c>immuneTo</c> tag each <c>EntityType.Builder</c> names.</summary>
    private static Identifier ImmuneTo(IEntityType type) {
        Identifier id = type.Identifier;
        return id == EntityType.Fox.Identifier ? "minecraft:fox_immune_to"
            : id == EntityType.PolarBear.Identifier ? "minecraft:polar_bear_immune_to"
            : id == EntityType.SnowGolem.Identifier ? "minecraft:snow_golem_immune_to"
            : id == EntityType.Stray.Identifier ? "minecraft:stray_immune_to"
            : id == EntityType.Wither.Identifier ? "minecraft:wither_immune_to"
            : id == EntityType.WitherSkeleton.Identifier ? "minecraft:wither_skeleton_immune_to"
            : DefaultImmuneTo;
    }

    /// <summary><c>NodeEvaluator.isBurningBlock</c>.</summary>
    private static bool IsBurningBlock(MinecraftRegistry registry, IBlock block) {
        Identifier id = block.Identifier;
        return InTag(registry, Fire, block)
               || id == Minecraft.Data.Generated.Block.Lava.Identifier
               || id == Minecraft.Data.Generated.Block.MagmaBlock.Identifier
               || (BlockClasses.Is(id, BlockClass.CampfireBlock) && block.ToStateNbt()["lit"] is StringTag { Value: "true" })
               || id == Minecraft.Data.Generated.Block.LavaCauldron.Identifier;
    }

    /// <summary><c>getFluidState().is(FluidTags.WATER)</c>: a source, a flow, or a waterlogged block.</summary>
    private static bool IsWaterFluid(IBlock block) => IsWater(block);

    /// <summary><c>is(Blocks.WATER)</c>: the water block itself, not something waterlogged.</summary>
    private static bool IsWaterBlock(IBlock block) {
        return block.Identifier == Minecraft.Data.Generated.Block.Water.Identifier;
    }

    private static bool IsWater(IBlock block) {
        return block.Fluid is { } fluid && (fluid.Equals("minecraft:water") || fluid.Equals("minecraft:flowing_water"));
    }

    private static bool IsLava(IBlock block) {
        return block.Fluid is { } fluid && (fluid.Equals("minecraft:lava") || fluid.Equals("minecraft:flowing_lava"));
    }

    private static IBlock Block(ISpawnLevel level, int x, int y, int z) {
        return level.Registry.Blocks.GetByStateId(level.GetState(x, y, z));
    }

    private static bool BlockIn(ISpawnLevel level, Identifier tag, int x, int y, int z) {
        return InTag(level.Registry, tag, Block(level, x, y, z));
    }

    private static bool InTag(MinecraftRegistry registry, Identifier tag, IBlock block) {
        return TagSets.Of(registry, registry.Blocks.Tags, tag).Contains(block.Identifier);
    }
}
