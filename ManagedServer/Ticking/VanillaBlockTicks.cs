using ManagedServer.Ticking.Rules;
using Minecraft.Data.Generated;

namespace ManagedServer.Ticking;

/// <summary>
/// Vanilla's block tick rules for everything that grows food or wood, one per vanilla class, and the
/// two that keep a tree's canopy and a lawn alive.
/// <p/>
/// <b>Not here</b>, though vanilla ticks them: the pitcher crop, chorus flowers, nylium and the fungi,
/// moss and the dripleaves (the remaining growing plants, none of them food or wood); fire, ice and snow,
/// copper weathering, coral, dripstone, budding amethyst, sculk, frogspawn and the eggs, redstone and
/// the falling blocks, which are not growth at all. A block with no rule never schedules a tick and is
/// never handed a random one.
/// </summary>
public static class VanillaBlockTicks {
    /// <summary>Every rule, the ones that place a feature reading it from <paramref name="features"/>.</summary>
    public static IReadOnlyList<IBlockTickRule> All(GrowthFeatures features) => [
        new CropTickRule(),
        new BeetrootTickRule(),
        new TorchflowerCropTickRule(),
        new FarmlandTickRule(),
        new StemTickRule(),
        new SugarCaneTickRule(),
        new CactusTickRule(),
        new SweetBerryBushTickRule(),
        new CocoaTickRule(),
        new NetherWartTickRule(),
        new BambooStalkTickRule(),
        new BambooSaplingTickRule(),
        new GrowingPlantHeadTickRule(),
        new GrowingPlantBodyTickRule(),
        new MushroomTickRule(features),
        new SaplingTickRule(features),
        new MangrovePropaguleTickRule(features),
        new LeavesTickRule(),
        new SpreadingSnowyTickRule()
    ];

    /// <summary>The whole set without the named classes.</summary>
    public static IReadOnlyList<IBlockTickRule> Except(GrowthFeatures features, params BlockClass[] classes) {
        return All(features).Where(rule => !classes.Contains(rule.VanillaClass)).ToArray();
    }

    /// <summary>Only the named classes.</summary>
    public static IReadOnlyList<IBlockTickRule> Only(GrowthFeatures features, params BlockClass[] classes) {
        return All(features).Where(rule => classes.Contains(rule.VanillaClass)).ToArray();
    }
}

/// <summary>
/// Vanilla's bone meal rules for the blocks <see cref="VanillaBlockTicks"/> grows, and the grass,
/// tall grass and azalea besides.
/// <p/>
/// <b>Not here</b>: seagrass, sea pickles, the dripleaves, moss, glow lichen, flower beds, nylium, the
/// fungi, the pitcher crop and the mangrove leaves' propagules.
/// </summary>
public static class VanillaBonemealRules {
    public static IReadOnlyList<IBonemealableRule> All(GrowthFeatures features) => [
        new CropTickRule(),
        new BeetrootTickRule(),
        new TorchflowerCropTickRule(),
        new StemTickRule(),
        new SweetBerryBushTickRule(),
        new CocoaTickRule(),
        new BambooStalkTickRule(),
        new BambooSaplingTickRule(),
        new GrowingPlantHeadTickRule(),
        new GrowingPlantBodyTickRule(),
        new MushroomTickRule(features),
        new SaplingTickRule(features),
        new MangrovePropaguleTickRule(features),
        new AzaleaBonemealRule(features),
        new GrassBonemealRule(features),
        new TallGrassBonemealRule()
    ];

    public static IReadOnlyList<IBonemealableRule> Except(GrowthFeatures features, params BlockClass[] classes) {
        return All(features).Where(rule => !classes.Contains(rule.VanillaClass)).ToArray();
    }

    public static IReadOnlyList<IBonemealableRule> Only(GrowthFeatures features, params BlockClass[] classes) {
        return All(features).Where(rule => classes.Contains(rule.VanillaClass)).ToArray();
    }
}
