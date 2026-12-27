using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Fluids;
using ManagedServer.Spawning;
using ManagedServer.Terrain.Biomes;
using ManagedServer.Worlds;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Vec;
using Minecraft;
using NBT;
using NBT.Tags;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Features.Undead;

/// <summary>
/// On hard, a hurt zombie may call for help, <c>Zombie.hurtServer</c>'s tail: with the chance its
/// <c>minecraft:spawn_reinforcements</c> attribute gives, up to fifty tries at a spot seven to forty
/// blocks off on each axis for another of its type that will go for the same target. Each call costs the
/// caller five points of the chance and starts the newcomer five down.
/// </summary>
/// <remarks>
/// The attribute is zero until a spawn sets it (<c>Zombie.randomizeReinforcementsChance</c>), so a zombie
/// from a spawn egg never calls. The reinforcement is not finalised (<c>finalizeSpawn</c> is the spawning
/// port's) and it does not check for a solid block under a corner of its box, only under its centre.
/// </remarks>
public class ZombieReinforcementsFeature : ScopedFeature {
    public static readonly Identifier CallerChargeId = "minecraft:reinforcement_caller_charge";
    public static readonly Identifier CalleeChargeId = "minecraft:reinforcement_callee_charge";

    public override void Register() {
        AddEventHandler<EntityDamagedEvent>(e => {
            if (e.LivingEntity is Zombie zombie) {
                MaybeCallReinforcements(e.World, zombie, e.Source.Attacker as LivingEntity);
            }
        });
    }

    public static void MaybeCallReinforcements(World world, Zombie zombie, LivingEntity? attacker) {
        LivingEntity? target = zombie.Target ?? attacker;
        if (target == null || world.Difficulty != Difficulty.Hard
            || !(zombie.Random.NextFloat() < zombie.GetAttributeValue(Attribute.SpawnReinforcements))) {
            return;
        }

        int x = Mth.Floor(zombie.Position.X);
        int y = Mth.Floor(zombie.Position.Y);
        int z = Mth.Floor(zombie.Position.Z);
        if (Mobs.Create(zombie.Type) is not Zombie reinforcement) {
            return;
        }

        WorldSpawnLevel level = new(world, new BiomeZoom(0));
        for (int i = 0; i < 50; i++) {
            int xt = x + Mth.NextInt(zombie.Random, 7, 40) * Mth.NextInt(zombie.Random, -1, 1);
            int yt = y + Mth.NextInt(zombie.Random, 7, 40) * Mth.NextInt(zombie.Random, -1, 1);
            int zt = z + Mth.NextInt(zombie.Random, 7, 40) * Mth.NextInt(zombie.Random, -1, 1);
            Vec3<int> pos = new(xt, yt, zt);
            if (!IsSpawnPositionOk(level, zombie, pos) || !CheckSpawnRules(world, level, zombie, pos)) {
                continue;
            }

            reinforcement.Position = new Vec3<double>(xt, yt, zt);
            if (NearbyAlivePlayer(world, reinforcement.Position, 7.0) || !Unobstructed(world, reinforcement)
                || InLiquid(world, reinforcement) && reinforcement is not Drowned) {
                continue;
            }

            reinforcement.Target = target;
            world.Spawn(reinforcement);

            zombie.ReinforcementCallerCharge -= 0.05;
            zombie.RemoveAttributeModifier(Attribute.SpawnReinforcements, CallerChargeId);
            zombie.AddAttributeModifier(Attribute.SpawnReinforcements,
                new AttributeModifier(CallerChargeId, zombie.ReinforcementCallerCharge, AttributeOperation.Add));
            reinforcement.AddAttributeModifier(Attribute.SpawnReinforcements,
                new AttributeModifier(CalleeChargeId, -0.05f, AttributeOperation.Add));
            break;
        }
    }

