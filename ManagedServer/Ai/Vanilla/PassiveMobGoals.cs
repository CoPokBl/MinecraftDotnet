using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Goals.Target;
using ManagedServer.Damage;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Equine;
using ManagedServer.Ai.Util;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Ambient;
using ManagedServer.Entities.Types.Tamable;
using ManagedServer.Entities.Types.Water;
using Minecraft.Data.Generated;

namespace ManagedServer.Ai.Vanilla;

/// <summary>
/// The <c>registerGoals</c> of the passive mobs that are not farm animals, each in vanilla's insertion
/// order, which the selector ticks in. A mob built as a plain <see cref="Mob"/> of one of these types
/// has none of the state the goals drive and gets nothing.
/// </summary>
internal static class PassiveMobGoals {
    public static void AddTo(MobAiRegistry registry) {
        registry.Set(EntityType.Cod.Identifier, SchoolingFish);
        registry.Set(EntityType.Salmon.Identifier, SchoolingFish);
        registry.Set(EntityType.TropicalFish.Identifier, SchoolingFish);
        registry.Set(EntityType.Pufferfish.Identifier, Pufferfish);
        registry.Set(EntityType.Squid.Identifier, Squid);
        registry.Set(EntityType.GlowSquid.Identifier, Squid);
        registry.Set(EntityType.Bat.Identifier, Bat);
        registry.Set(EntityType.Parrot.Identifier, Parrot);
        registry.Set(EntityType.Rabbit.Identifier, Rabbit);
        registry.Set(EntityType.Wolf.Identifier, Wolf);
        registry.Set(EntityType.Fox.Identifier, Fox);
        registry.Set(EntityType.Horse.Identifier, Horse);
        registry.Set(EntityType.Donkey.Identifier, Horse);
        registry.Set(EntityType.Mule.Identifier, Horse);
        registry.Set(EntityType.Llama.Identifier, Llama);
        registry.Set(EntityType.TraderLlama.Identifier, Llama);
        registry.Set(EntityType.Turtle.Identifier, Turtle);
        registry.Set(EntityType.PolarBear.Identifier, PolarBear);
        registry.Set(EntityType.Ocelot.Identifier, Ocelot);
        registry.Set(EntityType.Cat.Identifier, Cat);
        registry.Set(EntityType.Strider.Identifier, Strider);
        registry.Set(EntityType.Dolphin.Identifier, Dolphin);
    }

    /// <summary><c>AbstractFish.registerGoals</c>.</summary>
    private static void Fish(AbstractFish fish) {
        fish.Goals.AddGoal(0, new PanicGoal(fish, 1.25));
        fish.Goals.AddGoal(2, new AvoidEntityGoal(fish, e => e is Player, 8.0f, 1.6, 1.4, EntitySelectors.NoSpectators));
        fish.Goals.AddGoal(4, new FishSwimGoal(fish));
    }

    /// <summary><c>AbstractSchoolingFish.registerGoals</c>.</summary>
    private static void SchoolingFish(Mob mob) {
        if (mob is not AbstractSchoolingFish fish) {
            return;
        }

        Fish(fish);
        fish.Goals.AddGoal(5, new FollowFlockLeaderGoal(fish));
    }

    /// <summary><c>Pufferfish.registerGoals</c>.</summary>
    private static void Pufferfish(Mob mob) {
        if (mob is not Pufferfish fish) {
            return;
        }

        Fish(fish);
        fish.Goals.AddGoal(1, new Pufferfish.PuffGoal(fish));
    }

    /// <summary><c>AbstractFish.FishSwimGoal</c>: a random swim every forty ticks, unless schooling.</summary>
    private sealed class FishSwimGoal(AbstractFish fish) : RandomSwimmingGoal(fish, 1.0, 40) {
        public override bool CanUse() {
            return fish.CanRandomSwim && base.CanUse();
        }
    }

    /// <summary><c>Squid.registerGoals</c>.</summary>
    private static void Squid(Mob mob) {
        if (mob is not Squid squid) {
            return;
        }

        squid.Goals.AddGoal(0, new Squid.RandomMovementGoal(squid));
        squid.Goals.AddGoal(1, new Squid.FleeGoal(squid));
    }

    /// <summary>A bat's <c>customServerAiStep</c>, which is its whole AI.</summary>
    private static void Bat(Mob mob) {
        if (mob is Bat bat) {
            bat.Goals.AddGoal(0, new Bat.FlightGoal(bat));
        }
    }

