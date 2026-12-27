using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Entities.Types.Projectiles;
using ManagedServer.Projectiles;
using Minecraft.Data.Entities;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>AbstractSkeleton</c>: a bow when it has one and a sword arm when it does not. Which of
/// the two attack goals it runs is decided again whenever its hands change, which is
/// <see cref="ReassessWeaponGoal"/>.
/// </summary>
/// <remarks>
/// The two goals are vanilla's own fields, but here they are handed over by whoever installs the AI
/// (<see cref="SetWeaponGoals"/>): with no AI installed a skeleton has neither and never shoots, which is
/// what a bare server is.
/// </remarks>
public abstract class AbstractSkeleton : Monster, IRangedAttackMob {
    public const int HardAttackIntervalDefault = 20;
    public const int NormalAttackIntervalDefault = 40;

    protected AbstractSkeleton(IEntityType type, LivingEntityMeta? meta = null) : base(type, meta ?? new MobMeta()) { }

    public RangedBowAttackGoal? BowGoal { get; private set; }

    public MeleeAttackGoal? MeleeGoal { get; private set; }

    /// <summary><c>AbstractSkeleton.populateDefaultEquipmentSlots</c>: the armour roll, and always a bow.</summary>
    public override void PopulateDefaultEquipmentSlots(Minecraft.Schemas.RandomSource random, float specialMultiplier, bool hard) {
        base.PopulateDefaultEquipmentSlots(random, specialMultiplier, hard);
        SetEquipmentItem(EquipmentSlot.MainHand, new ItemStack(Item.Bow));
    }

    /// <summary>The weapon goals <see cref="ReassessWeaponGoal"/> chooses between, both at priority four.</summary>
    public void SetWeaponGoals(RangedBowAttackGoal bow, MeleeAttackGoal melee) {
        BowGoal = bow;
        MeleeGoal = melee;
        ReassessWeaponGoal();
    }

    /// <summary>The draw interval on hard, vanilla's <c>getHardAttackInterval</c>.</summary>
    protected virtual int HardAttackInterval => HardAttackIntervalDefault;

    /// <summary>The draw interval on anything easier, vanilla's <c>getAttackInterval</c>.</summary>
    protected virtual int AttackInterval => NormalAttackIntervalDefault;

    /// <summary>
    /// <c>reassessWeaponGoal</c>: the bow goal, with the difficulty's interval, while the bow hand holds a
    /// bow; the melee goal otherwise.
    /// </summary>
    public void ReassessWeaponGoal() {
        if (BowGoal == null || MeleeGoal == null || World is not { } world) {
            return;
        }

        Goals.RemoveGoal(MeleeGoal);
        Goals.RemoveGoal(BowGoal);
        ItemStack weapon = GetItemInHand(ProjectileWeapons.WeaponHoldingHand(this, Item.Bow.Identifier));
        if (weapon.Type.Identifier == Item.Bow.Identifier) {
            BowGoal.AttackIntervalMin = world.Difficulty != Difficulty.Hard ? AttackInterval : HardAttackInterval;
            Goals.AddGoal(4, BowGoal);
        }
        else {
            Goals.AddGoal(4, MeleeGoal);
        }
    }

    protected override void OnEquipItem(EquipmentSlot slot, ItemStack previous, ItemStack current) {
        base.OnEquipItem(slot, previous, current);
        ReassessWeaponGoal();
    }

    protected override void AfterEnteringWorld(Worlds.World world) {
        base.AfterEnteringWorld(world);
        ReassessWeaponGoal();
    }

    /// <summary><c>performRangedAttack</c>.</summary>
    public virtual void PerformRangedAttack(LivingEntity target, float power) {
        ProjectileWeapons.PerformMobBowAttack(this, target, power, World!.Difficulty, GetArrow);
    }

    /// <summary><c>getArrow</c>, where a stray, a bogged, a parched and a wither skeleton add their touch.</summary>
    protected virtual AbstractArrow GetArrow(ItemStack projectile, float power, ItemStack weapon) {
        return ProjectileWeapons.GetMobArrow(this, projectile, power, weapon, World!.Difficulty);
    }
}

/// <summary>
/// Vanilla's <c>Skeleton</c>. A skeleton in powder snow for seven seconds starts turning into a stray and
/// finishes fifteen seconds later; that conversion is not ported, so <see cref="StrayConversionTime"/>
/// is only kept and saved.
/// </summary>
public class Skeleton(IEntityType? type = null) : AbstractSkeleton(type ?? EntityType.Skeleton, new SkeletonMeta()) {
    /// <summary>Ticks spent in powder snow, vanilla's <c>FreezingTime</c>.</summary>
    public int InPowderSnowTime { get; set; }

