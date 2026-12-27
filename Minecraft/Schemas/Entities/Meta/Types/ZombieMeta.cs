using Minecraft.Data.Generated;

namespace Minecraft.Schemas.Entities.Meta.Types;

/// <param name="SpecialType">Unused by every vanilla zombie, and still sent.</param>
/// <param name="DrownedConversion">Whether the zombie is shaking on its way to becoming a drowned.</param>
public record ZombieMeta(bool? Baby = null, int? SpecialType = null, bool? DrownedConversion = null) : MobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (ZombieMeta)base.LoadFields(container) with {
            Baby = container.GetValue<bool>(EntityDataFields.Zombie.Baby.Index),
            SpecialType = container.GetValue<int>(EntityDataFields.Zombie.SpecialType.Index),
            DrownedConversion = container.GetValue<bool>(EntityDataFields.Zombie.DrownedConversion.Index)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(EntityDataFields.Zombie.Baby.Index, MetaFieldType.Boolean, Baby)
            .WithField(EntityDataFields.Zombie.SpecialType.Index, MetaFieldType.VarInt, SpecialType)
            .WithField(EntityDataFields.Zombie.DrownedConversion.Index, MetaFieldType.Boolean, DrownedConversion);
    }
}
