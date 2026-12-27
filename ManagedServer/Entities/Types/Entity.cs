using System.Diagnostics;
using ManagedServer.Events;
using ManagedServer.Events.Types;
using ManagedServer.Features;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft;
using Minecraft.Data.Attributes;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Implementations;
using Minecraft.Implementations.Events;
using Minecraft.Implementations.Server.Events;
using Minecraft.Implementations.Tags;
using Minecraft.Packets;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Shapes;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types;

public class Entity : MappedTaggable, IViewable, IFeatureScope {
    public Guid Uuid = Guid.NewGuid();
    public readonly IEntityType Type;
    public Vec3<double> Position = Vec3<double>.Zero;
    public Angle Pitch = Angle.Zero;
    public Angle Yaw = Angle.Zero;

    /// <summary>
    /// Where the entity is looking, vanilla's <c>yHeadRot</c>, as opposed to <see cref="Yaw"/> which is
    /// where its body points. They differ only for something that turns its head separately: a mob's
    /// look control writes this and its body rotation control drags <see cref="Yaw"/> after it.
    /// <p/>
    /// Unset it reads as <see cref="Yaw"/>, which is what a player is. Their client reports one
    /// rotation and vanilla keeps it as both, so nothing on the player path has to maintain this.
    /// </summary>
    public Angle HeadYaw {
        get => _headYaw ?? Yaw;
        set => _headYaw = value;
    }

    private Angle? _headYaw;

    /// <summary>
    /// The wire form of the rotation last sent to viewers, or null if none has been. <c>ServerEntity</c>
    /// upstream decides which movement packet to send by diffing against what it last sent rather than
    /// from what the mover passed it, and <see cref="IEntityManager.MoveEntity"/> does the same, so
    /// these are written wherever a rotation goes out.
    /// </summary>
    internal byte? LastSentYaw, LastSentPitch, LastSentHeadYaw;


    public Aabb BoundingBox { get; set; }

    /// <summary>
    /// <c>Entity.getBbWidth</c>. A float, because vanilla's is: the pathfinder does
    /// <c>floor(width + 1)</c> and <c>width / 2</c> in float, and the AI compares against float
    /// literals like 0.5 and 1.0.
    /// </summary>
    public virtual float BbWidth => (float)Type.Width;

    /// <summary><c>Entity.getBbHeight</c>, a float for the same reason.</summary>
    public virtual float BbHeight => (float)Type.Height;

    public Func<Player, bool> ViewableRule {
        get;
        set {
            field = value;
            UpdateViewers();
        }
    } = _ => true;

    /// <summary>
    /// Entity data, sent to whoever is watching this entity and <b>never to the entity itself</b>.
    /// <p/>
    /// That is vanilla: <c>ChunkMap.TrackedEntity.updatePlayer</c> returns early for
    /// <c>player == this.entity</c>, so a player is never in their own <c>seenBy</c> and
    /// <c>ServerEntity.sendChanges</c> never reaches them. The one place vanilla goes out of its way
    /// to include the entity is <c>sendToTrackingPlayersAndSelf</c>, which is the damage event and
    /// not this.
    /// <p/>
    /// Sending it to the player as well is not the harmless extra it looks like. Health rides in here
    /// (index 9), and the client's own health is read straight off this data, so a player who is told
    /// their own health this way is already at the new value by the time
    /// <see cref="ClientBoundSetHealthPacket"/> arrives. <c>LocalPlayer.hurtTo</c> works out the hit
    /// from the difference, sees zero, and skips the hurt flash and camera tilt it exists to play.
    /// That is the whole of the client's feedback for any hit that does not broadcast a damage event,
    /// which is every hit topped up inside the invulnerable window.
    /// </summary>
    public EntityMeta Meta {
        get;
        set {
            field = value;
            SendToViewers(new ClientBoundSetEntityMetadataPacket {
                EntityId = NetId,
                Meta = field
            });
        }
    } = null!;

