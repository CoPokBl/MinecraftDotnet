using Minecraft.Data.Generated;

namespace Minecraft.Schemas.Entities.Meta.Types;

/// <param name="StrayConversion">Whether the skeleton is shaking on its way to becoming a stray.</param>
public record SkeletonMeta(bool? StrayConversion = null) : MobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (SkeletonMeta)base.LoadFields(container) with {
            StrayConversion = container.GetValue<bool>(EntityDataFields.Skeleton.StrayConversion.Index)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(EntityDataFields.Skeleton.StrayConversion.Index, MetaFieldType.Boolean, StrayConversion);
    }
}
