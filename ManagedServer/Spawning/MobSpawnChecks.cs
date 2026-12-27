using Minecraft.Data.Entities;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Spawning;

/// <summary>
/// What a mob's class answers for despawning: the state <c>removeWhenFarAway</c> and
/// <c>requiresCustomPersistence</c> read, as one record so a mob being spawned and a mob in the world
/// are asked the same way.
/// </summary>
/// <remarks>
/// A field the framework does not model on the live entity is false, which is what a mob that never
/// did the thing answers: nothing here rides, is leashed or comes out of a bucket.
/// </remarks>
public sealed record DespawnSubject(IEntityType Type) {
    /// <summary><c>Mob.persistenceRequired</c>: named with a name tag, given an item, picked one up.</summary>
    public bool PersistenceRequired { get; init; }

    public bool IsPassenger { get; init; }
    public bool IsLeashed { get; init; }
    public bool HasCustomName { get; init; }

    /// <summary><c>Bucketable.fromBucket</c>, a fish's, an axolotl's or a sulfur cube's.</summary>
    public bool FromBucket { get; init; }

    public int TickCount { get; init; }

    /// <summary><c>isTame</c>: a cat's, a nautilus's; an ocelot's <c>isTrusting</c>.</summary>
    public bool Tame { get; init; }

    /// <summary><c>Chicken.isChickenJockey</c>.</summary>
    public bool ChickenJockey { get; init; }

    /// <summary><c>PatrollingMonster.patrolling</c>.</summary>
    public bool Patrolling { get; init; }

    /// <summary>A raider's <c>getCurrentRaid() != null</c>.</summary>
    public bool InRaid { get; init; }

    /// <summary>A zombie villager curing, or one with any villager experience.</summary>
    public bool ZombieVillagerKept { get; init; }

    /// <summary>An enderman carrying a block, a sulfur cube holding one.</summary>
    public bool Carrying { get; init; }

    /// <summary>A mob of the type as <c>EntityType.create</c> leaves it, before anything has happened to it.</summary>
    public static DespawnSubject Fresh(IEntityType type) => new(type);
}

/// <summary>
/// The per class answers the spawner and despawning ask a mob: <c>removeWhenFarAway</c>,
/// <c>requiresCustomPersistence</c>, <c>checkSpawnObstruction</c>, <c>getMaxSpawnClusterSize</c> and
/// <c>isMaxGroupSizeReached</c>, and <c>Mob.checkDespawn</c> over them.
/// </summary>
public static class MobSpawnChecks {
    private static bool Is(IEntityType type, EntityClass type2) => EntityClasses.Is(type.Identifier, type2);

    /// <summary><c>Mob.removeWhenFarAway</c> as each class overrides it.</summary>
    public static bool RemoveWhenFarAway(DespawnSubject mob, double distSqr) {
        IEntityType type = mob.Type;
        Identifier id = type.Identifier;

        if (Is(type, EntityClass.AbstractFish) || id == EntityType.Axolotl.Identifier) {
            return !mob.FromBucket && !mob.HasCustomName;
        }

        if (id == EntityType.Ocelot.Identifier || id == EntityType.Cat.Identifier) {
            return !mob.Tame && mob.TickCount > 2400;
        }

        if (id == EntityType.Chicken.Identifier) {
            return mob.ChickenJockey;
        }

        if (id == EntityType.Hoglin.Identifier || id == EntityType.ZombieHorse.Identifier || id == EntityType.CamelHusk.Identifier
            || Is(type, EntityClass.AbstractNautilus)) {
            return true;
        }

        if (id == EntityType.ZombieVillager.Identifier) {
            return !mob.ZombieVillagerKept;
        }

        if (id == EntityType.Allay.Identifier || id == EntityType.Villager.Identifier || id == EntityType.WanderingTrader.Identifier
            || id == EntityType.Warden.Identifier || Is(type, EntityClass.AbstractGolem) || Is(type, EntityClass.Animal)) {
            return false;
        }

        if (Is(type, EntityClass.Raider) && mob.InRaid) {
            return false;
        }

        if (Is(type, EntityClass.PatrollingMonster)) {
            return !mob.Patrolling || distSqr > 16384.0;
        }

        return true;
    }

    /// <summary><c>Mob.requiresCustomPersistence</c> as each class overrides it.</summary>
    public static bool RequiresCustomPersistence(DespawnSubject mob) {
        if (mob.IsPassenger || mob.IsLeashed) {
            return true;
        }

        IEntityType type = mob.Type;
        Identifier id = type.Identifier;
        if (Is(type, EntityClass.AbstractFish) || id == EntityType.Axolotl.Identifier) {
            return mob.FromBucket;
        }

        if (id == EntityType.SulfurCube.Identifier) {
            return mob.Carrying || mob.FromBucket;
        }

        if (id == EntityType.Enderman.Identifier) {
            return mob.Carrying;
        }

        if (Is(type, EntityClass.AbstractNautilus)) {
            return mob.Tame;
        }

        return Is(type, EntityClass.Raider) && mob.InRaid;
    }

    /// <summary>What <c>checkDespawn</c> decided.</summary>
    public enum Despawn {
        /// <summary>Kept, with its idle time left alone.</summary>
        Keep,

        /// <summary>Kept, and close enough to a player that its idle time goes back to zero.</summary>
        KeepAndResetIdle,

        Discard
    }

