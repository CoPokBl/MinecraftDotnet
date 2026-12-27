using ManagedServer.Entities.Types.Animals;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Equine;

/// <summary>Vanilla's <c>Mule</c>.</summary>
public class Mule(IEntityType? type = null) : AbstractChestedHorse(type ?? EntityType.Mule, new ChestedHorseMeta(HasChest: false)) {
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) => new Mule(Type);
}
