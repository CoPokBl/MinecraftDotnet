using Minecraft.Data.Entities;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>
/// Vanilla's <c>ThrowableItemProjectile</c>: a throwable the client draws as the item it carries, which
/// is entity data, so a snowball thrown from a renamed stack still looks like a snowball.
/// </summary>
public abstract class ThrowableItemProjectile : ThrowableProjectile {
    protected ThrowableItemProjectile(IEntityType type, ItemStack? item) : base(type, new ItemMeta()) {
        Item = item ?? new ItemStack(DefaultItem);
    }

    protected abstract Minecraft.Data.Items.IItem DefaultItem { get; }

    /// <summary><c>getItem</c>/<c>setItem</c>: always a single item.</summary>
    public ItemStack Item {
        get => ((ItemMeta)base.Meta).Item ?? new ItemStack(DefaultItem);
        set => base.Meta = (ItemMeta)base.Meta with { Item = value.WithCount(1) };
    }
}
