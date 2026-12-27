using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Food;
using Minecraft.Data.DamageType;
using Minecraft.Registry.SubRegistries;

namespace ManagedServer.Features.Impl;

/// <summary>
/// What being hurt costs a player, the exhaustion in <c>Player.actuallyHurt</c>: the damage type's own
/// <c>exhaustion</c>, charged for any hit that got through absorption, whatever it came to. A hit
/// armour or absorption soaked entirely costs nothing.
/// <p/>
/// The figure is read from the server's registry by the type's name, so a datapack that changes a
/// damage type's exhaustion is honoured whichever copy of the type the hit was dealt with.
/// </summary>
public class DamageExhaustionFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityDamagedEvent>(e => {
            if (e.LivingEntity is not Player player || e.Amount == 0.0f) {
                return;
            }

            DamageTypeRegistry types = player.Server.Registry.DamageTypes;
            IDamageType type = types.Contains(e.Source.Type.Identifier) ? types[e.Source.Type.Identifier] : e.Source.Type;
            player.CauseFoodExhaustion(type.Exhaustion);
        });
    }
}
