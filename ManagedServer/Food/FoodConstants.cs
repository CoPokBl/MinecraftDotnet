namespace ManagedServer.Food;

/// <summary>
/// Vanilla's <c>FoodConstants</c>. The exhaustion figures are what each action costs, and the movement
/// ones are per centimetre once multiplied by the <c>0.01F</c> their call sites add.
/// </summary>
public static class FoodConstants {
    public const int MaxFood = 20;
    public const float MaxSaturation = 20.0f;
    public const float StartSaturation = 5.0f;
    public const float ExhaustionDrop = 4.0f;
    public const int HealthTickCount = 80;
    public const int HealthTickCountSaturated = 10;
    public const int HealLevel = 18;
    public const int SprintLevel = 6;
    public const int StarveLevel = 0;
    public const float ExhaustionHeal = 6.0f;
    public const float ExhaustionJump = 0.05f;
    public const float ExhaustionSprintJump = 0.2f;
    public const float ExhaustionMine = 0.005f;
    public const float ExhaustionAttack = 0.1f;
    public const float ExhaustionWalk = 0.0f;
    public const float ExhaustionCrouch = 0.0f;
    public const float ExhaustionSprint = 0.1f;
    public const float ExhaustionSwim = 0.01f;

    /// <summary>The cap <c>FoodData.addExhaustion</c> holds the level under.</summary>
    public const float MaxExhaustion = 40.0f;

    /// <summary><c>FoodConstants.saturationByModifier</c>, multiplied in float in this order.</summary>
    public static float SaturationByModifier(int nutrition, float modifier) {
        return nutrition * modifier * 2.0f;
    }
}
