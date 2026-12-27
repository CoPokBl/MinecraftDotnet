using ManagedServer.Entities.Types;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>Vanilla's <c>RangedAttackMob</c>: something a ranged goal can make fire.</summary>
public interface IRangedAttackMob {
    /// <param name="power">How far the weapon was drawn, zero to one.</param>
    void PerformRangedAttack(LivingEntity target, float power);
}
