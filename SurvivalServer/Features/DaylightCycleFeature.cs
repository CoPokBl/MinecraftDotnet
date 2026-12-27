using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Worlds;

namespace SurvivalServer.Features;

/// <summary>
/// Moves time forward a tick per tick in every world, vanilla's <c>ServerLevel.tickTime</c> with
/// <c>advance_time</c> on.
/// </summary>
/// <remarks>
/// Diverges in what the client sees between updates. <c>World</c> sends its clock with a rate of zero,
/// so the client holds the sun still until the next update instead of running it itself, and an update
/// goes out once a second as vanilla's does. The sun therefore moves in one second steps of 0.3 degrees,
/// which is not visible but is not what a vanilla client is told either. Nothing that reads the time of
/// day (mobs burning, sleeping, spawning) exists to be affected.
/// </remarks>
public class DaylightCycleFeature(long startTime) : ScopedFeature {
    private const int TicksPerUpdate = 20;

    public long Time { get; private set; } = startTime;

    public override void Register() {
        AddEventHandler<ServerTickEvent>(_ => {
            Time++;
            if (Time % TicksPerUpdate != 0) {
                return;
            }

            foreach (World world in Scope.Server.Worlds) {
                world.Time = (int)Time;
            }
        });
    }
}
