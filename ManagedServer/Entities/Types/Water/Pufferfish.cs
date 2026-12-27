using ManagedServer.Ai.Goals;
using ManagedServer.Ai.Targeting;
using ManagedServer.Damage;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Sounds;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Shapes;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Water;

/// <summary>
/// Vanilla's <c>Pufferfish</c>. The puff state is synched and sizes the box: half scale deflated, 0.7 half
/// puffed, full when puffed. <c>PufferfishFeature</c> runs the inflating and the sting; the goal that
/// decides to puff is <see cref="PuffGoal"/>.
/// </summary>
public class Pufferfish : AbstractFish {
    public const int StateSmall = 0, StateMid = 1, StateFull = 2;

    public Pufferfish(IEntityType? type = null) : base(type ?? EntityType.Pufferfish, new PufferfishMeta(PuffState: StateSmall)) {
        RefreshDimensions();
    }

    /// <summary><c>inflateCounter</c>.</summary>
    public int InflateCounter { get; set; }

    /// <summary><c>deflateTimer</c>.</summary>
    public int DeflateTimer { get; set; }

    protected override ISoundType FlopSound => SoundType.PufferFishFlop;

    public int PuffState {
        get => ((PufferfishMeta)Meta).PuffState ?? StateSmall;
        set {
            if (value == PuffState) {
                return;
            }

            Meta = (PufferfishMeta)Meta with { PuffState = value };
            RefreshDimensions();
        }
    }

    private static float ScaleOf(int state) => state switch {
        0 => 0.5f,
        1 => 0.7f,
        _ => 1.0f
    };

    public override float BbWidth => (float)Type.Width * ScaleOf(PuffState);
    public override float BbHeight => (float)Type.Height * ScaleOf(PuffState);

    private void RefreshDimensions() {
        BoundingBox = new Aabb(new Vec3<double>(BbWidth * -0.5, 0.0, BbWidth * -0.5), new Vec3<double>(BbWidth, BbHeight, BbWidth));
    }

    /// <summary>
    /// <c>SCARY_MOB</c> under non combat conditions that see through walls and invisibility: anything but
    /// a creative player and the types in <c>minecraft:not_scary_for_pufferfish</c>.
    /// </summary>
    public static readonly TargetingConditions Targeting = TargetingConditions.ForNonCombat().IgnoreInvisibilityTesting()
        .IgnoreLineOfSight().Selecting(target => target is not Player { GameMode: GameMode.Creative }
                                                 && !(target.World is { } w && w.Server.Registry.EntityTypes.Tags.Contains(
                                                     w.Server.Registry, NotScaryForPufferfish, target.Type.Identifier)));

    public static readonly Identifier NotScaryForPufferfish = "minecraft:not_scary_for_pufferfish";

    /// <summary>The state half of <c>Pufferfish.tick</c>, before <c>super.tick()</c>.</summary>
    public void TickPuff() {
        if (!IsAlive || NoAi) {
            return;
        }

        if (InflateCounter > 0) {
            if (PuffState == StateSmall) {
                MakeSound(SoundType.PufferFishBlowUp);
                PuffState = StateMid;
            }
            else if (InflateCounter > 40 && PuffState == StateMid) {
                MakeSound(SoundType.PufferFishBlowUp);
                PuffState = StateFull;
            }

            InflateCounter++;
        }
        else if (PuffState != StateSmall) {
            if (DeflateTimer > 60 && PuffState == StateFull) {
                MakeSound(SoundType.PufferFishBlowOut);
                PuffState = StateMid;
            }
            else if (DeflateTimer > 100 && PuffState == StateMid) {
                MakeSound(SoundType.PufferFishBlowOut);
                PuffState = StateSmall;
            }

            DeflateTimer++;
        }
    }

    /// <summary>
    /// The sting at the tail of <c>Pufferfish.aiStep</c>: every scary mob in the box grown by 0.3 takes one
    /// plus the puff state, and poison for sixty ticks a state if the hit lands.
    /// </summary>
    public void Sting(World world) {
        if (!IsAlive || PuffState <= 0 || Manager == null) {
            return;
        }

        Box box = new Box(BoundingBox).Translate(Position).Inflate(0.3);
        foreach (Entity entity in Manager.GetEntitiesInBox(box)) {
            if (entity is not LivingEntity target || ReferenceEquals(target, this) || !Targeting.Test(this, target) || !target.IsAlive) {
                continue;
            }

            if (target is Player player) {
                StingPlayer(player);
                continue;
            }

            if (target is not Mob) {
                continue;
            }

            int puffState = PuffState;
            if (target.Damage(new DamageSource(DamageType.MobAttack) { Attacker = this, Direct = this }, 1 + puffState)) {
                target.Effects.Add(PotionEffectType.Poison, 0, 60 * puffState);
            }
        }
    }

    /// <summary>
    /// <c>Pufferfish.playerTouch</c>, which upstream runs from the player's tick for anything it touches.
    /// The game event that plays the sting to the stung player is sent here too.
    /// </summary>
    private void StingPlayer(Player player) {
        int puffState = PuffState;
        if (puffState <= 0 || !player.Damage(new DamageSource(DamageType.MobAttack) { Attacker = this, Direct = this }, 1 + puffState)) {
            return;
        }

        if (Meta.Silent != true) {
            player.SendPacket(new Minecraft.Packets.Play.ClientBound.ClientBoundGameEventPacket {
                Event = GameEvent.PlayPufferfishStingSound,
                Value = 0.0f
            });
        }

        player.Effects.Add(PotionEffectType.Poison, 0, 60 * puffState);
    }

    /// <summary>
    /// <c>Pufferfish.PufferfishPuffGoal</c>: anything scary within two blocks starts the inflating, and the
    /// counter is cleared when nothing is.
    /// </summary>
    public class PuffGoal(Pufferfish fish) : Goal {
        public override bool CanUse() {
            if (fish.Manager == null) {
                return false;
            }

            Box box = new Box(fish.BoundingBox).Translate(fish.Position).Inflate(2.0);
            foreach (Entity entity in fish.Manager.GetEntitiesInBox(box)) {
                if (entity is LivingEntity living && !ReferenceEquals(living, fish) && Targeting.Test(fish, living)) {
                    return true;
                }
            }

            return false;
        }

        public override void Start() {
            fish.InflateCounter = 1;
            fish.DeflateTimer = 0;
        }

        public override void Stop() {
            fish.InflateCounter = 0;
        }
    }
}
