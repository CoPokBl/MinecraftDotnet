using ManagedServer.Entities.Types.Animals;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Equine;

/// <summary>Vanilla's <c>Donkey</c>: breeds a donkey, or a mule with a horse.</summary>
public class Donkey(IEntityType? type = null) : AbstractChestedHorse(type ?? EntityType.Donkey, new ChestedHorseMeta(HasChest: false)) {
    public override bool CanMate(Animal partner) {
        return !ReferenceEquals(partner, this) && partner is Donkey or Horse && CanParent && ((AbstractHorse)partner).CanParent;
    }

    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        return partner is Horse ? new Mule() : new Donkey(Type);
    }
}
