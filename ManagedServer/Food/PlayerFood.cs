using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Food;

/// <summary>The parts of vanilla's <c>Player</c> that hunger asks about.</summary>
public static class PlayerFood {
    /// <summary>
    /// <c>Player.causeFoodExhaustion</c>. Every exhaustion source goes through this rather than
    /// <see cref="FoodData.AddExhaustion"/>, since a creative or spectating player is spared it here.
    /// </summary>
    public static void CauseFoodExhaustion(this Player player, float amount) {
        if (!player.IsInvulnerable()) {
            player.FoodData.AddExhaustion(amount);
        }
    }

    /// <summary>
    /// <c>abilities.invulnerable</c>, which <c>GameType.updatePlayerAbilities</c> sets for creative and
    /// spectator and nothing else does.
    /// </summary>
    public static bool IsInvulnerable(this Player player) {
        return player.GameMode is GameMode.Creative or GameMode.Spectator;
    }

    /// <summary><c>Player.isHurt</c>.</summary>
    public static bool IsHurt(this LivingEntity entity) {
        return entity.Health > 0.0f && entity.Health < MaxHealth(entity);
    }

    /// <summary><c>Player.canEat</c>.</summary>
    public static bool CanEat(this Player player, bool canAlwaysEat) {
        return player.IsInvulnerable() || canAlwaysEat || player.FoodData.NeedsFood;
    }

    /// <summary>
    /// <c>LivingEntity.heal</c>, which leaves an entity at zero health alone. <see cref="LivingEntity.Heal"/>
    /// does not, because a respawn uses it to bring a dead player back.
    /// </summary>
    public static void HealIfAlive(this LivingEntity entity, float amount) {
        if (entity.Health > 0.0f) {
            entity.Health = Mth.Clamp(entity.Health + amount, 0.0f, MaxHealth(entity));
        }
    }

    /// <summary><c>LivingEntity.getMaxHealth</c>, narrowed before it is compared as upstream does.</summary>
    private static float MaxHealth(LivingEntity entity) {
        return (float)entity.GetAttributeValue(Attribute.MaxHealth);
    }

    /// <summary>A player as <see cref="FoodData.Tick"/> sees it.</summary>
    public readonly struct Owner(Player player) : FoodData.IOwner {
        public float Health => player.Health;
        public bool IsHurt => player.IsHurt();
        public void Heal(float amount) => player.HealIfAlive(amount);
        public void Starve() => player.Damage(new DamageSource(DamageType.Starve), 1.0f);
    }
}
