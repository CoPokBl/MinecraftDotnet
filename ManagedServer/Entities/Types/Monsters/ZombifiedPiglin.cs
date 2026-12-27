using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Sound;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>ZombifiedPiglin</c>, a <c>NeutralMob</c>: left alone until something hurts it, then
/// angry at that for twenty to forty seconds, faster while it is, and calling every idle piglin within
/// its follow range in on the fight every four to six seconds it can see its target.
/// </summary>
/// <remarks>
/// Universal anger and forgiving dead players are game rules that are off and on by default; neither is
/// modelled, so anger is always at one entity and dying does not end it.
/// </remarks>
public class ZombifiedPiglin : Zombie {
    public static readonly Identifier SpeedModifierAttackingId = "minecraft:attacking";

    private static readonly AttributeModifier SpeedModifierAttacking = new(SpeedModifierAttackingId, 0.05, AttributeOperation.Add);

    public ZombifiedPiglin(IEntityType? type = null) : base(type ?? EntityType.ZombifiedPiglin) {
        SetPathfindingMalus(PathType.Lava, 8.0f);
    }

    public override bool ConvertsInWater => false;

    /// <summary><c>ZombifiedPiglin.populateDefaultEquipmentSlots</c>: a golden sword, or a golden spear one time in twenty.</summary>
    public override void PopulateDefaultEquipmentSlots(Minecraft.Schemas.RandomSource random, float specialMultiplier, bool hard) {
        SetEquipmentItem(Minecraft.Schemas.Entities.EquipmentSlot.MainHand,
            new Minecraft.Schemas.Items.ItemStack(random.NextInt(20) == 0 ? Item.GoldenSpear : Item.GoldenSword));
    }

    /// <summary>The game tick the anger ends on, or -1, vanilla's <c>anger_end_time</c>.</summary>
    public long PersistentAngerEndTime { get; set; } = -1;

    /// <summary>Whom it is angry at, vanilla's <c>angry_at</c>.</summary>
    public Guid? PersistentAngerTarget { get; set; }

    private int _playFirstAngerSoundIn;
    private int _ticksUntilNextAlert;
    private LivingEntity? _lastTarget;
    private bool _attackingSpeed;

    private long GameTime => (long)(World?.Server.CurrentTick ?? 0);

    /// <summary><c>NeutralMob.isAngry</c>.</summary>
    public bool IsAngry => PersistentAngerEndTime > 0 && PersistentAngerEndTime - GameTime > 0;

    /// <summary><c>NeutralMob.isAngryAt</c>, without universal anger.</summary>
    public bool IsAngryAt(LivingEntity entity) {
        return CanAttack(entity) && PersistentAngerTarget is { } target && target == entity.Uuid;
    }

    /// <summary><c>startPersistentAngerTimer</c>: twenty to thirty nine seconds from now.</summary>
    public void StartPersistentAngerTimer() {
        PersistentAngerEndTime = GameTime + RangeOfSeconds(20, 39);
    }

    /// <summary><c>NeutralMob.stopBeingAngry</c>.</summary>
    public void StopBeingAngry() {
        LastHurtByMob = null;
        PersistentAngerTarget = null;
        Target = null;
        PersistentAngerEndTime = -1;
    }

    /// <summary>
    /// <c>customServerAiStep</c>: the attacking speed while angry, the first anger sound, the anger
    /// bookkeeping, and the alert. Vanilla samples the sound delay and alert interval in <c>setTarget</c>
    /// when a target first appears; the target setter is not overridable here, so that is noticed here,
    /// after the goals that set it and on the same tick.
    /// </summary>
    protected override void CustomServerAiStep(World world) {
        if (_lastTarget == null && Target != null) {
            _playFirstAngerSoundIn = RangeOfSeconds(0, 1);
            _ticksUntilNextAlert = RangeOfSeconds(4, 6);
        }

        _lastTarget = Target;

        if (IsAngry) {
            if (!IsBaby && !_attackingSpeed) {
                AddAttributeModifier(Attribute.MovementSpeed, SpeedModifierAttacking);
                _attackingSpeed = true;
            }

            MaybePlayFirstAngerSound();
        }
        else if (_attackingSpeed) {
            RemoveAttributeModifier(Attribute.MovementSpeed, SpeedModifierAttackingId);
            _attackingSpeed = false;
        }

        UpdatePersistentAnger(world);
        if (Target != null) {
            MaybeAlertOthers(world);
        }

        base.CustomServerAiStep(world);
    }