    /// <summary><c>SpawnPlacements.isSpawnPositionOk</c> for <c>ON_GROUND</c>, or in water for a drowned.</summary>
    private static bool IsSpawnPositionOk(WorldSpawnLevel level, Zombie zombie, Vec3<int> pos) {
        if (zombie is Drowned) {
            return SpawnRules.IsSpawnPositionOk(level, zombie.Type, pos);
        }

        IBlockAt below = new(level, pos.X, pos.Y - 1, pos.Z);
        return SpawnRules.IsValidSpawn(below.Block, zombie.Type)
               && SpawnRules.IsValidEmptySpawnBlock(level, new IBlockAt(level, pos.X, pos.Y, pos.Z).Block, zombie.Type)
               && SpawnRules.IsValidEmptySpawnBlock(level, new IBlockAt(level, pos.X, pos.Y + 1, pos.Z).Block, zombie.Type);
    }

    private readonly record struct IBlockAt(WorldSpawnLevel Level, int X, int Y, int Z) {
        public Minecraft.Data.Blocks.IBlock Block => Level.Registry.Blocks.GetByStateId(Level.GetState(X, Y, Z));
    }

    /// <summary>
    /// <c>Monster.checkMonsterSpawnRules</c> with the reinforcement reason: dark enough, and a block below
    /// it can spawn on. The draws are the level's.
    /// </summary>
    private static bool CheckSpawnRules(World world, WorldSpawnLevel level, Zombie zombie, Vec3<int> pos) {
        RandomSource random = world.Random;
        if (world.GetBrightness(LightLayer.Sky, pos) > random.NextInt(32)) {
            return false;
        }

        int blockLightLimit = world.Dimension.MonsterSpawnBlockLightLimit;
        if (blockLightLimit < 15 && world.GetBrightness(LightLayer.Block, pos) > blockLightLimit) {
            return false;
        }

        if (world.GetMaxLocalRawBrightness(pos) > SampleMonsterSpawnLight(world, random)) {
            return false;
        }

        return SpawnRules.IsValidSpawn(new IBlockAt(level, pos.X, pos.Y - 1, pos.Z).Block, zombie.Type);
    }

    /// <summary>
    /// <c>monsterSpawnLightTest().sample</c>: a constant, or a <c>minecraft:uniform</c> provider's inclusive
    /// range. Any other provider reads as zero.
    /// </summary>
    private static int SampleMonsterSpawnLight(World world, RandomSource random) {
        if (world.Dimension.MonsterSpawnLightLevel is not { } level) {
            return 0;
        }

        if (level.Value2 is not CompoundTag provider) {
            return level.Value1;
        }

        if (provider["type"]?.GetString() is not "minecraft:uniform") {
            return 0;
        }

        int min = provider["min_inclusive"]!.AsInt();
        int max = provider["max_inclusive"]!.AsInt();
        return random.NextInt(max - min + 1) + min;
    }

    private static bool NearbyAlivePlayer(World world, Vec3<double> pos, double range) {
        return world.Players.Snapshot.Any(player => player.IsAlive && player.GameMode != GameMode.Spectator
                                                    && player.Position.DistanceSquaredTo(pos) < range * range);
    }

    /// <summary><c>isUnobstructed</c> and <c>noCollision</c>: nothing solid and no living entity in the box.</summary>
    private static bool Unobstructed(World world, Mob mob) {
        Box box = new Box(mob.BoundingBox).Translate(mob.Position);
        List<Box> shapes = [];
        Physics.EntityPhysics.CollectColliders(world, box, shapes);
        if (shapes.Any(shape => shape.Intersects(box))) {
            return false;
        }

        return world.Entities.GetEntitiesInBox(box, entity => entity is LivingEntity).Length == 0;
    }

    private static bool InLiquid(World world, Mob mob) {
        return EntityFluids.IsIn(world, mob, Minecraft.Fluids.FluidKind.Water) || EntityFluids.IsIn(world, mob, Minecraft.Fluids.FluidKind.Lava);
    }
}