    public bool Crouching {
        get;

        set {
            if (field == value) {
                return;
            }

            Meta = Meta with {
                Pose = value ? EntityPose.Sneaking : EntityPose.Standing,
                Status = value ? EntityStatus.Sneaking : EntityStatus.None
            };
            field = value;
        }
    }

    /// <summary>
    /// Vanilla's <c>isSprinting</c>/<c>setSprinting</c>, the <see cref="EntityStatus.Sprinting"/> bit.
    /// It is what decides whether a jump gets its forward nudge.
    /// <p/>
    /// Unlike <see cref="Crouching"/> above, this keeps the other status bits: clearing it does not
    /// put out a burning entity.
    /// </summary>
    public bool Sprinting {
        get => ((Meta.Status ?? EntityStatus.None) & EntityStatus.Sprinting) != 0;

        set {
            EntityStatus status = Meta.Status ?? EntityStatus.None;
            EntityStatus updated = value ? status | EntityStatus.Sprinting : status & ~EntityStatus.Sprinting;
            if (updated == status) {
                return;
            }

            Meta = Meta with {
                Status = updated
            };
        }
    }

    /// <summary>
    /// How many ticks this entity has been ticked for, vanilla's <c>tickCount</c>. Vanilla increments
    /// it in <c>ServerLevel.tickNonPassenger</c> <b>before</b> <c>Entity.tick</c>, so it reads one on
    /// the first tick rather than zero, and <see cref="Tick"/> does the same.
    /// <p/>
    /// It is not decoration: mob AI reselects its goals on <c>(TickCount + NetId) % 2</c> with a
    /// <c>TickCount &gt; 1</c> guard, so the offset by entity id is what spreads that cost across
    /// ticks, and a timestamp compared against it (<see cref="LivingEntity.LastHurtByMobTimestamp"/>)
    /// is how vanilla asks whether something happened again rather than how long ago it happened.
    /// </summary>
    public int TickCount { get; set; }

    /// <summary>
    /// The entity's own randomness, vanilla's <c>Entity.random</c>. It is a
    /// <see cref="LegacyRandomSource"/> rather than <see cref="Random"/> so that a sequence can be
    /// reproduced from a seed and diffed against the jar; set it to one with a known seed to make
    /// anything random driven deterministic in a test.
    /// </summary>
    public RandomSource Random { get; set; } = LegacyRandomSource.Create();

    /// <summary>
    /// Where the entity was at the start of the tick, vanilla's <c>xo</c>/<c>yo</c>/<c>zo</c>. Written
    /// by <c>EntityPhysics.Tick</c> before anything moves, which is where vanilla's
    /// <c>setOldPosAndRot</c> runs. Anything asking "did it move this tick" measures against this.
    /// </summary>
    public Vec3<double> LastTickPosition { get; set; } = Vec3<double>.Zero;

    private Vec3<double> _lastVelocity = Vec3<double>.Zero;
    public virtual Vec3<double> Velocity { get; set; } = Vec3<double>.Zero;  // units: m/(1/20)s

    public virtual bool OnGround { get; set; }

    #region physics_state
    // Written by PhysicsFeature via ManagedServer.Physics.EntityPhysics, mirroring the flags vanilla
    // keeps on Entity. They stay at their defaults for an entity nothing is simulating.

    /// <summary>Whether the last move was clipped on X or Z.</summary>
    public bool HorizontalCollision { get; set; }

    /// <summary>Whether the last move was clipped on Y.</summary>
    public bool VerticalCollision { get; set; }

    /// <summary>
    /// <c>Entity.getLightLevelDependentMagicValue</c>: the light at the eye, curved and lifted by the
    /// dimension's ambient light, zero in a chunk that is not loaded. What a spider and an enderman read
    /// to decide it is day.
    /// </summary>
    public virtual float LightLevelDependentMagicValue {
        get {
            if (World is not { } world) {
                return 0.0f;
            }

            int x = Mth.Floor(Position.X);
            int z = Mth.Floor(Position.Z);
            if (!world.IsChunkLoaded(new Vec2<int>(x >> 4, z >> 4))) {
                return 0.0f;
            }

            return Monsters.Monster.LevelLightLevelDependentMagicValue(world,
                new Vec3<int>(x, Mth.Floor(Position.Y + (float)Type.EyeHeight), z));
        }
    }