    /// <summary>Ticks left until it becomes a stray, or -1, vanilla's <c>StrayConversionTime</c>.</summary>
    public int StrayConversionTime { get; set; } = -1;
}

/// <summary>Vanilla's <c>Stray</c>: its arrows slow for thirty seconds.</summary>
public class Stray(IEntityType? type = null) : AbstractSkeleton(type ?? EntityType.Stray) {
    protected override AbstractArrow GetArrow(ItemStack projectile, float power, ItemStack weapon) {
        AbstractArrow arrow = base.GetArrow(projectile, power, weapon);
        if (arrow is Arrow tipped) {
            tipped.AddEffect(new PotionEffect(PotionEffectType.Slowness, 0, 600, false, true, true));
        }

        return arrow;
    }
}

/// <summary>
/// Vanilla's <c>Bogged</c>: its arrows poison for five seconds and it draws more slowly. Shearing its
/// mushrooms is not ported; <see cref="Sheared"/> is kept, saved and shown.
/// </summary>
public class Bogged(IEntityType? type = null) : AbstractSkeleton(type ?? EntityType.Bogged, new BoggedMeta(Sheared: false)) {
    protected override int HardAttackInterval => 50;

    protected override int AttackInterval => 70;

    public bool Sheared {
        get => ((BoggedMeta)base.Meta).Sheared ?? false;
        set => base.Meta = (BoggedMeta)base.Meta with { Sheared = value };
    }

    protected override AbstractArrow GetArrow(ItemStack projectile, float power, ItemStack weapon) {
        AbstractArrow arrow = base.GetArrow(projectile, power, weapon);
        if (arrow is Arrow tipped) {
            tipped.AddEffect(new PotionEffect(PotionEffectType.Poison, 0, 100, false, true, true));
        }

        return arrow;
    }
}

/// <summary>Vanilla's <c>Parched</c>: its arrows weaken for thirty seconds, and it cannot be weakened.</summary>
public class Parched(IEntityType? type = null) : AbstractSkeleton(type ?? EntityType.Parched) {
    protected override int HardAttackInterval => 50;

    protected override int AttackInterval => 70;

    protected override AbstractArrow GetArrow(ItemStack projectile, float power, ItemStack weapon) {
        AbstractArrow arrow = base.GetArrow(projectile, power, weapon);
        if (arrow is Arrow tipped) {
            tipped.AddEffect(new PotionEffect(PotionEffectType.Weakness, 0, 600, false, true, true));
        }

        return arrow;
    }
}

/// <summary>
/// Vanilla's <c>WitherSkeleton</c>: lava costs it little to path through, its hits wither, its arrows burn,
/// and wither cannot touch it.
/// </summary>
public class WitherSkeleton : AbstractSkeleton {
    public WitherSkeleton(IEntityType? type = null) : base(type ?? EntityType.WitherSkeleton) {
        SetPathfindingMalus(PathType.Lava, 8.0f);
    }

    /// <summary><c>WitherSkeleton.populateDefaultEquipmentSlots</c>: a stone sword and no armour roll.</summary>
    public override void PopulateDefaultEquipmentSlots(Minecraft.Schemas.RandomSource random, float specialMultiplier, bool hard) {
        SetEquipmentItem(EquipmentSlot.MainHand, new ItemStack(Item.StoneSword));
    }

    /// <summary><c>doHurtTarget</c>: a hit that lands withers for ten seconds.</summary>
    public override bool DoHurtTarget(Worlds.World world, LivingEntity target) {
        if (!base.DoHurtTarget(world, target)) {
            return false;
        }

        if (EffectImmunity.CanBeAffected(target, PotionEffectType.Wither)) {
            target.Effects.Add(new PotionEffect(PotionEffectType.Wither, 0, 200, false, true, true));
        }

        return true;
    }

    /// <summary><c>getArrow</c>: alight for a hundred seconds.</summary>
    protected override AbstractArrow GetArrow(ItemStack projectile, float power, ItemStack weapon) {
        AbstractArrow arrow = base.GetArrow(projectile, power, weapon);
        Fluids.EntityFluids.IgniteForTicks(arrow, 100 * 20);
        return arrow;
    }
}
