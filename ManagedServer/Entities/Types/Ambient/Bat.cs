using ManagedServer.Ai.Goals;
using ManagedServer.Ai.Targeting;
using ManagedServer.Damage;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Ambient;

/// <summary>
/// Vanilla's <c>Bat</c>. It has no goals and no navigation in use upstream: its flight is
/// <c>customServerAiStep</c>, which is <see cref="FlightGoal"/> here so that it is part of the AI a
/// consumer installs rather than of the class. The resting snap and the vertical damping are
/// <c>Bat.tick</c> and run whatever is installed.
/// </summary>
public class Bat : Mob {
    private const byte FlagResting = 1;

    public Bat(IEntityType? type = null) : base(type ?? EntityType.Bat, new BatMeta(BatFlags: 0)) {
        Resting = true;
    }

    /// <summary><c>isResting</c>, bit one of the synched flags.</summary>
    public bool Resting {
        get => ((((BatMeta)Meta).BatFlags ?? 0) & FlagResting) != 0;
        set {
            sbyte current = ((BatMeta)Meta).BatFlags ?? 0;
            sbyte updated = (sbyte)(value ? current | FlagResting : current & ~FlagResting);
            if (updated != current) {
                Meta = (BatMeta)Meta with { BatFlags = updated };
            }
        }
    }

    /// <summary>Where it is flying, <c>targetPosition</c>.</summary>
    public Vec3<int>? TargetPosition { get; set; }

    /// <summary><c>Bat.tick</c> after <c>super.tick()</c>: a resting bat hangs still under its block.</summary>
    public override void TickTail(World world) {
        base.TickTail(world);
        if (Resting) {
            Velocity = Vec3<double>.Zero;
            Position = new Vec3<double>(Position.X, Mth.Floor(Position.Y) + 1.0 - BbHeight, Position.Z);
        }
        else {
            Velocity = new Vec3<double>(Velocity.X, Velocity.Y * 0.6, Velocity.Z);
        }
    }

    /// <summary>
    /// <c>Bat.hurtServer</c> wakes it before the invulnerable window is judged; here it is woken once the
    /// window lets the hit through. A hit the window eats was always preceded by one that woke it.
    /// </summary>
    protected override void ActuallyHurt(World world, DamageSource source) {
        Resting = false;
        base.ActuallyHurt(world, source);
    }

    /// <summary>Wakes the bat with the take off level event, unless it is silent.</summary>
    private void WakeUp(World world, Vec3<int> pos) {
        Resting = false;
        if (Meta.Silent != true) {
            world.GetAudienceOf(pos).SendPacket(new ClientBoundWorldEventPacket {
                Event = 1025,
                Location = pos,
                Data = 0,
                DisableRelativeVolume = false
            });
        }
    }

    private static readonly TargetingConditions RestingTargeting = TargetingConditions.ForNonCombat().WithRange(4.0);

    /// <summary>
    /// <c>Bat.customServerAiStep</c>. Resting, it stays while the block above is a redstone conductor and no
    /// player is within four blocks, turning its head now and then. Flying, it picks a target within about
    /// six blocks whenever it has none, one tick in thirty, or on arriving, and accelerates a tenth of the
    /// way towards half a block a tick on each axis; one tick in a hundred it hangs from a conductor above.
    /// </summary>
    public class FlightGoal(Bat bat) : Goal {
        public override bool CanUse() => true;

        public override bool RequiresUpdateEveryTick => true;

        public override void Tick() {
            if (bat.World is not { } world) {
                return;
            }

            Vec3<int> pos = bat.Position.ToBlockPos();
            Vec3<int> above = new(pos.X, pos.Y + 1, pos.Z);
            if (bat.Resting) {
                if (world.GetBlockOr(above, Block.Air).RedstoneConductor) {
                    if (bat.Random.NextInt(200) == 0) {
                        bat.HeadYaw = Angle.FromDegrees(bat.Random.NextInt(360));
                    }

                    if (NearestPlayer(world) != null) {
                        bat.WakeUp(world, pos);
                    }
                }
                else {
                    bat.WakeUp(world, pos);
                }

                return;
            }

            if (bat.TargetPosition is { } target && (!world.GetBlockOr(target, Block.Air).Air || target.Y <= world.MinY)) {
                bat.TargetPosition = null;
            }

            if (bat.TargetPosition == null || bat.Random.NextInt(30) == 0 || CloserToCenterThan(bat.TargetPosition.Value, bat.Position, 2.0)) {
                int dx = bat.Random.NextInt(7) - bat.Random.NextInt(7);
                double dy = bat.Random.NextInt(6) - 2.0;
                int dz = bat.Random.NextInt(7) - bat.Random.NextInt(7);
                bat.TargetPosition = new Vec3<int>(Mth.Floor(bat.Position.X + dx), Mth.Floor(bat.Position.Y + dy), Mth.Floor(bat.Position.Z + dz));
            }

            Vec3<int> to = bat.TargetPosition.Value;
            double xd = to.X + 0.5 - bat.Position.X;
            double yd = to.Y + 0.1 - bat.Position.Y;
            double zd = to.Z + 0.5 - bat.Position.Z;
            Vec3<double> movement = bat.Velocity;
            Vec3<double> updated = new(
                movement.X + (Math.Sign(xd) * 0.5 - movement.X) * 0.1f,
                movement.Y + (Math.Sign(yd) * 0.7f - movement.Y) * 0.1f,
                movement.Z + (Math.Sign(zd) * 0.5 - movement.Z) * 0.1f);
            bat.Velocity = updated;
            float yRotD = (float)(Mth.Atan2(updated.Z, updated.X) * Ai.Control.MoveControl.RadToDeg) - 90.0f;
            float rotDiff = Mth.WrapDegrees(yRotD - bat.Yaw.DegreesF);
            bat.Zza = 0.5f;
            bat.Yaw = Angle.FromDegrees(bat.Yaw.DegreesF + rotDiff);
            if (bat.Random.NextInt(100) == 0 && world.GetBlockOr(above, Block.Air).RedstoneConductor) {
                bat.Resting = true;
            }
        }

        /// <summary><c>Level.getNearestPlayer(BAT_RESTING_TARGETING, bat)</c>.</summary>
        private Player? NearestPlayer(World world) {
            Player? best = null;
            double bestSqr = -1.0;
            foreach (Player player in world.Players) {
                if (!RestingTargeting.Test(bat, player)) {
                    continue;
                }

                double d = DistanceSqr(player.Position, bat.Position);
                if (bestSqr == -1.0 || d < bestSqr) {
                    bestSqr = d;
                    best = player;
                }
            }

            return best;
        }

        private static bool CloserToCenterThan(Vec3<int> block, Vec3<double> pos, double distance) {
            return DistanceSqr(new Vec3<double>(block.X + 0.5, block.Y + 0.5, block.Z + 0.5), pos) < distance * distance;
        }

        private static double DistanceSqr(Vec3<double> a, Vec3<double> b) {
            double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return dx * dx + dy * dy + dz * dz;
        }
    }
}
