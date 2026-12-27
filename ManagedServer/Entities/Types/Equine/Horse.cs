using ManagedServer.Entities.Types.Animals;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Equine;

/// <summary>
/// Vanilla's <c>Horse</c>: a coat and markings packed into one synched int, the coat in the low byte and
/// the markings in the next.
/// </summary>
public class Horse(IEntityType? type = null) : AbstractHorse(type ?? EntityType.Horse, new HorseMeta(PackedVariant: 0)) {
    public int PackedVariant {
        get => ((HorseMeta)Meta).PackedVariant ?? 0;
        set => Meta = (HorseMeta)Meta with { PackedVariant = value };
    }

    public int Coat => PackedVariant & 0xFF;
    public int Markings => (PackedVariant & 0xFF00) >> 8;

    public override bool CanMate(Animal partner) {
        return !ReferenceEquals(partner, this) && partner is Horse or Donkey && CanParent && ((AbstractHorse)partner).CanParent;
    }

    /// <summary>
    /// <c>Horse.getBreedOffspring</c>. <b>Divergence:</b> the foal's health, jump and speed are averaged from
    /// its parents with random noise upstream (<c>setOffspringAttributes</c>); without riding no horse breeds
    /// here, so that is left out and the foal keeps its type's defaults.
    /// </summary>
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        if (partner is Donkey) {
            return new Mule();
        }

        Horse other = (Horse)partner;
        int selectSkin = Random.NextInt(9);
        int coat = selectSkin < 4 ? Coat : selectSkin < 8 ? other.Coat : Random.NextInt(7);
        int selectMarking = Random.NextInt(5);
        int markings = selectMarking < 2 ? Markings : selectMarking < 4 ? other.Markings : Random.NextInt(5);
        return new Horse(Type) { PackedVariant = (coat & 0xFF) | ((markings << 8) & 0xFF00) };
    }
}
