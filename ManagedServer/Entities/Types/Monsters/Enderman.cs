using ManagedServer.Damage;
using ManagedServer.Events;
using ManagedServer.Physics;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>Enderman</c>: the carried block, the two synched flags, the anger it keeps as a
/// <see cref="INeutralMob"/>, the stare check and the teleport itself. What makes it teleport is
/// <c>EndermanTeleportFeature</c>; what hurts it in water is <c>WaterSensitivityFeature</c>. Its goals
/// are in the AI registry and teleport from inside the look goal, as vanilla's do.
/// </summary>
/// <remarks>
/// Rain is never a reason: there is no weather here. A thrown water potion is not modelled, since nothing
/// throws one.
/// </remarks>
public class Enderman : Monster, INeutralMob {
    /// <summary><c>SPEED_MODIFIER_ATTACKING</c>: the float literal widened, added while it has a target.</summary>
    public static readonly AttributeModifier AttackingSpeed = new("minecraft:attacking", 0.15f, AttributeOperation.Add);

    private bool _attackingSpeedApplied;

    public Enderman(IEntityType? type = null)
        : base(type ?? EntityType.Enderman, new EndermanMeta(Optional<IBlock>.Empty, false, false)) {
        Health = (float)GetAttributeValue(Attribute.MaxHealth);
        SetPathfindingMalus(PathType.Water, -1.0f);
    }

    private EndermanMeta EndermanMeta => (EndermanMeta)Meta;

    /// <summary><c>getCarriedBlock</c>/<c>setCarriedBlock</c>, null for nothing. Synched and saved.</summary>
    public IBlock? CarriedBlock {
        get => EndermanMeta.CarriedBlock is { Present: true } carried ? carried.Value : null;
        set => Meta = EndermanMeta with { CarriedBlock = value == null ? Optional<IBlock>.Empty : new Optional<IBlock>(true, value) };
    }

    /// <summary><c>isCreepy</c>, the open mouth: set while it has a target.</summary>
    public bool Creepy {
        get => EndermanMeta.Creepy ?? false;
        private set {
            if (Creepy != value) {
                Meta = EndermanMeta with { Creepy = value };
            }
        }
    }

    /// <summary><c>hasBeenStaredAt</c>: set by the look goal when a stare starts, cleared with the target.</summary>
    public bool StaredAt {
        get => EndermanMeta.StaredAt ?? false;
        set {
            if (StaredAt != value) {
                Meta = EndermanMeta with { StaredAt = value };
            }
        }
    }

    /// <summary>The tick the target last changed to something, <c>targetChangeTime</c>.</summary>
    public int TargetChangeTime { get; private set; }

    /// <summary>
    /// <c>Enderman.setTarget</c>: a target opens the mouth and adds the attacking speed, losing it closes
    /// the mouth and forgets the stare. Judged on what was asked for rather than on what
    /// <see cref="Mob.Target"/> accepted, as vanilla's override is.
    /// </summary>
    public override LivingEntity? Target {
        get => base.Target;
        set {
            base.Target = value;

            if (value == null) {
                TargetChangeTime = 0;
                Creepy = false;
                StaredAt = false;
                if (_attackingSpeedApplied) {
                    RemoveAttributeModifier(Attribute.MovementSpeed, AttackingSpeed.Id);
                    _attackingSpeedApplied = false;
                }
            }
            else {
                TargetChangeTime = TickCount;
                Creepy = true;
                if (!_attackingSpeedApplied) {
                    AddAttributeModifier(Attribute.MovementSpeed, AttackingSpeed);
                    _attackingSpeedApplied = true;
                }
            }
        }
    }

    public override bool IsSensitiveToWater => true;

    #region anger

    public long PersistentAngerEndTime { get; set; } = INeutralMob.NoAngerEndTime;

    public EntityReference? PersistentAngerTarget { get; set; }

    /// <summary><c>PERSISTENT_ANGER_TIME</c>: twenty to thirty nine seconds.</summary>
    public void StartPersistentAngerTimer() {
        ((INeutralMob)this).SetTimeToRemainAngry(Mth.RandomBetweenInclusive(Random, 20 * 20, 39 * 20));
    }

    /// <summary>
    /// The start of <c>Enderman.aiStep</c>. Run from the entity's own tick, which a server tick reaches
    /// before the next AI step either way round.
    /// </summary>
    protected override void Tick() {
        base.Tick();
        if (World is { } world && IsAlive) {
            ((INeutralMob)this).UpdatePersistentAnger(world, true);
        }
    }