    /// <summary>
    /// <c>Parrot.registerGoals</c>, without <c>LandOnOwnersShoulderGoal</c> (3): a player here has no
    /// shoulder for it to sit on.
    /// </summary>
    private static void Parrot(Mob mob) {
        if (mob is not Parrot parrot) {
            return;
        }

        parrot.Goals.AddGoal(0, new TamableAnimal.TamablePanicGoal(parrot, 1.25));
        parrot.Goals.AddGoal(0, new FloatGoal(parrot));
        parrot.Goals.AddGoal(1, new LookAtPlayerGoal(parrot, 8.0f));
        parrot.Goals.AddGoal(2, new SitWhenOrderedToGoal(parrot));
        parrot.Goals.AddGoal(2, new FollowOwnerGoal(parrot, 1.0, 5.0f, 1.0f));
        parrot.Goals.AddGoal(2, new Parrot.WanderGoal(parrot, 1.0));
        parrot.Goals.AddGoal(3, new FollowMobGoal(parrot, 1.0, 3.0f, 7.0f));
    }

    /// <summary>
    /// <c>Rabbit.registerGoals</c>, without <c>ClimbOnTopOfPowderSnowGoal</c> (1), and the killer bunny's
    /// three goals <c>setVariant</c> adds when the rabbit is evil.
    /// </summary>
    private static void Rabbit(Mob mob) {
        if (mob is not Rabbit rabbit) {
            return;
        }

        rabbit.Goals.AddGoal(1, new FloatGoal(rabbit));
        rabbit.Goals.AddGoal(1, new Rabbit.RabbitPanicGoal(rabbit, 2.2));
        rabbit.Goals.AddGoal(2, new BreedGoal(rabbit, 0.8));
        rabbit.Goals.AddGoal(3, new TemptGoal(rabbit, 1.0, TemptGoal.InTag(rabbit, Entities.Types.Animals.Rabbit.RabbitFood), false));
        rabbit.Goals.AddGoal(4, new Rabbit.RabbitAvoidEntityGoal(rabbit, e => e is Player, 8.0f, 2.2, 2.2));
        rabbit.Goals.AddGoal(4, new Rabbit.RabbitAvoidEntityGoal(rabbit, e => e is Wolf, 10.0f, 2.2, 2.2));
        rabbit.Goals.AddGoal(4, new Rabbit.RabbitAvoidEntityGoal(rabbit,
            e => EntityClasses.Is(e.Type.Identifier, EntityClass.Monster), 4.0f, 2.2, 2.2));
        rabbit.Goals.AddGoal(5, new Rabbit.RaidGardenGoal(rabbit));
        rabbit.Goals.AddGoal(6, new WaterAvoidingRandomStrollGoal(rabbit, 0.6));
        rabbit.Goals.AddGoal(11, new LookAtPlayerGoal(rabbit, 10.0f));

        if (rabbit.Variant == Entities.Types.Animals.Rabbit.RabbitVariant.Evil) {
            rabbit.Goals.AddGoal(4, new MeleeAttackGoal(rabbit, 1.4, true));
            rabbit.TargetGoals.AddGoal(1, new HurtByTargetGoal(rabbit).SetAlertOthers());
            rabbit.TargetGoals.AddGoal(2, new NearestAttackableTargetGoal(rabbit, e => e is Player));
            rabbit.TargetGoals.AddGoal(2, new NearestAttackableTargetGoal(rabbit, e => e is Wolf));
        }
    }

