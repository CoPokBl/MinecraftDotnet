import com.google.gson.JsonElement;
import com.google.gson.JsonParser;
import com.mojang.serialization.DynamicOps;
import com.mojang.serialization.JsonOps;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.io.Reader;
import java.io.UncheckedIOException;
import java.lang.reflect.Constructor;
import java.lang.reflect.Field;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.core.Holder;
import net.minecraft.core.HolderLookup;
import net.minecraft.core.Registry;
import net.minecraft.core.RegistryAccess;
import net.minecraft.core.component.DataComponentInitializers;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.core.registries.Registries;
import net.minecraft.resources.FileToIdConverter;
import net.minecraft.resources.Identifier;
import net.minecraft.resources.RegistryDataLoader;
import net.minecraft.resources.ResourceKey;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.RegistryLayer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.server.packs.PackType;
import net.minecraft.server.packs.repository.ServerPacksSource;
import net.minecraft.server.packs.resources.MultiPackResourceManager;
import net.minecraft.server.packs.resources.Resource;
import net.minecraft.tags.TagLoader;
import net.minecraft.util.RandomSource;
import net.minecraft.world.damagesource.DamageSource;
import net.minecraft.world.damagesource.DamageTypes;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.EntityTypes;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.entity.animal.Animal;
import net.minecraft.world.entity.animal.chicken.Chicken;
import net.minecraft.world.entity.animal.cow.Cow;
import net.minecraft.world.entity.animal.pig.Pig;
import net.minecraft.world.entity.animal.sheep.Sheep;
import net.minecraft.world.entity.monster.cubemob.MagmaCube;
import net.minecraft.world.entity.monster.cubemob.Slime;
import net.minecraft.world.entity.monster.skeleton.Skeleton;
import net.minecraft.world.entity.monster.zombie.Zombie;
import net.minecraft.world.flag.FeatureFlagSet;
import net.minecraft.world.flag.FeatureFlags;
import net.minecraft.world.item.DyeColor;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import net.minecraft.world.item.crafting.Recipe;
import net.minecraft.world.item.crafting.RecipeHolder;
import net.minecraft.world.item.crafting.RecipeManager;
import net.minecraft.world.item.crafting.RecipeMap;
import net.minecraft.world.item.enchantment.Enchantment;
import net.minecraft.world.item.enchantment.Enchantments;
import net.minecraft.world.level.storage.loot.LootContext;
import net.minecraft.world.level.storage.loot.LootParams;
import net.minecraft.world.level.storage.loot.LootTable;
import net.minecraft.world.level.storage.loot.parameters.LootContextParamSets;
import net.minecraft.world.level.storage.loot.parameters.LootContextParams;
import net.minecraft.world.phys.Vec3;

/**
 * Rolls the real entity loot tables over a grid of deaths and writes down what came out, for
 * ManagedServer.Testing/Animals/EntityLootConformanceTest.cs.
 * <p>
 * Pins everything between the JSON and the stacks: the parse, every condition and function the tables
 * use (killed_by_player, entity_properties over flags, equipment, sheep colour and shearing,
 * random_chance_with_enchanted_bonus, enchanted_count_increase, furnace_smelt, set_potion, nested
 * tables, tag and empty entries), and the order every one of them draws from the random. Also pins
 * which items each farm animal takes as food, which is a tag read.
 * <p>
 * Not pinned: whether our entities report the state a table asks about (that a burning cow says it is
 * on fire), which is the server's side of the question, nor the random a real death draws from, which
 * is the level's random sequence and not a seeded LegacyRandomSource.
 * <p>
 * getRandomItems needs a ServerLevel and a resolver for nested tables, neither of which exists without
 * a running server. The loot tables, predicates and providers are loaded the way
 * ReloadableServerRegistries does, the context is built through its private constructor with that
 * lookup, and the level is a ServerLevel allocated without a constructor that answers the two things a
 * roll asks of it: the enabled features (for the stack splitter) and the recipes (for furnace_smelt).
 * The entities are allocated the same way, with the fields their predicates read set directly.
 * <p>
 * The slime and magma cube tables are rolled a second time with a real cube of each size as the
 * victim, since their pools read the size; the first pass's zombie stand-in is no cube at all.
 * <p>
 * Line format:
 *   L table seed onFire player looting fireAspect colour sheared => item*count ...
 *   S table seed onFire player looting fireAspect size => item*count ...
 *   F animal => item ...
 */
public class EntityLootHarness {
    static HolderLookup.Provider lookup;
    static RecipeManager recipes;

