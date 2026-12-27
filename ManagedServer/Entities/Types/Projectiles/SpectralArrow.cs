using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>Vanilla's <c>SpectralArrow</c>: whatever it hits glows for ten seconds.</summary>
public class SpectralArrow(ItemStack? pickupItemStack = null, ItemStack? firedFromWeapon = null)
    : AbstractArrow(EntityType.SpectralArrow, new AbstractArrowMeta(), pickupItemStack, firedFromWeapon) {
    /// <summary>How long the glow lasts, vanilla's <c>duration</c>, saved as <c>Duration</c>.</summary>
    public int Duration { get; set; } = 200;

    protected override ItemStack DefaultPickupItem => new(Item.SpectralArrow);

    protected override void DoPostHurtEffects(LivingEntity mob) {
        if (EffectImmunity.CanBeAffected(mob, PotionEffectType.Glowing)) {
            mob.Effects.Add(new PotionEffect(PotionEffectType.Glowing, 0, Duration, false, true, true));
        }
    }
}