    /// <summary>
    /// <c>Wolf.registerGoals</c>. The prey goal for baby turtles on land and the skeleton target are kept;
    /// <c>ResetUniversalAngerTargetGoal</c> (8) is left out because universal anger is a game rule, off by
    /// default, that is not modelled.
    /// </summary>
    private static void Wolf(Mob mob) {
        if (mob is not Wolf wolf) {
            return;
        }

        wolf.Goals.AddGoal(1, new FloatGoal(wolf));
        wolf.Goals.AddGoal(1, new WolfPanicGoal(wolf));
        wolf.Goals.AddGoal(2, new SitWhenOrderedToGoal(wolf));
        wolf.Goals.AddGoal(3, new Wolf.AvoidLlamaGoal(wolf));
        wolf.Goals.AddGoal(4, new LeapAtTargetGoal(wolf, 0.4f));
        wolf.Goals.AddGoal(5, new MeleeAttackGoal(wolf, 1.0, true));
        wolf.Goals.AddGoal(6, new FollowOwnerGoal(wolf, 1.0, 10.0f, 2.0f));
        wolf.Goals.AddGoal(7, new BreedGoal(wolf, 1.0));
        wolf.Goals.AddGoal(8, new WaterAvoidingRandomStrollGoal(wolf, 1.0));
        wolf.Goals.AddGoal(9, new Wolf.BegGoal(wolf, 8.0f));
        wolf.Goals.AddGoal(10, new LookAtPlayerGoal(wolf, 8.0f));
        wolf.Goals.AddGoal(10, new RandomLookAroundGoal(wolf));

        wolf.TargetGoals.AddGoal(1, new OwnerHurtByTargetGoal(wolf));
        wolf.TargetGoals.AddGoal(2, new OwnerHurtTargetGoal(wolf));
        wolf.TargetGoals.AddGoal(3, new HurtByTargetGoal(wolf).SetAlertOthers());
        wolf.TargetGoals.AddGoal(4, new NearestAttackableTargetGoal(wolf, e => e is Player, true, false, 10, wolf.IsAngryAt));
        wolf.TargetGoals.AddGoal(5, new NonTameRandomTargetGoal(wolf, e => e is Entities.Types.Animals.Animal, false,
            e => e is Sheep or Entities.Types.Animals.Rabbit or Entities.Types.Animals.Fox));
        wolf.TargetGoals.AddGoal(6, new NonTameRandomTargetGoal(wolf, e => e is Entities.Types.Animals.Turtle, false, Entities.Types.Animals.Turtle.BabyOnLand));
        wolf.TargetGoals.AddGoal(7, new NearestAttackableTargetGoal(wolf,
            e => EntityClasses.Is(e.Type.Identifier, EntityClass.AbstractSkeleton), false));
    }

    /// <summary><c>TamableAnimalPanicGoal(1.5, PANIC_ENVIRONMENTAL_CAUSES)</c>: a wolf only panics at fire and the like.</summary>
    private sealed class WolfPanicGoal(Wolf wolf) : PanicGoal(wolf, 1.5, DamageTypeTags.PanicEnvironmentalCauses) {
        public override void Tick() {
            if (!wolf.UnableToMoveToOwner && wolf.ShouldTryTeleportToOwner) {
                wolf.TryToTeleportToOwner();
            }

            base.Tick();
        }
    }

    /// <summary>
    /// <c>Fox.registerGoals</c> as far as it is ported (see <see cref="Entities.Types.Animals.Fox"/>): the
    /// chicken and rabbit hunt is its land target goal, which upstream is added by <c>setTargetGoals</c>
    /// whenever the fox is not a baby or trusted.
    /// </summary>
    private static void Fox(Mob mob) {
        if (mob is not Fox fox) {
            return;
        }

        fox.Goals.AddGoal(0, new Fox.FoxFloatGoal(fox));
        fox.Goals.AddGoal(2, new Fox.FoxPanicGoal(fox, 2.2));
        fox.Goals.AddGoal(3, new Fox.FoxBreedGoal(fox, 1.0));
        fox.Goals.AddGoal(4, new AvoidEntityGoal(fox, e => e is Player, 16.0f, 1.6, 1.4,
            e => EntitySelectors.NoCreativeOrSpectator(e) && e is LivingEntity living && !fox.Trusts(living) && !fox.IsDefending,
            _ => true));
        fox.Goals.AddGoal(4, new AvoidEntityGoal(fox, e => e is Wolf { IsTame: false }, 8.0f, 1.6, 1.4,
            e => EntitySelectors.NoCreativeOrSpectator(e) && !fox.IsDefending));
        fox.Goals.AddGoal(4, new AvoidEntityGoal(fox, e => e.Type.Identifier == EntityType.PolarBear.Identifier, 8.0f, 1.6, 1.4,
            e => EntitySelectors.NoCreativeOrSpectator(e) && !fox.IsDefending));
        fox.Goals.AddGoal(7, new Fox.FoxMeleeAttackGoal(fox, 1.2f, true));
        fox.Goals.AddGoal(7, new Fox.SleepGoal(fox));
        fox.Goals.AddGoal(8, new Fox.FoxFollowParentGoal(fox, 1.25));
        fox.Goals.AddGoal(10, new Fox.EatBerriesGoal(fox, 1.2f, 12, 1));
        fox.Goals.AddGoal(10, new LeapAtTargetGoal(fox, 0.4f));
        fox.Goals.AddGoal(11, new WaterAvoidingRandomStrollGoal(fox, 1.0));
        fox.Goals.AddGoal(12, new Fox.FoxLookAtPlayerGoal(fox, 24.0f));
        fox.Goals.AddGoal(13, new Fox.PerchAndSearchGoal(fox));

        if (!fox.IsBaby && !fox.TrustedUuids.Any()) {
            fox.TargetGoals.AddGoal(4, new NearestAttackableTargetGoal(fox, e => e is Chicken or Entities.Types.Animals.Rabbit,
                false, false, 10));
        }
    }

