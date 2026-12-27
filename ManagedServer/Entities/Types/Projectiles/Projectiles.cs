using Minecraft.Data.Entities;
using Minecraft.Data.Generated;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>The class a projectile type is built as, for loading one from a save.</summary>
public static class Projectiles {
    public static Projectile? Create(IEntityType type) {
        Minecraft.Schemas.Identifier id = type.Identifier;
        if (id == EntityType.Arrow.Identifier) {
            return new Arrow();
        }

        if (id == EntityType.SpectralArrow.Identifier) {
            return new SpectralArrow();
        }

        if (id == EntityType.Trident.Identifier) {
            return new ThrownTrident();
        }

        if (id == EntityType.Snowball.Identifier) {
            return new Snowball();
        }

        return id == EntityType.Egg.Identifier ? new ThrownEgg() : null;
    }
}
