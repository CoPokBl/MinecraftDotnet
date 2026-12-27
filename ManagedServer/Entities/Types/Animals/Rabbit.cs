using ManagedServer.Ai.Control;
using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Attributes;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;
using Minecraft.Text;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// Vanilla's <c>Rabbit</c>. It moves only by hopping: its jump control turns every jump request into a
/// fifteen tick hop, its move control sets the speed to zero whenever it is on the ground and not about to
/// hop, and <see cref="CustomServerAiStep"/> starts a hop towards the next node whenever the move control
/// has somewhere to go and the landing delay has run out.
/// </summary>
public class Rabbit : Animal {
    public enum RabbitVariant {
        Brown = 0,
        White = 1,
        Black = 2,
        WhiteSplotched = 3,
        Gold = 4,
        Salt = 5,
        Evil = 99
    }

    private int _jumpTicks;
    private int _jumpDuration;
    private bool _wasOnGround;
    private int _jumpDelayTicks;

    public Rabbit(IEntityType? type = null) : base(type ?? EntityType.Rabbit, new RabbitMeta(RabbitType: 0)) { }

    /// <summary><c>moreCarrotTicks</c>: how long until it wants another carrot.</summary>
    public int MoreCarrotTicks { get; set; }

    public bool WantsMoreFood => MoreCarrotTicks <= 0;

    /// <summary><c>Rabbit.BABY_DIMENSIONS</c>.</summary>
    protected override (float Width, float Height) BabyDimensions => (0.24f, 0.4f);

    public override SoundCategory SoundSource => Variant == RabbitVariant.Evil ? SoundCategory.Hostile : SoundCategory.Neutral;

    public static readonly Identifier RabbitFood = "minecraft:rabbit_food";

    public override bool IsFood(ItemStack stack) => IsIn(stack, RabbitFood);

    public RabbitVariant Variant {
        get => ById(((RabbitMeta)Meta).RabbitType ?? 0);
        set => SetVariant(value);
    }

    /// <summary><c>Variant.BY_ID</c>: sparse, anything unknown is brown.</summary>
    public static RabbitVariant ById(int id) {
        return Enum.IsDefined(typeof(RabbitVariant), id) ? (RabbitVariant)id : RabbitVariant.Brown;
    }

    private static readonly Identifier EvilAttackPower = "minecraft:evil";

    /// <summary>
    /// <c>setVariant</c>. The killer bunny's armour, extra damage and name are set here as upstream; its
    /// hostile goals are added by the AI table when it sees an evil rabbit, since goals are not the class's.
    /// </summary>
    private void SetVariant(RabbitVariant variant) {
        if (variant == RabbitVariant.Evil) {
            SetAttributeBaseValue(Attribute.Armor, 8.0);
            RemoveAttributeModifier(Attribute.AttackDamage, EvilAttackPower);
            AddAttributeModifier(Attribute.AttackDamage, new AttributeModifier(EvilAttackPower, 5.0, AttributeOperation.Add));
            if (Meta.CustomName is not { Present: true }) {
                Meta = Meta with { CustomName = new Optional<TextComponent>(true, TextComponent.Translatable("entity.minecraft.killer_bunny")) };
            }
        }
        else {
            RemoveAttributeModifier(Attribute.AttackDamage, EvilAttackPower);
        }

        Meta = (RabbitMeta)Meta with { RabbitType = (int)variant };
    }

    protected override JumpControl CreateJumpControl() => new RabbitJumpControl(this);

    protected override MoveControl CreateMoveControl() => new RabbitMoveControl(this);

    /// <summary>
    /// <c>Rabbit.setSpeedModifier</c>: both the navigation's and the move control's, keeping the move
    /// control's wanted position. The constructor's call to it is made on entering a world, where the
    /// navigation first exists.
    /// </summary>
    public void SetSpeedModifier(double speed) {
        Navigation.SetSpeedModifier(speed);
        MoveControl.SetWantedPosition(MoveControl.WantedX, MoveControl.WantedY, MoveControl.WantedZ, speed);
    }

