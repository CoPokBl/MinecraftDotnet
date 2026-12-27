using Minecraft.Data.Generated;

namespace Minecraft.Schemas.Entities.Meta.Types;

/// <summary><c>Creeper</c>'s three fields: which way it is swelling, and the powered and ignited flags.</summary>
public record CreeperMeta(int? SwellDir = null, bool? Powered = null, bool? Ignited = null) : MobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (CreeperMeta)base.LoadFields(container) with {
            SwellDir = container.GetValue<int>(EntityDataFields.Creeper.SwellDir.Index),
            Powered = container.GetValue<bool>(EntityDataFields.Creeper.IsPowered.Index),
            Ignited = container.GetValue<bool>(EntityDataFields.Creeper.IsIgnited.Index)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(EntityDataFields.Creeper.SwellDir.Index, MetaFieldType.VarInt, SwellDir)
            .WithField(EntityDataFields.Creeper.IsPowered.Index, MetaFieldType.Boolean, Powered)
            .WithField(EntityDataFields.Creeper.IsIgnited.Index, MetaFieldType.Boolean, Ignited);
    }
}