    /// <summary>Whether the last move was clipped on Y while moving downwards, i.e. the entity landed.</summary>
    public bool VerticalCollisionBelow { get; set; }

    /// <summary>
    /// The block the entity is standing on, which is not always the one below its centre: vanilla picks
    /// the nearest block its feet actually rest on, which is what makes standing on the edge of an ice
    /// block still slide. Null when the entity is not on the ground.
    /// </summary>
    public Vec3<int>? SupportingBlockPos { get; set; }

    /// <summary>Vanilla's <c>onGroundNoBlocks</c>: on the ground with nothing found underneath.</summary>
    internal bool OnGroundNoBlocks;

    /// <summary>
    /// Vanilla's <c>fallDistance</c>: how far the entity has fallen since it was last on the ground,
    /// in blocks. <c>EntityPhysics.CheckFallDamage</c> keeps it, from the movement it works out for a
    /// simulated entity and from the movement its client reports for a player, and clears it on the
    /// landing that ends a fall. What that landing costs is <c>FallDamageFeature</c>'s business.
    /// </summary>
    public double FallDistance { get; set; }

    #endregion

    public virtual SnapshotList<Player> Players { get; } = new();  // for ScopedFeature
    public ManagedMinecraftServer Server => World.ThrowIfNull().Server;
    public FeatureHandler FeatureHandler { get; }
    public EventNode<IServerEvent> Events { get; } = new();
    
    // these should be set by an entity tracker
    // not doing so is unsupported and will cause issues.
    public int NetId { get; internal set; } = -1;

    /// <summary>
    /// The manager this entity is registered with, or null when it is in no world. Backed by a field
    /// rather than an auto property because <see cref="Despawn"/> claims it with an interlocked
    /// exchange, which is what makes despawning idempotent across threads.
    /// </summary>
    public IEntityManager? Manager {
        get => _manager;
        private set => _manager = value;
    }

    private IEntityManager? _manager;

    public World? World { get; private set; }

    private readonly Dictionary<IAttribute, (double Base, List<AttributeModifier> Modifiers)> _attributes = [];

    public Entity(IEntityType type, EntityMeta? meta = null) {
        Type = type;
        FeatureHandler = new FeatureHandler(this);
        
        // EntityDimensions.makeBoundingBox halves the width in float, so a 1.4 wide spider stops against a
        // wall at 0.699999988 from its centre, not 0.7.
        float width = (float)Type.Width;
        float height = (float)Type.Height;
        BoundingBox = new Aabb(new Vec3<double>(width * -0.5, 0.0, width * -0.5), new Vec3<double>(width, height, width));

        if (meta == null) {
            // guess the meta type based on the entity type
            // we set this so that you can do:
            // entity.Meta = (MetaType)entity.Meta with { ... };
            // otherwise the cast wouldn't work
            if (type.Identifier == EntityType.Player.Identifier) {
                Meta = new PlayerMeta();
            } else if (type.Identifier == EntityType.Arrow.Identifier) {
                Meta = new ArrowMeta();
            } else if (type.Identifier == EntityType.ArmorStand.Identifier) {
                Meta = new ArmorStandMeta();
            } else if (type.Identifier == EntityType.AreaEffectCloud.Identifier) {
                Meta = new AreaEffectCloudMeta();
            } else if (type.Identifier == EntityType.FallingBlock.Identifier) {
                Meta = new FallingBlockMeta();
            } else if (type.Identifier == EntityType.Item.Identifier) {
                Meta = new ItemMeta();
            } else if (type.Identifier == EntityType.Painting.Identifier) {
                Meta = new PaintingMeta();
            } else if (type.Identifier == EntityType.EndCrystal.Identifier) {
                Meta = new EndCrystalMeta();
            } else if (type.Identifier == EntityType.ExperienceOrb.Identifier) {
                Meta = new ExperienceOrbMeta();
            } else if (type.Identifier == EntityType.EyeOfEnder.Identifier) {
                Meta = new EyeOfEnderMeta();
            } else if (type.Identifier == EntityType.Fireball.Identifier) {
                Meta = new FireballMeta();
            } else if (type.Identifier == EntityType.FireworkRocket.Identifier) {
                Meta = new FireworkRocketMeta();
            } else if (type.Identifier == EntityType.FishingBobber.Identifier) {
                Meta = new FishingBobberMeta();
            } else if (type.Identifier == EntityType.Interaction.Identifier) {
                Meta = new InteractionMeta();
            } else if (type.Identifier == EntityType.ItemFrame.Identifier) {
                Meta = new ItemFrameMeta();
            } else if (type.Identifier == EntityType.Item.Identifier) {
                Meta = new ItemMeta();
            } else {
                Meta = new EntityMeta();
            }
        }
        else {
            Meta = meta;
        }

        Events.AddListener<ServerTickEvent>(_ => Tick());
    }

