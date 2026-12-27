using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Goals.Target;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Fluids;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Schemas;

namespace ManagedServer.Ai.Vanilla;

public partial class MobAiRegistry {
    /// <summary>
    /// <c>Level.getSeaLevel</c> for the overworld, which is what a drowned swims up toward. The level does
    /// not carry its own here.
    /// </summary>
    private const int SeaLevel = 63;

    private static void AddUndead(MobAiRegistry registry) {
        foreach (IEntityType type in (IEntityType[])[EntityType.Skeleton, EntityType.Stray, EntityType.Bogged, EntityType.Parched]) {
            registry.Set(type.Identifier, AbstractSkeleton);
        }

        registry.Set(EntityType.WitherSkeleton.Identifier, WitherSkeleton);

        foreach (IEntityType type in (IEntityType[])[EntityType.Zombie, EntityType.Husk, EntityType.ZombieVillager]) {
            registry.Set(type.Identifier, Zombie);
        }

        registry.Set(EntityType.Drowned.Identifier, Drowned);
        registry.Set(EntityType.ZombifiedPiglin.Identifier, ZombifiedPiglin);
    }

    /// <summary><c>Turtle.BABY_ON_LAND_SELECTOR</c>: a baby turtle out of the water.</summary>
    private static bool BabyTurtleOnLand(LivingEntity candidate) {
        return candidate.Type.Identifier == EntityType.Turtle.Identifier && candidate is AgeableMob { IsBaby: true }
               && candidate.World is { } world && !EntityFluids.IsIn(world, candidate, FluidKind.Water);
    }

    private static Func<LivingEntity, bool> OfType(params IEntityType[] types) {
        return candidate => types.Any(type => type.Identifier == candidate.Type.Identifier);
    }

    /// <summary><c>AbstractVillager.class</c>: a villager or a wandering trader.</summary>
    private static readonly Func<LivingEntity, bool> Villagers = OfType(EntityType.Villager, EntityType.WanderingTrader);

