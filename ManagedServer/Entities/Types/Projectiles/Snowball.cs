using ManagedServer.Damage;
using ManagedServer.Projectiles;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>
/// Vanilla's <c>Snowball</c>: a hit for nothing, three against a blaze, and a puff on whatever it hits.
/// A hit for nothing is still a hit: the target flashes and is knocked back.
/// </summary>
public class Snowball(ItemStack? item = null) : ThrowableItemProjectile(EntityType.Snowball, item) {
    protected override Minecraft.Data.Items.IItem DefaultItem => Minecraft.Data.Generated.Item.Snowball;

    protected override void OnHitEntity(IProjectileLevel level, EntityHitResult hit) {
        base.OnHitEntity(level, hit);
        if (hit.Entity is not LivingEntity living) {
            return;
        }

        int damage = living.Type.Identifier == EntityType.Blaze.Identifier ? 3 : 0;
        DamageSource source = new(DamageType.Thrown) { Attacker = Owner, Direct = this };
        if (living.Damage(source, damage)) {
            DealDefaultKnockback(living, source);
        }
    }

    protected override void OnHit(IProjectileLevel level, HitResult hit) {
        base.OnHit(level, hit);
        SendToViewers(new ClientBoundEntityEventPacket {
            EntityId = NetId,
            Status = ClientBoundEntityEventPacket.EntityEventType.SnowballPoof
        });
        Discard();
    }
}
