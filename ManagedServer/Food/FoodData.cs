using Minecraft.Data.Components.Types;
using Minecraft.Data.GameTests;
using Minecraft.Schemas;

namespace ManagedServer.Food;

/// <summary>
/// A player's hunger, vanilla's <c>FoodData</c>: the food level the bar shows, the saturation hidden
/// behind it, the exhaustion that wears saturation and then food away, and the timer regeneration and
/// starvation share.
/// <p/>
/// Holding it does nothing. <see cref="Features.Impl.HungerFeature"/> is what ticks it, and every source
/// of exhaustion is a feature of its own, so without them the bar stays where it is set.
/// <p/>
/// The arithmetic is float throughout and kept in vanilla's order, and <see cref="Tick"/> keeps its if
/// chain: the four branches share <see cref="TickTimer"/>, which is why turning regeneration off makes
/// a starving player's timer count where a regenerating one's would have.
/// </summary>
public sealed class FoodData {
    public int FoodLevel { get; set; } = FoodConstants.MaxFood;
    public float SaturationLevel { get; set; } = FoodConstants.StartSaturation;
    public float ExhaustionLevel { get; set; }
    public int TickTimer { get; set; }

    /// <summary>
    /// What <see cref="Tick"/> needs from the player it belongs to, which is vanilla's
    /// <c>ServerPlayer</c> as <c>FoodData.tick</c> uses it.
    /// </summary>
    public interface IOwner {
        float Health { get; }

        /// <summary><c>Player.isHurt</c>: alive and below full health.</summary>
        bool IsHurt { get; }

        /// <summary><c>LivingEntity.heal</c>, which does nothing to an entity at zero health.</summary>
        void Heal(float amount);

        /// <summary><c>hurtServer(level, damageSources().starve(), 1.0F)</c>.</summary>
        void Starve();
    }

    /// <summary><c>FoodData.add</c>. The saturation is capped by the food level after it has moved.</summary>
    private void Add(int food, float saturation) {
        FoodLevel = Mth.Clamp(food + FoodLevel, 0, FoodConstants.MaxFood);
        SaturationLevel = Mth.Clamp(saturation + SaturationLevel, 0.0f, FoodLevel);
    }

    /// <summary><c>FoodData.eat(int, float)</c>, with a saturation modifier rather than an amount.</summary>
    public void Eat(int food, float saturationModifier) {
        Add(food, FoodConstants.SaturationByModifier(food, saturationModifier));
    }

    /// <summary>
    /// <c>FoodData.eat(FoodProperties)</c>. The component's saturation is already the amount, not the
    /// modifier it was built from.
    /// </summary>
    public void Eat(FoodComponent.Info food) {
        Add(food.Nutrition, food.Saturation);
    }

    public void AddExhaustion(float amount) {
        ExhaustionLevel = Math.Min(ExhaustionLevel + amount, FoodConstants.MaxExhaustion);
    }

    /// <summary>
    /// <c>FoodData.hasEnoughFood</c>, the client's test for whether it may start sprinting. The server
    /// never asks it.
    /// </summary>
    public bool HasEnoughFood => FoodLevel > (float)FoodConstants.SprintLevel;

    public bool NeedsFood => FoodLevel < FoodConstants.MaxFood;

    /// <summary>
    /// <c>FoodData.tick</c>. <paramref name="naturalRegeneration"/> is the
    /// <c>natural_health_regeneration</c> game rule.
    /// </summary>
    public void Tick(IOwner owner, Difficulty difficulty, bool naturalRegeneration) {
        if (ExhaustionLevel > FoodConstants.ExhaustionDrop) {
            ExhaustionLevel -= FoodConstants.ExhaustionDrop;
            if (SaturationLevel > 0.0f) {
                SaturationLevel = Math.Max(SaturationLevel - 1.0f, 0.0f);
            }
            else if (difficulty != Difficulty.Peaceful) {
                FoodLevel = Math.Max(FoodLevel - 1, 0);
            }
        }

        if (naturalRegeneration && SaturationLevel > 0.0f && owner.IsHurt && FoodLevel >= FoodConstants.MaxFood) {
            TickTimer++;
            if (TickTimer >= FoodConstants.HealthTickCountSaturated) {
                float saturationSpent = Math.Min(SaturationLevel, FoodConstants.ExhaustionHeal);
                owner.Heal(saturationSpent / FoodConstants.ExhaustionHeal);
                AddExhaustion(saturationSpent);
                TickTimer = 0;
            }
        }
        else if (naturalRegeneration && FoodLevel >= FoodConstants.HealLevel && owner.IsHurt) {
            TickTimer++;
            if (TickTimer >= FoodConstants.HealthTickCount) {
                owner.Heal(1.0f);
                AddExhaustion(FoodConstants.ExhaustionHeal);
                TickTimer = 0;
            }
        }
        else if (FoodLevel <= FoodConstants.StarveLevel) {
            TickTimer++;
            if (TickTimer >= FoodConstants.HealthTickCount) {
                if (owner.Health > 10.0f || difficulty == Difficulty.Hard
                                         || owner.Health > 1.0f && difficulty == Difficulty.Normal) {
                    owner.Starve();
                }

                TickTimer = 0;
            }
        }
        else {
            TickTimer = 0;
        }
    }

    /// <summary>Back to a new player's, which is what vanilla's respawn amounts to.</summary>
    public void Reset() {
        FoodLevel = FoodConstants.MaxFood;
        SaturationLevel = FoodConstants.StartSaturation;
        ExhaustionLevel = 0.0f;
        TickTimer = 0;
    }
}
