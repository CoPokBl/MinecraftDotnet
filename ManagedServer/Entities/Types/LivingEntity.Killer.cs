using ManagedServer.Damage;
using ManagedServer.Worlds;

namespace ManagedServer.Entities.Types;

public partial class LivingEntity {
    /// <summary><c>resolvePlayerResponsibleForDamage</c>'s memory: five seconds.</summary>
    public const int PlayerKillMemoryTicks = 100;

    /// <summary>
    /// Who last hurt this entity among players, vanilla's <c>getLastHurtByPlayer</c>. It is what makes a
    /// death count as a player kill for loot and experience, and it outlives the hit by
    /// <see cref="LastHurtByPlayerMemoryTime"/>, so a mob knocked off a cliff still pays out. Read through
    /// the same world check <see cref="LastHurtByMob"/> uses.
    /// </summary>
    public Player? LastHurtByPlayer {
        get => field?.World == World ? field : null;
        set;
    }

    /// <summary>
    /// Ticks left before <see cref="LastHurtByPlayer"/> is forgotten, vanilla's
    /// <c>lastHurtByPlayerMemoryTime</c>. A death while it is above zero is a player kill.
    /// </summary>
    public int LastHurtByPlayerMemoryTime { get; set; }

    /// <summary>
    /// The last hit that landed, vanilla's <c>lastDamageSource</c>. Read it through
    /// <see cref="GetLastDamageSource"/>, which forgets it after two seconds as vanilla's getter does.
    /// </summary>
    public DamageSource? LastDamageSource { get; private set; }

    private ulong _lastDamageStamp;

    /// <summary><c>getLastDamageSource</c>: the last hit if it was no more than <paramref name="timeout"/> ticks ago.</summary>
    public DamageSource? GetLastDamageSource(int timeout = 40) {
        if (World is not { } world || LastDamageSource == null) {
            return null;
        }

        return world.Server.CurrentTick - _lastDamageStamp > (ulong)timeout ? null : LastDamageSource;
    }

    /// <summary>
    /// <c>resolvePlayerResponsibleForDamage</c>. A tamed wolf hands its owner the credit upstream; there
    /// are no tamed wolves here, so that branch is left out.
    /// </summary>
    private void ResolvePlayerResponsibleForDamage(DamageSource source) {
        if (source.Attacker is Player player) {
            LastHurtByPlayer = player;
            LastHurtByPlayerMemoryTime = PlayerKillMemoryTicks;
        }
    }

    /// <summary>The countdown in <c>LivingEntity.baseTick</c>.</summary>
    private void TickLastHurtByPlayer() {
        if (LastHurtByPlayerMemoryTime > 0) {
            LastHurtByPlayerMemoryTime--;
        }
        else {
            LastHurtByPlayer = null;
        }
    }

    private void RecordDamageSource(World world, DamageSource source) {
        LastDamageSource = source;
        _lastDamageStamp = world.Server.CurrentTick;
    }

    /// <summary>
    /// <c>getBaseExperienceReward</c>: what a death pays a player before enchantments, drawn from this
    /// entity's random. Zero, as <c>LivingEntity</c>'s is. <b>Only <c>Animal</c>'s override is ported</b>:
    /// <c>Mob</c>'s reads an <c>xpReward</c> each class sets as a constructor literal (five for a
    /// <c>Monster</c>), which nothing here has a table of, so a zombie pays nothing yet.
    /// </summary>
    public virtual int BaseExperienceReward() {
        return 0;
    }

    /// <summary>
    /// Where vanilla's <c>actuallyHurt</c> starts, for a subclass that reacts to a hit getting past the
    /// invulnerable window before any reduction: <c>Animal</c> forgets it was in love.
    /// </summary>
    protected virtual void ActuallyHurt(World world, DamageSource source) { }
}