    private void MaybePlayFirstAngerSound() {
        if (_playFirstAngerSoundIn > 0) {
            _playFirstAngerSoundIn--;
            if (_playFirstAngerSoundIn == 0) {
                SendToViewers(new ClientBoundSoundEffectPacket(SoundType.ZombifiedPiglinAngry, SoundCategory.Hostile,
                    Position, 2.0f, ((Random.NextFloat() - Random.NextFloat()) * 0.2f + 1.0f) * 1.8f, System.Random.Shared.NextInt64()));
            }
        }
    }

    private void MaybeAlertOthers(World world) {
        if (_ticksUntilNextAlert > 0) {
            _ticksUntilNextAlert--;
            return;
        }

        if (Target is { } target && Sensing.HasLineOfSight(target)) {
            AlertOthers(world, target);
        }

        _ticksUntilNextAlert = RangeOfSeconds(4, 6);
    }

    /// <summary>
    /// <c>alertOthers</c>: every other piglin in a box the follow range across and ten up and down, that has
    /// no target, takes this one's.
    /// </summary>
    private void AlertOthers(World world, LivingEntity target) {
        double within = GetAttributeValue(Attribute.FollowRange);
        Box area = new Box(Position.X, Position.Y, Position.Z, Position.X + 1, Position.Y + 1, Position.Z + 1)
            .Inflate(within, 10.0, within);
        foreach (Entity entity in world.Entities.GetEntitiesInBox(area)) {
            if (entity is ZombifiedPiglin other && other != this && other.Target == null) {
                other.Target = target;
            }
        }
    }

    /// <summary><c>NeutralMob.updatePersistentAnger(level, true)</c>.</summary>
    private void UpdatePersistentAnger(World world) {
        LivingEntity? previous = TargetUnchecked;
        if (previous != null && (previous.IsDead || previous.Health <= 0) && PersistentAngerTarget == previous.Uuid
            && previous is Mob) {
            StopBeingAngry();
            return;
        }

        LivingEntity? target = Target;
        if (target != null) {
            bool newTarget = PersistentAngerTarget != target.Uuid;
            if (newTarget) {
                PersistentAngerTarget = target.Uuid;
            }

            StartPersistentAngerTimer();
        }

        if (PersistentAngerTarget != null && !IsAngry && (target == null || !IsValidPlayerTarget(world, target))) {
            StopBeingAngry();
        }

        if (PersistentAngerTarget is { } angryAt && world.Players.Snapshot.FirstOrDefault(p => p.Uuid == angryAt) is { } player
            && (player.GameMode is GameMode.Creative or GameMode.Spectator || world.Difficulty == Minecraft.Data.GameTests.Difficulty.Peaceful)) {
            StopBeingAngry();
        }
    }

    private static bool IsValidPlayerTarget(World world, LivingEntity target) {
        return target is Player { GameMode: not (GameMode.Creative or GameMode.Spectator) }
               && world.Difficulty != Minecraft.Data.GameTests.Difficulty.Peaceful;
    }

    /// <summary><c>TimeUtil.rangeOfSeconds(a, b).sample</c>: a uniform whole number of ticks.</summary>
    private int RangeOfSeconds(int min, int max) {
        return Random.NextInt(max * 20 - min * 20 + 1) + min * 20;
    }
}
