using ManagedServer.Ai.Goals;
using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Goals.Target;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace ManagedServer.Ai.Vanilla;

/// <summary>
/// Which goals each vanilla entity type gets, the table vanilla keeps as a <c>registerGoals</c>
/// override on every mob class. <c>VanillaMobAiFeature</c> applies it when a mob spawns.
/// <p/>
/// A game implementation mutates its own copy rather than this one: take
/// <see cref="MobAiRegistry.Vanilla"/>, <see cref="Copy"/> it, change the entries it cares about and
/// hand it to the feature. Overriding one mob does not mean forking the table.
/// <p/>
/// <b>This table is incomplete and knows it.</b> Vanilla has around sixty goal driven mobs and eighty
/// two goal classes; the goal library is built in a later phase, and until then only the mobs whose
/// behaviour can be written out of the goals that exist are listed. Every entry below states what it
/// leaves out, so a mob that behaves nearly right is distinguishable from one that behaves right.
/// A type with no entry gets no goals at all and stands still, which is the honest result rather than
/// a guess.
/// </summary>
public partial class MobAiRegistry {
    private readonly Dictionary<Identifier, Action<Mob>> _definitions = [];

    public MobAiRegistry() { }

    private MobAiRegistry(Dictionary<Identifier, Action<Mob>> definitions) {
        _definitions = new Dictionary<Identifier, Action<Mob>>(definitions);
    }

    public MobAiRegistry Copy() {
        return new MobAiRegistry(_definitions);
    }

    /// <summary>Replaces whatever was registered for the type, so a game can override one mob.</summary>
    public MobAiRegistry Set(Identifier entityType, Action<Mob> registerGoals) {
        _definitions[entityType] = registerGoals;
        return this;
    }

    public MobAiRegistry Remove(Identifier entityType) {
        _definitions.Remove(entityType);
        return this;
    }

    public Action<Mob>? Get(Identifier entityType) {
        return _definitions.GetValueOrDefault(entityType);
    }

    /// <summary>Puts the goals for a type onto a mob, doing nothing for a type with no entry.</summary>
    public bool Apply(Mob mob) {
        if (!_definitions.TryGetValue(mob.Type.Identifier, out Action<Mob>? register)) {
            return false;
        }

        register(mob);
        return true;
    }

    /// <summary>
    /// Vanilla's behaviour, as far as the goal library goes. A fresh instance every call, so a game
    /// mutating what it gets cannot affect anybody else.
    /// </summary>
    public static MobAiRegistry Vanilla {
        get {
            MobAiRegistry registry = new();

            AddUndead(registry);

            foreach (Identifier type in FarmAnimals) {
                registry.Set(type, FarmAnimal);
            }

            registry.Set(EntityType.Creeper.Identifier, Creeper);
            HostileMobAi.Register(registry);
            PassiveMobGoals.AddTo(registry);

            return registry;
        }
    }

    /// <summary>
    /// The farm animals, each with its own <c>registerGoals</c>. They share a shape (float, panic, breed,
    /// be tempted, follow a parent, stroll, look) and differ in speeds, foods and priorities.
    /// </summary>
    private static readonly Identifier[] FarmAnimals = [
        EntityType.Cow.Identifier,
        EntityType.Mooshroom.Identifier,
        EntityType.Pig.Identifier,
        EntityType.Sheep.Identifier,
        EntityType.Chicken.Identifier
    ];