    /// <summary>
    /// A unit vector pointing in the direction that the player is facing.
    /// </summary>
    public Vec3<double> Direction {
        get {
            double rotX = Yaw.Radians;
            double rotY = Pitch.Radians;
            double xz = Math.Cos(rotY);
            return new Vec3<double>(-xz * Math.Sin(rotX), -Math.Sin(rotY), xz * Math.Cos(rotX));
        }
    }

    protected virtual void Tick() {
        // Vanilla counts the tick before running it, in ServerLevel.tickNonPassenger rather than in
        // Entity.tick, so anything reading TickCount during a tick sees the number of that tick.
        TickCount++;

        // Check for changed properties
        if (_lastVelocity != Velocity) {
            SendToViewers(new ClientBoundSetEntityVelocityPacket {
                EntityId = NetId,
                Velocity = Velocity
            });
            _lastVelocity = Velocity;
        }
    }

    public virtual MinecraftPacket[] GenerateSpawnEntityPackets() {
        return [new ClientBoundSpawnEntityPacket {
            EntityType = Type,
            Uuid = Uuid,
            Id = NetId,
            Position = Position,
            Pitch = Pitch,
            Yaw = Yaw,
            HeadYaw = HeadYaw,
            Data = Meta.GetObjectData(),
            Velocity = Vec3<double>.Zero
        }, new ClientBoundSetEntityMetadataPacket {
            EntityId = NetId,
            Meta = Meta
        }];
    }

    /// <summary>
    /// Apply server side movement to entity.
    /// </summary>
    /// <param name="newPos">Their new position.</param>
    /// <param name="yaw">Their new yaw.</param>
    /// <param name="pitch">Their new pitch.</param>
    /// <param name="forceTeleport">Whether to force this method to use the Teleport packet.</param>
    public void Move(Vec3<double> newPos, Angle? yaw = null, Angle? pitch = null, bool forceTeleport = false) {
        EntityMoveEvent e = new() {
            Entity = this,
            NewPos = newPos,
            World = World!
        };
        Events.CallEvent(e);

        if (forceTeleport) {
            Manager?.TeleportEntity(this, newPos, yaw ?? Angle.Zero, pitch ?? Angle.Zero);
        }
        else Manager?.MoveEntity(this, newPos, yaw, pitch);
        Position = newPos;

        if (yaw != null) {
            Yaw = yaw.Value;
        }

        if (pitch != null) {
            Pitch = pitch.Value;
        }
    }

    public void Teleport(PlayerPosition pos) {
        Teleport(pos.Position, pos.Yaw, pos.Pitch);
    }

    public virtual void Teleport(Vec3<double> pos, Angle? yaw = null, Angle? pitch = null) {
        Move(pos, yaw, pitch, true);
    }

