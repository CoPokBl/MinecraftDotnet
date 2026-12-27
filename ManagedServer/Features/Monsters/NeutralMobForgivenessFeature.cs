using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using Minecraft.Physics;

namespace ManagedServer.Features.Monsters;

/// <summary>
/// The <c>forgive_dead_players</c> game rule at its default: a player's death drops every grudge a
/// neutral mob within 32 blocks sideways and 10 up or down holds against them, vanilla's
/// <c>ServerPlayer.tellNeutralMobsThatIDied</c>. Without it an enderman stays after a player who
/// respawned for as long as its anger runs.
/// </summary>
public class NeutralMobForgivenessFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerDeathEvent>(e => {
            Player player = e.Player;
            Box area = new Box(player.BoundingBox).Translate(player.Position).Inflate(32.0, 10.0, 32.0);

            // DeathFeature reads Cancelled once every listener has run.
            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (e.Cancelled || player.Manager == null) {
                    return;
                }

                foreach (Entity entity in player.Manager.GetEntitiesInBox(area)) {
                    if (entity is INeutralMob neutral) {
                        neutral.PlayerDied(player);
                    }
                }
            });
        });
    }
}
