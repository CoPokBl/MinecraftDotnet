using ManagedServer.Ai.Util;
using ManagedServer.Entities.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>RandomSwimmingGoal</c>: a stroll whose destination is redrawn until it is somewhere a
/// swimmer can be, <c>BehaviorUtils.getRandomSwimmablePos</c>.
/// </summary>
public class RandomSwimmingGoal(Mob mob, double speedModifier, int interval) : RandomStrollGoal(mob, speedModifier, interval) {
    protected override Vec3<double>? GetPosition() {
        return RandomPos.GetRandomSwimmablePos(Mob, 10, 7);
    }
}