    public virtual void SetWorld(World? world) {
        Manager?.BaseEventNode.RemoveChild(Events);

        World?.Entities.Despawn(this);
        world?.Entities.Register(this, NetId == -1 ? null : NetId);  // this ensures that Manager will not be null (it sets it)
        World = world;
        Manager = world?.Entities;

        if (world == null) {
            return;
        }

        Debug.Assert(Manager != null, nameof(Manager) + " != null");
        Manager?.BaseEventNode.AddChild(Events, serverEvent => {
            return serverEvent switch {
                IEntityEvent ev => ev.Entity == this,
                IPermissionHolderEvent he => he.PermissionHolder == this,
                _ => true
            };
        });

        AfterEnteringWorld(world);

        // Announced last, so a listener sees a fully wired entity: registered with the manager, World
        // and Manager set, its event node attached, and whatever the subclass needed to build already
        // built.
        world.Events.CallEvent(new EntitySpawnEvent {
            Entity = this,
            World = world
        });
    }

    /// <summary>
    /// Where a subclass builds whatever it needs a world for. It runs after the entity is wired up
    /// and before <see cref="EntitySpawnEvent"/>, which is what lets a feature listening for that
    /// event find a mob's navigation already there.
    /// </summary>
    protected virtual void AfterEnteringWorld(World world) { }

    /// <summary>
    /// Takes the entity out of its world and tells whoever could see it. Safe to call twice and safe
    /// to call on an entity that was never spawned, both of which happen on a disconnect: the tick
    /// thread and the network thread can notice a dead connection at the same moment, and a
    /// connection that dies mid login belongs to a player who never reached a world.
    /// <p/>
    /// The manager is claimed with an interlocked exchange, so exactly one caller does the work. It is
    /// still passed to <see cref="IEntityManager.Despawn"/> after being cleared here, because the
    /// remove packet has to reach the viewers this entity had a moment ago.
    /// </summary>
    public void Despawn() {
        IEntityManager? manager = Interlocked.Exchange(ref _manager, null);
        if (manager == null) {
            return;
        }

        World = null;
        manager.BaseEventNode.RemoveChild(Events);
        manager.Despawn(this);
    }

    /// <summary>
    /// Play the hurt animation. (Flash red)
    /// </summary>
    public void Hurt() {
        SendToSelfAndViewers(new ClientBoundHurtAnimationPacket {
            EntityId = NetId,
            Yaw = Angle.Zero
        });
    }
    
    public void AddAttributeModifier(IAttribute attribute, AttributeModifier modifier) {
        if (!_attributes.TryGetValue(attribute, out (double Base, List<AttributeModifier> Modifiers) value)) {
            value = (Type.DefaultAttributeValue(attribute), []);
            _attributes[attribute] = value;
        }
        
        (double baseValue, List<AttributeModifier> modifiers) = value;
        if (modifiers.Any(m => m.Id == modifier.Id)) {
            throw new InvalidOperationException($"Attribute modifier with name {modifier.Id} already exists for attribute {attribute.Identifier}.");
        }
        
        modifiers.Add(modifier);
        _attributes[attribute] = (baseValue, modifiers);
        
        SendAttributeUpdate(attribute);  // send update to viewers
    }
    
    public bool RemoveAttributeModifier(IAttribute attribute, Identifier id) {
        if (!_attributes.TryGetValue(attribute, out (double Base, List<AttributeModifier> Modifiers) value)) {
            return false;  // no modifiers to remove
        }
        
        List<AttributeModifier> modifiers = value.Modifiers;
        if (modifiers.RemoveAll(m => m.Id == id) > 0) {
            _attributes[attribute] = (value.Base, modifiers);
            SendAttributeUpdate(attribute);  // send update to viewers
            return true;  // modifier was removed
        }
        
        return false;  // modifier not found
    }
    
    public void ClearAttributeModifiers(IAttribute attribute) {
        if (!_attributes.TryGetValue(attribute, out (double Base, List<AttributeModifier> Modifiers) value)) {
            return;  // no modifiers to clear
        }
        
        _attributes[attribute] = (value.Base, []);
        SendAttributeUpdate(attribute);  // send update to viewers
    }
    
