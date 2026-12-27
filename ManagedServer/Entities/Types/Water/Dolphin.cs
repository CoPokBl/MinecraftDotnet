using ManagedServer.Ai.Control;
using ManagedServer.Ai.Goals;
using ManagedServer.Ai.Navigation;
using ManagedServer.Damage;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Fluids;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// Vanilla's <c>Dolphin</c>: smooth swimming, breaching navigation, four minutes of air that runs down only
/// while its eyes are under water, and two minutes of moisture out of it. Following a swimming player,
/// treasure hunting, jumping out of the water and playing with items are left out.
/// </summary>
public class Dolphin : AgeableWaterCreature, IWaterBreather {
    public const int MaxDolphinAir = 4800;
    public const int TotalMoisture = 2400;

    public Dolphin(IEntityType? type = null) : base(type ?? EntityType.Dolphin, new DolphinMeta(GotFish: false, Moistness: TotalMoisture)) {
        Meta = Meta with { AirTicks = MaxDolphinAir };
    }

    public int Moistness {
        get => ((DolphinMeta)Meta).Moistness ?? TotalMoisture;
        set {
            if (value != Moistness) {
                Meta = (DolphinMeta)Meta with { Moistness = value };
            }
        }
    }

    public bool GotFish {
        get => ((DolphinMeta)Meta).GotFish ?? false;
        set => Meta = (DolphinMeta)Meta with { GotFish = value };
    }

    protected override MoveControl CreateMoveControl() => new SmoothSwimmingMoveControl(this, 85, 10, 0.02f, 0.1f, true);

    protected override LookControl CreateLookControl() => new SmoothSwimmingLookControl(this, 10);

    protected override PathNavigation CreateNavigation(World world) => new WaterBoundPathNavigation(this, world);

    /// <summary><c>Dolphin.travelInWater</c>: its own speed as thrust, and a sink with no target.</summary>
    public override void TravelInWater(World world, Vec3<double> input, double baseGravity, bool isFalling, double oldY) {
        EntityPhysics.MoveRelative(this, Speed, input);
        EntityPhysics.Move(world, this, Velocity);
        Velocity *= 0.9;
        if (Target == null) {
            Velocity = Velocity.AddY(-0.005);
        }
    }

    /// <summary>
    /// What <c>LivingEntity.baseTick</c> does with a dolphin's air, its own <c>handleAirSupply</c> being empty:
    /// a point a tick lost with its eyes under water, drowning at minus twenty, and four a tick back out of it.
    /// Oxygen bonus is not modelled, so no tick is spared.
    /// </summary>
    void IWaterBreather.HandleAirSupply(int preTickAirSupply) {
        if (World is not { } world || !IsAlive) {
            return;
        }

        int air = IWaterBreather.AirSupplyOf(this);
        if (EntityFluids.IsEyeIn(world, this, FluidKind.Water, ScaledEyeHeight)) {
            air--;
            if (air == -20) {
                air = 0;
                Damage(new DamageSource(DamageType.Drown), 2.0f);
            }
        }
        else if (air < MaxDolphinAir) {
            air = Math.Min(air + 4, MaxDolphinAir);
        }

        IWaterBreather.SetAirSupply(this, air);
    }

    /// <summary>
    /// The moisture half of <c>Dolphin.tick</c>: out of water it dries, takes a point a tick once dry, and
    /// flops about on the ground.
    /// </summary>
    public override void TickTail(World world) {
        base.TickTail(world);
        if (NoAi) {
            IWaterBreather.SetAirSupply(this, MaxDolphinAir);
            return;
        }

        if (IsInWater) {
            Moistness = TotalMoisture;
            return;
        }

        Moistness--;
        if (Moistness <= 0) {
            Damage(new DamageSource(DamageType.DryOut), 1.0f);
        }

        if (OnGround) {
            float dx = (Random.NextFloat() * 2.0f - 1.0f) * 0.2f;
            float dz = (Random.NextFloat() * 2.0f - 1.0f) * 0.2f;
            Velocity += new Vec3<double>(dx, 0.5, dz);
            Yaw = Angle.FromDegrees(Random.NextFloat() * 360.0f);
            OnGround = false;
        }
    }

    /// <summary>
    /// <c>BreathAirGoal</c>: under 140 air, head for the first block of the eight above that holds air,
    /// thrusting along the inputs every tick.
    /// </summary>
    public class BreathAirGoal : Goal {
        private readonly Mob _mob;

        public BreathAirGoal(Mob mob) {
            _mob = mob;
            SetFlags(GoalFlag.Move | GoalFlag.Look);
        }

        public override bool CanUse() => IWaterBreather.AirSupplyOf(_mob) < 140;

        public override bool IsInterruptable => false;

        public override void Start() {
            _mob.Navigation.Stop();
            FindAirPosition();
        }

        private void FindAirPosition() {
            World world = _mob.World!;
            Vec3<int> pos = _mob.Position.ToBlockPos();
            Vec3<int>? destination = null;
            for (int y = pos.Y; y <= pos.Y + 8; y++) {
                Vec3<int> candidate = new(pos.X, y, pos.Z);
                if (GivesAir(world, candidate)) {
                    destination = candidate;
                    break;
                }
            }

            Vec3<int> to = destination ?? new Vec3<double>(_mob.Position.X, _mob.Position.Y + 8.0, _mob.Position.Z).ToBlockPos();
            _mob.Navigation.MoveTo(to.X, to.Y + 1, to.Z, 1.0);
        }

        public override void Tick() {
            FindAirPosition();
            EntityPhysics.MoveRelative(_mob, 0.02f, new Vec3<double>(_mob.Xxa, _mob.Yya, _mob.Zza));
            EntityPhysics.Move(_mob.World!, _mob, _mob.Velocity);
        }

        private static bool GivesAir(World world, Vec3<int> pos) {
            Minecraft.Data.Blocks.IBlock block = world.GetBlockOr(pos, Block.Air);
            return (EntityPhysics.FluidAt(world, pos) == FluidKind.Empty || block.Identifier == Block.BubbleColumn.Identifier)
                   && block.PathfindableLand;
        }
    }
}