    protected override void AfterEnteringWorld(World world) {
        base.AfterEnteringWorld(world);
        SetSpeedModifier(0.0);
    }

    /// <summary>
    /// <c>Rabbit.getJumpPower</c>: 0.3 a hop, 0.2 when strolling, half a block when the next node or the
    /// wanted position is half a block up or the rabbit is against something, as a scale of the 0.42 base.
    /// It replaces the scale <see cref="LivingEntity.JumpFromGround"/> passes, which is always one.
    /// </summary>
    public override float JumpPower(float scale, float blockJumpFactor) {
        float baseJumpPower = 0.3f;
        if (MoveControl.SpeedModifier <= 0.6) {
            baseJumpPower = 0.2f;
        }

        if (Navigation.Path is { IsDone: false } path && path.GetNextEntityPos(this).Y > Position.Y + 0.5) {
            baseJumpPower = 0.5f;
        }

        if (HorizontalCollision || (Jumping && MoveControl.WantedY > Position.Y + 0.5)) {
            baseJumpPower = 0.5f;
        }

        return base.JumpPower(baseJumpPower / 0.42f, blockJumpFactor);
    }

    /// <summary><c>Rabbit.jumpFromGround</c>: a standing hop gets a push forwards, and the client is told.</summary>
    public override void JumpFromGround(float blockJumpFactor) {
        base.JumpFromGround(blockJumpFactor);
        if (MoveControl.SpeedModifier > 0.0) {
            double current = Velocity.X * Velocity.X + Velocity.Z * Velocity.Z;
            if (current < 0.01) {
                EntityPhysics.MoveRelative(this, 0.1f, new Vec3<double>(0.0, IsBaby ? 0.5 : 1.5, 1.0));
            }
        }

        BroadcastEntityEvent(ClientBoundEntityEventPacket.EntityEventType.RabbitJump);
    }

    public void StartJumping() {
        Jumping = true;
        _jumpDuration = 15;
        _jumpTicks = 0;
    }

    /// <summary><c>Rabbit.customServerAiStep</c>: the landing delay, the carrot cooldown and the hop.</summary>
    protected override void CustomServerAiStep(World world) {
        if (_jumpDelayTicks > 0) {
            _jumpDelayTicks--;
        }

        if (MoreCarrotTicks > 0) {
            MoreCarrotTicks -= Random.NextInt(3);
            if (MoreCarrotTicks < 0) {
                MoreCarrotTicks = 0;
            }
        }

        if (OnGround) {
            if (!_wasOnGround) {
                Jumping = false;
                _jumpDelayTicks = MoveControl.SpeedModifier < 2.2 ? 10 : 3;
                ((RabbitJumpControl)JumpControl).CanJump = false;
            }

            if (Variant == RabbitVariant.Evil && _jumpDelayTicks == 0 && Target is { } target
                && DistanceSqr(target.Position, Position) < 16.0) {
                FacePoint(target.Position.X, target.Position.Z);
                MoveControl.SetWantedPosition(target.Position.X, target.Position.Y, target.Position.Z, MoveControl.SpeedModifier);
                StartJumping();
                _wasOnGround = true;
            }

            RabbitJumpControl jumpControl = (RabbitJumpControl)JumpControl;
            if (!jumpControl.WantJump) {
                if (MoveControl.HasWanted && _jumpDelayTicks == 0) {
                    Vec3<double> pos = new(MoveControl.WantedX, MoveControl.WantedY, MoveControl.WantedZ);
                    if (Navigation.Path is { IsDone: false } path) {
                        pos = path.GetNextEntityPos(this);
                    }

                    FacePoint(pos.X, pos.Z);
                    StartJumping();
                }
            }
            else if (!jumpControl.CanJump) {
                jumpControl.CanJump = true;
            }
        }

        _wasOnGround = OnGround;
    }