    public void ClearAttributeModifiers() {
        foreach (KeyValuePair<IAttribute, (double Base, List<AttributeModifier> Modifiers)> kvp in _attributes) {
            _attributes[kvp.Key] = (kvp.Value.Base, []);
        }
        SendAttributeUpdates();  // send updates for all attributes
    }
    
    public void SetAttributeBaseValue(IAttribute attribute, double baseValue) {
        if (!_attributes.TryGetValue(attribute, out (double Base, List<AttributeModifier> Modifiers) value)) {
            value = (Type.DefaultAttributeValue(attribute), []);
            _attributes[attribute] = value;
        }
        
        _attributes[attribute] = (baseValue, value.Modifiers);
        SendAttributeUpdate(attribute);  // send update to viewers
    }
    
    public double GetAttributeBaseValue(IAttribute attribute) {
        if (!_attributes.TryGetValue(attribute, out (double Base, List<AttributeModifier> Modifiers) value)) {
            return Type.DefaultAttributeValue(attribute);
        }
        
        return value.Base;
    }
    
    public double GetAttributeValue(IAttribute attribute) {
        if (!_attributes.TryGetValue(attribute, out (double Base, List<AttributeModifier> Modifiers) value)) {
            return Type.DefaultAttributeValue(attribute);
        }
        
        double total = value.Base;
        
        AttributeModifier[] adds = value.Modifiers.Where(m => m.Operation == AttributeOperation.Add).ToArray();
        AttributeModifier[] addsMultBase = value.Modifiers.Where(m => m.Operation == AttributeOperation.AddMultipliedBase).ToArray();
        AttributeModifier[] addsMultTotal = value.Modifiers.Where(m => m.Operation == AttributeOperation.AddMultipliedTotal).ToArray();
        
        if (adds.Length > 0) {
            total += adds.Sum(m => m.Value);
        }
        if (addsMultBase.Length > 0) {
            total += addsMultBase.Sum(m => m.Value * value.Base);
        }
        if (addsMultTotal.Length > 0) {
            total += addsMultTotal.Sum(m => m.Value * total);
        }
        
        return total;
    }
    
    public void SendAttributeUpdate(IAttribute attribute) {
        if (!_attributes.TryGetValue(attribute, out (double Base, List<AttributeModifier> Modifiers) value)) {
            return;  // no modifiers to send
        }
        
        SendToSelfAndViewers(new ClientBoundUpdateAttributesPacket {
            EntityId = NetId,
            Attributes = [
                new AttributeValue(attribute, value.Base, value.Modifiers.ToArray())
            ]
        });
    }
    
    public void SendAttributeUpdates() {
        List<AttributeValue> attributes = [];
        foreach (KeyValuePair<IAttribute, (double Base, List<AttributeModifier> Modifiers)> entry in _attributes) {
            attributes.Add(new AttributeValue(entry.Key, entry.Value.Base, entry.Value.Modifiers.ToArray()));
        }
        
        if (attributes.Count > 0) {
            SendToSelfAndViewers(new ClientBoundUpdateAttributesPacket {
                EntityId = NetId,
                Attributes = attributes.ToArray()
            });
        }
    }
    
    /// <summary>
    /// Method that can be overriden for players.
    /// </summary>
    /// <param name="packets">The packets to send.</param>
    public virtual void SendToSelf(params MinecraftPacket[] packets) {
        
    }
    
    
    public void SendToSelfAndViewers(params MinecraftPacket[] packets) {
        SendToViewers(packets);
        SendToSelf(packets);
    }

    public void SendToViewers(params MinecraftPacket[] packets) {
        Manager?.SendPacketsToViewers(this, packets);
    }
    
    public void UpdateViewers() {
        Manager?.RefreshViewers(this);
    }

    public Player[] GetViewers() {
        return Manager?.GetViewersOf(this) ?? [];
    }
}