    /// <summary>
    /// <c>AbstractSkeleton.registerGoals</c>, and the two weapon goals its constructor builds, handed to the
    /// skeleton so its <c>reassessWeaponGoal</c> can swap them. The stroll is the plain random stroll for
    /// <c>WaterAvoidingRandomStrollGoal</c>, as the other mobs here have it. A mob built as a plain
    /// <see cref="Mob"/> gets everything but the weapon goals, and so never attacks.
    /// </summary>
    private static void AbstractSkeleton(Mob mob) {
        mob.Goals.AddGoal(2, new RestrictSunGoal(mob));
        mob.Goals.AddGoal(3, new FleeSunGoal(mob, 1.0));
        mob.Goals.AddGoal(3, new AvoidEntityGoal(mob, OfType(EntityType.Wolf), 6.0f, 1.0, 1.2));
        mob.Goals.AddGoal(5, new RandomStrollGoal(mob, 1.0));
        mob.Goals.AddGoal(6, new LookAtPlayerGoal(mob, 8.0f));
        mob.Goals.AddGoal(6, new RandomLookAroundGoal(mob));

        mob.TargetGoals.AddGoal(1, new HurtByTargetGoal(mob));
        mob.TargetGoals.AddGoal(2, new NearestAttackableTargetGoal(mob));
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, OfType(EntityType.IronGolem)));
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, BabyTurtleOnLand, randomInterval: 10, mustSee: true,
            mustReach: false));

        if (mob is AbstractSkeleton skeleton) {
            skeleton.SetWeaponGoals(new RangedBowAttackGoal(skeleton, skeleton, 1.0, 20, 15.0f),
                new MeleeAttackGoal(skeleton, 1.2, false));
        }
    }

    /// <summary><c>WitherSkeleton.registerGoals</c>: piglins first, then a skeleton's.</summary>
    private static void WitherSkeleton(Mob mob) {
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, OfType(EntityType.Piglin, EntityType.PiglinBrute)));
        AbstractSkeleton(mob);
    }

    /// <summary>
    /// <c>Zombie.registerGoals</c> plus <c>addBehaviourGoals</c>. Left out, with vanilla's priority:
    /// <c>ZombieAttackTurtleEggGoal</c> (4), <c>SpearUseGoal</c> (2) and <c>MoveThroughVillageGoal</c> (6), and
    /// the door breaking goal hard difficulty adds at 1. The stroll stands in for
    /// <c>WaterAvoidingRandomStrollGoal</c>.
    /// </summary>
    private static void Zombie(Mob mob) {
        mob.Goals.AddGoal(8, new LookAtPlayerGoal(mob, 8.0f));
        mob.Goals.AddGoal(8, new RandomLookAroundGoal(mob));
        mob.Goals.AddGoal(3, new ZombieAttackGoal(mob, 1.0, false));
        mob.Goals.AddGoal(7, new RandomStrollGoal(mob, 1.0));

        mob.TargetGoals.AddGoal(1, new HurtByTargetGoal(mob).SetAlertOthers(OfType(EntityType.ZombifiedPiglin)));
        mob.TargetGoals.AddGoal(2, new NearestAttackableTargetGoal(mob));
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, Villagers, mustSee: false));
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, OfType(EntityType.IronGolem)));
        mob.TargetGoals.AddGoal(5, new NearestAttackableTargetGoal(mob, BabyTurtleOnLand, randomInterval: 10));
    }

    /// <summary>
    /// <c>Drowned.addBehaviourGoals</c> on top of <c>Zombie.registerGoals</c>. <c>DrownedGoToBeachGoal</c> (5)
    /// is left out, since <c>MoveToBlockGoal</c> is not ported.
    /// </summary>
    private static void Drowned(Mob mob) {
        mob.Goals.AddGoal(8, new LookAtPlayerGoal(mob, 8.0f));
        mob.Goals.AddGoal(8, new RandomLookAroundGoal(mob));
        mob.Goals.AddGoal(7, new RandomStrollGoal(mob, 1.0));

        if (mob is not Drowned drowned) {
            return;
        }

        mob.Goals.AddGoal(1, new DrownedGoToWaterGoal(drowned, 1.0));
        mob.Goals.AddGoal(2, new DrownedTridentAttackGoal(drowned, 1.0, 40, 10.0f));
        mob.Goals.AddGoal(2, new DrownedAttackGoal(drowned, 1.0, false));
        mob.Goals.AddGoal(6, new DrownedSwimUpGoal(drowned, 1.0, SeaLevel));

        mob.TargetGoals.AddGoal(1, new HurtByTargetGoal(mob, OfType(EntityType.Drowned)).SetAlertOthers(OfType(EntityType.ZombifiedPiglin)));
        mob.TargetGoals.AddGoal(2, new NearestAttackableTargetGoal(mob, NearestAttackableTargetGoal.OnlyPlayers, randomInterval: 10,
            mustSee: true, mustReach: false, selector: drowned.OkTarget));
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, Villagers, mustSee: false));
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, OfType(EntityType.IronGolem)));
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, OfType(EntityType.Axolotl), mustSee: true, mustReach: false));
        mob.TargetGoals.AddGoal(5, new NearestAttackableTargetGoal(mob, BabyTurtleOnLand, randomInterval: 10));
    }

    /// <summary>
    /// <c>ZombifiedPiglin.addBehaviourGoals</c> on top of <c>Zombie.registerGoals</c>: it only targets the
    /// player it is angry at. <c>ResetUniversalAngerTargetGoal</c> (3) is left out with universal anger.
    /// </summary>
    private static void ZombifiedPiglin(Mob mob) {
        mob.Goals.AddGoal(8, new LookAtPlayerGoal(mob, 8.0f));
        mob.Goals.AddGoal(8, new RandomLookAroundGoal(mob));
        mob.Goals.AddGoal(2, new ZombieAttackGoal(mob, 1.0, false));
        mob.Goals.AddGoal(7, new RandomStrollGoal(mob, 1.0));

        mob.TargetGoals.AddGoal(1, new HurtByTargetGoal(mob).SetAlertOthers());
        if (mob is ZombifiedPiglin piglin) {
            mob.TargetGoals.AddGoal(2, new NearestAttackableTargetGoal(mob, NearestAttackableTargetGoal.OnlyPlayers,
                randomInterval: 10, mustSee: true, mustReach: false, selector: piglin.IsAngryAt));
        }
    }
}
