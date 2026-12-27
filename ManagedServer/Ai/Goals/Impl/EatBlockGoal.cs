using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Graze, vanilla's <c>EatBlockGoal</c>: now and then a mob standing on grass lowers its head for two
/// seconds and eats either the plant at its feet or the grass block under it, which becomes dirt.
/// With <c>mob_griefing</c> off it still eats, and the block is left as it was.
/// </summary>
public class EatBlockGoal : Goal {
    private readonly Mob _mob;

    public EatBlockGoal(Mob mob) {
        _mob = mob;
        SetFlags(GoalFlag.Move | GoalFlag.Look | GoalFlag.Jump);
    }

    /// <summary>What the client's head animation would read; counts down from 40 ticks of goal time.</summary>
    public int EatAnimationTick { get; private set; }

    public override bool CanUse() {
        bool baby = _mob is AgeableMob { IsBaby: true };
        if (_mob.Random.NextInt(AdjustedTickDelay(baby ? 50 : 1000)) != 0 || _mob.World is not { } world) {
            return false;
        }

        Vec3<int> pos = BlockPosition();
        return IsEdible(world.GetBlockOr(pos, Block.Air), world)
               || world.GetBlockOr(new Vec3<int>(pos.X, pos.Y - 1, pos.Z), Block.Air).Identifier == Block.GrassBlock.Identifier;
    }

    public override void Start() {
        EatAnimationTick = AdjustedTickDelay(40);
        _mob.SendToViewers(new ClientBoundEntityEventPacket {
            EntityId = _mob.NetId,
            Status = ClientBoundEntityEventPacket.EntityEventType.SheepEat
        });
        _mob.Navigation.Stop();
    }

    public override void Stop() {
        EatAnimationTick = 0;
    }

    public override bool CanContinueToUse() {
        return EatAnimationTick > 0;
    }

    public override void Tick() {
        EatAnimationTick = Math.Max(0, EatAnimationTick - 1);
        if (EatAnimationTick != AdjustedTickDelay(4) || _mob.World is not { } world) {
            return;
        }

        Vec3<int> pos = BlockPosition();
        bool griefing = world.Server.GameRules.MobGriefing;
        if (IsEdible(world.GetBlockOr(pos, Block.Air), world)) {
            if (griefing) {
                world.DestroyBlock(pos, false);
            }

            Ate();
            return;
        }

        Vec3<int> below = new Vec3<int>(pos.X, pos.Y - 1, pos.Z);
        if (world.GetBlockOr(below, Block.Air).Identifier == Block.GrassBlock.Identifier) {
            if (griefing) {
                world.GetAudienceOf(below).SendPacket(new ClientBoundWorldEventPacket {
                    Event = 2001,
                    Location = below,
                    Data = (int)Block.GrassBlock.StateId,
                    DisableRelativeVolume = false
                });
                world.SetBlock(below, Block.Dirt, flags: BlockUpdateFlags.Clients);
            }

            Ate();
        }
    }

    /// <summary><c>Mob.ate</c>, which only a sheep overrides.</summary>
    private void Ate() {
        if (_mob is Sheep sheep) {
            sheep.Ate();
        }
    }

    private static bool IsEdible(Minecraft.Data.Blocks.IBlock block, Worlds.World world) {
        return world.Server.Registry.Blocks.Tags.Contains(world.Server.Registry, AnimalTags.EdibleForSheep, block.Identifier);
    }

    private Vec3<int> BlockPosition() {
        return new Vec3<int>(Mth.Floor(_mob.Position.X), Mth.Floor(_mob.Position.Y), Mth.Floor(_mob.Position.Z));
    }
}
