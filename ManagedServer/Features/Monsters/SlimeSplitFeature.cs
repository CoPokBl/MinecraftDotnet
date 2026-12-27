using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Worlds;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Monsters;

/// <summary>
/// A dead cube bigger than the smallest comes apart as it is removed, vanilla's
/// <c>AbstractCubeMob.remove</c>: two to four of half its size, at the corners of a square half its width
/// across, half a block up, each facing a random way. They are new cubes at full health that keep what
/// <c>ConversionType.SPLIT_ON_DEATH</c> copies and the framework models: absorption, effects, the hand,
/// no AI, the name and whether it shows, silence and no gravity.
/// </summary>
/// <remarks>
/// The split waits for <c>DeathFeature</c> to take the corpse out of its world, which is where vanilla's
/// removal sits too, and happens wherever the body ended up. A cube taken out any other way, or healed
/// first, does not split.
/// </remarks>
public class SlimeSplitFeature : ScopedFeature {
    private readonly Dictionary<AbstractCubeMob, World> _dying = [];

    public override void Register() {
        AddEventHandler<EntityDeathEvent>(e => {
            if (e.LivingEntity is AbstractCubeMob { Size: > 1 } cube) {
                _dying[cube] = e.World;
            }
        });

        AddEventHandler<ServerTickEvent>(_ => {
            if (_dying.Count == 0) {
                return;
            }

            foreach ((AbstractCubeMob cube, World world) in _dying.ToArray()) {
                if (!cube.IsDead) {
                    _dying.Remove(cube);
                }
                else if (cube.World == null) {
                    _dying.Remove(cube);
                    Split(world, cube);
                }
            }
        });
    }

    /// <summary>
    /// The offsets are float, from the parent's float width, and added to its double position. The
    /// split count and each yaw come off the parent's random, in that order.
    /// </summary>
    public static List<AbstractCubeMob> Split(World world, AbstractCubeMob parent) {
        List<AbstractCubeMob> children = [];
        float offset = parent.BbWidth / 2.0f;
        int halfSize = parent.Size / 2;
        int count = parent.SplitCount();

        for (int i = 0; i < count; i++) {
            float xd = (i % 2 - 0.5f) * offset;
            float zd = (i / 2 - 0.5f) * offset;

            AbstractCubeMob child = parent.CreateSplit();
            CopyOnSplit(parent, child);
            child.SetSize(halfSize, true);

            float yaw = parent.Random.NextFloat() * 360.0f;
            child.Position = new Vec3<double>(parent.Position.X + xd, parent.Position.Y + 0.5, parent.Position.Z + zd);
            child.Yaw = Angle.FromDegrees(yaw);
            child.Pitch = Angle.Zero;
            child.LastTickPosition = child.Position;

            child.SetWorld(world);
            children.Add(child);
        }

        return children;
    }

    /// <summary><c>ConversionType.convertCommon</c>, the parts with something to copy here.</summary>
    private static void CopyOnSplit(AbstractCubeMob from, AbstractCubeMob to) {
        to.Absorption = from.Absorption;
        foreach (PotionEffect effect in from.Effects.All) {
            to.Effects.Add(effect);
        }

        to.Age = from.Age;
        to.ForcedAge = from.ForcedAge;
        to.ForcedAgeTimer = from.ForcedAgeTimer;
        to.LeftHanded = from.LeftHanded;
        to.NoAi = from.NoAi;
        to.Meta = to.Meta with {
            CustomName = from.Meta.CustomName,
            CustomNameVisible = from.Meta.CustomNameVisible,
            Silent = from.Meta.Silent,
            NoGravity = from.Meta.NoGravity
        };
    }
}
