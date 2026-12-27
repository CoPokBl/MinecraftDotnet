using ManagedServer.Entities.Types.Water;
using ManagedServer.Events;

namespace ManagedServer.Features.Passive;

/// <summary>
/// The hurt half of <c>Squid.hurtServer</c> and <c>GlowSquid.hurtServer</c>: a squid hit by a mob squirts
/// ink, and a glow squid hit by anything goes dark for a hundred ticks.
/// </summary>
public class SquidInkFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityDamagedEvent>(e => {
            if (e.LivingEntity is not Squid squid) {
                return;
            }

            if (squid.LastHurtByMob != null) {
                squid.SpawnInk();
            }

            if (squid is GlowSquid glow) {
                glow.DarkTicksRemaining = 100;
            }
        });
    }
}
