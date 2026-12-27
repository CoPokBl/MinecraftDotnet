using ManagedServer.Ai.Util;
using ManagedServer.Entities.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>WaterAvoidingRandomStrollGoal</c>: in water, head for land fifteen out; on land, a land
/// position, except one time in a thousand (<paramref name="probability"/>) when any position will do.
/// </summary>
public class WaterAvoidingRandomStrollGoal(Mob mob, double speedModifier, float probability = WaterAvoidingRandomStrollGoal.Probability)
    : RandomStrollGoal(mob, speedModifier) {
    public const float Probability = 0.001f;

    protected readonly float ProbabilityValue = probability;

    protected override Vec3<double>? GetPosition() {
        if (Mob.IsInWater) {
            return LandRandomPos.GetPos(Mob, 15, 7) ?? base.GetPosition();
        }

        return Mob.Random.NextFloat() >= ProbabilityValue ? LandRandomPos.GetPos(Mob, 10, 7) : base.GetPosition();
    }
}