    public static class Level extends ServerLevel {
        Level() {
            super(null, null, null, null, null, null, false, 0L, null, false);
        }

        @Override
        public FeatureFlagSet enabledFeatures() {
            return FeatureFlags.DEFAULT_FLAGS;
        }

        @Override
        public RecipeManager recipeAccess() {
            return recipes;
        }
    }

    public static class Attacker extends Zombie {
        ItemStack mainHand = ItemStack.EMPTY;

        Attacker() {
            super(null, null);
        }

        @Override
        public ItemStack getItemBySlot(EquipmentSlot slot) {
            return slot == EquipmentSlot.MAINHAND ? mainHand : ItemStack.EMPTY;
        }

        @Override
        public boolean isBaby() {
            return false;
        }
    }

    public static class Killer extends ServerPlayer {
        ItemStack mainHand = ItemStack.EMPTY;

        Killer() {
            super(null, null, null, null);
        }

        @Override
        public ItemStack getItemBySlot(EquipmentSlot slot) {
            return slot == EquipmentSlot.MAINHAND ? mainHand : ItemStack.EMPTY;
        }
    }

    /** Anything that is not one of the farm animals: a zombie wearing the table's type. */
    public static class Generic extends Zombie {
        Generic() {
            super(null, null);
        }

        @Override
        public boolean isBaby() {
            return false;
        }
    }

    public static class Sheared extends Sheep {
        DyeColor colour = DyeColor.WHITE;
        boolean sheared;

        Sheared() {
            super(null, null);
        }

        @Override
        public DyeColor getColor() {
            return colour;
        }

        @Override
        public boolean isSheared() {
            return sheared;
        }
    }

    public static class SizedSlime extends Slime {
        int size = 1;

        SizedSlime() {
            super(null, null);
        }

        @Override
        public int getSize() {
            return size;
        }
    }

    public static class SizedMagmaCube extends MagmaCube {
        int size = 1;

        SizedMagmaCube() {
            super(null, null);
        }

        @Override
        public int getSize() {
            return size;
        }
    }

