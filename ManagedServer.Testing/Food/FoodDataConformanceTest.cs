using System.IO.Compression;
using ManagedServer.Entities.Types;
using ManagedServer.Food;
using Minecraft.Data.Components.Types;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace ManagedServer.Testing.Food;

/// <summary>
/// Replays the sequences the vanilla <c>FoodData</c> was driven through and asks for the same state
/// after every step, bit for bit: the exhaustion drop, both regeneration timers, starvation per
/// difficulty, and eating's clamps.
/// </summary>
/// <remarks>
/// The owner here is a living entity read through <see cref="PlayerFood"/>, so its <c>isHurt</c> and
/// <c>heal</c> are pinned too, against the jar's own. The starvation hit is stubbed on both sides as one
/// point of health off and a count, since it is the damage path's business rather than this one's.
/// Regenerate on a version bump, see Conformance/food.sh.
/// </remarks>
[TestFixture]
public class FoodDataConformanceTest {
    private const string Fixture = "Food/vanilla-food.txt.gz";

    /// <summary>How many differing steps to name before a failure message stops being useful.</summary>
    private const int Reported = 20;

    private sealed class Owner(LivingEntity entity) : FoodData.IOwner {
        public int Starves;
        public float Health => entity.Health;
        public bool IsHurt => entity.IsHurt();
        public void Heal(float amount) => entity.HealIfAlive(amount);

        public void Starve() {
            Starves++;
            entity.Health = Mth.Clamp(entity.Health - 1.0f, 0.0f, 20.0f);
        }
    }

    [Test]
    public void EveryStepMatchesVanilla() {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        using FileStream file = File.OpenRead(path);
        using GZipStream unzipped = new(file, CompressionMode.Decompress);
        using StreamReader reader = new(unzipped);

        FoodData food = null!;
        Owner owner = null!;
        LivingEntity entity = null!;
        Difficulty difficulty = Difficulty.Normal;
        bool regeneration = true;
        string scenario = "";
        int step = 0, steps = 0, scenarios = 0;
        List<string> differences = [];
        int differing = 0;

        while (reader.ReadLine() is { } line) {
            string[] parts = line.Split(' ');
            if (parts[0] == "scenario") {
                scenario = parts[1];
                difficulty = (Difficulty)int.Parse(parts[2]);
                regeneration = parts[3] == "1";
                food = new FoodData {
                    FoodLevel = int.Parse(parts[4]),
                    SaturationLevel = Float(parts[5]),
                    ExhaustionLevel = Float(parts[6]),
                    TickTimer = int.Parse(parts[7])
                };
                entity = new LivingEntity(EntityType.Player) {
                    Health = Float(parts[8])
                };
                owner = new Owner(entity);
                step = 0;
                scenarios++;
                continue;
            }

            int arrow = Array.IndexOf(parts, "=>");
            switch (parts[0]) {
                case "T":
                    food.Tick(owner, difficulty, regeneration);
                    break;
                case "X":
                    food.AddExhaustion(Float(parts[1]));
                    break;
                case "E":
                    food.Eat(int.Parse(parts[1]), Float(parts[2]));
                    break;
                case "F":
                    food.Eat(new FoodComponent.Info(int.Parse(parts[1]), Float(parts[2]), false));
                    break;
                case "H":
                    entity.Health = Float(parts[1]);
                    break;
                case "D":
                    difficulty = (Difficulty)int.Parse(parts[1]);
                    break;
                case "R":
                    regeneration = parts[1] == "1";
                    break;
                default:
                    throw new InvalidDataException($"unknown step {line}");
            }

            step++;
            steps++;
            string expected = string.Join(' ', parts.Skip(arrow + 1));
            string actual = $"{food.FoodLevel} {Bits(food.SaturationLevel)} {Bits(food.ExhaustionLevel)} "
                            + $"{food.TickTimer} {Bits(entity.Health)} {owner.Starves}";
            if (expected != actual) {
                differing++;
                if (differences.Count < Reported) {
                    differences.Add($"{scenario} step {step} ({string.Join(' ', parts.Take(arrow))}): "
                                    + $"vanilla {Describe(expected)}, ours {Describe(actual)}");
                }
            }
        }

        Assert.That(scenarios, Is.GreaterThan(10), "the fixture is missing its scenarios");
        Assert.That(differing, Is.Zero,
            $"{differing} of {steps} steps differ from vanilla:\n" + string.Join('\n', differences));
    }

    private static float Float(string bits) => BitConverter.Int32BitsToSingle(int.Parse(bits));

    private static int Bits(float value) => BitConverter.SingleToInt32Bits(value);

    private static string Describe(string state) {
        string[] p = state.Split(' ');
        return $"food {p[0]} saturation {Float(p[1]):R} exhaustion {Float(p[2]):R} timer {p[3]} "
               + $"health {Float(p[4]):R} starved {p[5]}";
    }
}