    /// <summary>
    /// <c>AbstractHorse.registerGoals</c> and <c>addBehaviourGoals</c>, without <c>RunAroundLikeCrazyGoal</c>
    /// (1), which needs a rider. The mount panic is a plain panic, since nothing is ever mounted.
    /// </summary>
    private static void Horse(Mob mob) {
        if (mob is not AbstractHorse horse) {
            return;
        }

        horse.Goals.AddGoal(2, new BreedGoal(horse, 1.0, typeof(AbstractHorse)));
        horse.Goals.AddGoal(4, new FollowParentGoal(horse, 1.0));
        horse.Goals.AddGoal(6, new WaterAvoidingRandomStrollGoal(horse, 0.7));
        horse.Goals.AddGoal(7, new LookAtPlayerGoal(horse, 6.0f));
        horse.Goals.AddGoal(8, new RandomLookAroundGoal(horse));
        if (horse.CanPerformRearing) {
            horse.Goals.AddGoal(9, new AbstractHorse.RandomStandGoal(horse));
        }

        horse.Goals.AddGoal(0, new FloatGoal(horse));
        horse.Goals.AddGoal(1, new PanicGoal(horse, 1.2));
        horse.Goals.AddGoal(3, new TemptGoal(horse, 1.25, TemptGoal.InTag(horse, AbstractHorse.HorseTemptItems), false));
    }

    /// <summary>
    /// <c>Llama.registerGoals</c>, without <c>RunAroundLikeCrazyGoal</c> (1), <c>LlamaFollowCaravanGoal</c> (2)
    /// and the spit (3), and the trader llama's extra panic. The llama hurt and wolf target goals are kept as
    /// the plain ones they extend; a llama with no spit only walks at its target.
    /// </summary>
    private static void Llama(Mob mob) {
        if (mob is not Llama llama) {
            return;
        }

        llama.Goals.AddGoal(0, new FloatGoal(llama));
        if (llama is TraderLlama) {
            llama.Goals.AddGoal(1, new PanicGoal(llama, 2.0));
        }

        llama.Goals.AddGoal(3, new PanicGoal(llama, 1.2));
        llama.Goals.AddGoal(4, new BreedGoal(llama, 1.0));
        llama.Goals.AddGoal(5, new TemptGoal(llama, 1.25, TemptGoal.InTag(llama, Entities.Types.Equine.Llama.LlamaTemptItems), false));
        llama.Goals.AddGoal(6, new FollowParentGoal(llama, 1.0));
        llama.Goals.AddGoal(7, new WaterAvoidingRandomStrollGoal(llama, 0.7));
        llama.Goals.AddGoal(8, new LookAtPlayerGoal(llama, 6.0f));
        llama.Goals.AddGoal(9, new RandomLookAroundGoal(llama));
    }

    /// <summary><c>Turtle.registerGoals</c>.</summary>
    private static void Turtle(Mob mob) {
        if (mob is not Turtle turtle) {
            return;
        }

        turtle.Goals.AddGoal(0, new Turtle.TurtlePanicGoal(turtle, 1.2));
        turtle.Goals.AddGoal(1, new Turtle.TurtleBreedGoal(turtle, 1.0));
        turtle.Goals.AddGoal(1, new Turtle.TurtleLayEggGoal(turtle, 1.0));
        turtle.Goals.AddGoal(2, new TemptGoal(turtle, 1.1, TemptGoal.InTag(turtle, Entities.Types.Animals.Turtle.TurtleFood), false));
        turtle.Goals.AddGoal(3, new Turtle.TurtleGoToWaterGoal(turtle, 1.0));
        turtle.Goals.AddGoal(4, new Turtle.TurtleGoHomeGoal(turtle, 1.0));
        turtle.Goals.AddGoal(7, new Turtle.TurtleTravelGoal(turtle, 1.0));
        turtle.Goals.AddGoal(8, new LookAtPlayerGoal(turtle, 8.0f));
        turtle.Goals.AddGoal(9, new Turtle.TurtleRandomStrollGoal(turtle, 1.0, 100));
    }

