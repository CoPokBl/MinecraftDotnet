using ManagedServer.Ai.Sensing;
using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;

namespace ManagedServer.Features.Monsters;

/// <summary>
/// A cube hurts by touch, vanilla's <c>AbstractCubeMob.playerTouch</c> and <c>dealDamage</c>, reached
/// from <c>Player.aiStep</c>'s touch of everything within a block sideways and half a block up or down of
/// the player's box. A cube that can deal damage, within melee reach and in sight, hits for its attack
/// damage. The iron golem half, <c>push</c>, is left out with the golem.
/// </summary>
public class CubeMobContactDamageFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Player player in world.Players.Snapshot) {
                    Touch(world, player);
                }
            }
        });
    }

    private static void Touch(World world, Player player) {
        if (player.Health <= 0.0f || player.GameMode == GameMode.Spectator || player.Manager == null) {
            return;
        }

        Box area = new Box(player.BoundingBox).Translate(player.Position).Inflate(1.0, 0.5, 1.0);
        foreach (Entity entity in player.Manager.GetEntitiesInBox(area)) {
            if (entity is AbstractCubeMob { CanDealDamage: true } cube && cube.World != null) {
                DealDamage(cube, player);
            }
        }
    }

    /// <summary><c>dealDamage</c>. Teams are not modelled.</summary>
    public static void DealDamage(AbstractCubeMob cube, LivingEntity target) {
        if (!cube.IsAlive || !cube.IsWithinMeleeAttackRange(target) || !LineOfSight.Between(cube, target)) {
            return;
        }

        DamageSource source = new(DamageType.MobAttack) {
            Attacker = cube,
            Direct = cube,
            Weapon = ItemStack.Air
        };

        if (target.Damage(source, cube.AttackDamage)) {
            cube.PlayCubeSound(SoundType.SlimeAttack, 1.0f, (cube.Random.NextFloat() - cube.Random.NextFloat()) * 0.2f + 1.0f);
        }
    }
}
