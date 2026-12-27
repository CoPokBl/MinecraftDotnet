namespace Minecraft.Schemas.Entities.Meta.Types;

/// <summary>
/// <c>AgeableMob</c>'s two fields. The baby flag is all the client is told about age: it reads
/// <c>getAge</c> as -1 or 1 off it, and scales the model and box from that.
/// </summary>
public record AgeableMobMeta(bool? Baby = null, bool? AgeLocked = null) : MobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (AgeableMobMeta)base.LoadFields(container) with {
            Baby = container.GetValue<bool>(16),
            AgeLocked = container.GetValue<bool>(17)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(16, MetaFieldType.Boolean, Baby)
            .WithField(17, MetaFieldType.Boolean, AgeLocked);
    }
}

/// <summary>
/// <c>Sheep.DATA_WOOL_ID</c>: the colour in the low four bits and the sheared flag in bit 16, one byte.
/// </summary>
public record SheepMeta(sbyte? Wool = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (SheepMeta)base.LoadFields(container) with {
            Wool = container.GetValue<sbyte>(18)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.Byte, Wool);
    }
}
