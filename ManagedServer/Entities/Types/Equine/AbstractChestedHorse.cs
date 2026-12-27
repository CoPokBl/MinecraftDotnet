using Minecraft.Data.Entities;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Equine;

/// <summary>Vanilla's <c>AbstractChestedHorse</c>: the chest flag, synched and saved. No inventory is modelled.</summary>
public abstract class AbstractChestedHorse(IEntityType type, ChestedHorseMeta meta) : AbstractHorse(type, meta) {
    public bool HasChest {
        get => ((ChestedHorseMeta)Meta).HasChest ?? false;
        set => Meta = (ChestedHorseMeta)Meta with { HasChest = value };
    }
}