    #endregion

    #region stare

    /// <summary>
    /// <c>isBeingStaredBy</c>: a player not wearing a gaze disguise, looking within a cone that narrows
    /// with distance, 0.025 over the distance, at this enderman's eye, with nothing solid in between.
    /// </summary>
    public bool IsBeingStaredBy(Player player) {
        MinecraftRegistry registry = player.Server.Registry;
        Identifier helmet = player.GetEquipmentItem(EquipmentSlot.Helmet).Type.Identifier;
        if (registry.Items.Tags.Contains(registry, MonsterTags.GazeDisguiseEquipment, helmet)) {
            return false;
        }

        return MobGeometry.IsLookingAt(player, this, 0.025, true, MobGeometry.EyeY(this));
    }

    #endregion

    #region teleport

    /// <summary><c>Enderman.teleport()</c>: anywhere in a 64 block cube, landed by <see cref="TeleportTo"/>.</summary>
    public bool Teleport() {
        if (World == null || !IsAlive) {
            return false;
        }

        double x = Position.X + (Random.NextDouble() - 0.5) * 64.0;
        double y = Position.Y + (Random.NextInt(64) - 32);
        double z = Position.Z + (Random.NextDouble() - 0.5) * 64.0;
        return TeleportTo(x, y, z);
    }

    /// <summary>
    /// <c>teleportTowards</c>: sixteen blocks along the line from <paramref name="entity"/>'s eye to this
    /// enderman's middle, reversed, with eight blocks of scatter.
    /// </summary>
    public bool TeleportTowards(Entity entity) {
        Vec3<double> dir = MobGeometry.Normalize(new Vec3<double>(Position.X - entity.Position.X,
            Position.Y + BbHeight * 0.5 - MobGeometry.EyeY(entity), Position.Z - entity.Position.Z));
        double x = Position.X + (Random.NextDouble() - 0.5) * 8.0 - dir.X * 16.0;
        double y = Position.Y + (Random.NextInt(16) - 8) - dir.Y * 16.0;
        double z = Position.Z + (Random.NextDouble() - 0.5) * 8.0 - dir.Z * 16.0;
        return TeleportTo(x, y, z);
    }

    /// <summary><c>repeatedlyTryToTeleport</c>: up to 64 random teleports until one lands.</summary>
    public void RepeatedlyTryToTeleport() {
        for (int i = 0; i < 64; i++) {
            if (Teleport()) {
                return;
            }
        }
    }

    /// <summary>
    /// <c>Enderman.teleport(x, y, z)</c>: <see cref="RandomTeleport"/> avoiding
    /// <c>minecraft:enderman_does_not_teleport_to</c>, then the trail of particles between the two block
    /// positions and the sound at both ends.
    /// </summary>
    public bool TeleportTo(double x, double y, double z) {
        World world = World!;
        Vec3<double> old = LastTickPosition;
        Vec3<int> oldBlock = Position.ToBlockPos();
        MinecraftRegistry registry = world.Server.Registry;

        bool result = RandomTeleport(world, x, y, z, true,
            block => registry.Blocks.Tags.Contains(registry, MonsterTags.EndermanDoesNotTeleportTo, block.Identifier));

        if (result && Meta.Silent != true) {
            Vec3<int> now = Position.ToBlockPos();
            world.GetAudienceOf(World.GetChunkPos(oldBlock)).SendPacket(new ClientBoundWorldEventPacket {
                Event = 2018,
                Location = oldBlock,
                Data = PackDifference(oldBlock, now),
                DisableRelativeVolume = false
            });
            world.PlaySound(SoundType.EndermanTeleport, old, SoundCategory.Hostile);
            world.PlaySound(SoundType.EndermanTeleport, Position, SoundCategory.Hostile);
        }

        return result;
    }

