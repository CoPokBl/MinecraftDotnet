using Minecraft.Data.Entities;
using Minecraft.Data.Generated;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// The class an entity type is built as, vanilla's <c>EntityType.create</c>. A type with a port gets
/// it; any other mob is a plain <see cref="Mob"/>, which has the AI apparatus and none of the type's own
/// behaviour, and anything else living a plain <see cref="LivingEntity"/>.
/// </summary>
public static class Mobs {
    private static readonly Dictionary<Minecraft.Schemas.Identifier, Func<IEntityType, LivingEntity>> Ported = new() {
        { EntityType.Cow.Identifier, type => new Cow(type) },
        { EntityType.Pig.Identifier, type => new Pig(type) },
        { EntityType.Sheep.Identifier, type => new Sheep(type) },
        { EntityType.Chicken.Identifier, type => new Chicken(type) },
        { EntityType.Creeper.Identifier, type => new Monsters.Creeper(type) },
        { EntityType.Skeleton.Identifier, type => new Monsters.Skeleton(type) },
        { EntityType.Stray.Identifier, type => new Monsters.Stray(type) },
        { EntityType.Bogged.Identifier, type => new Monsters.Bogged(type) },
        { EntityType.Parched.Identifier, type => new Monsters.Parched(type) },
        { EntityType.WitherSkeleton.Identifier, type => new Monsters.WitherSkeleton(type) },
        { EntityType.Zombie.Identifier, type => new Monsters.Zombie(type) },
        { EntityType.Husk.Identifier, type => new Monsters.Husk(type) },
        { EntityType.Drowned.Identifier, type => new Monsters.Drowned(type) },
        { EntityType.ZombieVillager.Identifier, type => new Monsters.ZombieVillager(type) },
        { EntityType.ZombifiedPiglin.Identifier, type => new Monsters.ZombifiedPiglin(type) },
        { EntityType.Spider.Identifier, type => new Monsters.Spider(type) },
        { EntityType.CaveSpider.Identifier, type => new Monsters.CaveSpider(type) },
        { EntityType.Enderman.Identifier, type => new Monsters.Enderman(type) },
        { EntityType.Slime.Identifier, type => new Monsters.Slime(type) },
        { EntityType.MagmaCube.Identifier, type => new Monsters.MagmaCube(type) },
        { EntityType.Silverfish.Identifier, type => new Monsters.Silverfish(type) },
        { EntityType.Endermite.Identifier, type => new Monsters.Endermite(type) },
        { EntityType.Cod.Identifier, type => new Water.Cod(type) },
        { EntityType.Salmon.Identifier, type => new Water.Salmon(type) },
        { EntityType.TropicalFish.Identifier, type => new Water.TropicalFish(type) },
        { EntityType.Pufferfish.Identifier, type => new Water.Pufferfish(type) },
        { EntityType.Squid.Identifier, type => new Water.Squid(type) },
        { EntityType.GlowSquid.Identifier, type => new Water.GlowSquid(type) },
        { EntityType.Bat.Identifier, type => new Ambient.Bat(type) },
        { EntityType.Parrot.Identifier, type => new Tamable.Parrot(type) },
        { EntityType.Wolf.Identifier, type => new Tamable.Wolf(type) },
        { EntityType.Rabbit.Identifier, type => new Rabbit(type) },
        { EntityType.Fox.Identifier, type => new Fox(type) },
        { EntityType.Horse.Identifier, type => new Equine.Horse(type) },
        { EntityType.Donkey.Identifier, type => new Equine.Donkey(type) },
        { EntityType.Mule.Identifier, type => new Equine.Mule(type) },
        { EntityType.Llama.Identifier, type => new Equine.Llama(type) },
        { EntityType.TraderLlama.Identifier, type => new Equine.TraderLlama(type) },
        { EntityType.Turtle.Identifier, type => new Turtle(type) },
        { EntityType.Mooshroom.Identifier, type => new MushroomCow(type) },
        { EntityType.PolarBear.Identifier, type => new PolarBear(type) },
        { EntityType.Ocelot.Identifier, type => new Ocelot(type) },
        { EntityType.Cat.Identifier, type => new Tamable.Cat(type) },
        { EntityType.Strider.Identifier, type => new Strider(type) },
        { EntityType.Dolphin.Identifier, type => new Water.Dolphin(type) }
    };

    /// <summary>Null for a type that is not a <c>LivingEntity</c> at all.</summary>
    public static LivingEntity? Create(IEntityType type) {
        if (Ported.TryGetValue(type.Identifier, out Func<IEntityType, LivingEntity>? create)) {
            return create(type);
        }

        if (EntityClasses.Is(type.Identifier, EntityClass.Mob)) {
            return new Mob(type);
        }

        return EntityClasses.Is(type.Identifier, EntityClass.LivingEntity) ? new LivingEntity(type) : null;
    }
}
