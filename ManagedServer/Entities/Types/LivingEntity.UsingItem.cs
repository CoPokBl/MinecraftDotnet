using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types;

public partial class LivingEntity {
    /// <summary>The item being held up, drawn or eaten, vanilla's <c>useItem</c>. Air while nothing is.</summary>
    public ItemStack UseItem { get; private set; } = ItemStack.Air;

    /// <summary>The server tick <see cref="StartUsingItem"/> ran on.</summary>
    private ulong _useStartTick;

    /// <summary>
    /// <c>isUsingItem</c>, the flag the client draws a bow being pulled from. Vanilla's per tick
    /// <c>updatingUsingItem</c> stops a use whose item has left the hand; that check is made here when the
    /// question is asked, which reaches the same answer without ticking every living entity.
    /// </summary>
    public bool IsUsingItem {
        get {
            if (((Meta.HandStates ?? HandState.None) & HandState.HandActive) == 0) {
                return false;
            }

            if (!SameItem(GetItemInHand(UsedItemHand), UseItem)) {
                StopUsingItem();
                return false;
            }

            return true;
        }
    }

    /// <summary><c>getUsedItemHand</c>, the second flag bit.</summary>
    public Hand UsedItemHand =>
        ((Meta.HandStates ?? HandState.None) & HandState.ActiveHandOffhand) != 0 ? Hand.OffHand : Hand.MainHand;

    /// <summary>
    /// <c>getTicksUsingItem</c>: how many ticks the use has run. Vanilla counts <c>useItemRemaining</c>
    /// down in <c>LivingEntity.tick</c>, ahead of the AI step that reads it, so on the tick after the start
    /// this is one; counting from the start tick says the same.
    /// </summary>
    public int TicksUsingItem => IsUsingItem && World is { } world ? (int)(world.Server.CurrentTick - _useStartTick) : 0;

    /// <summary>
    /// <c>startUsingItem</c>: hold up what is in <paramref name="hand"/>, unless the hand is empty or
    /// something is already in use. The viewers are sent that slot again, as vanilla does.
    /// </summary>
    public void StartUsingItem(Hand hand) {
        ItemStack item = GetItemInHand(hand);
        if (item.IsAir() || IsUsingItem) {
            return;
        }

        UseItem = item;
        _useStartTick = World?.Server.CurrentTick ?? 0;
        SendToViewers(new ClientBoundSetEquipmentPacket {
            EntityId = NetId,
            Equipment = new Dictionary<EquipmentSlot, ItemStack> {
                { hand == Hand.OffHand ? EquipmentSlot.OffHand : EquipmentSlot.MainHand, item }
            }
        });

        HandState flags = (Meta.HandStates ?? HandState.None) | HandState.HandActive;
        flags = hand == Hand.OffHand ? flags | HandState.ActiveHandOffhand : flags & ~HandState.ActiveHandOffhand;
        Meta = Meta with { HandStates = flags };
    }

    /// <summary><c>stopUsingItem</c>.</summary>
    public void StopUsingItem() {
        HandState flags = Meta.HandStates ?? HandState.None;
        if ((flags & HandState.HandActive) != 0) {
            Meta = Meta with { HandStates = flags & ~HandState.HandActive };
        }

        UseItem = ItemStack.Air;
    }

    /// <summary><c>ItemStack.isSameItem</c>: the same item, whatever its count and components.</summary>
    private static bool SameItem(ItemStack a, ItemStack b) {
        return !a.IsAir() && !b.IsAir() && a.Type.Identifier == b.Type.Identifier;
    }
}
