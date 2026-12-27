using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Goals.Target;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// Vanilla's <c>PolarBear</c>: neutral, angry at whoever hurt it, hostile to players near its cubs, and
/// standing up to swipe. Nothing feeds it into love.
/// </summary>
public class PolarBear : Animal {
    private int _warningSoundTicks;
    private long _angerEndTime = NeutralMobAnger.NoAngerEndTime;

    public PolarBear(IEntityType? type = null) : base(type ?? EntityType.PolarBear, new PolarBearMeta(Standing: false)) {
        Anger = new NeutralMobAnger(this, () => _angerEndTime, t => _angerEndTime = t);
    }

    public NeutralMobAnger Anger { get; }

    public bool Standing {
        get => ((PolarBearMeta)Meta).Standing ?? false;
        set {
            if (value != Standing) {
                Meta = (PolarBearMeta)Meta with { Standing = value };
            }
        }
    }

    public override bool IsFood(ItemStack stack) => false;

    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) => new PolarBear(Type);

    /// <summary><c>playWarningSound</c>: once a second at most.</summary>
    public void PlayWarningSound() {
        if (_warningSoundTicks <= 0) {
            PlaySound(SoundType.PolarBearWarning, 1.0f, VoicePitch());
            _warningSoundTicks = 40;
        }
    }

    /// <summary>The server half of <c>PolarBear.tick</c>: the warning cooldown and the anger.</summary>
    public override void TickTail(World world) {
        base.TickTail(world);
        if (_warningSoundTicks > 0) {
            _warningSoundTicks--;
        }

        Anger.Update(true);
    }

    /// <summary><c>PolarBear.PolarBearMeleeAttackGoal</c>: rear up as the swipe comes due, drop to land it.</summary>
    public class PolarBearMeleeAttackGoal(PolarBear bear) : MeleeAttackGoal(bear, 1.25, true) {
        protected override void CheckAndPerformAttack(LivingEntity target) {
            if (CanPerformAttack(target)) {
                ResetAttackCooldown();
                bear.DoHurtTarget(bear.World!, target);
                bear.Standing = false;
                return;
            }

            double dx = bear.Position.X - target.Position.X, dy = bear.Position.Y - target.Position.Y, dz = bear.Position.Z - target.Position.Z;
            double reach = target.BbWidth + 3.0f;
            if (dx * dx + dy * dy + dz * dz < reach * reach) {
                if (IsTimeToAttack) {
                    bear.Standing = false;
                    ResetAttackCooldown();
                }

                if (TicksUntilNextAttack <= 10) {
                    bear.Standing = true;
                    bear.PlayWarningSound();
                }
            }
            else {
                ResetAttackCooldown();
                bear.Standing = false;
            }
        }

        public override void Stop() {
            bear.Standing = false;
            base.Stop();
        }
    }

    /// <summary><c>PolarBear.PolarBearHurtByTargetGoal</c>: a hurt cub calls the adults and does not fight.</summary>
    public class PolarBearHurtByTargetGoal(PolarBear bear) : HurtByTargetGoal(bear) {
        public override void Start() {
            base.Start();
            if (bear.IsBaby) {
                AlertOthers();
                Stop();
            }
        }

        protected override void AlertOther(Mob other, LivingEntity hurtBy) {
            if (other is PolarBear { IsBaby: false }) {
                base.AlertOther(other, hurtBy);
            }
        }
    }

    /// <summary>
    /// <c>PolarBear.PolarBearAttackPlayersGoal</c>: an adult with a cub within eight goes for a player, at
    /// half its follow range.
    /// </summary>
    public class PolarBearAttackPlayersGoal(PolarBear bear) : NearestAttackableTargetGoal(bear, e => e is Player, true, true, 20) {
        public override bool CanUse() {
            if (bear.IsBaby || !base.CanUse() || bear.Manager == null) {
                return false;
            }

            Box box = new Box(bear.BoundingBox).Translate(bear.Position).Inflate(8.0, 4.0, 8.0);
            return bear.Manager.GetEntitiesInBox(box).Any(e => e is PolarBear { IsBaby: true });
        }

        protected override double FollowDistance => base.FollowDistance * 0.5;
    }
}
