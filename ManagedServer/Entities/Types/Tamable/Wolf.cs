using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Damage;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Interaction;
using ManagedServer.Worlds;
using Minecraft.Data.Components;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.WolfSoundVariant;
using Minecraft.Data.WolfVariant;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Tamable;

/// <summary>
/// Vanilla's <c>Wolf</c>: tamed with bones one time in three, sits and stands on its owner's use, follows
/// and defends its owner, hunts sheep, rabbits and foxes while wild, and stays angry at whoever hurt it
/// for twenty to forty seconds (<c>NeutralMob</c>).
/// <p/>
/// Not modelled: wolf armour, whose absorption needs the body slot's durability and crackiness, and rain,
/// so only water makes a wolf wet.
/// </summary>
public class Wolf : TamableAnimal {
    public const float StartHealth = 8.0f;
    public const float TameHealth = 40.0f;

    private bool _isWet;
    private bool _isShaking;
    private float _shakeAnim;
    private float _shakeAnimO;

    public Wolf(IEntityType? type = null) : base(type ?? EntityType.Wolf, new WolfMeta(Interested: false,
        CollarColor: (int)DyeColor.Red, AngerEndTime: -1L) { TameFlags = 0, Owner = Optional<Guid>.Empty }) {
        SetTame(false, false);
        SetPathfindingMalus(PathType.PowderSnow, -1.0f);
        SetPathfindingMalus(PathType.OnTopOfPowderSnow, -1.0f);
    }

    private WolfMeta WolfData => (WolfMeta)Meta;

    public IWolfVariant Variant {
        get;
        set {
            field = value;
            SyncVariants();
        }
    } = WolfVariant.Pale;

    public IWolfSoundVariant SoundVariant {
        get;
        set {
            field = value;
            SyncVariants();
        }
    } = WolfSoundVariant.Classic;

    /// <summary>The two holders travel as registry ids, which need the world's registry to resolve.</summary>
    private void SyncVariants() {
        if (World is not { } world) {
            return;
        }

        Meta = WolfData with {
            WolfVariant = world.Server.Registry.WolfVariants.GetProtocolId(Variant),
            WolfSoundVariant = world.Server.Registry.WolfSoundVariants.GetProtocolId(SoundVariant)
        };
    }

    protected override void AfterEnteringWorld(World world) {
        base.AfterEnteringWorld(world);
        SyncVariants();
    }

    public DyeColor CollarColor {
        get => (DyeColor)(WolfData.CollarColor ?? (int)DyeColor.Red);
        set => Meta = WolfData with { CollarColor = (int)value };
    }

    public bool IsInterested {
        get => WolfData.Interested ?? false;
        set {
            if (value != IsInterested) {
                Meta = WolfData with { Interested = value };
            }
        }
    }

    public static readonly Identifier WolfFood = "minecraft:wolf_food";
    public static readonly Identifier WolfCollarDyes = "minecraft:wolf_collar_dyes";

    public override bool IsFood(ItemStack stack) => IsIn(stack, WolfFood);

    /// <summary><c>Wolf.BABY_DIMENSIONS</c>.</summary>
    protected override (float Width, float Height) BabyDimensions => (0.3f, 0.425f);

    public override float MaxHeadXRot => InSittingPose ? 20 : base.MaxHeadXRot;

    #region anger

    /// <summary><c>DATA_ANGER_END_TIME</c>, a game time, or minus one for none.</summary>
    public long PersistentAngerEndTime {
        get => WolfData.AngerEndTime ?? -1L;
        set {
            if (value != PersistentAngerEndTime) {
                Meta = WolfData with { AngerEndTime = value };
            }
        }
    }

    public NeutralMobAnger Anger => field ??= new NeutralMobAnger(this, () => PersistentAngerEndTime, t => PersistentAngerEndTime = t);

    public Guid? PersistentAngerTarget {
        get => Anger.Target;
        set => Anger.Target = value;
    }

    public bool IsAngry => Anger.IsAngry;

    public bool IsAngryAt(LivingEntity entity) => Anger.IsAngryAt(entity);

    #endregion

    /// <summary><c>Wolf.applyTamingSideEffects</c>: forty health tame, eight wild.</summary>
    protected override void ApplyTamingSideEffects() {
        if (IsTame) {
            SetAttributeBaseValue(Attribute.MaxHealth, TameHealth);
            Health = TameHealth;
        }
        else {
            SetAttributeBaseValue(Attribute.MaxHealth, StartHealth);
        }
    }

    /// <summary><c>Wolf.hurtServer</c> stands it up; here once the hit gets through the window.</summary>
    protected override void ActuallyHurt(World world, DamageSource source) {
        OrderedToSit = false;
        base.ActuallyHurt(world, source);
    }

