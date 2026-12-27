using Minecraft.Data.Generated;

namespace Minecraft.Schemas.Entities.Meta.Types;

/// <param name="Color">The potion colour the client draws particles in, -1 for none.</param>
public record ArrowMeta(int? Color = null) : AbstractArrowMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (ArrowMeta)base.LoadFields(container) with {
            Color = container.GetValue<int>(EntityDataFields.Arrow.IdEffectColor.Index)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(EntityDataFields.Arrow.IdEffectColor.Index, MetaFieldType.VarInt, Color);
    }
}
