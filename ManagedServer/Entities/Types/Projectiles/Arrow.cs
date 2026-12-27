using ManagedServer.Projectiles;
using Minecraft.Data.Components.Types;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>
/// Vanilla's <c>Arrow</c>: an <see cref="AbstractArrow"/> whose pickup stack can carry potion contents,
/// which it applies to what it hits. A tipped arrow left in the ground for thirty seconds loses them.
/// </summary>
/// <remarks>
/// Two parts are short of vanilla. A named potion (<c>potion_contents.potion</c>) applies nothing, since
/// the effects each potion holds are code upstream and the generator does not emit them; the custom
/// effects a stray or a bogged adds are applied. And the particle colour is only a
/// <c>custom_color</c>: <c>PotionContents.getColor</c> mixes the effects' colours, which are not
/// generated either, so an arrow without one shows no particles.
/// </remarks>
public class Arrow : AbstractArrow {
    public const int ExposedPotionDecayTime = 600;

    public Arrow(IEntityType? type = null, ItemStack? pickupItemStack = null, ItemStack? firedFromWeapon = null)
        : base(type ?? EntityType.Arrow, new ArrowMeta(Color: -1), pickupItemStack, firedFromWeapon) {
        UpdateColor();
    }

    public new ArrowMeta Meta {
        get => (ArrowMeta)base.Meta;
        set => base.Meta = value;
    }

    protected override ItemStack DefaultPickupItem => new(Item.Arrow);

    private PotionContentsComponent.Data? PotionContents => PickupItemStack.GetOrNull(DataComponent.PotionContents);

    private float PotionDurationScale => PickupItemStack.GetOrDefault(DataComponent.PotionDurationScale, 1.0f);

    /// <summary><c>addEffect</c>: one more custom effect on the pickup stack.</summary>
    public void AddEffect(PotionEffect effect) {
        PotionContentsComponent.Data contents = PotionContents ?? new PotionContentsComponent.Data();
        PickupItemStack = PickupItemStack.With(DataComponent.PotionContents,
            contents with { CustomEffects = [..contents.CustomEffects, effect] });
        UpdateColor();
    }

    private void UpdateColor() {
        int colour = PotionContents is { CustomColor: { } custom } ? custom : -1;
        if (Meta.Color != colour) {
            Meta = Meta with { Color = colour };
        }
    }

    /// <summary>
    /// <c>Arrow.tick</c>'s server half: thirty seconds in the ground and the potion is gone, the client
    /// told to puff its particles one last time.
    /// </summary>
    protected override void InGroundTick(IProjectileLevel level) {
        if (InGroundTime != 0 && PotionContents != null && InGroundTime >= ExposedPotionDecayTime) {
            SendToViewers(new ClientBoundEntityEventPacket {
                EntityId = NetId,
                Status = ClientBoundEntityEventPacket.EntityEventType.ArrowTippedParticles
            });
            PickupItemStack = new ItemStack(Item.Arrow);
            UpdateColor();
        }
    }

    /// <summary>
    /// <c>doPostHurtEffects</c>: every effect the stack carries, each duration scaled and floored but never
    /// below a tick, through <c>addEffect</c>'s refusal of what the target is immune to.
    /// </summary>
    protected override void DoPostHurtEffects(LivingEntity mob) {
        if (PotionContents is not { } contents) {
            return;
        }

        float scale = PotionDurationScale;
        foreach (PotionEffect effect in contents.CustomEffects) {
            if (!EffectImmunity.CanBeAffected(mob, effect.Type)) {
                continue;
            }

            int duration = effect.Duration == -1 ? -1 : Math.Max(Mth.Floor(effect.Duration * scale), 1);
            mob.Effects.Add(effect with { Duration = duration });
        }
    }
}