    public static void main(String[] args) throws Exception {
        if (args.length != 1) {
            System.err.println("Usage: EntityLootHarness <output-file>");
            System.exit(1);
        }

        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();

        MultiPackResourceManager resources = new MultiPackResourceManager(PackType.SERVER_DATA,
                List.of(ServerPacksSource.createVanillaPackSource().fullResources()));
        load(resources);

        Level level = (Level) allocate(Level.class);
        List<Identifier> tables = new ArrayList<>();
        lookup.lookupOrThrow(Registries.LOOT_TABLE).listElementIds()
                .map(ResourceKey::identifier)
                .filter(id -> id.getPath().startsWith("entities/") && id.getPath().indexOf('/', 9) < 0)
                .sorted()
                .forEach(tables::add);

        Holder<Enchantment> looting = lookup.lookupOrThrow(Registries.ENCHANTMENT).getOrThrow(Enchantments.LOOTING);
        Holder<Enchantment> fireAspect = lookup.lookupOrThrow(Registries.ENCHANTMENT).getOrThrow(Enchantments.FIRE_ASPECT);

        int lines = 0;
        try (PrintWriter out = new PrintWriter(new OutputStreamWriter(
                new GZIPOutputStream(new FileOutputStream(args[0])), StandardCharsets.UTF_8))) {

            for (Identifier id : tables) {
                LootTable table = lookup.lookupOrThrow(Registries.LOOT_TABLE)
                        .getOrThrow(ResourceKey.create(Registries.LOOT_TABLE, id)).value();
                String type = id.getPath().substring("entities/".length());
                boolean sheep = type.equals("sheep");

                for (int seed = 1; seed <= (sheep ? 3 : 12); seed++) {
                    for (int onFire = 0; onFire <= 1; onFire++) {
                        for (int player = 0; player <= 1; player++) {
                            for (int lootingLevel : new int[]{0, 1, 3}) {
                                for (int aspect = 0; aspect <= 1; aspect++) {
                                    for (int colour = sheep ? 0 : -1; colour < (sheep ? 16 : 0); colour++) {
                                        for (int sheared = 0; sheared <= (sheep ? 1 : 0); sheared++) {
                                            ItemStack sword = new ItemStack(Items.DIAMOND_SWORD);
                                            if (lootingLevel > 0) {
                                                sword.enchant(looting, lootingLevel);
                                            }
                                            if (aspect == 1) {
                                                sword.enchant(fireAspect, 2);
                                            }

                                            Entity self = victim(level, type, onFire == 1, colour, sheared == 1);
                                            List<ItemStack> drops = roll(level, table, seed, self, player == 1, sword);
                                            out.println("L " + id + " " + seed + " " + onFire + " " + player + " "
                                                    + lootingLevel + " " + aspect + " "
                                                    + (colour < 0 ? "-" : DyeColor.byId(colour).getSerializedName())
                                                    + " " + sheared + " =>" + format(drops));
                                            lines++;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            for (String cube : new String[]{"slime", "magma_cube"}) {
                Identifier id = Identifier.withDefaultNamespace("entities/" + cube);
                LootTable table = lookup.lookupOrThrow(Registries.LOOT_TABLE)
                        .getOrThrow(ResourceKey.create(Registries.LOOT_TABLE, id)).value();
                EntityType<?> entityType = BuiltInRegistries.ENTITY_TYPE.getValue(Identifier.withDefaultNamespace(cube));

                for (int size : new int[]{1, 2, 3, 4, 8}) {
                    for (int seed = 1; seed <= 12; seed++) {
                        for (int player = 0; player <= 1; player++) {
                            for (int lootingLevel : new int[]{0, 1, 3}) {
                                ItemStack sword = new ItemStack(Items.DIAMOND_SWORD);
                                if (lootingLevel > 0) {
                                    sword.enchant(looting, lootingLevel);
                                }

                                Entity self;
                                if (cube.equals("slime")) {
                                    SizedSlime slime = (SizedSlime) allocate(SizedSlime.class);
                                    slime.size = size;
                                    self = slime;
                                } else {
                                    SizedMagmaCube magma = (SizedMagmaCube) allocate(SizedMagmaCube.class);
                                    magma.size = size;
                                    self = magma;
                                }

                                set(Entity.class, self, "type", entityType);
                                set(Entity.class, self, "level", level);
                                set(Entity.class, self, "remainingFireTicks", 0);

                                List<ItemStack> drops = roll(level, table, seed, self, player == 1, sword);
                                out.println("S " + id + " " + seed + " 0 " + player + " " + lootingLevel + " 0 " + size
                                        + " =>" + format(drops));
                                lines++;
                            }
                        }
                    }
                }
            }

            for (String animal : new String[]{"cow", "pig", "sheep", "chicken"}) {
                Animal entity = (Animal) victim(level, animal, false, 0, false);
                StringBuilder line = new StringBuilder("F minecraft:" + animal + " =>");
                for (Item item : BuiltInRegistries.ITEM) {
                    if (entity.isFood(new ItemStack(item))) {
                        line.append(' ').append(BuiltInRegistries.ITEM.getKey(item));
                    }
                }
                out.println(line);
            }
        }

        System.out.println("entity loot: " + tables.size() + " tables, " + lines + " rolls");
    }

    static List<ItemStack> roll(ServerLevel level, LootTable table, long seed, Entity self, boolean byPlayer,
                                ItemStack sword) throws Exception {
        LivingEntity attacker;
        if (byPlayer) {
            Killer killer = (Killer) allocate(Killer.class);
            set(Entity.class, killer, "type", EntityTypes.PLAYER);
            set(Entity.class, killer, "level", level);
            killer.mainHand = sword;
            attacker = killer;
        } else {
            Attacker zombie = (Attacker) allocate(Attacker.class);
            set(Entity.class, zombie, "type", EntityTypes.ZOMBIE);
            set(Entity.class, zombie, "level", level);
            zombie.mainHand = sword;
            attacker = zombie;
        }

        DamageSource source = new DamageSource(
                lookup.lookupOrThrow(Registries.DAMAGE_TYPE).getOrThrow(byPlayer ? DamageTypes.PLAYER_ATTACK : DamageTypes.MOB_ATTACK),
                attacker, attacker);

        LootParams.Builder builder = new LootParams.Builder(level)
                .withParameter(LootContextParams.THIS_ENTITY, self)
                .withParameter(LootContextParams.ORIGIN, Vec3.ZERO)
                .withParameter(LootContextParams.DAMAGE_SOURCE, source)
                .withOptionalParameter(LootContextParams.ATTACKING_ENTITY, attacker)
                .withOptionalParameter(LootContextParams.DIRECT_ATTACKING_ENTITY, attacker);
        if (byPlayer) {
            builder = builder.withParameter(LootContextParams.LAST_DAMAGE_PLAYER, (ServerPlayer) attacker);
        }

        LootParams params = builder.create(LootContextParamSets.ENTITY);
        Constructor<LootContext> constructor = LootContext.class.getDeclaredConstructor(
                LootParams.class, RandomSource.class, net.minecraft.core.HolderGetter.Provider.class);
        constructor.setAccessible(true);
        LootContext context = constructor.newInstance(params, RandomSource.create(seed), lookup);

        List<ItemStack> drops = new ArrayList<>();
        table.getRandomItems(context, drops::add);
        return drops;
    }

    static Entity victim(ServerLevel level, String type, boolean onFire, int colour, boolean sheared) throws Exception {
        Entity entity;
        EntityType<?> entityType = BuiltInRegistries.ENTITY_TYPE.getValue(Identifier.withDefaultNamespace(type));

        switch (type) {
            case "cow" -> entity = (Entity) allocate(Cow.class);
            case "pig" -> entity = (Entity) allocate(Pig.class);
            case "chicken" -> entity = (Entity) allocate(Chicken.class);
            case "sheep" -> {
                Sheared sheep = (Sheared) allocate(Sheared.class);
                sheep.colour = DyeColor.byId(Math.max(colour, 0));
                sheep.sheared = sheared;
                entity = sheep;
            }
            default -> entity = (Entity) allocate(Generic.class);
        }

        set(Entity.class, entity, "type", entityType);
        set(Entity.class, entity, "level", level);
        set(Entity.class, entity, "remainingFireTicks", onFire ? 100 : 0);
        return entity;
    }

    static String format(List<ItemStack> drops) {
        StringBuilder text = new StringBuilder();
        for (ItemStack stack : drops) {
            text.append(' ').append(BuiltInRegistries.ITEM.getKey(stack.getItem())).append('*').append(stack.getCount());
        }
        return text.toString();
    }

    /**
     * The static registries with their tags, the datapack registries (enchantments, damage types)
     * through RegistryDataLoader, then the reloadable ones (loot tables, predicates, item modifiers,
     * context providers, recipes) against all of those, as ReloadableServerRegistries.reload does.
     */
    @SuppressWarnings({"unchecked", "rawtypes"})
    static void load(MultiPackResourceManager resources) throws Exception {
        List<Registry<?>> all = new ArrayList<>();
        java.util.Set<ResourceKey<? extends Registry<?>>> seen = new java.util.HashSet<>();
        RegistryLayer.createRegistryAccess().compositeAccess().registries().forEach(entry -> {
            all.add(entry.value());
            seen.add(entry.key());
        });

        TagLoader.loadTagsForExistingRegistries(resources, RegistryAccess.fromRegistryOfRegistries(BuiltInRegistries.REGISTRY))
                .forEach(Registry.PendingTags::apply);

        List<HolderLookup.RegistryLookup<?>> lookups = new ArrayList<>();
        all.forEach(registry -> lookups.add((HolderLookup.RegistryLookup<?>) registry));
        RegistryAccess.Frozen world = RegistryDataLoader.load(resources, lookups, RegistryDataLoader.WORLD_REGISTRIES, Runnable::run).join();
        world.registries().filter(entry -> !seen.contains(entry.key())).forEach(entry -> {
            all.add(entry.value());
            seen.add(entry.key());
        });

        List<HolderLookup.RegistryLookup<?>> withWorld = new ArrayList<>();
        all.forEach(registry -> withWorld.add((HolderLookup.RegistryLookup<?>) registry));
        RegistryAccess.Frozen reloadable = RegistryDataLoader.load(resources, withWorld, RegistryDataLoader.RELOADABLE_REGISTRIES, Runnable::run).join();
        reloadable.registries().filter(entry -> !seen.contains(entry.key())).forEach(entry -> all.add(entry.value()));

        RegistryAccess.Frozen combined = new RegistryAccess.ImmutableRegistryAccess(all).freeze();
        BuiltInRegistries.DATA_COMPONENT_INITIALIZERS.build(combined).forEach(DataComponentInitializers.PendingComponents::apply);
        lookup = combined;

        // Recipes are a reloadable registry now, and RecipeManager builds its map from the lookup.
        recipes = new RecipeManager(combined);
        System.out.println("recipes: " + recipes.getRecipes().size());
    }

    static void set(Class<?> owner, Object target, String name, Object value) throws Exception {
        Field field = owner.getDeclaredField(name);
        field.setAccessible(true);
        field.set(target, value);
    }

    static Object allocate(Class<?> type) throws Exception {
        Field f = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        f.setAccessible(true);
        return ((sun.misc.Unsafe) f.get(null)).allocateInstance(type);
    }
}
