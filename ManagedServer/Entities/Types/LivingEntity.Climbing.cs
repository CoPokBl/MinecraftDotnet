using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types;

public partial class LivingEntity {
    /// <summary>
    /// <c>LivingEntity.onClimbable</c>: a block in <c>minecraft:climbable</c> at the entity's block
    /// position, or an open trapdoor over a ladder facing the same way. A spider overrides it with its
    /// climbing flag. The travel step reads it twice a tick, before and after the move.
    /// </summary>
    public virtual bool OnClimbable(World world) {
        if (this is Player { GameMode: GameMode.Spectator }) {
            return false;
        }

        MinecraftRegistry registry = world.Server.Registry;
        Vec3<int> pos = Position.ToBlockPos();
        IBlock block = world.GetBlockOr(pos, Block.Air);

        if (((Meta.Status ?? EntityStatus.None) & EntityStatus.ElytraFlying) != 0
            && registry.Blocks.Tags.Contains(registry, MonsterTags.CanGlideThrough, block.Identifier)) {
            return false;
        }

        if (registry.Blocks.Tags.Contains(registry, MonsterTags.Climbable, block.Identifier)) {
            return true;
        }

        return BlockClasses.Is(block.Identifier, BlockClass.TrapDoorBlock)
               && block is IOpenable { Open: true } and IHorizontalFacing trapdoor
               && world.GetBlockOr(new Vec3<int>(pos.X, pos.Y - 1, pos.Z), Block.Air) is LadderBlock ladder
               && ladder.Facing == trapdoor.Facing;
    }

    /// <summary>
    /// <c>LivingEntity.canBeAffected</c>, which <see cref="EntityEffects.Add(PotionEffect)"/> asks before
    /// anything else: infested, oozing and, for the undead, poison and regeneration are refused by type
    /// tag. A spider refuses poison on top.
    /// </summary>
    public virtual bool CanBeAffected(PotionEffect effect) {
        if (World is not { } world) {
            return true;
        }

        MinecraftRegistry registry = world.Server.Registry;
        Identifier type = Type.Identifier;

        if (registry.EntityTypes.Tags.Contains(registry, MonsterTags.ImmuneToInfested, type)) {
            return !effect.Type.Identifier.Equals(PotionEffectType.Infested.Identifier);
        }

        if (registry.EntityTypes.Tags.Contains(registry, MonsterTags.ImmuneToOozing, type)) {
            return !effect.Type.Identifier.Equals(PotionEffectType.Oozing.Identifier);
        }

        return !registry.EntityTypes.Tags.Contains(registry, MonsterTags.IgnoresPoisonAndRegen, type)
               || (!effect.Type.Identifier.Equals(PotionEffectType.Regeneration.Identifier)
                   && !effect.Type.Identifier.Equals(PotionEffectType.Poison.Identifier));
    }

    /// <summary>
    /// <c>LivingEntity.isSensitiveToWater</c>: whether standing in water hurts, which
    /// <c>WaterSensitivityFeature</c> acts on. False unless a class says otherwise.
    /// </summary>
    public virtual bool IsSensitiveToWater => false;
}
