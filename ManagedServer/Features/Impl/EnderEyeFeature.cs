using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Interaction;
using ManagedServer.Inventories;
using ManagedServer.Portals;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using NBT.Tags;

namespace ManagedServer.Features.Impl;

/// <summary>
/// An eye of ender put into an end portal frame, <c>EnderEyeItem.useOn</c>: the frame takes the eye, and
/// a frame that completes the ring fills its middle with end portal.
/// <p/>
/// Only the half that acts on a frame. Thrown, an eye flies towards the nearest stronghold, which needs
/// the projectile and a structure search that are not here. The comparator signal a filled frame gives is
/// not updated, there being no redstone.
/// </summary>
public class EnderEyeFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerUseItemOnBlockEvent>(e => {
            if (e.Result.ConsumesAction || e.Item.Type.Identifier != Item.EnderEye.Identifier) {
                return;
            }

            e.Result = UseOn(e);
        });
    }

    private InteractionResult UseOn(PlayerUseItemOnBlockEvent e) {
        World world = e.World;
        Vec3<int> pos = e.Position;
        if (world.GetBlock(pos) is not EndPortalFrameBlock { Eye: false } targetState) {
            return InteractionResult.Pass;
        }

        IBlock newState = targetState with { Eye = true };
        PushEntitiesUp(world, pos);
        world.SetBlock(pos, newState, flags: BlockUpdateFlags.Clients);

        // ServerPlayerGameMode.useItemOn puts the count back for a player with infinite materials.
        if (e.Player.GameMode != GameMode.Creative) {
            e.Player.SetItemInHand(e.Hand, e.Item.SubtractCount(1));
        }

        world.GetAudienceOf(pos).SendPacket(new ClientBoundWorldEventPacket {
            Event = LevelEvents.EndPortalFrameFill,
            Location = pos,
            Data = 0,
            DisableRelativeVolume = false
        });

        if (EndPortalFrameShape.Find(world, pos) is { } frontTopLeft) {
            Vec3<int> corner = new(frontTopLeft.X - 3, frontTopLeft.Y, frontTopLeft.Z - 3);

            for (int x = 0; x < 3; x++) {
                for (int z = 0; z < 3; z++) {
                    Vec3<int> portalBlockPos = new(corner.X + x, corner.Y, corner.Z + z);
                    world.DestroyBlock(portalBlockPos, true);
                    world.SetBlock(portalBlockPos, Block.EndPortal, BlockEntityType.EndPortal, new CompoundTag(),
                        flags: BlockUpdateFlags.Clients);
                }
            }

            // Level.globalLevelEvent: every player on the server, wherever they are, at full volume.
            ClientBoundWorldEventPacket spawned = new() {
                Event = LevelEvents.SoundEndPortalSpawn,
                Location = new Vec3<int>(corner.X + 1, corner.Y, corner.Z + 1),
                Data = 0,
                DisableRelativeVolume = true
            };
            foreach (World anyWorld in Scope.Server.Worlds) {
                foreach (Player player in anyWorld.Players.Snapshot) {
                    player.SendPacket(spawned);
                }
            }
        }

        return InteractionResult.Success;
    }

    /// <summary>
    /// <c>Block.pushEntitiesUp</c> from an empty frame to a full one: what the eye adds is the box from four
    /// to twelve pixels across and thirteen to sixteen up, and anything standing in it is lifted onto the
    /// top of the frame.
    /// </summary>
    private static void PushEntitiesUp(World world, Vec3<int> pos) {
        Box added = new(pos.X + 4.0 / 16.0, pos.Y + 13.0 / 16.0, pos.Z + 4.0 / 16.0,
            pos.X + 12.0 / 16.0, pos.Y + 1.0, pos.Z + 12.0 / 16.0);

        foreach (Entity entity in world.Entities.GetEntitiesInBox(added, _ => true)) {
            double top = pos.Y + 1.0;
            if (entity.Position.Y < top) {
                entity.Teleport(entity.Position.WithY(top));
            }
        }
    }
}
