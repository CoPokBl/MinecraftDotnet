using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// Vanilla's <c>MushroomCow</c>: a cow that is red or brown, prefers mycelium, gives stew to a bowl and
/// turns into a cow when sheared (<c>MooshroomFeature</c>). It has no cow variant of its own; the
/// <see cref="Cow.Variant"/> it inherits is never sent or saved. Lightning, which swaps the colour, and
/// suspicious stew, which needs the flowers' stew effects, are left out.
/// </summary>
public class MushroomCow(IEntityType? type = null) : Cow(type ?? EntityType.Mooshroom, new MooshroomMeta(MooshroomType: 0)) {
    public enum MooshroomVariant {
        Red = 0,
        Brown = 1
    }

    public MooshroomVariant Colour {
        get => (MooshroomVariant)Math.Clamp(((MooshroomMeta)Meta).MooshroomType ?? 0, 0, 1);
        set => Meta = (MooshroomMeta)Meta with { MooshroomType = (int)value };
    }

    public static string NameOf(MooshroomVariant variant) => variant == MooshroomVariant.Brown ? "brown" : "red";

    public static MooshroomVariant? Parse(string name) => name switch {
        "red" => MooshroomVariant.Red,
        "brown" => MooshroomVariant.Brown,
        _ => null
    };

    /// <summary><c>MushroomCow.BABY_DIMENSIONS</c>.</summary>
    protected override (float Width, float Height) BabyDimensions => (0.45f, 0.7f);

    public bool ReadyForShearing => !IsBaby;

    /// <summary><c>MushroomCow.getWalkTargetValue</c>: mycelium rather than grass.</summary>
    public override float WalkTargetValue(Vec3<int> pos) {
        if (World is not { } world) {
            return 0.0f;
        }

        return world.GetBlockOr(new Vec3<int>(pos.X, pos.Y - 1, pos.Z), Block.Air).Identifier == Block.Mycelium.Identifier
            ? 10.0f
            : PathfindingCostFromLightLevels(world, pos);
    }

    /// <summary>
    /// <c>MushroomCow.getBreedOffspring</c>: two of one colour have a one in 1024 chance of the other, otherwise
    /// a parent's at random.
    /// </summary>
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        MushroomCow mate = (MushroomCow)partner;
        MooshroomVariant variant = Colour;
        MooshroomVariant baby = variant == mate.Colour && Random.NextInt(1024) == 0
            ? variant == MooshroomVariant.Brown ? MooshroomVariant.Red : MooshroomVariant.Brown
            : Random.NextBoolean() ? variant : mate.Colour;
        return new MushroomCow(Type) { Colour = baby };
    }
}
