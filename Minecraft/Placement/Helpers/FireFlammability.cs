using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace Minecraft.Placement.Helpers;

/// <summary>
/// <c>FireBlock.bootStrap</c>: the ignite and burn odds of every block fire treats as fuel.
/// <p/>
/// A hand table because upstream it is code, a list of <c>setFlammable</c> calls on the fire block
/// instance, and the dumper reflects over block properties and states rather than over a field of
/// the <c>FireBlock</c> object. The calls are transcribed in their order, which matters only where a
/// block is set twice: <c>setFlammable</c> is a map put, so the later call wins.
/// <p/>
/// Fire's placement and survival read only whether a block is in the table at all
/// (<c>canBurn</c>, ignite odds above zero). The odds themselves are what the fire tick spreads by,
/// and nothing registers a tick rule for fire.
/// </summary>
public static class FireFlammability {
    private static readonly Dictionary<Identifier, (int Ignite, int Burn)> Table = Build();

    /// <summary>
    /// <c>FireBlock.getIgniteOdds(BlockState)</c>: zero for anything not in the table, and zero for a
    /// waterlogged state of something that is.
    /// </summary>
    public static int IgniteOdds(IBlock block) {
        if (block is IWaterlogged { Waterlogged: true }) {
            return 0;
        }

        return Table.TryGetValue(block.Identifier, out (int Ignite, int Burn) odds) ? odds.Ignite : 0;
    }

    /// <summary><c>FireBlock.getBurnOdds(BlockState)</c>, with the same waterlogged exception.</summary>
    public static int BurnOdds(IBlock block) {
        if (block is IWaterlogged { Waterlogged: true }) {
            return 0;
        }

        return Table.TryGetValue(block.Identifier, out (int Ignite, int Burn) odds) ? odds.Burn : 0;
    }

    /// <summary><c>FireBlock.canBurn</c>.</summary>
    public static bool CanBurn(IBlock block) => IgniteOdds(block) > 0;

    private static void Set(Dictionary<Identifier, (int, int)> table, IBlock block, int ignite, int burn) {
        table[block.Identifier] = (ignite, burn);
    }

