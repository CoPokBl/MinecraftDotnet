using Minecraft.Data.Blocks;

namespace Minecraft.Schemas.Entities.Meta.Types;

/// <summary><c>Spider.DATA_FLAGS_ID</c>: bit one is the climbing flag the client animates.</summary>
public record SpiderMeta(sbyte? SpiderFlags = null) : MobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (SpiderMeta)base.LoadFields(container) with {
            SpiderFlags = container.GetValue<sbyte>(16)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(16, MetaFieldType.Byte, SpiderFlags);
    }
}

/// <summary>
/// <c>Enderman</c>'s three fields: the carried state, the open mouth (<c>DATA_CREEPY</c>) and whether a
/// player has stared it into aggression, which is what gates the client's stare sound.
/// </summary>
public record EndermanMeta(Optional<IBlock>? CarriedBlock = null, bool? Creepy = null, bool? StaredAt = null)
    : MobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (EndermanMeta)base.LoadFields(container) with {
            CarriedBlock = container.GetValue<Optional<IBlock>>(16),
            Creepy = container.GetValue<bool>(17),
            StaredAt = container.GetValue<bool>(18)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(16, MetaFieldType.OptionalBlockState, CarriedBlock)
            .WithField(17, MetaFieldType.Boolean, Creepy)
            .WithField(18, MetaFieldType.Boolean, StaredAt);
    }
}

/// <summary>
/// <c>AbstractCubeMob.ID_SIZE</c>. A cube mob is an <c>AgeableMob</c> in 26.3, so the size comes after
/// the baby and age lock fields.
/// </summary>
public record CubeMobMeta(int? Size = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (CubeMobMeta)base.LoadFields(container) with {
            Size = container.GetValue<int>(18)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.VarInt, Size);
    }
}
