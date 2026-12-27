using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Goals.Monsters;
using ManagedServer.Ai.Goals.Target;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace ManagedServer.Ai.Vanilla;

/// <summary>
/// The <c>registerGoals</c> of the spiders, the enderman, the cube mobs, the silverfish and the
/// endermite, for <see cref="MobAiRegistry.Vanilla"/>.
/// <p/>
/// Each stroll is vanilla's <c>WaterAvoidingRandomStrollGoal</c> without the water avoidance, as the
/// zombie's is. A mob built as a plain <see cref="Mob"/> rather than its own class gets nothing, since
/// every list here leans on its class.
/// </summary>
public static class HostileMobAi {
    public static void Register(MobAiRegistry registry) {
        registry.Set(EntityType.Spider.Identifier, SpiderGoals);
        registry.Set(EntityType.CaveSpider.Identifier, SpiderGoals);
        registry.Set(EntityType.Enderman.Identifier, EndermanGoals);
        registry.Set(EntityType.Slime.Identifier, CubeMobGoals);
        registry.Set(EntityType.MagmaCube.Identifier, CubeMobGoals);
        registry.Set(EntityType.Silverfish.Identifier, SilverfishGoals);
        registry.Set(EntityType.Endermite.Identifier, EndermiteGoals);
    }

    private static readonly Func<LivingEntity, bool> IronGolems = HurtByTargetGoal.OfType(EntityType.IronGolem);

    /// <summary>
    /// <c>Spider.registerGoals</c>. Left out: <c>AvoidEntityGoal</c> for a scared armadillo (2), as there
    /// is no armadillo to be scared.
    /// </summary>
    private static void SpiderGoals(Mob mob) {
        if (mob is not Spider) {
            return;
        }

        mob.Goals.AddGoal(1, new FloatGoal(mob));
        mob.Goals.AddGoal(3, new LeapAtTargetGoal(mob, 0.4f));
        mob.Goals.AddGoal(4, new SpiderAttackGoal(mob));
        mob.Goals.AddGoal(5, new RandomStrollGoal(mob, 0.8));
        mob.Goals.AddGoal(6, new LookAtPlayerGoal(mob, 8.0f));
        mob.Goals.AddGoal(6, new RandomLookAroundGoal(mob));

        mob.TargetGoals.AddGoal(1, new HurtByTargetGoal(mob));
        mob.TargetGoals.AddGoal(2, new SpiderTargetGoal(mob, NearestAttackableTargetGoal.OnlyPlayers));
        mob.TargetGoals.AddGoal(3, new SpiderTargetGoal(mob, IronGolems));
    }

    /// <summary>
    /// <c>Enderman.registerGoals</c>. Left out: <c>ResetUniversalAngerTargetGoal</c> (4), which only runs
    /// with the <c>universal_anger</c> game rule on, and that rule is not modelled.
    /// </summary>
    private static void EndermanGoals(Mob mob) {
        if (mob is not Enderman enderman) {
            return;
        }

        mob.Goals.AddGoal(0, new FloatGoal(mob));
        mob.Goals.AddGoal(1, new EndermanFreezeWhenLookedAtGoal(enderman));
        mob.Goals.AddGoal(2, new MeleeAttackGoal(mob, 1.0, false));
        mob.Goals.AddGoal(7, new RandomStrollGoal(mob, 1.0));
        mob.Goals.AddGoal(8, new LookAtPlayerGoal(mob, 8.0f));
        mob.Goals.AddGoal(8, new RandomLookAroundGoal(mob));
        mob.Goals.AddGoal(10, new EndermanLeaveBlockGoal(enderman));
        mob.Goals.AddGoal(11, new EndermanTakeBlockGoal(enderman));

        mob.TargetGoals.AddGoal(1, new EndermanLookForPlayerGoal(enderman));
        mob.TargetGoals.AddGoal(2, new HurtByTargetGoal(mob));
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, HurtByTargetGoal.OfType(EntityType.Endermite),
            mustSee: true, mustReach: false));
    }

    /// <summary>
    /// <c>AbstractCubeMob.registerGoals</c> with <c>Slime</c>'s and <c>MagmaCube</c>'s behaviour and
    /// targeting goals, which are the same: a player within four blocks of height, then an iron golem.
    /// </summary>
    private static void CubeMobGoals(Mob mob) {
        if (mob is not AbstractCubeMob cube) {
            return;
        }

        mob.Goals.AddGoal(1, new CubeMobFloatGoal(cube));
        mob.Goals.AddGoal(4, new CubeMobRandomDirectionGoal(cube));
        mob.Goals.AddGoal(5, new CubeMobKeepOnJumpingGoal(cube));
        mob.Goals.AddGoal(2, new CubeMobAttackGoal(cube));

        mob.TargetGoals.AddGoal(1, new NearestAttackableTargetGoal(mob, NearestAttackableTargetGoal.OnlyPlayers,
            mustSee: true, mustReach: false, randomInterval: 10,
            selector: target => Math.Abs(target.Position.Y - mob.Position.Y) <= 4.0));
        mob.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(mob, IronGolems, mustSee: true));
    }

    /// <summary>
    /// <c>Silverfish.registerGoals</c>. Left out: <c>ClimbOnTopOfPowderSnowGoal</c> (1), as powder snow
    /// is not modelled.
    /// </summary>
    private static void SilverfishGoals(Mob mob) {
        if (mob is not Silverfish silverfish) {
            return;
        }

        SilverfishWakeUpFriendsGoal friends = new(silverfish);
        silverfish.FriendsGoal = friends;

        mob.Goals.AddGoal(1, new FloatGoal(mob));
        mob.Goals.AddGoal(3, friends);
        mob.Goals.AddGoal(4, new MeleeAttackGoal(mob, 1.0, false));
        mob.Goals.AddGoal(5, new SilverfishMergeWithStoneGoal(silverfish));

        mob.TargetGoals.AddGoal(1, new HurtByTargetGoal(mob).SetAlertOthers());
        mob.TargetGoals.AddGoal(2, new NearestAttackableTargetGoal(mob));
    }

    /// <summary>
    /// <c>Endermite.registerGoals</c>. Left out: <c>ClimbOnTopOfPowderSnowGoal</c> (1), as for the
    /// silverfish.
    /// </summary>
    private static void EndermiteGoals(Mob mob) {
        mob.Goals.AddGoal(1, new FloatGoal(mob));
        mob.Goals.AddGoal(2, new MeleeAttackGoal(mob, 1.0, false));
        mob.Goals.AddGoal(3, new RandomStrollGoal(mob, 1.0));
        mob.Goals.AddGoal(7, new LookAtPlayerGoal(mob, 8.0f));
        mob.Goals.AddGoal(8, new RandomLookAroundGoal(mob));

        mob.TargetGoals.AddGoal(1, new HurtByTargetGoal(mob).SetAlertOthers());
        mob.TargetGoals.AddGoal(2, new NearestAttackableTargetGoal(mob));
    }
}
