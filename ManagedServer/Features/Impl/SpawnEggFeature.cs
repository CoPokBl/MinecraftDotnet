using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Interaction;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Spawn eggs, vanilla's <c>SpawnEggItem</c>: right clicking a block puts the egg's mob on it
/// (<c>useOn</c>), and right clicking a mob of the egg's own type makes a baby of it
/// (<c>spawnOffspringFromSpawnEgg</c>, from <c>Mob.checkAndHandleImportantInteractions</c>). An egg is
/// any item with a <c>minecraft:entity_data</c> component, which is how vanilla tells them apart.
/// <p/>
/// What a mob is built as is <see cref="Mobs.Create"/>, so a type with no port arrives as a plain
/// <see cref="Mob"/>. Left out: clicking a spawner, which needs block entity behaviour; clicking water
/// (<c>SpawnEggItem.use</c>); and applying the egg's entity data, which is empty on every vanilla egg.
/// </summary>
public class SpawnEggFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerUseItemOnBlockEvent>(e => {
            if (e.Result.ConsumesAction || e.Item.GetOrNull(DataComponent.EntityData) is not { } data) {
                return;
            }

            e.Result = UseOn(e.Player, e.World, e.Hand, e.Item, data.Type, e.Position, e.Face);
        });

        AddEventHandler<PlayerEntityInteractEvent>(e => {
            if (e.Result.ConsumesAction || !AnimalInteraction.CanInteract(e, out Mob? parent)) {
                return;
            }

            ItemStack stack = e.Player.GetItemInHand(e.UsedHand);
            if (stack.GetOrNull(DataComponent.EntityData) is not { } data) {
                return;
            }

            e.Result = SpawnOffspring(e.Player, e.World, e.UsedHand, parent, data.Type, stack)
                ? InteractionResult.SuccessServer
                : InteractionResult.Pass;
        });
    }

    /// <summary>
    /// <c>SpawnEggItem.useOn</c>: into the clicked block if nothing in it collides, otherwise against the
    /// face, then <c>EntityType.spawn</c> with the drop down to the floor.
    /// </summary>
    private static InteractionResult UseOn(Player player, World world, Hand hand, ItemStack stack, IEntityType type,
        Vec3<int> clicked, BlockFace face) {

        uint state = world.GetBlockStateIdOr(clicked.X, clicked.Y, clicked.Z, Block.Air.StateId);
        Vec3<int> spawnPos = BlockPhysicsData.Get(world.Server.Registry, state).Collision.Length == 0
            ? clicked
            : clicked.GetBlockTowards(face);

        bool movedUp = spawnPos != clicked && face == BlockFace.PosY;
        if (Spawn(world, type, spawnPos, true, movedUp) == null) {
            return InteractionResult.Fail;
        }

        Consume(player, hand, stack);
        return InteractionResult.Success;
    }

    /// <summary>
    /// <c>EntityType.spawn</c> and <c>create</c>: the middle of the block, dropped onto whatever is
    /// below when <paramref name="tryMoveDown"/>, facing a random way, then <c>finalizeSpawn</c>.
    /// </summary>
    public static LivingEntity? Spawn(World world, IEntityType type, Vec3<int> spawnPos, bool tryMoveDown, bool movedUp) {
        if (Mobs.Create(type) is not { } entity) {
            return null;
        }

        double yOffset = tryMoveDown ? 1.0 + YOffset(world, spawnPos, movedUp, entity) : 0.0;
        float yaw = Mth.WrapDegrees(world.Random.NextFloat() * 360.0f);

        entity.Position = new Vec3<double>(spawnPos.X + 0.5, spawnPos.Y + yOffset, spawnPos.Z + 0.5);
        entity.Yaw = Angle.FromDegrees(yaw);
        entity.Pitch = Angle.Zero;
        entity.HeadYaw = Angle.FromDegrees(yaw);

        if (entity is Mob mob) {
            mob.BodyYaw = Angle.FromDegrees(yaw);
        }

        if (entity is Mob finalized) {
            finalized.FinalizeSpawn(world);
        }

        entity.SetWorld(world);
        return entity;
    }

    /// <summary>
    /// <c>EntityType.getYOffset</c> less its leading one: how far the box, standing a block above the
    /// spawn position, can fall into the block (or two, when <paramref name="movedUp"/>) before it hits
    /// something.
    /// </summary>
    private static double YOffset(World world, Vec3<int> spawnPos, bool movedUp, Entity entity) {
        Box query = new(spawnPos.X, spawnPos.Y, spawnPos.Z, spawnPos.X + 1, spawnPos.Y + 1, spawnPos.Z + 1);
        if (movedUp) {
            query = query.ExpandTowards(0.0, -1.0, 0.0);
        }

        List<Box> shapes = [];
        EntityPhysics.CollectColliders(world, query, shapes);

        Box box = new Box(entity.BoundingBox).Translate(spawnPos.X + 0.5, spawnPos.Y + 1, spawnPos.Z + 0.5);
        return EntityPhysics.CollideWithShapes(new Vec3<double>(0.0, movedUp ? -2.0 : -1.0, 0.0), box, shapes).Y;
    }

    /// <summary>
    /// <c>SpawnEggItem.spawnOffspringFromSpawnEgg</c>: only an egg of the parent's own type, and only if
    /// the result can be a baby. An animal's offspring is its <c>getBreedOffspring</c> with itself.
    /// </summary>
    private static bool SpawnOffspring(Player player, World world, Hand hand, Mob parent, IEntityType type, ItemStack stack) {
        if (parent.Type.Identifier != type.Identifier) {
            return false;
        }

        AgeableMob? offspring = parent is Animal animal
            ? animal.GetBreedOffspring(world, animal)
            : Mobs.Create(type) as AgeableMob;

        if (offspring == null) {
            return false;
        }

        offspring.IsBaby = true;
        if (!offspring.IsBaby) {
            return false;
        }

        offspring.Position = parent.Position;
        offspring.Yaw = Angle.Zero;
        offspring.Pitch = Angle.Zero;
        offspring.SetWorld(world);
        Consume(player, hand, stack);
        return true;
    }

    /// <summary><c>ItemStack.consume(1, player)</c>, which leaves a creative player's stack alone.</summary>
    private static void Consume(Player player, Hand hand, ItemStack stack) {
        if (player.GameMode != GameMode.Creative) {
            player.SetItemInHand(hand, stack.SubtractCount(1));
        }
    }
}
