using ManagedServer.Ticking;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Explosions;

/// <summary>
/// What one vanilla block class overrides of <c>Block.dropFromExplosion</c>, <c>Block.wasExploded</c>
/// and <c>BlockBehaviour.onExplosionHit</c>. Registered on
/// <see cref="ManagedMinecraftServer.ExplosionHitRules"/>, which starts empty, so a block nothing speaks
/// for takes the base class's three bodies: it drops, it does nothing after, and it is replaced by air.
/// </summary>
public interface IExplosionHitRule : IBlockClassRule {
    /// <summary><c>Block.dropFromExplosion</c>. TNT is the one vanilla block that answers false.</summary>
    public bool DropFromExplosion(Explosion explosion) => true;

    /// <summary><c>Block.wasExploded</c>, run after the block has been replaced by air.</summary>
    public void WasExploded(World world, Vec3<int> pos, Explosion explosion) { }

    /// <summary>
    /// <c>BlockBehaviour.onExplosionHit</c>. The default is the base body; every vanilla override reacts
    /// to <see cref="BlockInteraction.TriggerBlock"/> and then calls it.
    /// </summary>
    public void OnExplosionHit(IBlock state, World world, Vec3<int> pos, Explosion explosion,
        Action<Minecraft.Schemas.Items.ItemStack, Vec3<int>> onHit) {
        Explosion.DefaultOnExplosionHit(this, state, world, pos, explosion, onHit);
    }
}
