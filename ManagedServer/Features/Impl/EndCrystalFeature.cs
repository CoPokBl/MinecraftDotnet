using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using Minecraft.Data.Generated;

namespace ManagedServer.Features.Impl;

/// <summary>
/// A player's hit on an <see cref="EndCrystal"/>, which <c>Player.attack</c> turns into
/// <c>hurtServer</c> with a player attack. The crystal's answer is its own; this is only the hit reaching
/// it, since nothing else here deals melee damage to an entity that is not alive.
/// </summary>
public class EndCrystalFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerAttackEntityEvent>(e => {
            if (e.Target is not EndCrystal crystal || e.Player.GameMode == Minecraft.Schemas.GameMode.Spectator) {
                return;
            }

            crystal.Hurt(e.World, new DamageSource(DamageType.PlayerAttack) {
                Attacker = e.Player,
                Direct = e.Player,
                Weapon = e.Player.HeldItem
            });
        });
    }
}
