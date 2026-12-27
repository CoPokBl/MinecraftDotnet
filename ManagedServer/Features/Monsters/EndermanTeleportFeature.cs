using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Worlds;

namespace ManagedServer.Features.Monsters;

/// <summary>
/// The three things that make an enderman teleport on its own, from vanilla's <c>Enderman</c>:
/// <list type="bullet">
/// <item>a projectile, dodged whole by up to 64 tries (<c>hurtServer</c>'s first branch);</item>
/// <item>any other hit without a living attacker, nine times in ten, which is how water and fire drive
/// it off (<c>hurtServer</c>'s last);</item>
/// <item>daylight under open sky, once it has gone thirty seconds without a new target
/// (<c>customServerAiStep</c>).</item>
/// </list>
/// The stare and chase teleports are the look goal's and need nothing here.
/// </summary>
/// <remarks>
/// The daylight teleport runs on the server tick rather than inside the AI step, so it lands after the
/// enderman's travel for that tick instead of before. It costs one tick of walking from where it was;
/// the draws come off the enderman's own random, which nothing in between touches, so they are
/// vanilla's.
/// </remarks>
public class EndermanTeleportFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EndermanHurtEvent>(e => {
            Enderman enderman = e.Enderman;

            if (e.Stage == EndermanHurtEvent.Phase.Before) {
                if (e.Source.IsIn(e.World.Server.Registry, MonsterTags.IsProjectile)) {
                    enderman.RepeatedlyTryToTeleport();
                    e.Dodged = true;
                }

                return;
            }

            if (e.Source.Attacker is not LivingEntity && enderman.Random.NextInt(10) != 0) {
                enderman.Teleport();
            }
        });

        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is Enderman { NoAi: false, IsImmobile: false, IsAlive: true } enderman) {
                        DaylightTeleport(world, enderman);
                    }
                }
            }
        });
    }

    /// <summary>
    /// <c>Enderman.customServerAiStep</c>. <c>isBrightOutside</c> is a sky darkening under four in a
    /// dimension whose time moves.
    /// </summary>
    private static void DaylightTeleport(World world, Enderman enderman) {
        bool brightOutside = !world.Dimension.HasFixedTime && world.SkyDarken < 4;
        if (!brightOutside || enderman.TickCount < enderman.TargetChangeTime + 600) {
            return;
        }

        float brightness = enderman.LightLevelDependentMagicValue;
        if (brightness > 0.5f && world.CanSeeSky(enderman.Position.ToBlockPos())
            && enderman.Random.NextFloat() * 30.0f < (brightness - 0.4f) * 2.0f) {
            enderman.Target = null;
            enderman.Teleport();
        }
    }
}
