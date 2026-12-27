using ManagedServer.Entities.Types.Animals;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// Vanilla's <c>AgeableWaterCreature</c>: a water animal that has babies, the squid and the dolphin. Its
/// air runs as a <see cref="WaterAnimal"/>'s does, through <c>WaterCreatureAirFeature</c>.
/// </summary>
public abstract class AgeableWaterCreature : AgeableMob, IWaterBreather {
    protected AgeableWaterCreature(IEntityType type, AgeableMobMeta? meta = null) : base(type, meta) {
        SetPathfindingMalus(PathType.Water, 0.0f);
    }

    public override int BaseExperienceReward() {
        return 1 + Random.NextInt(3);
    }
}
