using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;

namespace ManagedServer.Entities.Types.Water;

/// <summary>Vanilla's <c>Cod</c>.</summary>
public class Cod(IEntityType? type = null) : AbstractSchoolingFish(type ?? EntityType.Cod) {
    protected override ISoundType FlopSound => SoundType.CodFlop;
}
