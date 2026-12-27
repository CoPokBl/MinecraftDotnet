using ManagedServer.Ai.Goals;
using ManagedServer.Ai.Targeting;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Equine;

/// <summary>
/// Vanilla's <c>AbstractHorse</c>, without riding: nothing here carries a passenger, so a horse cannot be
/// broken in, which is the only way it is tamed upstream (<c>RunAroundLikeCrazyGoal</c>), and so it never
/// breeds, since <c>canParent</c> wants it tame. What is left is a horse that grazes, rears, follows its
/// mother, is tempted and panics, with its flags synched so the client draws the grazing and rearing.
/// </summary>
public abstract class AbstractHorse : Animal {
    public const int FlagTame = 2, FlagBred = 8, FlagEating = 16, FlagStanding = 32, FlagOpenMouth = 64;

    private int _eatingCounter;
    private int _mouthCounter;
    private int _standCounter;

    protected AbstractHorse(IEntityType type, AbstractHorseMeta meta) : base(type, meta) { }

    private AbstractHorseMeta HorseMeta => (AbstractHorseMeta)Meta;

    protected bool GetFlag(int flag) => ((HorseMeta.HorseFlags ?? 0) & flag) != 0;

    protected void SetFlag(int flag, bool value) {
        sbyte current = HorseMeta.HorseFlags ?? 0;
        sbyte updated = (sbyte)(value ? (current & 0xFF) | flag : current & ~flag);
        if (updated != current) {
            Meta = HorseMeta with { HorseFlags = updated };
        }
    }

    public bool IsTamed {
        get => GetFlag(FlagTame);
        set => SetFlag(FlagTame, value);
    }

    public bool IsBred {
        get => GetFlag(FlagBred);
        set => SetFlag(FlagBred, value);
    }

    public bool IsEating {
        get => GetFlag(FlagEating);
        set => SetFlag(FlagEating, value);
    }

    public bool IsStanding => GetFlag(FlagStanding);

    /// <summary><c>temper</c>, saved; feeding a wild horse would raise it towards taming by riding.</summary>
    public int Temper { get; set; }

    public Guid? OwnerUuid { get; set; }

    public static readonly Identifier HorseFood = "minecraft:horse_food";
    public static readonly Identifier HorseTemptItems = "minecraft:horse_tempt_items";

    public override bool IsFood(ItemStack stack) => IsIn(stack, HorseFood);

    /// <summary><c>canPerformRearing</c>.</summary>
    public virtual bool CanPerformRearing => true;

    /// <summary><c>canEatGrass</c>.</summary>
    public virtual bool CanEatGrass => true;

    /// <summary><c>Mob.getAmbientSoundInterval</c>, which <c>RandomStandGoal</c> waits out.</summary>
    public virtual int AmbientStandInterval => 80;

    /// <summary><c>AbstractHorse.isImmobile</c>: grazing or rearing holds it still. Nothing is ridden here.</summary>
    public override bool IsImmobile => base.IsImmobile || IsEating || IsStanding;

    /// <summary><c>canParent</c>: never true without riding, since it wants the horse tame.</summary>
    public bool CanParent => IsTamed && !IsBaby && Health >= (float)GetAttributeValue(Minecraft.Data.Generated.Attribute.MaxHealth)
                                && IsInLove;

    public void StandIfPossible() {
        if (CanPerformRearing) {
            SetFlag(FlagEating, false);
            SetFlag(FlagStanding, true);
            _standCounter = 20;
        }
    }

    private void ClearStanding() {
        SetFlag(FlagStanding, false);
        _standCounter = 0;
    }

    /// <summary>
    /// The head of <c>AbstractHorse.aiStep</c>: the tail flick is client side, but its one in two hundred is
    /// drawn from the horse's random first.
    /// </summary>
    public override void AiStepHead(World world) {
        base.AiStepHead(world);
        Random.NextInt(200);
    }

    /// <summary>
    /// The tail of <c>AbstractHorse.aiStep</c>: a one in nine hundred heal, grazing on grass one tick in three
    /// hundred for fifty ticks, and a bred foal pathing towards a parent.
    /// </summary>
    public override void AiStepTail(World world) {
        base.AiStepTail(world);
        if (!IsAlive) {
            return;
        }

        if (Random.NextInt(900) == 0) {
            Heal(1.0f);
        }

        if (CanEatGrass) {
            Vec3<int> below = Position.ToBlockPos();
            below = new Vec3<int>(below.X, below.Y - 1, below.Z);
            if (!IsEating && Random.NextInt(300) == 0 && world.GetBlockOr(below, Block.Air).Identifier == Block.GrassBlock.Identifier) {
                IsEating = true;
            }

            if (IsEating && ++_eatingCounter > 50) {
                _eatingCounter = 0;
                IsEating = false;
            }
        }

        FollowMommy();
    }

    private static readonly TargetingConditions MommyTargeting = TargetingConditions.ForNonCombat().WithRange(16.0)
        .IgnoreLineOfSight().Selecting(e => e is AbstractHorse { IsBred: false });

    /// <summary><c>followMommy</c>: a bred foal within sixteen of an unbred adult paths to it.</summary>
    protected virtual void FollowMommy() {
        if (!IsBred || !IsBaby || IsEating || Manager == null) {
            return;
        }

        Box box = new Box(BoundingBox).Translate(Position).Inflate(16.0);
        LivingEntity? mommy = null;
        double best = -1.0;
        foreach (Entity entity in Manager.GetEntitiesInBox(box)) {
            if (entity is not AbstractHorse horse || !MommyTargeting.Test(this, horse)) {
                continue;
            }

            double d = DistanceSqr(horse.Position);
            if (best == -1.0 || d < best) {
                best = d;
                mommy = horse;
            }
        }

        if (mommy != null && DistanceSqr(mommy.Position) > 4.0) {
            Navigation.CreatePath(mommy, 0);
        }
    }

    /// <summary>The counters at the tail of <c>AbstractHorse.tick</c>.</summary>
    public override void TickTail(World world) {
        base.TickTail(world);
        if (_mouthCounter > 0 && ++_mouthCounter > 30) {
            _mouthCounter = 0;
            SetFlag(FlagOpenMouth, false);
        }

        if (_standCounter > 0 && --_standCounter <= 0) {
            ClearStanding();
        }
    }

    private double DistanceSqr(Vec3<double> other) {
        double dx = other.X - Position.X, dy = other.Y - Position.Y, dz = other.Z - Position.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    /// <summary>
    /// <c>RandomStandGoal</c>: once the ambient interval has passed, a growing chance each tick, one in ten
    /// of which rears.
    /// </summary>
    public class RandomStandGoal : Goal {
        private readonly AbstractHorse _horse;
        private int _nextStand;

        public RandomStandGoal(AbstractHorse horse) {
            _horse = horse;
            _nextStand = -horse.AmbientStandInterval;
        }

        public override void Start() {
            _horse.StandIfPossible();
        }

        public override bool CanContinueToUse() => false;

        public override bool CanUse() {
            _nextStand++;
            if (_nextStand > 0 && _horse.Random.NextInt(1000) < _nextStand) {
                _nextStand = -_horse.AmbientStandInterval;
                return !_horse.IsImmobile && _horse.Random.NextInt(10) == 0;
            }

            return false;
        }

        public override bool RequiresUpdateEveryTick => true;
    }
}
