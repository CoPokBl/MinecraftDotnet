using ManagedServer.Damage;
using ManagedServer.Projectiles;
using Minecraft.Data.Enchantments;
using Minecraft.Data.EnchantmentEffects.Types;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Physics;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>
/// Vanilla's <c>ThrownTrident</c>: an arrow that hits one entity for eight, enchantments aside, then turns
/// back off it, and keeps going through the water.
/// </summary>
/// <remarks>
/// Loyalty is always zero. Vanilla reads it from the <c>minecraft:trident_return_acceleration</c>
/// enchantment effect, which nothing parses, so a loyal trident stays where it lands like any other.
/// </remarks>
public class ThrownTrident : AbstractArrow {
    public ThrownTrident(ItemStack? tridentItem = null)
        : base(EntityType.Trident, new ThrownTridentMeta(Loyalty: 0, Foil: false), tridentItem) {
        if (tridentItem != null) {
            Meta = Meta with { Foil = tridentItem.GetOrDefault(DataComponent.Enchantments, []).Any() };
        }
    }

    public new ThrownTridentMeta Meta {
        get => (ThrownTridentMeta)base.Meta;
        set => base.Meta = value;
    }

    /// <summary>Whether it has hit something, after which it hits nothing else, vanilla's <c>dealtDamage</c>.</summary>
    public bool DealtDamage { get; set; }

    protected override ItemStack DefaultPickupItem => new(Item.Trident);

    protected override ISoundType DefaultHitGroundSound => SoundType.TridentHitGround;

    protected override float WaterInertia => 0.99f;

    protected override Minecraft.Data.DamageType.IDamageType DamageType => Minecraft.Data.Generated.DamageType.Trident;

    /// <summary>The trident itself is the weapon whose enchantments count, vanilla's <c>getWeaponItem</c>.</summary>
    private ItemStack Weapon => PickupItemStack;

    protected override void ProjectileTick(IProjectileLevel level) {
        if (InGroundTime > 4) {
            DealtDamage = true;
        }

        base.ProjectileTick(level);
    }

    /// <summary>
    /// <c>findHitEntities</c> through <c>findHitEntity</c>: the nearest entity alone, and nothing once it
    /// has dealt its damage.
    /// </summary>
    protected override List<EntityHitResult> FindHitEntities(IProjectileLevel level, Vec3<double> from, Vec3<double> to) {
        if (DealtDamage) {
            return [];
        }

        Box search = ProjectileUtil.BoxOf(this).ExpandTowards(Velocity).Inflate(1.0);
        EntityHitResult? hit = ProjectileUtil.GetEntityHitResult(level, this, from, to, search, CanHitEntity,
            ProjectileUtil.ComputeMargin(this));
        return hit != null ? [hit] : [];
    }

    protected override void OnHitEntity(IProjectileLevel level, EntityHitResult hit) {
        Entity entity = hit.Entity;
        float damage = 8.0f;
        DamageSource source = new(DamageType) {
            Attacker = Owner ?? this,
            Direct = this,
            Weapon = Weapon
        };

        if (World is { } world && entity is LivingEntity victim) {
            damage = EnchantmentHelper.ModifyFilteredValue(ConditionalValueEnchantmentEffect.Damage, Weapon,
                DamageContext(world, victim, source), damage, victim.Random);
        }

        DealtDamage = true;
        if (entity is LivingEntity living && living.Damage(source, damage)) {
            DealDefaultKnockback(living, source);
            DoPostHurtEffects(living);
        }

        PlaySound(SoundType.TridentHit, 1.0f, 1.0f);
        float rotation = 170.0f + Random.NextFloat() * 20.0f;
        Velocity = new Vec3<double>(Velocity.X * (-0.02 * 0.5), Velocity.Y * (-0.2 * 0.5), Velocity.Z * (-0.02 * 0.5));
        SetYRot(YRot + rotation);
        NeedsSync = true;
    }

    /// <summary>A trident that will come back is never despawned for lying there; with no Loyalty, it is.</summary>
    protected override void TickDespawn() {
        if (Pickup != PickupRule.Allowed || (Meta.Loyalty ?? 0) <= 0) {
            base.TickDespawn();
        }
    }
}
