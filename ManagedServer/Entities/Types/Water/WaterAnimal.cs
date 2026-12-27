using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// Vanilla's <c>WaterAnimal</c>: free to path through water, and drowning in air through
/// <c>WaterCreatureAirFeature</c>.
/// </summary>
public abstract class WaterAnimal : Mob, IWaterBreather {
    protected WaterAnimal(IEntityType type, MobMeta? meta = null) : base(type, meta) {
        SetPathfindingMalus(PathType.Water, 0.0f);
    }

    /// <summary><c>WaterAnimal.getBaseExperienceReward</c>.</summary>
    public override int BaseExperienceReward() {
        return 1 + Random.NextInt(3);
    }
}
