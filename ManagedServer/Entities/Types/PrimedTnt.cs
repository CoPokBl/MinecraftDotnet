using ManagedServer.Explosions;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Packets;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Shapes;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types;

/// <summary>
/// Vanilla's <c>PrimedTnt</c>. It ticks itself, movement included, rather than leaving its movement to
/// <c>PhysicsFeature</c>: the client simulates a primed TNT on its own whatever the server does, so one
/// that only moved with a feature registered would explode somewhere the player never saw it.
/// <p/>
/// Not ported from the tick: <c>handlePortal</c> (so the portal damage calculator, which spares a
/// nether portal, is never chosen), the inside block half of <c>applyEffectsFromBlocks</c> and
/// <c>updateFluidInteraction</c>, so it is neither slowed by a cobweb nor carried by flowing water.
/// </summary>
public class PrimedTnt : Entity, IExplosionSource, IExplosionTarget {
    /// <summary><c>DEFAULT_FUSE_TIME</c>.</summary>
    public const int DefaultFuseTime = 80;

    /// <summary><c>DEFAULT_EXPLOSION_POWER</c>.</summary>
    public const float DefaultExplosionPower = 4.0f;

    public PrimedTnt() : base(EntityType.Tnt, new PrimedTntMeta(DefaultFuseTime, Block.Tnt)) {
        // EntityDimensions.makeBoundingBox halves the float width before widening it. The client runs
        // this entity's physics itself, so a box 1e-8 wider than vanilla's stops it short of a wall.
        double halfWidth = BbWidth / 2.0f;
        BoundingBox = new Aabb(new Vec3<double>(-halfWidth, 0.0, -halfWidth),
            new Vec3<double>(halfWidth * 2.0, BbHeight, halfWidth * 2.0));
    }

    /// <summary>
    /// <c>PrimedTnt(Level, x, y, z, owner)</c>: an eighty tick fuse and a hop in a random direction, drawn
    /// from the world's random.
    /// </summary>
    public PrimedTnt(World world, Vec3<double> position, LivingEntity? owner) : this() {
        Position = position;
        LastTickPosition = position;
        double rot = world.Random.NextDouble() * (float)(Math.PI * 2);
        Velocity = new Vec3<double>(-Math.Sin(rot) * 0.02, 0.2f, -Math.Cos(rot) * 0.02);
        Fuse = DefaultFuseTime;
        Owner = owner;
    }

    public new PrimedTntMeta Meta {
        get => (PrimedTntMeta)base.Meta;
        set => base.Meta = value;
    }

    /// <summary><c>DATA_FUSE_ID</c>, which the client flashes the block by.</summary>
    public int Fuse {
        get => Meta.FuseTime ?? DefaultFuseTime;
        set => Meta = Meta with { FuseTime = value };
    }

    /// <summary><c>DATA_BLOCK_STATE_ID</c>, what is drawn.</summary>
    public IBlock BlockState {
        get => Meta.Block ?? Block.Tnt;
        set => Meta = Meta with { Block = value };
    }

    /// <summary>Who lit it, which the explosion is credited to.</summary>
    public LivingEntity? Owner { get; set; }

    /// <summary>Saved, as upstream, only when it is not <see cref="DefaultExplosionPower"/>.</summary>
    public float ExplosionPower { get; set; } = DefaultExplosionPower;

    LivingEntity? IExplosionSource.ExplosionOwner => Owner?.World == World ? Owner : null;

    /// <summary><c>PrimedTnt.getRandomShortFuse</c>, the fuse of one lit by another explosion.</summary>
    public static int RandomShortFuse(int fuse, RandomSource random) {
        return random.NextInt(Math.Max(1, fuse / 4)) + fuse / 8;
    }

    /// <summary><c>PrimedTnt.tick</c>.</summary>
    protected override void Tick() {
        if (World is { } world && world.IsChunkLoaded(World.GetChunkPos(Position))) {
            LastTickPosition = Position;
            TickPrimed(world);
        }

        if (World != null) {
            base.Tick();
        }
    }

    private void TickPrimed(World world) {
        if (Meta.NoGravity != true) {
            Velocity = Velocity.SubtractY(Type.Acceleration);
        }

        EntityPhysics.Move(world, this, Velocity);
        StepOn(world);

        // getAirDrag is the float 0.98, widened by scale.
        Velocity *= (double)Type.AirDrag;
        if (OnGround) {
            Velocity = new Vec3<double>(Velocity.X * 0.7, Velocity.Y * -0.5, Velocity.Z * 0.7);
        }

        int fuse = Fuse - 1;
        Fuse = fuse;
        if (fuse <= 0) {
            Despawn();
            Explode(world);
        }
    }

    /// <summary>
    /// The <c>stepOn</c> half of <c>applyEffectsFromBlocks</c>. Of the blocks that override it only
    /// <c>SlimeBlock</c> changes how something that is not alive moves.
    /// </summary>
    private void StepOn(World world) {
        if (!OnGround) {
            return;
        }

        IBlock below = world.GetBlockOr(EntityPhysics.OnPosLegacy(world, this), Block.Air);
        double absDeltaY = Math.Abs(Velocity.Y);
        if (BlockClasses.Is(below.Identifier, BlockClass.SlimeBlock) && absDeltaY < 0.1) {
            double scale = 0.4 + absDeltaY * 0.2;
            Velocity = new Vec3<double>(Velocity.X * scale, Velocity.Y, Velocity.Z * scale);
        }
    }

    /// <summary>
    /// <c>PrimedTnt.explode</c>, a sixteenth of the way up the box. Nothing happens with
    /// <c>tnt_explodes</c> off, though the entity is gone either way.
    /// </summary>
    private void Explode(World world) {
        if (!world.Server.GameRules.TntExplodes) {
            return;
        }

        Vec3<double> center = Position.WithY(Position.Y + BbHeight * 0.0625);
        world.Explode(this, center, ExplosionPower, ExplosionInteraction.Tnt);
    }

    /// <summary><c>PrimedTnt.hurtServer</c> is final and answers false: an explosion pushes it and nothing else.</summary>
    bool IExplosionTarget.HurtByExplosion(World world, Damage.DamageSource source, float amount) => false;

    /// <summary>The add entity packet carries the hop, which the client starts simulating from.</summary>
    public override MinecraftPacket[] GenerateSpawnEntityPackets() {
        return [
            new ClientBoundSpawnEntityPacket {
                EntityType = Type,
                Uuid = Uuid,
                Id = NetId,
                Position = Position,
                Pitch = Pitch,
                Yaw = Yaw,
                HeadYaw = HeadYaw,
                Data = Meta.GetObjectData(),
                Velocity = Velocity
            },
            new ClientBoundSetEntityMetadataPacket {
                EntityId = NetId,
                Meta = Meta
            }
        ];
    }
}
