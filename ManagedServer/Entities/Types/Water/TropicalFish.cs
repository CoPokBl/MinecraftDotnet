using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// Vanilla's <c>TropicalFish</c>. The variant is one packed int: the pattern's id (its base size in the
/// low byte, its index in the next) and the two colours in the top two bytes.
/// </summary>
public class TropicalFish(IEntityType? type = null)
    : AbstractSchoolingFish(type ?? EntityType.TropicalFish, new TropicalFishMeta(PackedVariant: DefaultVariant)) {
    /// <summary><c>DEFAULT_VARIANT</c>: a white kob.</summary>
    public const int DefaultVariant = 0;

    /// <summary><c>isSchool</c>: a fish of a rare variant does not school.</summary>
    public bool IsSchool { get; set; } = true;

    protected override ISoundType FlopSound => SoundType.TropicalFishFlop;

    public int PackedVariant {
        get => ((TropicalFishMeta)Meta).PackedVariant ?? DefaultVariant;
        set => Meta = (TropicalFishMeta)Meta with { PackedVariant = value };
    }

    /// <summary>The twelve patterns, in <c>Pattern.values()</c> order, as packed ids.</summary>
    public static readonly int[] Patterns = [0, 256, 512, 768, 1024, 1280, 1, 257, 513, 769, 1025, 1281];

    private const int Kob = 0, Sunstreak = 256, Snooper = 512, Dasher = 768, Brinely = 1024, Spotty = 1280;
    private const int Flopper = 1, Stripey = 257, Glitter = 513, Blockfish = 769, Betty = 1025, Clayfish = 1281;

    /// <summary><c>packVariant</c>.</summary>
    public static int Pack(int pattern, DyeColor baseColor, DyeColor patternColor) {
        return (pattern & 65535) | (((int)baseColor & 0xFF) << 16) | (((int)patternColor & 0xFF) << 24);
    }

    /// <summary><c>COMMON_VARIANTS</c>, in order.</summary>
    public static readonly int[] CommonVariants = [
        Pack(Stripey, DyeColor.Orange, DyeColor.Gray), Pack(Flopper, DyeColor.Gray, DyeColor.Gray),
        Pack(Flopper, DyeColor.Gray, DyeColor.Blue), Pack(Clayfish, DyeColor.White, DyeColor.Gray),
        Pack(Sunstreak, DyeColor.Blue, DyeColor.Gray), Pack(Kob, DyeColor.Orange, DyeColor.White),
        Pack(Spotty, DyeColor.Pink, DyeColor.LightBlue), Pack(Blockfish, DyeColor.Purple, DyeColor.Yellow),
        Pack(Clayfish, DyeColor.White, DyeColor.Red), Pack(Spotty, DyeColor.White, DyeColor.Yellow),
        Pack(Glitter, DyeColor.White, DyeColor.Gray), Pack(Clayfish, DyeColor.White, DyeColor.Orange),
        Pack(Dasher, DyeColor.Cyan, DyeColor.Pink), Pack(Brinely, DyeColor.Lime, DyeColor.LightBlue),
        Pack(Betty, DyeColor.Red, DyeColor.White), Pack(Snooper, DyeColor.Gray, DyeColor.Red),
        Pack(Blockfish, DyeColor.Red, DyeColor.White), Pack(Flopper, DyeColor.White, DyeColor.Yellow),
        Pack(Kob, DyeColor.Red, DyeColor.White), Pack(Sunstreak, DyeColor.Gray, DyeColor.White),
        Pack(Dasher, DyeColor.Cyan, DyeColor.Yellow), Pack(Flopper, DyeColor.Yellow, DyeColor.Yellow)
    ];

    /// <summary>
    /// <c>TropicalFish.finalizeSpawn</c> for the first of a group: <c>Mob</c>'s draws, then nine in ten a
    /// common variant and otherwise a random pattern and two random colours, all from the level's random.
    /// </summary>
    public override void FinalizeSpawn(World world) {
        base.FinalizeSpawn(world);
        RandomSource random = world.Random;
        if (random.NextFloat() < 0.9) {
            PackedVariant = CommonVariants[random.NextInt(CommonVariants.Length)];
            return;
        }

        IsSchool = false;
        int pattern = Patterns[random.NextInt(Patterns.Length)];
        DyeColor baseColor = (DyeColor)random.NextInt(16);
        DyeColor patternColor = (DyeColor)random.NextInt(16);
        PackedVariant = Pack(pattern, baseColor, patternColor);
    }
}
