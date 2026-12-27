using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Projectiles;
using ManagedServer.Events;
using ManagedServer.Projectiles;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Packets.Play.ServerBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Projectiles;

/// <summary>
/// Throwing a snowball or an egg, <c>SnowballItem.use</c> and <c>EggItem.use</c>: the throw sound, the
/// projectile off the player's look at 1.5 with the player's own movement added, and one of the stack
/// spent outside creative.
/// </summary>
public class ThrowablesFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityMoveEvent>(PlayerKnownMovement.OnMove);

        AddEventHandler<PlayerPacketHandleEvent>(e => {
            PlayerKnownMovement.OnPacket(e);
            if (e.Packet is not ServerBoundUseItemPacket use || e.Player.GameMode == GameMode.Spectator) {
                return;
            }

            ItemStack stack = e.Player.GetItemInHand(use.UsedHand);
            Identifier item = stack.Type.Identifier;
            if (item == Item.Snowball.Identifier) {
                Throw(e.World, e.Player, use.UsedHand, stack, new Snowball(stack), SoundType.SnowballThrow);
            }
            else if (item == Item.Egg.Identifier || item == Item.BlueEgg.Identifier || item == Item.BrownEgg.Identifier) {
                Throw(e.World, e.Player, use.UsedHand, stack, new ThrownEgg(stack), SoundType.EggThrow);
            }
        });
    }

    /// <summary>
    /// <c>Projectile.spawnProjectileFromRotation</c> with no vertical offset, power 1.5 and spread one,
    /// from a tenth of a block below the eyes.
    /// </summary>
    private static void Throw(World world, Player player, Hand hand, ItemStack stack, ThrowableItemProjectile projectile,
        ISoundType sound) {
        player.SendToSelfAndViewers(new ClientBoundSoundEffectPacket(sound, SoundCategory.Neutral, player.Position, 0.5f,
            0.4f / (world.Random.NextFloat() * 0.4f + 0.8f), System.Random.Shared.NextInt64()));

        projectile.Position = new Vec3<double>(player.Position.X, ProjectileWeapons.EyeY(player) - 0.1f, player.Position.Z);
        projectile.Owner = player;
        projectile.ShootFromRotation(player.Pitch.DegreesF, player.Yaw.DegreesF, 0.0f, 1.5f, 1.0f,
            PlayerKnownMovement.Of(player), player.OnGround);
        world.Spawn(projectile);

        if (player.GameMode != GameMode.Creative) {
            player.SetItemInHand(hand, stack.SubtractCount(1));
        }
    }
}
