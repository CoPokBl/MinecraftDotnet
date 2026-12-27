namespace ManagedServer.Entities.Types;

public partial class LivingEntity {
    /// <summary>
    /// <c>LivingEntity.getLastHurtMob</c>: what this entity last hit, for anything that is not a
    /// <see cref="Mob"/>, which keeps its own. Set by whatever lands a player's hit; a pet's
    /// <c>OwnerHurtTargetGoal</c> reads it.
    /// </summary>
    public LivingEntity? LastAttacked {
        get => this is Mob mob ? mob.LastHurtMob : field;
        set {
            if (this is Mob mob) {
                mob.LastHurtMob = value;
            }
            else {
                field = value;
            }

            LastAttackedTimestamp = TickCount;
        }
    }

    /// <summary><c>getLastHurtMobTimestamp</c>: the tick count at which <see cref="LastAttacked"/> was last set.</summary>
    public int LastAttackedTimestamp { get; private set; }
}
