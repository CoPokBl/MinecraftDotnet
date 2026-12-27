using ManagedServer.Damage;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Projectiles;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>
/// Vanilla's <c>ThrownEgg</c>: a hit for nothing, and one in eight hatches a chick where it broke, one in
/// thirty two of those four. The chicks take the egg's variant.
/// </summary>
/// <remarks>
/// <c>fudgePositionAfterSizeChange</c>, which nudges a chick that does not fit out of the wall and gives
/// up on the rest if it cannot, is not ported: every chick is placed where the egg broke.
/// </remarks>
public class ThrownEgg(ItemStack? item = null) : ThrowableItemProjectile(EntityType.Egg, item) {
    protected override Minecraft.Data.Items.IItem DefaultItem => Minecraft.Data.Generated.Item.Egg;

    protected override void OnHitEntity(IProjectileLevel level, EntityHitResult hit) {
        base.OnHitEntity(level, hit);
        if (hit.Entity is LivingEntity living) {
            DamageSource source = new(DamageType.Thrown) { Attacker = Owner, Direct = this };
            if (living.Damage(source, 0.0f)) {
                DealDefaultKnockback(living, source);
            }
        }
    }

    protected override void OnHit(IProjectileLevel level, HitResult hit) {
        base.OnHit(level, hit);
        if (World is { } world && Random.NextInt(8) == 0) {
            int count = 1;
            if (Random.NextInt(32) == 0) {
                count = 4;
            }

            for (int i = 0; i < count; i++) {
                if (Mobs.Create(EntityType.Chicken) is not Chicken chicken) {
                    break;
                }

                chicken.Age = AgeableMob.BabyStartAge;
                chicken.Health = (float)chicken.GetAttributeValue(Minecraft.Data.Generated.Attribute.MaxHealth);
                chicken.Position = Position;
                chicken.Yaw = Angle.FromDegrees(YRot);
                chicken.HeadYaw = chicken.Yaw;
                if (Item.GetOrNull(DataComponent.ChickenVariant) is { } variant) {
                    chicken.Variant = variant;
                }

                world.Spawn(chicken);
            }
        }

        SendToViewers(new ClientBoundEntityEventPacket {
            EntityId = NetId,
            Status = ClientBoundEntityEventPacket.EntityEventType.EggCrack
        });
        Discard();
    }
}
