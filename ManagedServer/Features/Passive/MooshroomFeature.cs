using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Interaction;
using ManagedServer.Items;
using ManagedServer.Features.Impl;
using ManagedServer.Loot;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Data.Particles;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Passive;

/// <summary>
/// <c>MushroomCow.mobInteract</c>'s bowl and shears: an adult fills a bowl with mushroom stew, and shearing
/// one replaces it with a cow, keeping its position, rotation, health, age and name, and drops
/// <c>shearing/mooshroom</c>.
/// </summary>
public class MooshroomFeature(IEntityLootSource loot) : ScopedFeature {
    public static readonly Identifier ShearMooshroom = "minecraft:shearing/mooshroom";

    public override void Register() {
        AddEventHandler<PlayerEntityInteractEvent>(e => {
            if (e.Result.ConsumesAction || e.Target is not MushroomCow { IsAlive: true } cow || e.Player.GameMode == GameMode.Spectator) {
                return;
            }

            ItemStack stack = e.Player.GetItemInHand(e.UsedHand);
            if (stack.Type.Identifier == Item.Bowl.Identifier && !cow.IsBaby) {
                e.Player.SetItemInHand(e.UsedHand, Cow.CreateFilledResult(stack, e.Player, new ItemStack(Item.MushroomStew)));
                cow.PlaySound(SoundType.MooshroomMilk, 1.0f, 1.0f);
                e.Result = InteractionResult.Success;
                return;
            }

            if (stack.Type.Identifier == Item.Shears.Identifier && cow.ReadyForShearing) {
                Shear(e.World, cow, stack);
                e.Player.HurtAndBreak(e.UsedHand, 1);
                e.Result = InteractionResult.Success;
            }
        });
    }

    /// <summary><c>MushroomCow.shear</c>: <c>convertTo(COW)</c> and the shearing loot one item at a time.</summary>
    public void Shear(World world, MushroomCow mooshroom, ItemStack tool) {
        world.PlaySound(SoundType.MooshroomShear, mooshroom, SoundCategory.Players);
        Cow cow = new();
        cow.Position = mooshroom.Position;
        cow.Yaw = mooshroom.Yaw;
        cow.Pitch = mooshroom.Pitch;
        cow.HeadYaw = mooshroom.HeadYaw;
        cow.BodyYaw = mooshroom.BodyYaw;
        cow.Age = mooshroom.Age;
        cow.Health = mooshroom.Health;
        cow.Meta = cow.Meta with { CustomName = mooshroom.Meta.CustomName, CustomNameVisible = mooshroom.Meta.CustomNameVisible };
        mooshroom.SetWorld(null);
        cow.SetWorld(world);

        mooshroom.SendToViewers(new ClientBoundParticlePacket {
            Particle = Particle.Explosion, Position = new Vec3<double>(cow.Position.X, cow.Position.Y + cow.BbHeight * 0.5, cow.Position.Z),
            Offset = Vec3<float>.Zero, MaxSpeed = Vec3<float>.Zero, ParticleCount = 1, LongDistance = false, AlwaysVisible = false
        });

        if (loot.Table(ShearMooshroom) is not { } table) {
            return;
        }

        MinecraftRegistry registry = world.Server.Registry;
        LootContext context = new(null, mooshroom.Position.ToBlockPos(), world.Random, registry) {
            Tool = tool,
            HasBreaker = true,
            ThisEntity = new LootEntityView(mooshroom, registry),
            Origin = mooshroom.Position,
            Tables = loot.Table,
            Smelt = loot.Smelt
        };

        foreach (ItemStack drop in table.GetRandomItems(context)) {
            for (int i = 0; i < drop.Count; i++) {
                world.DropItem(new Vec3<double>(mooshroom.Position.X, mooshroom.Position.Y + mooshroom.BbHeight, mooshroom.Position.Z), drop.WithCount(1));
            }
        }
    }
}