    /// <summary>
    /// <c>PolarBear.registerGoals</c>, without <c>ResetUniversalAngerTargetGoal</c> (5), as the wolf's.
    /// </summary>
    private static void PolarBear(Mob mob) {
        if (mob is not PolarBear bear) {
            return;
        }

        bear.Goals.AddGoal(0, new FloatGoal(bear));
        bear.Goals.AddGoal(1, new PolarBear.PolarBearMeleeAttackGoal(bear));
        bear.Goals.AddGoal(1, new BearPanicGoal(bear));
        bear.Goals.AddGoal(4, new FollowParentGoal(bear, 1.25));
        bear.Goals.AddGoal(5, new RandomStrollGoal(bear, 1.0));
        bear.Goals.AddGoal(6, new LookAtPlayerGoal(bear, 6.0f));
        bear.Goals.AddGoal(7, new RandomLookAroundGoal(bear));

        bear.TargetGoals.AddGoal(1, new PolarBear.PolarBearHurtByTargetGoal(bear));
        bear.TargetGoals.AddGoal(2, new PolarBear.PolarBearAttackPlayersGoal(bear));
        bear.TargetGoals.AddGoal(3, new NearestAttackableTargetGoal(bear, e => e is Player, true, false, 10, bear.Anger.IsAngryAt));
        bear.TargetGoals.AddGoal(4, new NearestAttackableTargetGoal(bear, e => e is Entities.Types.Animals.Fox, true, true, 10, _ => !bear.IsBaby));
    }

    /// <summary>A cub panics at anything that hurts, an adult only at fire and the like.</summary>
    private sealed class BearPanicGoal(PolarBear bear) : PanicGoal(bear, 2.0) {
        protected override bool ShouldPanic() {
            return bear.World is { } world && bear.GetLastDamageSource() is { } source
                   && source.IsIn(world.Server.Registry, bear.IsBaby ? DamageTypeTags.PanicCauses : DamageTypeTags.PanicEnvironmentalCauses);
        }
    }

    /// <summary>
    /// <c>Ocelot.registerGoals</c> and <c>reassessTrustingGoals</c>: an ocelot that does not trust players runs
    /// from them.
    /// </summary>
    private static void Ocelot(Mob mob) {
        if (mob is not Ocelot ocelot) {
            return;
        }

        TemptGoal tempt = new(ocelot, 0.6, TemptGoal.InTag(ocelot, Entities.Types.Animals.Ocelot.OcelotFood), true);
        ocelot.TemptGoal = tempt;
        ocelot.Goals.AddGoal(1, new FloatGoal(ocelot));
        ocelot.Goals.AddGoal(3, tempt);
        ocelot.Goals.AddGoal(4, new TrustingAvoidGoal(ocelot));
        ocelot.Goals.AddGoal(7, new LeapAtTargetGoal(ocelot, 0.3f));
        ocelot.Goals.AddGoal(8, new OcelotAttackGoal(ocelot));
        ocelot.Goals.AddGoal(9, new BreedGoal(ocelot, 0.8));
        ocelot.Goals.AddGoal(10, new WaterAvoidingRandomStrollGoal(ocelot, 0.8, 1.0000001E-5f));
        ocelot.Goals.AddGoal(11, new LookAtPlayerGoal(ocelot, 10.0f));
        ocelot.TargetGoals.AddGoal(1, new NearestAttackableTargetGoal(ocelot, e => e is Chicken, false));
        ocelot.TargetGoals.AddGoal(1, new NearestAttackableTargetGoal(ocelot, e => e is Entities.Types.Animals.Turtle, false, false, 10,
            Entities.Types.Animals.Turtle.BabyOnLand));
    }

    /// <summary><c>Ocelot.OcelotAvoidEntityGoal</c> for players, while it does not trust them.</summary>
    private sealed class TrustingAvoidGoal(Ocelot ocelot) : AvoidEntityGoal(ocelot, e => e is Player, 16.0f, 0.8, 1.33) {
        public override bool CanUse() => !ocelot.Trusting && base.CanUse();

        public override bool CanContinueToUse() => !ocelot.Trusting && base.CanContinueToUse();
    }

