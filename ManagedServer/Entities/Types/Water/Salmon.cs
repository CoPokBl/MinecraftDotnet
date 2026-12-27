using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Physics;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Shapes;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Water;

/// <summary>Vanilla's <c>Salmon</c>: three sizes, each its own box, in schools of five.</summary>
public class Salmon : AbstractSchoolingFish {
    public enum Size {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    public Salmon(IEntityType? type = null) : base(type ?? EntityType.Salmon, new SalmonMeta(SalmonType: (int)Size.Medium)) {
        RefreshDimensions();
    }

    public override int MaxSchoolSize => 5;

    protected override ISoundType FlopSound => SoundType.SalmonFlop;

    public Size Variant {
        get => (Size)Math.Clamp(((SalmonMeta)Meta).SalmonType ?? 1, 0, 2);
        set {
            Meta = (SalmonMeta)Meta with { SalmonType = (int)value };
            RefreshDimensions();
        }
    }

    /// <summary><c>Variant.getSerializedName</c>, the saved form.</summary>
    public static string NameOf(Size size) => size switch {
        Size.Small => "small",
        Size.Large => "large",
        _ => "medium"
    };

    public static Size? Parse(string name) => name switch {
        "small" => Size.Small,
        "medium" => Size.Medium,
        "large" => Size.Large,
        _ => null
    };

    /// <summary><c>Variant.boundingBoxScale</c>.</summary>
    public float Scale => Variant switch {
        Size.Small => 0.5f,
        Size.Large => 1.5f,
        _ => 1.0f
    };

    public override float BbWidth => (float)Type.Width * Scale;
    public override float BbHeight => (float)Type.Height * Scale;

    private void RefreshDimensions() {
        BoundingBox = new Aabb(new Vec3<double>(BbWidth * -0.5, 0.0, BbWidth * -0.5), new Vec3<double>(BbWidth, BbHeight, BbWidth));
    }

    /// <summary><c>Salmon.finalizeSpawn</c>: a size drawn from 30, 50 and 15 before <c>Mob</c>'s draws.</summary>
    public override void FinalizeSpawn(World world) {
        int pick = Random.NextInt(95);
        Variant = pick < 30 ? Size.Small : pick < 80 ? Size.Medium : Size.Large;
        base.FinalizeSpawn(world);
    }
}
