using ManagedServer.Entities.Types.Animals;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Particles;
using Minecraft.Data.Sounds;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// Vanilla's <c>GlowSquid</c>: a squid that goes dark for a hundred ticks after a hit, which the client
/// draws from the synched counter.
/// </summary>
public class GlowSquid(IEntityType? type = null)
    : Squid(type ?? EntityType.GlowSquid, new GlowSquidMeta(DarkTicksRemaining: 0)) {
    public int DarkTicksRemaining {
        get => ((GlowSquidMeta)Meta).DarkTicksRemaining ?? 0;
        set {
            if (value != DarkTicksRemaining) {
                Meta = (GlowSquidMeta)Meta with { DarkTicksRemaining = value };
            }
        }
    }

    protected override ISoundType SquirtSound => SoundType.GlowSquidSquirt;

    protected override IParticle InkParticle => Particle.GlowSquidInk;

    public override AgeableMob? GetBreedOffspring(World world, AgeableMob partner) {
        return new GlowSquid(Type);
    }

    /// <summary>
    /// The dark countdown in <c>GlowSquid.aiStep</c>. The glow particle is a no-op on a server level, but its
    /// three random coordinates are still drawn, so they are drawn here.
    /// </summary>
    public override void AiStepTail(World world) {
        base.AiStepTail(world);
        if (DarkTicksRemaining > 0) {
            DarkTicksRemaining--;
        }

        RandomX(0.6);
        RandomY();
        RandomZ(0.6);
    }
}
