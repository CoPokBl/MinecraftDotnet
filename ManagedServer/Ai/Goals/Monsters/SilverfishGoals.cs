using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Monsters;

/// <summary>
/// <c>Silverfish.SilverfishWakeUpFriendsGoal</c>: ten selector ticks after a hit, the infested blocks
/// within ten blocks sideways and five up or down are broken open, nearest offsets first, with an even
/// chance of stopping after each.
/// </summary>
/// <param name="mobGriefing">
/// Overrides the <c>mob_griefing</c> game rule, which is read when this is null. Off turns each block
/// back into its host quietly instead of breaking it.
/// </param>
public class SilverfishWakeUpFriendsGoal(Silverfish silverfish, Func<World, bool>? mobGriefing = null) : Goal {
    private int _lookForFriends;

    public void NotifyHurt() {
        if (_lookForFriends == 0) {
            _lookForFriends = AdjustedTickDelay(20);
        }
    }

    public override bool CanUse() => _lookForFriends > 0;

    /// <summary>The offsets go 0, 1, -1, 2, -2 on each axis, y outermost, which decides who wakes first.</summary>
    public override void Tick() {
        _lookForFriends--;
        if (_lookForFriends > 0 || silverfish.World is not { } world) {
            return;
        }

        RandomSource random = silverfish.Random;
        Vec3<int> basePos = silverfish.Position.ToBlockPos();
        bool griefing = mobGriefing?.Invoke(world) ?? world.Server.GameRules.MobGriefing;

        for (int yOff = 0; yOff <= 5 && yOff >= -5; yOff = (yOff <= 0 ? 1 : 0) - yOff) {
            for (int xOff = 0; xOff <= 10 && xOff >= -10; xOff = (xOff <= 0 ? 1 : 0) - xOff) {
                for (int zOff = 0; zOff <= 10 && zOff >= -10; zOff = (zOff <= 0 ? 1 : 0) - zOff) {
                    Vec3<int> testPos = new(basePos.X + xOff, basePos.Y + yOff, basePos.Z + zOff);
                    IBlock block = world.GetBlockOr(testPos, Block.Air);
                    if (!InfestedBlocks.IsInfested(block)) {
                        continue;
                    }

                    if (griefing) {
                        world.DestroyBlock(testPos, true);
                    }
                    else {
                        world.SetBlock(testPos, InfestedBlocks.HostStateByInfested(block));
                    }

                    if (random.NextBoolean()) {
                        return;
                    }
                }
            }
        }
    }
}

/// <summary>
/// <c>Silverfish.SilverfishMergeWithStoneGoal</c>: a stroll that, one try in five selector ticks with
/// nothing to fight and nowhere to be, looks one random direction from its middle for a host block and
/// disappears into it.
/// </summary>
public class SilverfishMergeWithStoneGoal(Silverfish silverfish, Func<World, bool>? mobGriefing = null)
    : RandomStrollGoal(silverfish, 1.0, 10) {
    private BlockFace _selectedDirection;
    private bool _doMerge;

    public override bool CanUse() {
        if (Mob.Target != null || !Mob.Navigation.IsDone || Mob.World is not { } world) {
            return false;
        }

        RandomSource random = Mob.Random;
        if ((mobGriefing?.Invoke(world) ?? world.Server.GameRules.MobGriefing) && random.NextInt(ReducedTickDelay(10)) == 0) {
            // Direction.getRandom: values() order, which BlockFace's is.
            _selectedDirection = (BlockFace)random.NextInt(6);
            if (InfestedBlocks.IsCompatibleHostBlock(world.GetBlockOr(MergePos(), Block.Air))) {
                _doMerge = true;
                return true;
            }
        }

        _doMerge = false;
        return base.CanUse();
    }

    public override bool CanContinueToUse() {
        return !_doMerge && base.CanContinueToUse();
    }

    public override void Start() {
        if (!_doMerge) {
            base.Start();
            return;
        }

        World world = Mob.World!;
        Vec3<int> pos = MergePos();
        IBlock block = world.GetBlockOr(pos, Block.Air);
        if (!InfestedBlocks.IsCompatibleHostBlock(block)) {
            return;
        }

        world.SetBlock(pos, InfestedBlocks.InfestedStateByHost(block));
        Mob.SendToViewers(new ClientBoundEntityEventPacket {
            EntityId = Mob.NetId,
            Status = ClientBoundEntityEventPacket.EntityEventType.MobPoof
        });
        Mob.Despawn();
    }

    private Vec3<int> MergePos() {
        return new Vec3<double>(Mob.Position.X, Mob.Position.Y + 0.5, Mob.Position.Z).ToBlockPos()
            .GetBlockTowards(_selectedDirection);
    }
}