    /// <summary>
    /// <c>AbstractCow</c>, <c>Pig</c>, <c>Sheep</c> and <c>Chicken.registerGoals</c>. The stroll is
    /// vanilla's <c>WaterAvoidingRandomStrollGoal</c> without the water avoidance, as the zombie's is, and
    /// <c>Animal.getWalkTargetValue</c>'s preference for grass is not read by <c>RandomPos</c>, so an
    /// animal wanders without favouring grass. The pig's saddle and carrot on a stick steering are left
    /// out; its carrot on a stick still tempts.
    /// <p/>
    /// The breeding and parent goals need the mob to be an <see cref="Animal"/>, which a mob built as a
    /// plain <see cref="Mob"/> is not; it gets the rest.
    /// </summary>
    private static void FarmAnimal(Mob mob) {
        Identifier type = mob.Type.Identifier;
        Animal? animal = mob as Animal;

        if (type == EntityType.Cow.Identifier || type == EntityType.Mooshroom.Identifier) {
            Farm(mob, animal, panic: 2.0, breed: 2, tempt: 1.25, AnimalTags.CowFood, follow: 1.25, stroll: 5);
        }
        else if (type == EntityType.Sheep.Identifier) {
            EatBlockGoal eat = new(mob);
            if (mob is Sheep sheep) {
                sheep.EatBlockGoal = eat;
            }

            Farm(mob, animal, panic: 1.25, breed: 2, tempt: 1.1, AnimalTags.SheepFood, follow: 1.1, stroll: 6,
                beforeStroll: eat);
        }
        else if (type == EntityType.Chicken.Identifier) {
            Farm(mob, animal, panic: 1.4, breed: 2, tempt: 1.0, AnimalTags.ChickenFood, follow: 1.1, stroll: 5);
        }
        else {
            Farm(mob, animal, panic: 1.25, breed: 3, tempt: 1.2, AnimalTags.PigFood, follow: 1.1, stroll: 6,
                new TemptGoal(mob, 1.2, TemptGoal.Is(Item.CarrotOnAStick.Identifier), false));
        }
    }

    /// <summary>
    /// The shared list, in vanilla's insertion order, which the selector also ticks in. The pig's carrot
    /// on a stick tempt goes in just ahead of its food tempt, at the same priority, and the sheep's
    /// grazing just ahead of the stroll.
    /// </summary>
    private static void Farm(Mob mob, Animal? animal, double panic, int breed, double tempt, Identifier food,
        double follow, int stroll, TemptGoal? firstTempt = null, Goal? beforeStroll = null) {
        mob.Goals.AddGoal(0, new FloatGoal(mob));
        mob.Goals.AddGoal(1, new PanicGoal(mob, panic));

        if (animal != null) {
            mob.Goals.AddGoal(breed, new BreedGoal(animal, 1.0));
        }

        if (firstTempt != null) {
            mob.Goals.AddGoal(breed + 1, firstTempt);
        }

        mob.Goals.AddGoal(breed + 1, new TemptGoal(mob, tempt, TemptGoal.InTag(mob, food), false));

        if (animal != null) {
            mob.Goals.AddGoal(breed + 2, new FollowParentGoal(animal, follow));
        }

        if (beforeStroll != null) {
            mob.Goals.AddGoal(stroll - 1, beforeStroll);
        }

        mob.Goals.AddGoal(stroll, new RandomStrollGoal(mob, 1.0));
        mob.Goals.AddGoal(stroll + 1, new LookAtPlayerGoal(mob, 6.0f));
        mob.Goals.AddGoal(stroll + 2, new RandomLookAroundGoal(mob));
    }

    /// <summary>
    /// <c>Creeper.registerGoals</c>, whole but for the stroll, which is <c>RandomStrollGoal</c> without
    /// the water avoidance as the zombie's is. A mob built as a plain <see cref="Mob"/> rather than a
    /// <see cref="Entities.Types.Monsters.Creeper"/> gets everything but the swell.
    /// </summary>
    private static void Creeper(Mob mob) {
        mob.Goals.AddGoal(1, new FloatGoal(mob));
        if (mob is Entities.Types.Monsters.Creeper creeper) {
            mob.Goals.AddGoal(2, new SwellGoal(creeper));
        }

        mob.Goals.AddGoal(3, new AvoidEntityGoal(mob, AvoidEntityGoal.OfType(EntityClass.Ocelot), 6.0f, 1.0, 1.2));
        mob.Goals.AddGoal(3, new AvoidEntityGoal(mob, AvoidEntityGoal.OfType(EntityClass.Cat), 6.0f, 1.0, 1.2));
        mob.Goals.AddGoal(4, new MeleeAttackGoal(mob, 1.0, false));
        mob.Goals.AddGoal(5, new RandomStrollGoal(mob, 0.8));
        mob.Goals.AddGoal(6, new LookAtPlayerGoal(mob, 8.0f));
        mob.Goals.AddGoal(6, new RandomLookAroundGoal(mob));

        mob.TargetGoals.AddGoal(1, new NearestAttackableTargetGoal(mob));
        mob.TargetGoals.AddGoal(2, new HurtByTargetGoal(mob));
    }
}