    /// <summary><c>Wolf.canMate</c>: only two tame wolves, neither sitting.</summary>
    public override bool CanMate(Animal partner) {
        if (ReferenceEquals(partner, this) || !IsTame || partner is not Wolf wolf || !wolf.IsTame) {
            return false;
        }

        return !wolf.InSittingPose && IsInLove && wolf.IsInLove;
    }

    /// <summary>
    /// <c>Wolf.getBreedOffspring</c>: a parent's variant at random, the owner and the tame flag of this
    /// parent, and a sound variant from this wolf's random. <b>Divergence:</b> the collar is
    /// <c>DyeColor.getMixedColor</c>, a crafting lookup, which needs recipes the class does not have; the
    /// puppy takes this parent's collar.
    /// </summary>
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        Wolf baby = new(Type);
        if (partner is Wolf partnerWolf) {
            baby.Variant = Random.NextBoolean() ? Variant : partnerWolf.Variant;
            if (IsTame) {
                baby.OwnerUuid = OwnerUuid;
                baby.SetTame(true, true);
                baby.CollarColor = CollarColor;
            }

            baby.SoundVariant = RandomSoundVariant(world, Random);
        }

        return baby;
    }

    /// <summary><c>WolfSoundVariants.pickRandomSoundVariant</c>: any of the registry, by its order.</summary>
    public static IWolfSoundVariant RandomSoundVariant(World world, RandomSource random) {
        IWolfSoundVariant[] all = world.Server.Registry.WolfSoundVariants.All.ToArray();
        return all[random.NextInt(all.Length)];
    }

    /// <summary>
    /// <c>Wolf.wantsToAttack</c>: never a creeper, a ghast, an armour stand, a tamed horse or another tamed
    /// pet, and another wolf only if it is wild or someone else's.
    /// </summary>
    public override bool WantsToAttack(LivingEntity target, LivingEntity owner) {
        Identifier type = target.Type.Identifier;
        if (EntityClasses.Is(type, EntityClass.Creeper) || EntityClasses.Is(type, EntityClass.Ghast)
            || type == EntityType.ArmorStand.Identifier) {
            return false;
        }

        if (target is Wolf wolf) {
            return !wolf.IsTame || !ReferenceEquals(wolf.Owner, owner);
        }

        return target is not TamableAnimal { IsTame: true };
    }

    /// <summary>
    /// <c>Wolf.mobInteract</c> without the armour and dye branches' armour half: feeding a hurt tame wolf,
    /// dyeing its collar, toggling its sitting, or taming a wild one with a bone.
    /// </summary>
    public InteractionResult Interact(Player player, Hand hand) {
        ItemStack stack = player.GetItemInHand(hand);
        if (IsTame) {
            if (IsFood(stack) && Health < (float)GetAttributeValue(Attribute.MaxHealth)) {
                FeedPet(player, hand, stack, 2.0f, 2.0f);
                return InteractionResult.Success;
            }

            if (IsIn(stack, WolfCollarDyes) && IsOwnedBy(player)) {
                if (stack.GetStructOrNull(DataComponent.Dye) is { } color && color != CollarColor) {
                    CollarColor = color;
                    UsePlayerItem(player, hand, stack);
                    return InteractionResult.Success;
                }

                return InteractionResult.Pass;
            }

            InteractionResult result = Feed(player, hand);
            if (!result.ConsumesAction && IsOwnedBy(player)) {
                OrderedToSit = !OrderedToSit;
                Jumping = false;
                Navigation.Stop();
                Target = null;
                return InteractionResult.Success;
            }

            return result;
        }

        if (stack.Type.Identifier == Item.Bone.Identifier && !IsAngry) {
            UsePlayerItem(player, hand, stack);
            TryToTame(player);
            return InteractionResult.SuccessServer;
        }

        return Feed(player, hand);
    }

    /// <summary><c>Wolf.tryToTame</c>: one in three from the wolf's own random.</summary>
    public void TryToTame(Player player) {
        if (Random.NextInt(3) == 0) {
            Tame(player);
            Navigation.Stop();
            Target = null;
            OrderedToSit = true;
            BroadcastTamingResult(true);
        }
        else {
            BroadcastTamingResult(false);
        }
    }

    /// <summary>The tail of <c>Wolf.aiStep</c>: a wet wolf on the ground starts shaking, and the anger runs.</summary>
    public override void AiStepTail(World world) {
        base.AiStepTail(world);
        if (_isWet && !_isShaking && Navigation.IsDone && OnGround) {
            _isShaking = true;
            _shakeAnim = 0.0f;
            _shakeAnimO = 0.0f;
            BroadcastEntityEvent(ClientBoundEntityEventPacket.EntityEventType.WolfWaterShake);
        }

        Anger.Update(true);
    }

    /// <summary>
    /// The shake half of <c>Wolf.tick</c>. The splashes are client side, but their offsets are drawn from
    /// the wolf's random on the server too, so they are drawn here.
    /// </summary>
    public override void TickTail(World world) {
        base.TickTail(world);
        if (!IsAlive) {
            return;
        }

        if (IsInWater) {
            _isWet = true;
            if (_isShaking) {
                BroadcastEntityEvent(ClientBoundEntityEventPacket.EntityEventType.WolfStopWaterShake);
                _isShaking = false;
                _shakeAnimO = 0.0f;
            }

            return;
        }

        if (!_isShaking) {
            return;
        }

        if (_shakeAnim == 0.0f) {
            PlaySound(SoundType.WolfShake, 0.4f, (Random.NextFloat() - Random.NextFloat()) * 0.2f + 1.0f);
        }

        _shakeAnimO = _shakeAnim;
        _shakeAnim += 0.05f;
        if (_shakeAnimO >= 2.0f) {
            _isWet = false;
            _isShaking = false;
            _shakeAnimO = 0.0f;
            _shakeAnim = 0.0f;
        }

        if (_shakeAnim > 0.4f) {
            int shakeCount = (int)(Mth.Sin((_shakeAnim - 0.4f) * (float)Math.PI) * 7.0f);
            for (int i = 0; i < shakeCount; i++) {
                Random.NextFloat();
                Random.NextFloat();
            }
        }
    }

    /// <summary>
    /// <c>Wolf.WolfAvoidEntityGoal</c> for llamas: a wild wolf runs from a llama whose strength beats a draw
    /// of five, and drops its target while it does.
    /// </summary>
    public class AvoidLlamaGoal(Wolf wolf) : AvoidEntityGoal(wolf, e => e is Equine.Llama, 24.0f, 1.5, 1.5) {
        public override bool CanUse() {
            return base.CanUse() && ToAvoid is Equine.Llama llama && !wolf.IsTame && llama.Strength >= wolf.Random.NextInt(5);
        }

        public override void Start() {
            wolf.Target = null;
            base.Start();
        }

        public override void Tick() {
            wolf.Target = null;
            base.Tick();
        }
    }

    /// <summary>
    /// <c>BegGoal</c>: the nearest player within reach holding a bone or wolf food makes the wolf tilt its
    /// head and watch for two to four seconds.
    /// </summary>
    public class BegGoal : Ai.Goals.Goal {
        private readonly Wolf _wolf;
        private readonly float _lookDistance;
        private readonly Ai.Targeting.TargetingConditions _begTargeting;
        private Player? _player;
        private int _lookTime;

        public BegGoal(Wolf wolf, float lookDistance) {
            _wolf = wolf;
            _lookDistance = lookDistance;
            _begTargeting = Ai.Targeting.TargetingConditions.ForNonCombat().WithRange(lookDistance);
            SetFlags(Ai.Goals.GoalFlag.Look);
        }

        public override bool CanUse() {
            _player = NearestPlayer();
            return _player != null && HoldingInteresting(_player);
        }

        public override bool CanContinueToUse() {
            if (_player is not { IsAlive: true }) {
                return false;
            }

            return !(DistanceSqr(_wolf.Position, _player.Position) > _lookDistance * _lookDistance)
                   && _lookTime > 0 && HoldingInteresting(_player);
        }

        public override void Start() {
            _wolf.IsInterested = true;
            _lookTime = AdjustedTickDelay(40 + _wolf.Random.NextInt(40));
        }

        public override void Stop() {
            _wolf.IsInterested = false;
            _player = null;
        }

        public override void Tick() {
            _wolf.LookControl.SetLookAt(_player!.Position.X, _player.Position.Y + _player.EyeHeight, _player.Position.Z, 10.0f,
                _wolf.MaxHeadXRot);
            _lookTime--;
        }

        private bool HoldingInteresting(Player player) {
            foreach (Hand hand in new[] { Hand.MainHand, Hand.OffHand }) {
                ItemStack stack = player.GetItemInHand(hand);
                if ((!stack.IsAir() && stack.Type.Identifier == Item.Bone.Identifier) || _wolf.IsFood(stack)) {
                    return true;
                }
            }

            return false;
        }

        private Player? NearestPlayer() {
            Player? best = null;
            double bestSqr = -1.0;
            foreach (Player player in _wolf.World?.Players ?? []) {
                if (!_begTargeting.Test(_wolf, player)) {
                    continue;
                }

                double d = DistanceSqr(player.Position, _wolf.Position);
                if (bestSqr == -1.0 || d < bestSqr) {
                    bestSqr = d;
                    best = player;
                }
            }

            return best;
        }
    }
}
