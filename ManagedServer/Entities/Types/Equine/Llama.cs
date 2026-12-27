using ManagedServer.Entities.Types.Animals;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Equine;

/// <summary>
/// Vanilla's <c>Llama</c>: a strength of one to five, which wolves weigh before fleeing it, and four coats.
/// It does not rear, caravan (that needs leads) or spit (that needs projectiles).
/// </summary>
public class Llama(IEntityType? type = null)
    : AbstractChestedHorse(type ?? EntityType.Llama, new LlamaMeta(Strength: 0, LlamaVariant: 0) { HasChest = false }) {
    public enum LlamaVariant {
        Creamy = 0,
        White = 1,
        Brown = 2,
        Gray = 3
    }

    public int Strength {
        get => ((LlamaMeta)Meta).Strength ?? 0;
        set => Meta = (LlamaMeta)Meta with { Strength = Math.Clamp(value, 1, 5) };
    }

    public LlamaVariant Variant {
        get => (LlamaVariant)Math.Clamp(((LlamaMeta)Meta).LlamaVariant ?? 0, 0, 3);
        set => Meta = (LlamaMeta)Meta with { LlamaVariant = (int)value };
    }

    public override bool CanPerformRearing => false;

    public static readonly Identifier LlamaFood = "minecraft:llama_food";
    public static readonly Identifier LlamaTemptItems = "minecraft:llama_tempt_items";

    public override bool IsFood(ItemStack stack) => IsIn(stack, LlamaFood);

    public override bool CanMate(Animal partner) {
        return !ReferenceEquals(partner, this) && partner is Llama llama && CanParent && llama.CanParent;
    }

    /// <summary><c>Llama.getBreedOffspring</c>, without <c>setOffspringAttributes</c> (see <see cref="Horse"/>).</summary>
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        Llama other = (Llama)partner;
        Llama baby = MakeNewLlama();
        int babyStrength = Random.NextInt(Math.Max(Strength, other.Strength)) + 1;
        if (Random.NextFloat() < 0.03f) {
            babyStrength++;
        }

        baby.Strength = babyStrength;
        baby.Variant = Random.NextBoolean() ? Variant : other.Variant;
        return baby;
    }

    protected virtual Llama MakeNewLlama() => new(Type);
}
