using Minecraft.Data.EnvironmentAttributes;
using Minecraft.Data.Timelines;
using Minecraft.Registry;
using Minecraft.Schemas;
using EnvironmentAttribute = Minecraft.Data.Generated.EnvironmentAttribute;

namespace ManagedServer.Worlds;

/// <summary>
/// The server's <c>EnvironmentAttributeSystem</c> for a world, as far as <c>Level.updateSkyBrightness</c>
/// reads it: the dimension and its timelines, with no weather layer because there is no weather.
/// </summary>
/// <remarks>
/// Every world clock answers the world's <see cref="World.Time"/>, which is the one clock a world here
/// keeps.
/// </remarks>
internal sealed class WorldEnvironment(World world) : IClockSource, IEnvironmentBiomeSource {
    private EnvironmentAttributeSystem? _attributes;

    public long TotalTicks(Identifier clock) => world.Time;

    public BakedAttributeMap NoiseBiomeAtQuart(int quartX, int quartY, int quartZ) => BakedAttributeMap.Empty;

    public BakedAttributeMap BiomeAt(int x, int y, int z) => BakedAttributeMap.Empty;

    /// <summary><c>Level.skyDarken</c> as <c>updateSkyBrightness</c> works it out.</summary>
    public int SkyDarken() {
        EnvironmentAttributeSystem attributes = _attributes ??= Build();
        attributes.InvalidateTickCache();
        return (int)(15.0F - attributes.GetDimensionValue(EnvironmentAttribute.GameplaySkyLightLevel));
    }

    /// <summary>An attribute's value at a position, at the world's current time.</summary>
    public T Value<T>(EnvironmentAttribute<T> attribute, Minecraft.Schemas.Vec.Vec3<double> pos) {
        EnvironmentAttributeSystem attributes = _attributes ??= Build();
        // The cache is per tick of the clock, and a world that is not ticking can still have its time set.
        if (_cachedTime != world.Time) {
            _cachedTime = world.Time;
            attributes.InvalidateTickCache();
        }

        return attributes.GetValue(attribute, pos);
    }

    private long _cachedTime = long.MinValue;

    private EnvironmentAttributeSystem Build() {
        MinecraftRegistry registry = world.Server.Registry;
        IEnumerable<ITimeline> timelines = BakedTimeline.HolderSet(world.Dimension.Timelines, registry, tag =>
            registry.Timelines.Tags.Contains(tag)
                ? registry.Timelines.Tags[tag].GetValueIds(registry)
                    .Where(id => registry.Timelines.Contains(id))
                    .Select(id => registry.Timelines[id])
                : []);
        return EnvironmentAttributeSystem.CreateBuilder()
            .AddDefaultLayers(world.Dimension, registry, this, timelines, this, null)
            .Build();
    }
}
