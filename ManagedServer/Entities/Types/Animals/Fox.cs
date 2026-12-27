using ManagedServer.Ai.Control;
using ManagedServer.Ai.Goals;
using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Targeting;
using ManagedServer.Entities.Types.Tamable;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// Vanilla's <c>Fox</c>: red or snow, a byte of states the client draws (sitting, crouching, interested,
/// pouncing, sleeping, faceplanted, defending), and up to two trusted players. It sleeps in the shade by
/// day, sits and looks around, picks berries, hunts chickens and rabbits, and runs from players it does not
/// trust, wolves and polar bears.
/// <p/>
/// Not ported: stalking and pouncing on prey in snow, the faceplant, seeking shelter in a storm, strolling
/// through villages, picking up and eating dropped items, and defending a trusted player. Each is a goal of
/// its own that the AI table can add later; the states they set are all here.
/// </summary>
public class Fox : Animal {
    public const int FlagSitting = 1, FlagCrouching = 4, FlagInterested = 8, FlagPouncing = 16, FlagSleeping = 32,
        FlagFaceplanted = 64, FlagDefending = 128;

    public enum FoxType {
        Red = 0,
        Snow = 1
    }

    public Fox(IEntityType? type = null) : base(type ?? EntityType.Fox, new FoxMeta(FoxType: 0, FoxFlags: 0,
        TrustedFirst: Optional<Guid>.Empty, TrustedSecond: Optional<Guid>.Empty)) {
        SetPathfindingMalus(PathType.DamagingInNeighbor, 0.0f);
        SetPathfindingMalus(PathType.Damaging, 0.0f);
    }

    private FoxMeta FoxData => (FoxMeta)Meta;

    public FoxType Variant {
        get => (FoxType)Math.Clamp(FoxData.FoxType ?? 0, 0, 1);
        set => Meta = FoxData with { FoxType = (int)value };
    }

    public static string NameOf(FoxType type) => type == FoxType.Snow ? "snow" : "red";

    public static FoxType? Parse(string name) => name switch {
        "red" => FoxType.Red,
        "snow" => FoxType.Snow,
        _ => null
    };

    private bool GetFlag(int flag) => ((FoxData.FoxFlags ?? 0) & flag) != 0;

    private void SetFlag(int flag, bool value) {
        int current = (FoxData.FoxFlags ?? 0) & 0xFF;
        int updated = value ? current | flag : current & ~flag;
        if (updated != current) {
            Meta = FoxData with { FoxFlags = unchecked((sbyte)updated) };
        }
    }

    public bool IsSitting { get => GetFlag(FlagSitting); set => SetFlag(FlagSitting, value); }
    public bool IsCrouching { get => GetFlag(FlagCrouching); set => SetFlag(FlagCrouching, value); }
    public bool IsInterested { get => GetFlag(FlagInterested); set => SetFlag(FlagInterested, value); }
    public bool IsPouncing { get => GetFlag(FlagPouncing); set => SetFlag(FlagPouncing, value); }
    public bool IsSleeping { get => GetFlag(FlagSleeping); set => SetFlag(FlagSleeping, value); }
    public bool IsFaceplanted { get => GetFlag(FlagFaceplanted); set => SetFlag(FlagFaceplanted, value); }
    public bool IsDefending { get => GetFlag(FlagDefending); set => SetFlag(FlagDefending, value); }

    /// <summary><c>canMove</c>: a sleeping, sitting or faceplanted fox stays put.</summary>
    public bool CanMove => !IsSleeping && !IsSitting && !IsFaceplanted;

    public void ClearStates() {
        IsInterested = false;
        IsCrouching = false;
        IsSitting = false;
        IsSleeping = false;
        IsDefending = false;
        IsFaceplanted = false;
    }

    public IEnumerable<Guid> TrustedUuids {
        get {
            if (FoxData.TrustedFirst is { Present: true } first) {
                yield return first.Value;
            }

            if (FoxData.TrustedSecond is { Present: true } second) {
                yield return second.Value;
            }
        }
    }

    /// <summary><c>addTrustedEntity</c>: the first slot if it is free, else the second.</summary>
    public void AddTrusted(Guid uuid) {
        Meta = FoxData.TrustedFirst is { Present: true }
            ? FoxData with { TrustedSecond = new Optional<Guid>(true, uuid) }
            : FoxData with { TrustedFirst = new Optional<Guid>(true, uuid) };
    }

