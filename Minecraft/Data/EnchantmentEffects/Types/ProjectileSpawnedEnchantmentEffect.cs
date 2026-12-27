using Minecraft.Data.Loot;
using Minecraft.Registry;
using NBT;
using NBT.Tags;

namespace Minecraft.Data.EnchantmentEffects.Types;

/// <summary>
/// <c>minecraft:projectile_spawned</c>, what happens to a projectile the enchanted weapon fires, cut to
/// the one entity effect vanilla uses there: <c>minecraft:ignite</c>, which is Flame. Any other effect
/// is refused, which drops the component at registry load rather than reading it as nothing.
/// </summary>
/// <remarks>The tag is kept as it arrived, since this travels to the client in the enchantment registry.</remarks>
public sealed record ProjectileSpawnedEnchantmentEffect(ProjectileSpawnedEnchantmentEffect.Entry[] Entries, INbtTag Raw)
    : IEnchantmentEffect {
    public const string Component = "minecraft:projectile_spawned";

    public string Id => Component;

    /// <param name="IgniteSeconds"><c>Ignite.duration</c>, in seconds, by enchantment level.</param>
    public sealed record Entry(ILevelBasedValue IgniteSeconds, ILootCondition? Requirements) {
        public bool Matches(LootContext context) => Requirements == null || Requirements.Test(context);
    }

    public static IEnchantmentEffect ParseData(INbtTag tag, MinecraftRegistry reg) {
        return new ProjectileSpawnedEnchantmentEffect(tag.AsList().Select(entry => {
            CompoundTag compound = entry.GetCompound();
            CompoundTag effect = compound["effect"].ThrowIfNull().GetCompound();
            string type = effect["type"].ThrowIfNull().GetString();
            if (type != "minecraft:ignite") {
                throw new ArgumentOutOfRangeException(nameof(tag), "Unsupported projectile spawned effect: " + type);
            }

            return new Entry(ILevelBasedValue.FromNbt(effect["duration"].ThrowIfNull()),
                compound["requirements"] is { } requirements ? EnchantmentRequirements.Parse(requirements) : null);
        }).ToArray(), tag);
    }

    public INbtTag SerialiseData() => Raw;
}
