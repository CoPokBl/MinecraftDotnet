using Minecraft.Data.Generated;

namespace Minecraft.Schemas.Entities.Meta.Types;

public record BoggedMeta(bool? Sheared = null) : MobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (BoggedMeta)base.LoadFields(container) with {
            Sheared = container.GetValue<bool>(EntityDataFields.Bogged.Sheared.Index)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(EntityDataFields.Bogged.Sheared.Index, MetaFieldType.Boolean, Sheared);
    }
}