    private void FacePoint(double x, double z) {
        Yaw = Angle.FromDegrees((float)(Mth.Atan2(z - Position.Z, x - Position.X) * MoveControl.RadToDeg) - 90.0f);
    }

    /// <summary>The tail of <c>Rabbit.aiStep</c>: a hop lasts its fifteen ticks and then lets go of the jump.</summary>
    public override void AiStepTail(World world) {
        base.AiStepTail(world);
        if (_jumpTicks != _jumpDuration) {
            _jumpTicks++;
        }
        else if (_jumpDuration != 0) {
            _jumpTicks = 0;
            _jumpDuration = 0;
            Jumping = false;
        }
    }

    /// <summary>
    /// <c>getRandomRabbitVariant</c>: white or splotched in snowy biomes, gold in deserts, otherwise brown,
    /// salt or black, from one draw of the level's random whichever applies.
    /// </summary>
    public static RabbitVariant RandomVariant(World world, Vec3<int> pos) {
        int randomVal = world.Random.NextInt(100);
        if (AnimalWorld.BiomeIn(world, pos, SpawnsWhiteRabbits)) {
            return randomVal < 80 ? RabbitVariant.White : RabbitVariant.WhiteSplotched;
        }

        if (AnimalWorld.BiomeIn(world, pos, SpawnsGoldRabbits)) {
            return RabbitVariant.Gold;
        }

        return randomVal < 50 ? RabbitVariant.Brown : randomVal < 90 ? RabbitVariant.Salt : RabbitVariant.Black;
    }

    public static readonly Identifier SpawnsWhiteRabbits = "minecraft:spawns_white_rabbits";
    public static readonly Identifier SpawnsGoldRabbits = "minecraft:spawns_gold_rabbits";

    /// <summary><c>Rabbit.finalizeSpawn</c> for a single spawn: a variant for the biome.</summary>
    public override void FinalizeSpawn(World world) {
        Variant = RandomVariant(world, Position.ToBlockPos());
        base.FinalizeSpawn(world);
    }

    /// <summary>
    /// <c>Rabbit.getBreedOffspring</c>: nineteen times in twenty one parent's variant, otherwise the biome's.
    /// The biome's is drawn whichever happens.
    /// </summary>
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        Rabbit offspring = new(Type);
        RabbitVariant variant = RandomVariant(world, Position.ToBlockPos());
        if (Random.NextInt(20) != 0) {
            variant = partner is Rabbit rabbitPartner && Random.NextBoolean() ? rabbitPartner.Variant : Variant;
        }