    /// <summary>
    /// <c>LivingEntity.randomTeleport</c>: drop the column to the first block in
    /// <c>minecraft:entities_can_teleport_to</c>, then land there only if the box is clear of blocks and
    /// liquid and holds no invalid state, and <see cref="CanRandomlyTeleportTo"/> agrees. The world border
    /// clamp is left out, as there is no border, and so is the entity half of <c>noCollision</c>.
    /// </summary>
    public bool RandomTeleport(World world, double x, double y, double z, bool showParticles, Func<IBlock, bool> invalid) {
        MinecraftRegistry registry = world.Server.Registry;
        Vec3<int> pos = new Vec3<double>(x, y, z).ToBlockPos();
        if (!world.IsChunkLoaded(World.GetChunkPos(pos))) {
            return false;
        }

        while (pos.Y > world.MinY) {
            pos = pos.WithY(pos.Y - 1);
            IBlock state = world.GetBlockOr(pos, Block.Air);
            if (registry.Blocks.Tags.Contains(registry, MonsterTags.EntitiesCanTeleportTo, state.Identifier)) {
                return CheckPositionAndTeleport(world, x, y, z, showParticles, invalid, state);
            }

            y--;
        }

        return false;
    }

    private bool CheckPositionAndTeleport(World world, double x, double y, double z, bool showParticles,
        Func<IBlock, bool> invalid, IBlock below) {
        if (invalid(below)) {
            return false;
        }

        Box box = new Box(BoundingBox).Translate(x, y, z);
        if (EntityPhysics.HasBlockCollision(world, box) || AnyBlockIn(world, box, block => !FluidState.Of(block).IsEmpty)
            || AnyBlockIn(world, box, invalid) || !CanRandomlyTeleportTo(world, x, y, z)) {
            return false;
        }

        Vec3<double> to = new(x, y, z);
        Teleport(to, Yaw, Pitch);
        LastTickPosition = to;

        if (showParticles) {
            SendToViewers(new ClientBoundEntityEventPacket {
                EntityId = NetId,
                Status = ClientBoundEntityEventPacket.EntityEventType.LivingEntityEnderTeleport
            });
        }

        Navigation.Stop();
        return true;
    }

    /// <summary><c>Enderman.canRandomlyTeleportTo</c>: never onto water.</summary>
    public bool CanRandomlyTeleportTo(World world, double x, double y, double z) {
        Vec3<int> below = new Vec3<double>(x, y, z).ToBlockPos();
        below = below.WithY(below.Y - 1);
        return FluidState.Of(world.GetBlockOr(below, Block.Air)).Kind != FluidKind.Water;
    }

    /// <summary><c>findBlocksIn(aabb)</c>: every block from the floor of the minimum corner to the floor of the maximum, inclusive.</summary>
    private static bool AnyBlockIn(World world, Box box, Func<IBlock, bool> predicate) {
        int minX = Mth.Floor(box.MinX), minY = Mth.Floor(box.MinY), minZ = Mth.Floor(box.MinZ);
        int maxX = Mth.Floor(box.MaxX), maxY = Mth.Floor(box.MaxY), maxZ = Mth.Floor(box.MaxZ);

        for (int x = minX; x <= maxX; x++) {
            for (int y = minY; y <= maxY; y++) {
                for (int z = minZ; z <= maxZ; z++) {
                    if (predicate(world.GetBlockOr(new Vec3<int>(x, y, z), Block.Air))) {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary><c>BlockUtil.clampedPackDifferenceInPosition</c> with all three ranges at 127.</summary>
    public static int PackDifference(Vec3<int> from, Vec3<int> to) {
        int dx = Math.Clamp(to.X - from.X, -127, 127);
        int dy = Math.Clamp(to.Y - from.Y, -127, 127);
        int dz = Math.Clamp(to.Z - from.Z, -127, 127);
        return ((dx + 127) & 255) << 16 | ((dy + 127) & 255) << 8 | ((dz + 127) & 255);
    }

    #endregion

    #region hurt

    /// <summary>
    /// <c>Enderman.hurtServer</c>. A projectile is dodged rather than taken when
    /// <see cref="EndermanHurtEvent"/>'s listener says so, and whatever happens to the hit, a source
    /// without a living attacker is followed by the event's after half, which is where the nine in ten
    /// teleport lives. Without a listener a hit is an ordinary one.
    /// </summary>
    public override bool Damage(DamageSource source, float amount) {
        if (World is not { } world || IsDead || Health <= 0) {
            return base.Damage(source, amount);
        }

        EndermanHurtEvent before = new() { Enderman = this, World = world, Source = source, Stage = EndermanHurtEvent.Phase.Before };
        world.Events.CallEvent(before);
        if (before.Dodged) {
            return false;
        }

        bool result = base.Damage(source, amount);
        world.Events.CallEvent(new EndermanHurtEvent { Enderman = this, World = world, Source = source, Stage = EndermanHurtEvent.Phase.After });
        return result;
    }

    #endregion
}
