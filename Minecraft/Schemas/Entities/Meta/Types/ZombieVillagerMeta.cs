using Minecraft.Data.Generated;

namespace Minecraft.Schemas.Entities.Meta.Types;

/// <param name="Converting">Whether the zombie villager is being cured, which the client shakes it for.</param>
public record ZombieVillagerMeta(bool? Converting = null) : ZombieMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (ZombieVillagerMeta)base.LoadFields(container) with {
            Converting = container.GetValue<bool>(EntityDataFields.ZombieVillager.Converting.Index)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(EntityDataFields.ZombieVillager.Converting.Index, MetaFieldType.Boolean, Converting);
    }
}
