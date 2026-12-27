using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Food;
using Minecraft.Data.Generated;

namespace ManagedServer.Features.Impl;

/// <summary>
/// What landing a melee hit costs the player who swung, the exhaustion at the end of
/// <c>Player.attack</c>. A hit that did not land (the target's invulnerable window, a cancelled hit, a
/// shield taking all of it) costs nothing.
/// <p/>
/// A melee hit is a <c>minecraft:player_attack</c> landed by the player it is credited to, which is
/// what any melee feature here deals. Vanilla's sweep deals the same damage type to each entity it
/// catches and charges only the swing, so a melee feature that adds a sweep must not leave its
/// secondary hits looking like this.
/// </summary>
public class AttackExhaustionFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityDamagedEvent>(e => {
            DamageSource source = e.Source;
            if (source.Attacker is Player attacker && ReferenceEquals(source.Direct, attacker)
                && source.Type.Identifier.Equals(DamageType.PlayerAttack.Identifier)) {
                attacker.CauseFoodExhaustion(FoodConstants.ExhaustionAttack);
            }
        });
    }
}
