using ManagedServer.Worlds;
using Minecraft.Data.GameTests;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Spawning;

/// <summary>
/// Vanilla's <c>DifficultyInstance</c>, the local difficulty: the world's difficulty scaled up by how long
/// the world has run, how long players have spent in the chunk and how full the moon is.
/// </summary>
/// <remarks>
/// All float, as vanilla's is. The special multiplier is zero until the effective difficulty passes two,
/// which on normal it does not on the first day, so a new world's monsters wear and enchant nothing.
/// </remarks>
public readonly record struct DifficultyInstance {
    public DifficultyInstance(Difficulty difficulty, long totalGameTime, long localGameTime, float moonBrightness) {
        Difficulty = difficulty;
        EffectiveDifficulty = Calculate(difficulty, totalGameTime, localGameTime, moonBrightness);
    }

    public Difficulty Difficulty { get; }

    public float EffectiveDifficulty { get; }

    /// <summary><c>getSpecialMultiplier</c>.</summary>
    public float SpecialMultiplier => EffectiveDifficulty < 2.0f ? 0.0f
        : EffectiveDifficulty > 4.0f ? 1.0f
        : (EffectiveDifficulty - 2.0f) / 2.0f;

    /// <summary>
    /// <c>getCurrentDifficultyAt</c> for a mob reading its own world. Inhabited time is counted only by the
    /// natural spawner, so this passes none: the answer vanilla gives for a chunk nobody has stood in.
    /// </summary>
    public static DifficultyInstance At(World world, Vec3<int> pos) {
        Minecraft.Data.EnvironmentAttributes.MoonPhase phase = world.EnvironmentValue(
            Minecraft.Data.Generated.EnvironmentAttribute.VisualMoonPhase,
            new Vec3<double>(pos.X + 0.5, pos.Y + 0.5, pos.Z + 0.5));
        return new DifficultyInstance(world.Difficulty, world.Time, 0, MoonBrightnessPerPhase[(int)phase]);
    }

    /// <summary><c>DimensionType.MOON_BRIGHTNESS_PER_PHASE</c>, by moon phase index.</summary>
    public static readonly float[] MoonBrightnessPerPhase = [1.0f, 0.75f, 0.5f, 0.25f, 0.0f, 0.25f, 0.5f, 0.75f];

    private static float Calculate(Difficulty difficulty, long totalGameTime, long localGameTime, float moonBrightness) {
        if (difficulty == Difficulty.Peaceful) {
            return 0.0f;
        }

        bool isHard = difficulty == Difficulty.Hard;
        float scale = 0.75f;
        float globalScale = Math.Clamp(((float)totalGameTime + -72000.0f) / 1440000.0f, 0.0f, 1.0f) * 0.25f;
        scale += globalScale;
        float localScale = 0.0f;
        localScale += Math.Clamp((float)localGameTime / 3600000.0f, 0.0f, 1.0f) * (isHard ? 1.0f : 0.75f);
        localScale += Math.Clamp(moonBrightness * 0.25f, 0.0f, globalScale);
        if (difficulty == Difficulty.Easy) {
            localScale *= 0.5f;
        }

        scale += localScale;
        return (int)difficulty * scale;
    }
}
