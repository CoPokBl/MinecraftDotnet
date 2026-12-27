using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Persistence;

/// <summary>
/// Which class an entity type is built as, for the places that make an entity from its type alone:
/// loading one from storage, and a chunk spawning its animals.
/// </summary>
/// <remarks>
/// A consumer with its own class for a type registers it here, and every path that builds that type
/// gets it. Without a registration a mob type is whatever <see cref="Mobs.Create"/> builds, the ported
/// class or a plain <see cref="Mob"/>, an item an <see cref="ItemEntity"/>, a primed TNT a
/// <see cref="PrimedTnt"/>, an end crystal an <see cref="EndCrystal"/>
/// and an experience orb a plain <see cref="Entity"/> carrying its metadata; anything else has no
/// default, since nothing here knows what it would need, and is not built at all.
/// <p/>
/// A built living entity starts at its type's full health, which is <c>LivingEntity</c>'s constructor.
/// </remarks>
public sealed class EntityFactory {
    private readonly Dictionary<Identifier, Func<IEntityType, Entity>> _constructors = [];

    /// <summary>A fresh factory with only the defaults. A computed property, as a bundle's features are.</summary>
    public static EntityFactory Default => new();

    /// <summary>Builds <paramref name="type"/> with <paramref name="constructor"/>, replacing any earlier registration.</summary>
    public EntityFactory Register(IEntityType type, Func<IEntityType, Entity> constructor) {
        _constructors[type.Identifier] = constructor;
        return this;
    }

    /// <summary>Whether this factory can build the type.</summary>
    public bool CanCreate(IEntityType type) {
        return _constructors.ContainsKey(type.Identifier) || DefaultConstructor(type) != null;
    }

    /// <summary>A new entity of the type, in no world, or null for a type this factory cannot build.</summary>
    public Entity? Create(IEntityType type) {
        Func<IEntityType, Entity>? constructor = _constructors.GetValueOrDefault(type.Identifier) ?? DefaultConstructor(type);
        if (constructor == null) {
            return null;
        }

        Entity entity = constructor(type);
        if (entity is LivingEntity living) {
            living.Health = (float)living.GetAttributeValue(Attribute.MaxHealth);
        }

        return entity;
    }

    private static Func<IEntityType, Entity>? DefaultConstructor(IEntityType type) {
        if (type.Identifier == EntityType.Item.Identifier) {
            return _ => new ItemEntity();
        }

        if (type.Identifier == EntityType.Tnt.Identifier) {
            return _ => new PrimedTnt();
        }

        if (type.Identifier == EntityType.EndCrystal.Identifier) {
            return _ => new EndCrystal();
        }

        if (type.Identifier == EntityType.ExperienceOrb.Identifier) {
            return t => new Entity(t, new ExperienceOrbMeta());
        }

        if (Types.Projectiles.Projectiles.Create(type) != null) {
            return t => Types.Projectiles.Projectiles.Create(t)!;
        }

        if (EntityClasses.Is(type.Identifier, EntityClass.Mob)) {
            return t => Mobs.Create(t)!;
        }

        return null;
    }
}
