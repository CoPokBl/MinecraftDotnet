using Minecraft.Data.Generated;

namespace Minecraft.Schemas.Entities.Meta.Types;

/// <param name="Loyalty">The Loyalty level, which the client reads to draw the returning trail.</param>
/// <param name="Foil">Whether the trident was enchanted, which is the glint.</param>
public record ThrownTridentMeta(sbyte? Loyalty = null, bool? Foil = null) : AbstractArrowMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (ThrownTridentMeta)base.LoadFields(container) with {
            Loyalty = container.GetValue<sbyte>(EntityDataFields.ThrownTrident.IdLoyalty.Index),
            Foil = container.GetValue<bool>(EntityDataFields.ThrownTrident.IdFoil.Index)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(EntityDataFields.ThrownTrident.IdLoyalty.Index, MetaFieldType.Byte, Loyalty)
            .WithField(EntityDataFields.ThrownTrident.IdFoil.Index, MetaFieldType.Boolean, Foil);
    }
}
