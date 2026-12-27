using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using Minecraft.Data.Generated;
using Minecraft.Data.PotionEffectTypes;
using Minecraft.Registry;

namespace ManagedServer.Entities;

/// <summary>
/// <c>LivingEntity.canBeAffected</c> with its overrides: what an effect from a hit or an arrow is
/// refused by. <see cref="EntityEffects.Add(Minecraft.Schemas.PotionEffect)"/> asks nothing, so whatever
/// grants an effect the way <c>addEffect</c> does asks this first.
/// </summary>
public static class EffectImmunity {
    public static bool CanBeAffected(LivingEntity entity, IPotionEffectType effect) {
        if (entity is WitherSkeleton && effect.Identifier == PotionEffectType.Wither.Identifier) {
            return false;
        }

        if (entity is Parched && effect.Identifier == PotionEffectType.Weakness.Identifier) {
            return false;
        }

        MinecraftRegistry registry = entity.Server.Registry;
        if (InTag(registry, entity, MonsterTags.ImmuneToInfested)) {
            return effect.Identifier != PotionEffectType.Infested.Identifier;
        }

        if (InTag(registry, entity, MonsterTags.ImmuneToOozing)) {
            return effect.Identifier != PotionEffectType.Oozing.Identifier;
        }

        if (!InTag(registry, entity, MonsterTags.IgnoresPoisonAndRegen)) {
            return true;
        }

        return effect.Identifier != PotionEffectType.Regeneration.Identifier
               && effect.Identifier != PotionEffectType.Poison.Identifier;
    }

    private static bool InTag(MinecraftRegistry registry, Entity entity, Minecraft.Schemas.Identifier tag) {
        return registry.EntityTypes.Tags.Contains(registry, tag, entity.Type.Identifier);
    }
}
