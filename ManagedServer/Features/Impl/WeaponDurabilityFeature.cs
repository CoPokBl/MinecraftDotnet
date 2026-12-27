using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Items;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Entities;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Landing a melee hit wears the weapon, <c>ItemStack.postHurtEnemy</c>: the <c>weapon</c> component's
/// <c>item_damage_per_attack</c>, one for a sword and two for a tool. An item without the component, a
/// stick or a block, takes nothing. Whatever deals the hit, this only reacts to it landing, so it composes
/// with any melee feature.
/// <p/>
/// A melee hit is one a player is credited with and dealt directly, as <see cref="AttackExhaustionFeature"/>
/// reads it, and only one that landed: vanilla's <c>itemAttackInteraction</c> runs on <c>wasHurt</c>,
/// which is when <see cref="EntityDamagedEvent"/> fires. Vanilla's sweep deals the same damage type to
/// every entity it catches and wears the sword once, so a melee feature that adds a sweep must not leave
/// its secondary hits looking like this.
/// </summary>
public class WeaponDurabilityFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityDamagedEvent>(e => {
            DamageSource source = e.Source;
            if (source.Attacker is not Player attacker || !ReferenceEquals(source.Direct, attacker)
                || !source.Type.Identifier.Equals(DamageType.PlayerAttack.Identifier)) {
                return;
            }

            if (attacker.HeldItem.GetOrNull(DataComponent.Weapon) is { } weapon) {
                attacker.HurtAndBreak(EquipmentSlot.MainHand, weapon.ItemDamagePerAttack);
            }
        });
    }
}
