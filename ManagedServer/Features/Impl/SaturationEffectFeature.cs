using ManagedServer.Entities;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using Minecraft.Data.Generated;

namespace ManagedServer.Features.Impl;

/// <summary>
/// The saturation effect, vanilla's <c>SaturationMobEffect</c>: a meal of one food per level, with a
/// saturation modifier of one, every tick it lasts. It is an instant effect upstream, but an instant
/// effect with a duration is applied on every tick of it. Ticked by <see cref="Basic.EffectsFeature"/>,
/// so without that it does nothing.
/// </summary>
public class SaturationEffectFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityEffectTickEvent>(e => {
            if (e.LivingEntity is not Player player
                || !e.Effect.Type.Identifier.Equals(PotionEffectType.Saturation.Identifier)) {
                return;
            }

            // InstantaneousMobEffect.shouldApplyEffectTickThisTick, which an infinite effect is asked
            // with the entity's age rather than its duration.
            int tickCount = e.Effect.Duration == EntityEffects.InfiniteDuration ? player.TickCount : e.Effect.Duration;
            if (tickCount >= 1) {
                player.FoodData.Eat(e.Effect.Amplifier + 1, 1.0f);
            }
        });
    }
}
