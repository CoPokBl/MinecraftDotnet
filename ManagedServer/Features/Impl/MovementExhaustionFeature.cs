using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Fluids;
using ManagedServer.Food;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Fluids;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Impl;

/// <summary>
/// What moving costs a player, the exhaustion half of <c>ServerPlayer.checkMovementStatistics</c>:
/// swimming, walking under or on water, and sprinting on the ground, each per centimetre their client
/// reports. Walking and crouching cost nothing. Jumping is <see cref="JumpExhaustionFeature"/>.
/// <p/>
/// Sprinting is the server's record of it, which only <see cref="Basic.PlayerSprintFeature"/> keeps;
/// without that feature nobody is ever sprinting and only water costs anything.
/// <p/>
/// Whether a player is in water, has their eyes in it, or is swimming is worked out once a tick and
/// read by the moves that follow, because vanilla reads the state its last entity tick left. Two
/// approximations, both only able to move a stroke between the two water rates, which are the same
/// per centimetre and differ only in whether rising counts: the box and eyes are the standing or
/// crouching ones, since the swimming pose is not tracked, and flying is not known, so a player flying
/// through water is charged as a swimmer where vanilla would not.
/// </summary>
public class MovementExhaustionFeature : ScopedFeature {
    private static readonly Identifier ClimbableTag = "minecraft:climbable";

    /// <summary>Vanilla's <c>wasEyeInWater</c>, <c>wasTouchingWater</c>, eyes and <c>isSwimming</c>.</summary>
    private sealed class WaterState {
        public bool WasEyeInWater;
        public bool EyeInWater;
        public bool InWater;
        public bool Swimming;
    }

    private readonly ConditionalWeakTable<Player, WaterState> _water = new();
    private FrozenSet<Identifier>? _climbable;

    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Player player in world.Players.Snapshot) {
                    UpdateWater(world, player, _water.GetOrCreateValue(player));
                }
            }
        });

        AddEventHandler<PlayerMoveFromClientEvent>(e => {
            CheckMovementStatistics(e.World, e.Player, e.To - e.From, e.OnGround);
        });
    }

    /// <summary>
    /// The water part of <c>Entity.baseTick</c>: the eyes as the last update left them, then the
    /// update, then <c>updateSwimming</c>. Starting a swim needs the eyes to have been under on the
    /// previous tick, and keeping one only needs the box in water.
    /// </summary>
    private static void UpdateWater(World world, Player player, WaterState state) {
        state.WasEyeInWater = state.EyeInWater;
        state.InWater = EntityFluids.IsIn(world, player, FluidKind.Water);
        state.EyeInWater = EntityFluids.IsEyeIn(world, player, FluidKind.Water, player.EyeHeight);

        if (state.Swimming) {
            state.Swimming = player.Sprinting && state.InWater;
        }
        else {
            state.Swimming = player.Sprinting && state.WasEyeInWater && state.InWater
                             && FluidState.Of(world.GetBlockOr(player.Position, Block.Air)).IsSame(FluidKind.Water);
        }
    }

    /// <summary>
    /// <c>ServerPlayer.checkMovementStatistics</c> without the statistics. The distances are rounded
    /// centimetres, a float square root of a double sum, as upstream.
    /// </summary>
    private void CheckMovementStatistics(World world, Player player, Vec3<double> delta, bool onGround) {
        double dx = delta.X, dy = delta.Y, dz = delta.Z;
        if (dx == 0.0 && dy == 0.0 && dz == 0.0) {
            return;
        }

        WaterState water = _water.GetOrCreateValue(player);
        if (water.Swimming || water.EyeInWater) {
            int distance = Mth.JavaRound((float)Math.Sqrt(dx * dx + dy * dy + dz * dz) * 100.0f);
            if (distance > 0) {
                player.CauseFoodExhaustion(FoodConstants.ExhaustionSwim * distance * 0.01f);
            }
        }
        else if (water.InWater) {
            int horizontalDistance = Mth.JavaRound((float)Math.Sqrt(dx * dx + dz * dz) * 100.0f);
            if (horizontalDistance > 0) {
                player.CauseFoodExhaustion(FoodConstants.ExhaustionSwim * horizontalDistance * 0.01f);
            }
        }
        else if (OnClimbable(world, player)) {
            // Climbing costs nothing, but it is checked ahead of the ground, so sprinting into a
            // ladder from the ground does not cost a sprint.
        }
        else if (onGround) {
            int horizontalDistance = Mth.JavaRound((float)Math.Sqrt(dx * dx + dz * dz) * 100.0f);
            if (horizontalDistance > 0) {
                float rate = player.Sprinting ? FoodConstants.ExhaustionSprint
                    : player.Crouching ? FoodConstants.ExhaustionCrouch
                    : FoodConstants.ExhaustionWalk;
                player.CauseFoodExhaustion(rate * horizontalDistance * 0.01f);
            }
        }
    }

    /// <summary>
    /// <c>LivingEntity.onClimbable</c>: a block in <c>minecraft:climbable</c> where the player stands,
    /// or an open trapdoor over a ladder facing the same way. The elytra carve out is left out, as
    /// gliding is not tracked.
    /// </summary>
    private bool OnClimbable(World world, Player player) {
        if (player.GameMode == GameMode.Spectator) {
            return false;
        }

        Vec3<int> pos = player.Position.ToBlockPos();
        IBlock block = world.GetBlockOr(pos, Block.Air);
        _climbable ??= ClimbableBlocks(world.Server.Registry);
        if (_climbable.Contains(block.Identifier)) {
            return true;
        }

        return BlockClasses.Is(block.Identifier, BlockClass.TrapDoorBlock)
               && block is IOpenable { Open: true } and IHorizontalFacing trapdoor
               && world.GetBlockOr(new Vec3<int>(pos.X, pos.Y - 1, pos.Z), Block.Air) is LadderBlock ladder
               && ladder.Facing == trapdoor.Facing;
    }

    private static FrozenSet<Identifier> ClimbableBlocks(MinecraftRegistry registry) {
        return registry.Blocks.Tags.Contains(ClimbableTag)
            ? registry.Blocks.Tags[ClimbableTag].GetValueIds(registry).ToFrozenSet()
            : FrozenSet<Identifier>.Empty;
    }
}