    /// <summary>
    /// <c>Mob.checkDespawn</c>: on peaceful a type not allowed there goes at once; otherwise, against the
    /// nearest player that is not a spectator, past the category's despawn distance a mob that may
    /// despawn goes, and past 32 blocks one idle for over 600 ticks goes one time in 800.
    /// </summary>
    /// <remarks>
    /// The two tests are separate statements upstream, so a mob already discarded by the first still
    /// takes the second's <c>nextInt(800)</c> when it is idle; the draw is from the mob's own random.
    /// No player at all, or one only in another dimension, keeps everything.
    /// </remarks>
    public static Despawn CheckDespawn(DespawnSubject mob, Difficulty difficulty, Vec3<double> position, SpawnPlayer? nearestPlayer,
        int noActionTime, RandomSource mobRandom) {

        if (difficulty == Difficulty.Peaceful && !mob.Type.IsAllowedInPeaceful()) {
            return Despawn.Discard;
        }

        bool persistent = mob.PersistenceRequired || RequiresCustomPersistence(mob);
        if (nearestPlayer is not { } player) {
            return Despawn.Keep;
        }

        double dx = player.Position.X - position.X, dy = player.Position.Y - position.Y, dz = player.Position.Z - position.Z;
        double distSqr = dx * dx + dy * dy + dz * dz;
        MobCategory category = mob.Type.Category();
        int instant = category.DespawnDistance();
        bool discarded = !persistent && distSqr > instant * instant && RemoveWhenFarAway(mob, distSqr);

        int noDespawn = category.NoDespawnDistance();
        int noDespawnSqr = noDespawn * noDespawn;
        if (!persistent && noActionTime > 600 && mobRandom.NextInt(800) == 0 && distSqr > noDespawnSqr && RemoveWhenFarAway(mob, distSqr)) {
            return Despawn.Discard;
        }

        if (discarded) {
            return Despawn.Discard;
        }

        return distSqr < noDespawnSqr ? Despawn.KeepAndResetIdle : Despawn.Keep;
    }

    /// <summary>
    /// <c>Mob.checkSpawnObstruction</c> as each class overrides it: no liquid in the box's blocks and no
    /// entity in the box, the water and lava mobs dropping the liquid test, an ocelot adding its own.
    /// </summary>
    public static bool CheckSpawnObstruction(INaturalSpawnLevel level, IEntityType type, Box box, Vec3<int> blockPos) {
        Identifier id = type.Identifier;
        if (id == EntityType.Drowned.Identifier || id == EntityType.Guardian.Identifier || id == EntityType.ElderGuardian.Identifier
            || id == EntityType.Axolotl.Identifier || id == EntityType.Strider.Identifier
            || Is(type, EntityClass.WaterAnimal) || Is(type, EntityClass.AgeableWaterCreature) || Is(type, EntityClass.AbstractNautilus)) {
            return IsUnobstructed(level, box);
        }

        if (id == EntityType.Ocelot.Identifier) {
            if (IsUnobstructed(level, box) && !ContainsAnyLiquid(level, box)) {
                if (blockPos.Y < level.SeaLevel) {
                    return false;
                }

                Minecraft.Data.Blocks.IBlock below = level.Registry.Blocks.GetByStateId(level.GetState(blockPos.X, blockPos.Y - 1, blockPos.Z));
                return below.Identifier == Block.GrassBlock.Identifier
                       || TagSets.Of(level.Registry, level.Registry.Blocks.Tags, Leaves).Contains(below.Identifier);
            }

            return false;
        }

        return !ContainsAnyLiquid(level, box) && IsUnobstructed(level, box);
    }

    private static readonly Identifier Leaves = "minecraft:leaves";

    /// <summary>
    /// <c>EntityGetter.isUnobstructed</c> over the mob's box: no entity that blocks building overlaps it.
    /// The mob being spawned is in no level yet and rides nothing, so nothing is excused.
    /// </summary>
    public static bool IsUnobstructed(INaturalSpawnLevel level, Box box) {
        foreach (ISpawnEntity entity in level.EntitiesIn(box)) {
            if (entity.BlocksBuilding && entity.BoundingBox.Intersects(box)) {
                return false;
            }
        }

        return true;
    }

    /// <summary><c>LevelReader.containsAnyLiquid</c>: every block from the box's minimum to its maximum corner, both included.</summary>
    public static bool ContainsAnyLiquid(ISpawnLevel level, Box box) {
        int minY = Math.Max(level.MinY, (int)Math.Floor(box.MinY));
        int maxY = Math.Min(level.MinY + level.Height - 1, (int)Math.Floor(box.MaxY));
        for (int x = (int)Math.Floor(box.MinX); x <= (int)Math.Floor(box.MaxX); x++) {
            for (int y = minY; y <= maxY; y++) {
                for (int z = (int)Math.Floor(box.MinZ); z <= (int)Math.Floor(box.MaxZ); z++) {
                    if (level.Registry.Blocks.GetByStateId(level.GetState(x, y, z)).Fluid is not null) {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary><c>Mob.getMaxSpawnClusterSize</c> as each class overrides it.</summary>
    public static int MaxSpawnClusterSize(IEntityType type) {
        Identifier id = type.Identifier;
        if (id == EntityType.Salmon.Identifier) {
            return 5;
        }

        if (Is(type, EntityClass.AbstractFish) || id == EntityType.Wolf.Identifier) {
            return 8;
        }

        if (Is(type, EntityClass.AbstractHorse)) {
            return 6;
        }

        if (id == EntityType.Ghast.Identifier || id == EntityType.HappyGhast.Identifier || id == EntityType.Pillager.Identifier) {
            return 1;
        }

        return 4;
    }

    /// <summary><c>Mob.isMaxGroupSizeReached</c>: only a tropical fish of a rare pattern, which is no school, stops its group.</summary>
    public static bool IsMaxGroupSizeReached(SpawnedMob mob, int groupSize) {
        return mob.Type.Identifier == EntityType.TropicalFish.Identifier && mob.School == false;
    }
}