    private static Dictionary<Identifier, (int, int)> Build() {
        Dictionary<Identifier, (int, int)> table = [];
        Set(table, Block.OakPlanks, 5, 20);
        Set(table, Block.SprucePlanks, 5, 20);
        Set(table, Block.BirchPlanks, 5, 20);
        Set(table, Block.JunglePlanks, 5, 20);
        Set(table, Block.AcaciaPlanks, 5, 20);
        Set(table, Block.CherryPlanks, 5, 20);
        Set(table, Block.DarkOakPlanks, 5, 20);
        Set(table, Block.PaleOakPlanks, 5, 20);
        Set(table, Block.PoplarPlanks, 5, 20);
        Set(table, Block.MangrovePlanks, 5, 20);
        Set(table, Block.BambooPlanks, 5, 20);
        Set(table, Block.BambooMosaic, 5, 20);
        Set(table, Block.OakSlab, 5, 20);
        Set(table, Block.SpruceSlab, 5, 20);
        Set(table, Block.BirchSlab, 5, 20);
        Set(table, Block.JungleSlab, 5, 20);
        Set(table, Block.AcaciaSlab, 5, 20);
        Set(table, Block.CherrySlab, 5, 20);
        Set(table, Block.DarkOakSlab, 5, 20);
        Set(table, Block.PaleOakSlab, 5, 20);
        Set(table, Block.PoplarSlab, 5, 20);
        Set(table, Block.MangroveSlab, 5, 20);
        Set(table, Block.BambooSlab, 5, 20);
        Set(table, Block.BambooMosaicSlab, 5, 20);
        Set(table, Block.OakFenceGate, 5, 20);
        Set(table, Block.SpruceFenceGate, 5, 20);
        Set(table, Block.BirchFenceGate, 5, 20);
        Set(table, Block.JungleFenceGate, 5, 20);
        Set(table, Block.AcaciaFenceGate, 5, 20);
        Set(table, Block.CherryFenceGate, 5, 20);
        Set(table, Block.DarkOakFenceGate, 5, 20);
        Set(table, Block.PaleOakFenceGate, 5, 20);
        Set(table, Block.PoplarFenceGate, 5, 20);
        Set(table, Block.MangroveFenceGate, 5, 20);
        Set(table, Block.BambooFenceGate, 5, 20);
        Set(table, Block.OakFence, 5, 20);
        Set(table, Block.SpruceFence, 5, 20);
        Set(table, Block.BirchFence, 5, 20);
        Set(table, Block.JungleFence, 5, 20);
        Set(table, Block.AcaciaFence, 5, 20);
        Set(table, Block.CherryFence, 5, 20);
        Set(table, Block.DarkOakFence, 5, 20);
        Set(table, Block.PaleOakFence, 5, 20);
        Set(table, Block.PoplarFence, 5, 20);
        Set(table, Block.MangroveFence, 5, 20);
        Set(table, Block.BambooFence, 5, 20);
        Set(table, Block.OakStairs, 5, 20);
        Set(table, Block.BirchStairs, 5, 20);
        Set(table, Block.SpruceStairs, 5, 20);
        Set(table, Block.JungleStairs, 5, 20);
        Set(table, Block.AcaciaStairs, 5, 20);
        Set(table, Block.CherryStairs, 5, 20);
        Set(table, Block.DarkOakStairs, 5, 20);
        Set(table, Block.PaleOakStairs, 5, 20);
        Set(table, Block.PoplarStairs, 5, 20);
        Set(table, Block.MangroveStairs, 5, 20);
        Set(table, Block.BambooStairs, 5, 20);
        Set(table, Block.BambooMosaicStairs, 5, 20);
        Set(table, Block.OakLog, 5, 5);
        Set(table, Block.SpruceLog, 5, 5);
        Set(table, Block.BirchLog, 5, 5);
        Set(table, Block.JungleLog, 5, 5);
        Set(table, Block.AcaciaLog, 5, 5);
        Set(table, Block.CherryLog, 5, 5);
        Set(table, Block.PaleOakLog, 5, 5);
        Set(table, Block.PoplarLog, 5, 5);
        Set(table, Block.DarkOakLog, 5, 5);
        Set(table, Block.MangroveLog, 5, 5);
        Set(table, Block.BambooBlock, 5, 5);
        Set(table, Block.StrippedOakLog, 5, 5);
        Set(table, Block.StrippedSpruceLog, 5, 5);
        Set(table, Block.StrippedBirchLog, 5, 5);
        Set(table, Block.StrippedJungleLog, 5, 5);
        Set(table, Block.StrippedAcaciaLog, 5, 5);
        Set(table, Block.StrippedCherryLog, 5, 5);
        Set(table, Block.StrippedDarkOakLog, 5, 5);
        Set(table, Block.StrippedPaleOakLog, 5, 5);
        Set(table, Block.StrippedPoplarLog, 5, 5);
        Set(table, Block.StrippedMangroveLog, 5, 5);
        Set(table, Block.StrippedBambooBlock, 5, 5);
        Set(table, Block.StrippedOakWood, 5, 5);
        Set(table, Block.StrippedSpruceWood, 5, 5);
        Set(table, Block.StrippedBirchWood, 5, 5);
        Set(table, Block.StrippedJungleWood, 5, 5);
        Set(table, Block.StrippedAcaciaWood, 5, 5);
        Set(table, Block.StrippedCherryWood, 5, 5);
        Set(table, Block.StrippedDarkOakWood, 5, 5);
        Set(table, Block.StrippedPaleOakWood, 5, 5);
        Set(table, Block.StrippedPoplarWood, 5, 5);
        Set(table, Block.StrippedMangroveWood, 5, 5);
        Set(table, Block.OakWood, 5, 5);
        Set(table, Block.SpruceWood, 5, 5);
        Set(table, Block.BirchWood, 5, 5);
        Set(table, Block.JungleWood, 5, 5);
        Set(table, Block.AcaciaWood, 5, 5);
        Set(table, Block.CherryWood, 5, 5);
        Set(table, Block.PaleOakWood, 5, 5);
        Set(table, Block.PoplarWood, 5, 5);
        Set(table, Block.DarkOakWood, 5, 5);
        Set(table, Block.MangroveWood, 5, 5);
        Set(table, Block.MangroveRoots, 5, 20);
        Set(table, Block.OakLeaves, 30, 60);
        Set(table, Block.SpruceLeaves, 30, 60);
        Set(table, Block.BirchLeaves, 30, 60);
        Set(table, Block.JungleLeaves, 30, 60);
        Set(table, Block.AcaciaLeaves, 30, 60);
        Set(table, Block.CherryLeaves, 30, 60);
        Set(table, Block.DarkOakLeaves, 30, 60);
        Set(table, Block.PaleOakLeaves, 30, 60);
        Set(table, Block.MangroveLeaves, 30, 60);
        Set(table, Block.RedPoplarLeaves, 30, 60);
        Set(table, Block.OrangePoplarLeaves, 30, 60);
        Set(table, Block.YellowPoplarLeaves, 30, 60);
        Set(table, Block.Bookshelf, 30, 20);
        Set(table, Block.Tnt, 15, 100);
        Set(table, Block.ShortGrass, 60, 100);
        Set(table, Block.Fern, 60, 100);
        Set(table, Block.DeadBush, 60, 100);
        Set(table, Block.ShortDryGrass, 60, 100);
        Set(table, Block.TallDryGrass, 60, 100);
        Set(table, Block.Sunflower, 60, 100);
        Set(table, Block.Lilac, 60, 100);
        Set(table, Block.RoseBush, 60, 100);
        Set(table, Block.Peony, 60, 100);
        Set(table, Block.RedShrub, 60, 100);
        Set(table, Block.TallGrass, 60, 100);
        Set(table, Block.LargeFern, 60, 100);
        Set(table, Block.Dandelion, 60, 100);
        Set(table, Block.GoldenDandelion, 60, 100);
        Set(table, Block.Poppy, 60, 100);
        Set(table, Block.OpenEyeblossom, 60, 100);
        Set(table, Block.ClosedEyeblossom, 60, 100);
        Set(table, Block.BlueOrchid, 60, 100);
        Set(table, Block.Allium, 60, 100);
        Set(table, Block.AzureBluet, 60, 100);
        Set(table, Block.RedTulip, 60, 100);
        Set(table, Block.OrangeTulip, 60, 100);
        Set(table, Block.WhiteTulip, 60, 100);
        Set(table, Block.PinkTulip, 60, 100);
        Set(table, Block.OxeyeDaisy, 60, 100);
        Set(table, Block.Cornflower, 60, 100);
        Set(table, Block.LilyOfTheValley, 60, 100);
        Set(table, Block.Torchflower, 60, 100);
        Set(table, Block.PitcherPlant, 60, 100);
        Set(table, Block.WitherRose, 60, 100);
        Set(table, Block.PinkPetals, 60, 100);
        Set(table, Block.Wildflowers, 60, 100);
        Set(table, Block.LeafLitter, 60, 100);
        Set(table, Block.CactusFlower, 60, 100);
        Set(table, Block.WhiteWool, 30, 60);
        Set(table, Block.OrangeWool, 30, 60);
        Set(table, Block.MagentaWool, 30, 60);
        Set(table, Block.LightBlueWool, 30, 60);
        Set(table, Block.YellowWool, 30, 60);
        Set(table, Block.LimeWool, 30, 60);
        Set(table, Block.PinkWool, 30, 60);
        Set(table, Block.GrayWool, 30, 60);
        Set(table, Block.LightGrayWool, 30, 60);
        Set(table, Block.CyanWool, 30, 60);
        Set(table, Block.PurpleWool, 30, 60);
        Set(table, Block.BlueWool, 30, 60);
        Set(table, Block.BrownWool, 30, 60);
        Set(table, Block.GreenWool, 30, 60);
        Set(table, Block.RedWool, 30, 60);
        Set(table, Block.BlackWool, 30, 60);
        Set(table, Block.WhiteWoolStairs, 30, 60);
        Set(table, Block.OrangeWoolStairs, 30, 60);
        Set(table, Block.MagentaWoolStairs, 30, 60);
        Set(table, Block.LightBlueWoolStairs, 30, 60);
        Set(table, Block.YellowWoolStairs, 30, 60);
        Set(table, Block.LimeWoolStairs, 30, 60);
        Set(table, Block.PinkWoolStairs, 30, 60);
        Set(table, Block.GrayWoolStairs, 30, 60);
        Set(table, Block.LightGrayWoolStairs, 30, 60);
        Set(table, Block.CyanWoolStairs, 30, 60);
        Set(table, Block.PurpleWoolStairs, 30, 60);
        Set(table, Block.BlueWoolStairs, 30, 60);
        Set(table, Block.BrownWoolStairs, 30, 60);
        Set(table, Block.GreenWoolStairs, 30, 60);
        Set(table, Block.RedWoolStairs, 30, 60);
        Set(table, Block.BlackWoolStairs, 30, 60);
        Set(table, Block.WhiteWoolSlab, 30, 60);
        Set(table, Block.OrangeWoolSlab, 30, 60);
        Set(table, Block.MagentaWoolSlab, 30, 60);
        Set(table, Block.LightBlueWoolSlab, 30, 60);
        Set(table, Block.YellowWoolSlab, 30, 60);
        Set(table, Block.LimeWoolSlab, 30, 60);
        Set(table, Block.PinkWoolSlab, 30, 60);
        Set(table, Block.GrayWoolSlab, 30, 60);
        Set(table, Block.LightGrayWoolSlab, 30, 60);
        Set(table, Block.CyanWoolSlab, 30, 60);
        Set(table, Block.PurpleWoolSlab, 30, 60);
        Set(table, Block.BlueWoolSlab, 30, 60);
        Set(table, Block.BrownWoolSlab, 30, 60);
        Set(table, Block.GreenWoolSlab, 30, 60);
        Set(table, Block.RedWoolSlab, 30, 60);
        Set(table, Block.BlackWoolSlab, 30, 60);
        Set(table, Block.Vine, 15, 100);
        Set(table, Block.CoalBlock, 5, 5);
        Set(table, Block.HayBlock, 60, 20);
        Set(table, Block.Target, 15, 20);
        Set(table, Block.WhiteCarpet, 60, 20);
        Set(table, Block.OrangeCarpet, 60, 20);
        Set(table, Block.MagentaCarpet, 60, 20);
        Set(table, Block.LightBlueCarpet, 60, 20);
        Set(table, Block.YellowCarpet, 60, 20);
        Set(table, Block.LimeCarpet, 60, 20);
        Set(table, Block.PinkCarpet, 60, 20);
        Set(table, Block.GrayCarpet, 60, 20);
        Set(table, Block.LightGrayCarpet, 60, 20);
        Set(table, Block.CyanCarpet, 60, 20);
        Set(table, Block.PurpleCarpet, 60, 20);
        Set(table, Block.BlueCarpet, 60, 20);
        Set(table, Block.BrownCarpet, 60, 20);
        Set(table, Block.GreenCarpet, 60, 20);
        Set(table, Block.RedCarpet, 60, 20);
        Set(table, Block.BlackCarpet, 60, 20);
        Set(table, Block.PaleMossBlock, 5, 100);
        Set(table, Block.PaleMossCarpet, 5, 100);
        Set(table, Block.PaleHangingMoss, 5, 100);
        Set(table, Block.DriedKelpBlock, 30, 60);
        Set(table, Block.Bamboo, 60, 60);
        Set(table, Block.Scaffolding, 60, 60);
        Set(table, Block.Lectern, 30, 20);
        Set(table, Block.Composter, 5, 20);
        Set(table, Block.SweetBerryBush, 60, 100);
        Set(table, Block.Beehive, 5, 20);
        Set(table, Block.BeeNest, 30, 20);
        Set(table, Block.AzaleaLeaves, 30, 60);
        Set(table, Block.FloweringAzaleaLeaves, 30, 60);
        Set(table, Block.CaveVines, 15, 60);
        Set(table, Block.CaveVinesPlant, 15, 60);
        Set(table, Block.SporeBlossom, 60, 100);
        Set(table, Block.Azalea, 30, 60);
        Set(table, Block.FloweringAzalea, 30, 60);
        Set(table, Block.BigDripleaf, 60, 100);
        Set(table, Block.BigDripleafStem, 60, 100);
        Set(table, Block.SmallDripleaf, 60, 100);
        Set(table, Block.HangingRoots, 30, 60);
        Set(table, Block.GlowLichen, 15, 100);
        Set(table, Block.FireflyBush, 60, 100);
        Set(table, Block.Bush, 60, 100);
        Set(table, Block.AcaciaShelf, 30, 20);
        Set(table, Block.BambooShelf, 30, 20);
        Set(table, Block.BirchShelf, 30, 20);
        Set(table, Block.CherryShelf, 30, 20);
        Set(table, Block.DarkOakShelf, 30, 20);
        Set(table, Block.JungleShelf, 30, 20);
        Set(table, Block.MangroveShelf, 30, 20);
        Set(table, Block.PoplarShelf, 30, 20);
        Set(table, Block.OakShelf, 30, 20);
        Set(table, Block.PaleOakShelf, 30, 20);
        Set(table, Block.SpruceShelf, 30, 20);
        Set(table, Block.StrawBed, 30, 60);
        return table;
    }
}
