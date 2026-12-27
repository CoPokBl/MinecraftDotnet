using ManagedServer.Ticking;

namespace ManagedServer.Features.Basic;

/// <summary>
/// Vanilla's answers to "what does this block do when it is ticked": crops and saplings growing, leaves
/// decaying, grass spreading, farmland drying. The world's tick machinery is core and does nothing until
/// a rule is registered; these are the rules.
/// <p/>
/// Granularity is per rule, as for <see cref="VanillaPlacementRulesFeature"/>: pass
/// <c>VanillaBlockTicks.Except(features, BlockClass.LeavesBlock)</c> for a world whose leaves never decay,
/// or register your own rule after this feature to shadow ours.
/// </summary>
public class VanillaBlockTicksFeature(IReadOnlyList<IBlockTickRule> rules) : ScopedFeature {
    public override void Register() {
        foreach (IBlockTickRule rule in rules) {
            AddTickRule(rule);
        }
    }
}

/// <summary>
/// Vanilla's answers to "what does bone meal do to this block". Bone meal itself is
/// <c>BoneMealFeature</c>, which asks these; either does nothing without the other.
/// </summary>
public class VanillaBonemealRulesFeature(IReadOnlyList<IBonemealableRule> rules) : ScopedFeature {
    public override void Register() {
        foreach (IBonemealableRule rule in rules) {
            AddBonemealRule(rule);
        }
    }
}