    public bool Trusts(LivingEntity entity) => TrustedUuids.Contains(entity.Uuid);

    public static readonly Identifier FoxFood = "minecraft:fox_food";

    public override bool IsFood(ItemStack stack) => IsIn(stack, FoxFood);

    protected override MoveControl CreateMoveControl() => new FoxMoveControl(this);

    protected override LookControl CreateLookControl() => new FoxLookControl(this);

    /// <summary><c>Fox.isImmobile</c>: only dying; a sleeping fox is held still by its own aiStep instead.</summary>
    public override bool IsImmobile => !IsAlive;

    /// <summary>
    /// The head of <c>Fox.aiStep</c>: a fox without a living target stops crouching and staring, and a
    /// sleeping one has its input cleared before the AI runs. Eating what it holds is left out with item
    /// pickup.
    /// </summary>
    public override void AiStepHead(World world) {
        base.AiStepHead(world);
        if (IsAlive && !NoAi && Target is not { IsAlive: true }) {
            IsCrouching = false;
            IsInterested = false;
        }

        if (IsSleeping || IsImmobile) {
            Jumping = false;
            Xxa = 0.0f;
            Zza = 0.0f;
        }
    }

    /// <summary><c>Fox.getBreedOffspring</c>: either parent's type at random.</summary>
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        Fox baby = new(Type);
        baby.Variant = Random.NextBoolean() ? Variant : ((Fox)partner).Variant;
        return baby;
    }

    /// <summary><c>Fox.finalizeSpawn</c> for a single spawn: snow in the snowy biomes, red elsewhere.</summary>
    public override void FinalizeSpawn(World world) {
        Variant = AnimalWorld.BiomeIn(world, Position.ToBlockPos(), SpawnsSnowFoxes) ? FoxType.Snow : FoxType.Red;
        base.FinalizeSpawn(world);
    }

    public static readonly Identifier SpawnsSnowFoxes = "minecraft:spawns_snow_foxes";

    /// <summary><c>FoxAlertableEntitiesSelector</c>: what wakes a fox or keeps it from sitting.</summary>
    public bool IsAlertable(LivingEntity target) {
        if (target is Fox) {
            return false;
        }

        Identifier type = target.Type.Identifier;
        if (target is Chicken or Rabbit || EntityClasses.Is(type, EntityClass.Monster)) {
            return true;
        }

        if (target is TamableAnimal tamable) {
            return !tamable.IsTame;
        }

        if (target is Player { GameMode: GameMode.Spectator or GameMode.Creative }) {
            return false;
        }

        return !Trusts(target) && !target.Crouching;
    }

    private TargetingConditions AlertableTargeting =>
        field ??= TargetingConditions.ForCombat().WithRange(12.0).IgnoreLineOfSight().Selecting(IsAlertable);

    /// <summary><c>FoxBehaviorGoal.alertable</c>: anything alertable within twelve, six up or down.</summary>
    public bool Alertable() {
        if (Manager == null) {
            return false;
        }

        Box box = new Box(BoundingBox).Translate(Position).Inflate(12.0, 6.0, 12.0);
        return Manager.GetEntitiesInBox(box).OfType<LivingEntity>().Any(e => AlertableTargeting.Test(this, e));
    }

    /// <summary><c>FoxBehaviorGoal.hasShelter</c>: no sky above its head, and somewhere it would stroll to.</summary>
    public bool HasShelter() {
        Vec3<int> pos = new Vec3<double>(Position.X, Position.Y + BbHeight, Position.Z).ToBlockPos();
        return World is { } world && !world.CanSeeSky(pos) && WalkTargetValue(pos) >= 0.0f;
    }

    /// <summary><c>Level.isBrightOutside</c>: a dimension with a sky clock and the sky darkened by under four.</summary>
    public static bool IsBrightOutside(World world) => !world.Dimension.HasFixedTime && world.SkyDarken < 4;

    /// <summary><c>Fox.FoxMoveControl</c>.</summary>
    public class FoxMoveControl(Fox fox) : MoveControl(fox) {
        public override void Tick() {
            if (fox.CanMove) {
                base.Tick();
            }
        }
    }

    /// <summary><c>Fox.FoxLookControl</c>: a sleeping fox does not look about, and a crouching one keeps its pitch.</summary>
    public class FoxLookControl(Fox fox) : LookControl(fox) {
        public override void Tick() {
            if (!fox.IsSleeping) {
                base.Tick();
            }
        }

        protected override bool ResetXRotOnTick => !fox.IsPouncing && !fox.IsCrouching && !fox.IsInterested && !fox.IsFaceplanted;
    }

    /// <summary><c>Fox.FoxFloatGoal</c>: deeper than a quarter block, and clears the fox's states.</summary>
    public class FoxFloatGoal(Fox fox) : FloatGoal(fox) {
        public override void Start() {
            base.Start();
            fox.ClearStates();
        }

        public override bool CanUse() {
            return fox.World is { } world
                   && (Fluids.EntityFluids.FluidHeight(world, fox, Minecraft.Fluids.FluidKind.Water) > 0.25 || fox.IsInLava);
        }
    }

    /// <summary><c>Fox.FoxPanicGoal</c>: a defending fox does not panic.</summary>
    public class FoxPanicGoal(Fox fox, double speedModifier) : PanicGoal(fox, speedModifier) {
        protected override bool ShouldPanic() => !fox.IsDefending && base.ShouldPanic();
    }

    /// <summary><c>Fox.FoxBreedGoal</c>: both parents' states are cleared before the courtship.</summary>
    public class FoxBreedGoal(Fox fox, double speedModifier) : BreedGoal(fox, speedModifier) {
        public override void Start() {
            fox.ClearStates();
            (Partner as Fox)?.ClearStates();
            base.Start();
        }
    }

    /// <summary><c>Fox.FoxMeleeAttackGoal</c>: not while sitting, sleeping, crouching or faceplanted.</summary>
    public class FoxMeleeAttackGoal(Fox fox, double speedModifier, bool track) : MeleeAttackGoal(fox, speedModifier, track) {
        public override void Start() {
            fox.IsInterested = false;
            base.Start();
        }

        public override bool CanUse() {
            return !fox.IsSitting && !fox.IsSleeping && !fox.IsCrouching && !fox.IsFaceplanted && base.CanUse();
        }
    }

    /// <summary><c>Fox.FoxFollowParentGoal</c>.</summary>
    public class FoxFollowParentGoal(Fox fox, double speedModifier) : FollowParentGoal(fox, speedModifier) {
        public override bool CanUse() => !fox.IsDefending && base.CanUse();

        public override bool CanContinueToUse() => !fox.IsDefending && base.CanContinueToUse();

        public override void Start() {
            fox.ClearStates();
            base.Start();
        }
    }

    /// <summary><c>Fox.FoxLookAtPlayerGoal</c>.</summary>
    public class FoxLookAtPlayerGoal(Fox fox, float lookDistance) : LookAtPlayerGoal(fox, lookDistance) {
        public override bool CanUse() => base.CanUse() && !fox.IsFaceplanted && !fox.IsInterested;

        public override bool CanContinueToUse() => base.CanContinueToUse() && !fox.IsFaceplanted && !fox.IsInterested;
    }

    /// <summary>
    /// <c>Fox.SleepGoal</c>: standing still, after a random wait, by day under cover with nothing alertable
    /// near, the fox lies down until any of that stops being true.
    /// </summary>
    public class SleepGoal : Goal {
        private static readonly int WaitTimeBeforeSleep = ReducedTickDelay(140);
        private readonly Fox _fox;
        private int _countdown;

        public SleepGoal(Fox fox) {
            _fox = fox;
            _countdown = fox.Random.NextInt(WaitTimeBeforeSleep);
            SetFlags(GoalFlag.Move | GoalFlag.Look | GoalFlag.Jump);
        }

        public override bool CanUse() {
            return _fox.Xxa == 0.0f && _fox.Yya == 0.0f && _fox.Zza == 0.0f && (CanSleep() || _fox.IsSleeping);
        }

        public override bool CanContinueToUse() => CanSleep();

        private bool CanSleep() {
            if (_countdown > 0) {
                _countdown--;
                return false;
            }

            return _fox.World is { } world && IsBrightOutside(world) && _fox.HasShelter() && !_fox.Alertable();
        }

        public override void Stop() {
            _countdown = _fox.Random.NextInt(WaitTimeBeforeSleep);
            _fox.ClearStates();
        }

        public override void Start() {
            _fox.IsSitting = false;
            _fox.IsCrouching = false;
            _fox.IsInterested = false;
            _fox.Jumping = false;
            _fox.IsSleeping = true;
            _fox.Navigation.Stop();
            _fox.MoveControl.SetWantedPosition(_fox.Position.X, _fox.Position.Y, _fox.Position.Z, 0.0);
        }
    }

    /// <summary>
    /// <c>Fox.PerchAndSearchGoal</c>: now and then an idle fox sits and turns its head to two to four random
    /// directions.
    /// </summary>
    public class PerchAndSearchGoal : Goal {
        private readonly Fox _fox;
        private double _relX, _relZ;
        private int _lookTime, _looksRemaining;

        public PerchAndSearchGoal(Fox fox) {
            _fox = fox;
            SetFlags(GoalFlag.Move | GoalFlag.Look);
        }

        public override bool CanUse() {
            return _fox.LastHurtByMob == null && _fox.Random.NextFloat() < 0.02f && !_fox.IsSleeping && _fox.Target == null
                   && _fox.Navigation.IsDone && !_fox.Alertable() && !_fox.IsPouncing && !_fox.IsCrouching;
        }

        public override bool CanContinueToUse() => _looksRemaining > 0;

        public override void Start() {
            ResetLook();
            _looksRemaining = 2 + _fox.Random.NextInt(3);
            _fox.IsSitting = true;
            _fox.Navigation.Stop();
        }

        public override void Stop() {
            _fox.IsSitting = false;
        }

        public override void Tick() {
            _lookTime--;
            if (_lookTime <= 0) {
                _looksRemaining--;
                ResetLook();
            }

            _fox.LookControl.SetLookAt(_fox.Position.X + _relX, _fox.Position.Y + _fox.ScaledEyeHeight, _fox.Position.Z + _relZ,
                _fox.MaxHeadYRot, _fox.MaxHeadXRot);
        }

        private void ResetLook() {
            double rnd = Math.PI * 2 * _fox.Random.NextDouble();
            _relX = Math.Cos(rnd);
            _relZ = Math.Sin(rnd);
            _lookTime = AdjustedTickDelay(80 + _fox.Random.NextInt(20));
        }
    }

    /// <summary>
    /// <c>Fox.FoxEatBerriesGoal</c> for sweet berries: after waiting two seconds at a ripe bush it picks it
    /// back to age one, holding one berry if its mouth is empty and dropping the rest. Glow berries on cave
    /// vines are left out. <c>mob_griefing</c> is not modelled.
    /// </summary>
    public class EatBerriesGoal(Fox fox, double speedModifier, int searchRange, int verticalSearchRange)
        : MoveToBlockGoal(fox, speedModifier, searchRange, verticalSearchRange) {
        private int _ticksWaited;

        public override double AcceptedDistance => 2.0;

        public override bool ShouldRecalculatePath() => TryTicks % 100 == 0;

        protected override bool IsValidTarget(World world, Vec3<int> pos) {
            IBlock state = world.GetBlockOr(pos, Block.Air);
            return state.Identifier == Block.SweetBerryBush.Identifier && state is IAged { Age: >= 2 };
        }

        public override void Tick() {
            if (IsReachedTarget) {
                if (_ticksWaited >= 40) {
                    OnReachedTarget();
                }
                else {
                    _ticksWaited++;
                }
            }
            else if (fox.Random.NextFloat() < 0.05f) {
                fox.PlaySound(SoundType.FoxSniff, 1.0f, 1.0f);
            }

            base.Tick();
        }

        private void OnReachedTarget() {
            World world = fox.World!;
            IBlock state = world.GetBlockOr(BlockPos, Block.Air);
            if (state.Identifier != Block.SweetBerryBush.Identifier || state is not IAged aged) {
                return;
            }

            int age = aged.Age;
            int count = 1 + world.Random.NextInt(2) + (age == 3 ? 1 : 0);
            if (fox.GetEquipmentItem(EquipmentSlot.MainHand).IsAir()) {
                fox.SetEquipmentItem(EquipmentSlot.MainHand, new ItemStack(Item.SweetBerries));
                count--;
            }

            if (count > 0) {
                world.DropItem(new Vec3<double>(BlockPos.X + 0.5, BlockPos.Y + 0.5, BlockPos.Z + 0.5),
                    new ItemStack(Item.SweetBerries, count));
            }

            fox.PlaySound(SoundType.SweetBerryBushPickBerries, 1.0f, 1.0f);
            world.SetBlock(BlockPos, aged.WithAge(1), flags: Minecraft.Placement.BlockUpdateFlags.Clients);
        }

        public override bool CanUse() => !fox.IsSleeping && base.CanUse();

        public override void Start() {
            _ticksWaited = 0;
            fox.IsSitting = false;
            base.Start();
        }
    }
}
