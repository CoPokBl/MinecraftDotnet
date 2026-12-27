using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking;

/// <summary>
/// What one vanilla block class does when it is ticked: <c>BlockBehaviour.tick</c>, run when a tick it
/// scheduled comes due, and <c>BlockBehaviour.randomTick</c>, run when the random ticks land on it.
/// <p/>
/// One rule per vanilla class, as <c>IBlockPlacementRule</c> is. Both members default to vanilla's empty
/// bodies, so a rule writes only what its class overrides. A random tick only reaches a state whose
/// <see cref="IBlock.RandomlyTicking"/> is set, which is vanilla's own <c>isRandomlyTicking</c>, the
/// per state overrides included: a fully grown crop is never asked.
/// <p/>
/// A rule deriving from another rule's class must <c>override</c> these, and the base must declare them
/// <c>virtual</c>: a class implementing this interface fixes the mapping at itself, so a subclass's
/// method of the same name is never called.
/// </summary>
public interface IBlockTickRule : IBlockClassRule {
    /// <summary><c>BlockBehaviour.tick</c>.</summary>
    public void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) { }

    /// <summary><c>BlockBehaviour.randomTick</c>.</summary>
    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) { }
}
