using ManagedServer.Interaction;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// Vanilla's <c>Ocelot</c>: shy of players until it trusts them, which feeding it raw fish while it is
/// being tempted does one time in three, and a hunter of chickens.
/// </summary>
public class Ocelot(IEntityType? type = null) : Animal(type ?? EntityType.Ocelot, new OcelotMeta(Trusting: false)) {
    public static readonly Identifier OcelotFood = "minecraft:ocelot_food";

    public bool Trusting {
        get => ((OcelotMeta)Meta).Trusting ?? false;
        set => Meta = (OcelotMeta)Meta with { Trusting = value };
    }

    public override bool IsFood(ItemStack stack) => IsIn(stack, OcelotFood);

    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) => new Ocelot(Type);

    /// <summary>The tempt goal the trust test asks about, set by whoever installs the goals.</summary>
    public Ai.Goals.Impl.TemptGoal? TemptGoal { get; set; }

    /// <summary>
    /// <c>Ocelot.mobInteract</c>'s trust branch: while being tempted, within three blocks, an untrusting
    /// ocelot fed its food trusts the player one time in three. Otherwise the animal's feeding.
    /// </summary>
    public InteractionResult Interact(Player player, Hand hand) {
        ItemStack stack = player.GetItemInHand(hand);
        double dx = player.Position.X - Position.X, dy = player.Position.Y - Position.Y, dz = player.Position.Z - Position.Z;
        if ((TemptGoal == null || TemptGoal.IsRunning) && !Trusting && IsFood(stack) && dx * dx + dy * dy + dz * dz < 9.0) {
            UsePlayerItem(player, hand, stack);
            if (Random.NextInt(3) == 0) {
                Trusting = true;
                BroadcastEntityEvent(ClientBoundEntityEventPacket.EntityEventType.OcelotTamingSuccess);
            }
            else {
                BroadcastEntityEvent(ClientBoundEntityEventPacket.EntityEventType.OcelotTamingFailed);
            }

            return InteractionResult.Success;
        }

        return Feed(player, hand);
    }
}
