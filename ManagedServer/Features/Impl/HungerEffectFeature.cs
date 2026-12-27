using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Food;
using Minecraft.Data.Generated;

namespace ManagedServer.Features.Impl;

/// <summary>
/// The hunger effect, vanilla's <c>HungerMobEffect</c>: exhaustion every tick it lasts, more for each
/// level. Ticked by <see cref="Basic.EffectsFeature"/>, so without that it does nothing.
/// </summary>
public class HungerEffectFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityEffectTickEvent>(e => {
            if (e.LivingEntity is Player player && e.Effect.Type.Identifier.Equals(PotionEffectType.Hunger.Identifier)) {
                player.CauseFoodExhaustion(0.005f * (e.Effect.Amplifier + 1));
            }
        });
    }
}