        offspring.Variant = variant;
        return offspring;
    }

    private static double DistanceSqr(Vec3<double> a, Vec3<double> b) {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    /// <summary><c>Rabbit.RabbitJumpControl</c>: a jump request starts a hop and is never handed on as is.</summary>
    public class RabbitJumpControl(Rabbit rabbit) : JumpControl(rabbit) {
        public bool WantJump => WantsToJump;

        public bool CanJump { get; set; }

        public override void Tick() {
            if (WantsToJump) {
                rabbit.StartJumping();
                WantsToJump = false;
            }
        }
    }

    /// <summary>
    /// <c>Rabbit.RabbitMoveControl</c>: no speed on the ground between hops, the last hop's speed while
    /// hopping, and a speed of one and a half in water whatever was asked.
    /// </summary>
    public class RabbitMoveControl(Rabbit rabbit) : MoveControl(rabbit) {
        private double _nextJumpSpeed;

        public override void Tick() {
            if (rabbit.OnGround && !rabbit.Jumping && !((RabbitJumpControl)rabbit.JumpControl).WantJump) {
                rabbit.SetSpeedModifier(0.0);
            }
            else if (HasWanted || CurrentOperation == Operation.Jumping) {
                rabbit.SetSpeedModifier(_nextJumpSpeed);
            }

            base.Tick();
        }

        public override void SetWantedPosition(double x, double y, double z, double speedModifier) {
            if (rabbit.IsInWater) {
                speedModifier = 1.5;
            }

            base.SetWantedPosition(x, y, z, speedModifier);
            if (speedModifier > 0.0) {
                _nextJumpSpeed = speedModifier;
            }
        }
    }

    /// <summary><c>Rabbit.RabbitPanicGoal</c>: panicking keeps the hop at the panic speed.</summary>
    public class RabbitPanicGoal(Rabbit rabbit, double speedModifier) : PanicGoal(rabbit, speedModifier) {
        public override void Tick() {
            base.Tick();
            rabbit.SetSpeedModifier(SpeedModifier);
        }
    }

    /// <summary><c>Rabbit.RabbitAvoidEntityGoal</c>: a killer bunny runs from nothing.</summary>
    public class RabbitAvoidEntityGoal(Rabbit rabbit, Func<LivingEntity, bool> avoid, float maxDist, double walk, double sprint)
        : AvoidEntityGoal(rabbit, avoid, maxDist, walk, sprint) {
        public override bool CanUse() => rabbit.Variant != RabbitVariant.Evil && base.CanUse();
    }

    /// <summary>
    /// <c>Rabbit.RaidGardenGoal</c>: a rabbit that wants food walks onto farmland under a grown carrot and
    /// eats one age off it, the whole carrot at age zero. Vanilla gates it on <c>mob_griefing</c>, which is
    /// not modelled; registering the goal is the switch.
    /// </summary>
    public class RaidGardenGoal(Rabbit rabbit) : MoveToBlockGoal(rabbit, 0.7f, 16) {
        private bool _wantsToRaid;
        private bool _canRaid;

        public override bool CanUse() {
            if (NextStartTick <= 0) {
                _canRaid = false;
                _wantsToRaid = rabbit.WantsMoreFood;
            }

            return base.CanUse();
        }

        public override bool CanContinueToUse() => _canRaid && base.CanContinueToUse();

        public override void Tick() {
            base.Tick();
            rabbit.LookControl.SetLookAt(BlockPos.X + 0.5, BlockPos.Y + 1, BlockPos.Z + 0.5, 10.0f, rabbit.MaxHeadXRot);
            if (!IsReachedTarget) {
                return;
            }

            World world = rabbit.World!;
            Vec3<int> cropsPos = new(BlockPos.X, BlockPos.Y + 1, BlockPos.Z);
            IBlock state = world.GetBlockOr(cropsPos, Block.Air);
            if (_canRaid && BlockClasses.Is(state.Identifier, BlockClass.CarrotBlock) && state is IAged aged) {
                if (aged.Age == 0) {
                    world.SetBlock(cropsPos, Block.Air, flags: Minecraft.Placement.BlockUpdateFlags.Clients);
                    world.DestroyBlock(cropsPos, true);
                }
                else {
                    world.SetBlock(cropsPos, aged.WithAge(aged.Age - 1), flags: Minecraft.Placement.BlockUpdateFlags.Clients);
                    world.GetAudienceOf(cropsPos).SendPacket(new ClientBoundWorldEventPacket {
                        Event = 2001, Location = cropsPos, Data = (int)state.StateId, DisableRelativeVolume = false
                    });
                }

                rabbit.MoreCarrotTicks = 40;
            }

            _canRaid = false;
            NextStartTick = 10;
        }

        protected override bool IsValidTarget(World world, Vec3<int> pos) {
            IBlock state = world.GetBlockOr(pos, Block.Air);
            if (!world.Server.Registry.Blocks.Tags.Contains(world.Server.Registry, SupportsCrops, state.Identifier)
                || !_wantsToRaid || _canRaid) {
                return false;
            }

            IBlock above = world.GetBlockOr(new Vec3<int>(pos.X, pos.Y + 1, pos.Z), Block.Air);
            if (BlockClasses.Is(above.Identifier, BlockClass.CarrotBlock) && above is IAged { Age: >= 7 }) {
                _canRaid = true;
                return true;
            }

            return false;
        }

        private static readonly Identifier SupportsCrops = "minecraft:supports_crops";
    }
}
