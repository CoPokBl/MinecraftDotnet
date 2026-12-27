using ManagedServer.Damage;
using Minecraft.Data.Generated;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// What <c>WaterAnimal</c> and <c>AgeableWaterCreature</c> both declare, <c>handleAirSupply</c>: out of
/// water the air runs down a tick at a time and, once it reaches minus twenty, it is set to zero and the
/// creature takes two drowning damage; in water it is full again. The dolphin breathes the other way and
/// overrides it.
/// </summary>
public interface IWaterBreather {
    public const int MaxAirSupply = 300;

    /// <summary><c>Entity.getAirSupply</c>, the entity data vanilla keeps it in.</summary>
    public static int AirSupplyOf(LivingEntity entity) => entity.Meta.AirTicks ?? MaxAirSupply;

    public static void SetAirSupply(LivingEntity entity, int value) {
        if (entity.Meta.AirTicks != value) {
            entity.Meta = entity.Meta with { AirTicks = value };
        }
    }

    /// <summary><c>handleAirSupply</c>, given the air the creature had at the start of the tick.</summary>
    public void HandleAirSupply(int preTickAirSupply) {
        LivingEntity self = (LivingEntity)this;
        if (self.IsAlive && !self.IsInWater) {
            SetAirSupply(self, preTickAirSupply - 1);
            if (AirSupplyOf(self) <= -20) {
                SetAirSupply(self, 0);
                self.Damage(new DamageSource(DamageType.Drown), 2.0f);
            }
        }
        else {
            SetAirSupply(self, MaxAirSupply);
        }
    }
}