    /// <summary>
    /// <c>Cat.registerGoals</c> without relaxing on its owner (3), lying on a block (5) and sitting on one (7),
    /// and with <c>reassessTameGoals</c>' avoidance of players while wild.
    /// </summary>
    private static void Cat(Mob mob) {
        if (mob is not Cat cat) {
            return;
        }

        cat.Goals.AddGoal(1, new FloatGoal(cat));
        cat.Goals.AddGoal(1, new TamableAnimal.TamablePanicGoal(cat, 1.5));
        cat.Goals.AddGoal(2, new SitWhenOrderedToGoal(cat));
        cat.Goals.AddGoal(4, new TemptGoal(cat, 0.6, TemptGoal.InTag(cat, Entities.Types.Tamable.Cat.CatFood), true));
        cat.Goals.AddGoal(4, new WildCatAvoidGoal(cat));
        cat.Goals.AddGoal(6, new FollowOwnerGoal(cat, 1.0, 10.0f, 5.0f));
        cat.Goals.AddGoal(8, new LeapAtTargetGoal(cat, 0.3f));
        cat.Goals.AddGoal(9, new OcelotAttackGoal(cat));
        cat.Goals.AddGoal(10, new BreedGoal(cat, 0.8));
        cat.Goals.AddGoal(11, new WaterAvoidingRandomStrollGoal(cat, 0.8, 1.0000001E-5f));
        cat.Goals.AddGoal(12, new LookAtPlayerGoal(cat, 10.0f));
        cat.TargetGoals.AddGoal(1, new NonTameRandomTargetGoal(cat, e => e is Entities.Types.Animals.Rabbit, false));
        cat.TargetGoals.AddGoal(1, new NonTameRandomTargetGoal(cat, e => e is Entities.Types.Animals.Turtle, false,
            Entities.Types.Animals.Turtle.BabyOnLand));
    }

    /// <summary><c>Cat.CatAvoidEntityGoal</c> for players, while wild.</summary>
    private sealed class WildCatAvoidGoal(Cat cat) : AvoidEntityGoal(cat, e => e is Player, 16.0f, 0.8, 1.33) {
        public override bool CanUse() => !cat.IsTame && base.CanUse();

        public override bool CanContinueToUse() => !cat.IsTame && base.CanContinueToUse();
    }

    /// <summary><c>Strider.registerGoals</c>.</summary>
    private static void Strider(Mob mob) {
        if (mob is not Strider strider) {
            return;
        }

        strider.Goals.AddGoal(1, new PanicGoal(strider, 1.65));
        strider.Goals.AddGoal(2, new BreedGoal(strider, 1.0));
        strider.Goals.AddGoal(3, new TemptGoal(strider, 1.4, TemptGoal.InTag(strider, Entities.Types.Animals.Strider.StriderTemptItems), false));
        strider.Goals.AddGoal(4, new Strider.GoToLavaGoal(strider, 1.0));
        strider.Goals.AddGoal(5, new FollowParentGoal(strider, 1.0));
        strider.Goals.AddGoal(7, new RandomStrollGoal(strider, 1.0, 60));
        strider.Goals.AddGoal(8, new LookAtPlayerGoal(strider, 8.0f));
        strider.Goals.AddGoal(8, new RandomLookAroundGoal(strider));
        strider.Goals.AddGoal(9, new LookAtPlayerGoal(strider, 8.0f, matches: e => e is Strider));
    }

    /// <summary>
    /// <c>Dolphin.registerGoals</c>, without finding water from land (0), treasure (1), swimming with a player
    /// (2), jumping (5), items (7, 8) and following boats (8).
    /// </summary>
    private static void Dolphin(Mob mob) {
        if (mob is not Dolphin dolphin) {
            return;
        }

        dolphin.Goals.AddGoal(0, new Dolphin.BreathAirGoal(dolphin));
        dolphin.Goals.AddGoal(4, new RandomSwimmingGoal(dolphin, 1.0, 10));
        dolphin.Goals.AddGoal(4, new RandomLookAroundGoal(dolphin));
        dolphin.Goals.AddGoal(5, new LookAtPlayerGoal(dolphin, 6.0f));
        dolphin.Goals.AddGoal(6, new MeleeAttackGoal(dolphin, 1.2f, true));
        dolphin.Goals.AddGoal(9, new AvoidEntityGoal(dolphin, e => e.Type.Identifier == EntityType.Guardian.Identifier, 8.0f, 1.0, 1.0));
        dolphin.TargetGoals.AddGoal(1, new HurtByTargetGoal(dolphin, HurtByTargetGoal.OfType(EntityType.Guardian)).SetAlertOthers());
    }
}
