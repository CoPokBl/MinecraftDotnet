import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.EnumMap;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.TreeSet;
import java.util.zip.GZIPOutputStream;
import net.minecraft.SharedConstants;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Holder;
import net.minecraft.core.RegistryAccess;
import net.minecraft.core.component.DataComponentPatch;
import net.minecraft.core.component.DataComponentType;
import net.minecraft.core.component.DataComponents;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.core.registries.Registries;
import net.minecraft.resources.Identifier;
import net.minecraft.resources.ResourceKey;
import net.minecraft.server.Bootstrap;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.PlayerAdvancements;
import net.minecraft.server.ReloadableServerRegistries;
import net.minecraft.server.dedicated.DedicatedServer;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.stats.Stat;
import net.minecraft.util.RandomSource;
import net.minecraft.util.Unit;
import net.minecraft.world.damagesource.DamageSource;
import net.minecraft.world.damagesource.DamageType;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.entity.ExperienceOrb;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.component.Weapon;
import net.minecraft.world.item.crafting.CraftingInput;
import net.minecraft.world.item.crafting.RepairItemRecipe;
import net.minecraft.world.item.enchantment.Enchantment;
import net.minecraft.world.item.enchantment.EnchantmentHelper;
import net.minecraft.world.item.enchantment.ItemEnchantments;
import net.minecraft.world.item.equipment.Equippable;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.levelgen.LegacyRandomSource;

/**
 * Runs vanilla's item durability over a corpus and writes what it decided, for
 * ManagedServer.Testing/Items/DurabilityConformanceTest.cs.
 *
 * What runs is vanilla's own: ItemStack.hurtAndBreak and hurtWithoutBreaking whole,
 * EnchantmentHelper.processDurabilityChange and modifyDurabilityToRepairFromXp over the enchantments the
 * vanilla datapack defines (so Unbreaking's remove_binomial draws and its armour requirement are the
 * game's), Item.mineBlock and ShearsItem.mineBlock, ItemStack.hurtEnemy and postHurtEnemy,
 * LivingEntity.doHurtEquipment, ExperienceOrb.repairPlayerItems and RepairItemRecipe.
 *
 * The level, the player and the server are subclasses allocated without a constructor. What they stub
 * is storage and bookkeeping: the level answers a seeded LegacyRandomSource, the server only the
 * registries a loot context resolves through, the player its equipment from a map, its own seeded random,
 * an empty advancement table and no statistics. onEquippedItemBroken is recorded rather than broadcast.
 * The C# side has nothing behind those either, so what this pins is the arithmetic, the random draws and
 * the order they are made in, not the packets a break sends.
 *
 * Not covered: anything that needs a running world, so which feature calls these and when (the break
 * event's deferral, the attack landing) is pinned by the C# tests alone.
 *
 * Line format, items as id[,d=damage][,m=max_damage][,u][,c=count][,e=enchantment/level+...]:
 *   D item amount seed => result nextInt          processDurabilityChange
 *   H item amount creative => count damage broke  hurtAndBreak, with a player when creative is 0 or 1
 *   W item amount => damage                       hurtWithoutBreaking
 *   M item block => damage                        mineBlock from the item as given, by a survival player
 *   A item => weapon damage                       hurtEnemy's answer and postHurtEnemy's wear
 *   E item damage_type amount => damage           doHurtEquipment over the armour slots, item in its own slot
 *   R xp seed item item item item item item => remaining damages... nextInt   repairPlayerItems
 *   C item item => match [result]                 RepairItemRecipe over a two by two
 */
public final class DurabilityHarness {
    static RegistryAccess.Frozen registries;
    static Level level;
    static Host host;
    static PrintWriter out;

    public static class Level extends ServerLevel {
        RandomSource random;
        MinecraftServer server;

        Level() {
            super(null, null, null, null, null, null, false, 0L, null, false);
        }

        @Override
        public RandomSource getRandom() {
            return random;
        }

        @Override
        public MinecraftServer getServer() {
            return server;
        }
    }

    public static class Server extends DedicatedServer {
        ReloadableServerRegistries.Holder holder;

        Server() {
            super(null, null, null, null, null, null, null, null, null, null);
        }

        @Override
        public ReloadableServerRegistries.Holder reloadableRegistries() {
            return holder;
        }
    }

    public static class Host extends ServerPlayer {
        // Allocated without a constructor, so these are assigned in main rather than initialised here.
        Map<EquipmentSlot, ItemStack> slots;
        RandomSource random;
        PlayerAdvancements advancements;
        boolean creative;
        List<EquipmentSlot> broken;

        Host() {
            super(null, null, null, null);
        }

        @Override
        public ServerLevel level() {
            return level;
        }

        @Override
        public RandomSource getRandom() {
            return random;
        }

        @Override
        public ItemStack getItemBySlot(EquipmentSlot slot) {
            return slots.getOrDefault(slot, ItemStack.EMPTY);
        }

        @Override
        public boolean hasInfiniteMaterials() {
            return creative;
        }

        @Override
        public PlayerAdvancements getAdvancements() {
            return advancements;
        }

        @Override
        public void awardStat(Stat<?> stat, int count) {
        }

        @Override
        public void onEquippedItemBroken(ItemStack brokenItem, EquipmentSlot inSlot) {
            broken.add(inSlot);
        }
    }

    public static void main(String[] args) throws Exception {
        if (args.length != 1) {
            System.err.println("Usage: DurabilityHarness <output-file>");
            System.exit(1);
        }

        SharedConstants.tryDetectVersion();
        Bootstrap.bootStrap();
        registries = Harness.buildRegistryAccess();

        Server server = allocate(Server.class);
        server.holder = new ReloadableServerRegistries.Holder(registries);
        level = allocate(Level.class);
        level.server = server;
        level.random = new LegacyRandomSource(0L);

        host = allocate(Host.class);
        host.random = new LegacyRandomSource(0L);
        host.slots = new EnumMap<>(EquipmentSlot.class);
        host.broken = new ArrayList<>();
        host.advancements = allocate(PlayerAdvancements.class);
        setField(PlayerAdvancements.class, host.advancements, "activeTriggers", new HashMap<>());

        try (PrintWriter writer = new PrintWriter(new OutputStreamWriter(
                new GZIPOutputStream(new FileOutputStream(args[0])), StandardCharsets.UTF_8))) {
            out = writer;
            processDurabilityChange();
            hurtAndBreak();
            hurtWithoutBreaking();
            mineBlock();
            attack();
            armour();
            mending();
            repairRecipe();
        }

        System.out.println("durability: " + lines + " lines");
    }

    static int lines;

    static void line(String text) {
        out.println(text);
        lines++;
    }

    // ---------------------------------------------------------------- the cases

    static final String[] UNBREAKING_ITEMS = {
        "minecraft:wooden_pickaxe", "minecraft:diamond_sword", "minecraft:diamond_chestplate",
        "minecraft:leather_boots", "minecraft:turtle_helmet", "minecraft:elytra", "minecraft:shield",
        "minecraft:fishing_rod", "minecraft:mace", "minecraft:trident", "minecraft:wolf_armor"
    };

    static void processDurabilityChange() {
        for (String id : UNBREAKING_ITEMS) {
            for (int unbreaking = 0; unbreaking <= 5; unbreaking++) {
                String spec = unbreaking == 0 ? id : id + ",e=minecraft:unbreaking/" + unbreaking;
                for (int amount : new int[] {1, 2, 3, 10, 200, 1000}) {
                    int seeds = amount == 1 ? 12 : 4;
                    for (int i = 0; i < seeds; i++) {
                        long seed = seed(i);
                        ItemStack stack = stack(spec);
                        level.random = new LegacyRandomSource(seed);
                        int result = EnchantmentHelper.processDurabilityChange(level, stack, amount);
                        line("D " + spec + " " + amount + " " + seed + " => " + result + " " + level.random.nextInt());
                    }
                }
            }
        }

        // Mending carries no item_damage, so it must neither change the answer nor draw.
        for (int i = 0; i < 4; i++) {
            long seed = seed(i);
            String spec = "minecraft:iron_pickaxe,e=minecraft:mending/1+minecraft:unbreaking/3";
            ItemStack stack = stack(spec);
            level.random = new LegacyRandomSource(seed);
            int result = EnchantmentHelper.processDurabilityChange(level, stack, 1);
            line("D " + spec + " 1 " + seed + " => " + result + " " + level.random.nextInt());
        }
    }

    static void hurtAndBreak() {
        for (Item item : BuiltInRegistries.ITEM) {
            ItemStack prototype = new ItemStack(item);
            if (!prototype.has(DataComponents.MAX_DAMAGE)) {
                continue;
            }

            String id = BuiltInRegistries.ITEM.getKey(item).toString();
            int max = prototype.getMaxDamage();
            for (int damage : new int[] {0, max - 2, max - 1}) {
                for (int amount : new int[] {0, 1, 3}) {
                    hurt(id + ",d=" + damage, amount, -1);
                }
            }

            hurt(id + ",d=" + (max - 1) + ",u", 5, -1);
        }

        String[] specs = {
            "minecraft:diamond_pickaxe,d=10,m=12",
            "minecraft:diamond_pickaxe,d=0,m=1",
            "minecraft:iron_sword,d=249,c=2",
            "minecraft:iron_sword,d=200,c=3",
            "minecraft:stick,m=10",
            "minecraft:stick,m=10,d=9",
            "minecraft:golden_hoe,d=31"
        };
        for (String spec : specs) {
            for (int amount : new int[] {1, 2, 40}) {
                hurt(spec, amount, -1);
                hurt(spec, amount, 0);
                hurt(spec, amount, 1);
            }
        }

        // Unbreaking at the edge: whether the last point lands is the draw.
        for (int i = 0; i < 12; i++) {
            long seed = seed(i);
            String spec = "minecraft:golden_pickaxe,d=31,e=minecraft:unbreaking/3";
            ItemStack stack = stack(spec);
            level.random = new LegacyRandomSource(seed);
            boolean[] broke = {false};
            stack.hurtAndBreak(1, level, null, b -> broke[0] = true);
            line("S " + spec + " 1 " + seed + " => " + stack.getCount() + " " + stack.getDamageValue() + " "
                + (broke[0] ? 1 : 0) + " " + level.random.nextInt());
        }
    }

    /** creative is -1 for no player, as a mob's item or a dispenser's is hurt. */
    static void hurt(String spec, int amount, int creative) {
        ItemStack stack = stack(spec);
        level.random = new LegacyRandomSource(0L);
        host.creative = creative == 1;
        boolean[] broke = {false};
        stack.hurtAndBreak(amount, level, creative < 0 ? null : host, b -> broke[0] = true);
        line("H " + spec + " " + amount + " " + creative + " => " + stack.getCount() + " " + damageOf(stack)
            + " " + (broke[0] ? 1 : 0));
    }

    static void hurtWithoutBreaking() {
        host.creative = false;
        for (String spec : new String[] {"minecraft:elytra,d=0", "minecraft:elytra,d=420", "minecraft:elytra,d=430",
                "minecraft:elytra,d=431", "minecraft:elytra,d=400,u", "minecraft:brush,d=60"}) {
            for (int amount : new int[] {1, 5, 50}) {
                ItemStack stack = stack(spec);
                level.random = new LegacyRandomSource(0L);
                stack.hurtWithoutBreaking(amount, host);
                line("W " + spec + " " + amount + " => " + stack.getDamageValue());
            }
        }
    }

    static final String[] BLOCKS = {
        "minecraft:stone", "minecraft:dirt", "minecraft:oak_log", "minecraft:obsidian", "minecraft:short_grass",
        "minecraft:torch", "minecraft:cobweb", "minecraft:fire", "minecraft:soul_fire", "minecraft:oak_leaves",
        "minecraft:bedrock", "minecraft:snow", "minecraft:sugar_cane", "minecraft:tall_grass", "minecraft:poppy",
        "minecraft:redstone_wire", "minecraft:glass", "minecraft:white_wool", "minecraft:vine", "minecraft:tnt",
        "minecraft:melon", "minecraft:bamboo", "minecraft:air"
    };

    static void mineBlock() {
        host.creative = false;
        host.slots.clear();
        for (Item item : BuiltInRegistries.ITEM) {
            ItemStack prototype = new ItemStack(item);
            if (!prototype.has(DataComponents.TOOL)) {
                continue;
            }

            String id = BuiltInRegistries.ITEM.getKey(item).toString();
            for (String block : BLOCKS) {
                BlockState state = BuiltInRegistries.BLOCK.getValue(Identifier.parse(block)).defaultBlockState();
                ItemStack stack = stack(id);
                host.slots.put(EquipmentSlot.MAINHAND, stack);
                level.random = new LegacyRandomSource(0L);
                item.mineBlock(stack, level, state, BlockPos.ZERO, host);
                line("M " + id + " " + block + " => " + damageOf(stack));
            }
        }

        // A tool given a damage per block of its own, and one about to break.
        for (String spec : new String[] {"minecraft:wooden_pickaxe,d=58", "minecraft:shears,d=237"}) {
            for (String block : new String[] {"minecraft:stone", "minecraft:short_grass"}) {
                BlockState state = BuiltInRegistries.BLOCK.getValue(Identifier.parse(block)).defaultBlockState();
                ItemStack stack = stack(spec);
                host.broken.clear();
                stack.getItem().mineBlock(stack, level, state, BlockPos.ZERO, host);
                line("M " + spec + " " + block + " => " + damageOf(stack) + (stack.isEmpty() ? " broke" : ""));
            }
        }
    }

    static void attack() {
        host.creative = false;
        for (Item item : BuiltInRegistries.ITEM) {
            ItemStack prototype = new ItemStack(item);
            if (!prototype.has(DataComponents.WEAPON) && !prototype.has(DataComponents.MAX_DAMAGE)) {
                continue;
            }

            String id = BuiltInRegistries.ITEM.getKey(item).toString();
            ItemStack stack = stack(id);
            host.slots.put(EquipmentSlot.MAINHAND, stack);
            level.random = new LegacyRandomSource(0L);
            boolean weapon = stack.hurtEnemy(null, host);
            if (weapon) {
                stack.postHurtEnemy(null, host);
            }

            line("A " + id + " => " + (weapon ? 1 : 0) + " " + damageOf(stack));
        }
    }

    static void armour() throws Exception {
        Method doHurtEquipment = LivingEntity.class.getDeclaredMethod("doHurtEquipment", DamageSource.class, float.class,
            EquipmentSlot[].class);
        doHurtEquipment.setAccessible(true);
        EquipmentSlot[] armour = {EquipmentSlot.FEET, EquipmentSlot.LEGS, EquipmentSlot.CHEST, EquipmentSlot.HEAD};
        host.creative = false;

        for (Item item : BuiltInRegistries.ITEM) {
            ItemStack prototype = new ItemStack(item);
            Equippable equippable = prototype.get(DataComponents.EQUIPPABLE);
            if (equippable == null || !prototype.has(DataComponents.MAX_DAMAGE)) {
                continue;
            }

            String id = BuiltInRegistries.ITEM.getKey(item).toString();
            for (String type : new String[] {"minecraft:player_attack", "minecraft:lava", "minecraft:on_fire", "minecraft:fall"}) {
                DamageSource source = new DamageSource(registries.lookupOrThrow(Registries.DAMAGE_TYPE)
                    .getOrThrow(ResourceKey.create(Registries.DAMAGE_TYPE, Identifier.parse(type))));
                for (float amount : new float[] {0f, 0.5f, 3.9f, 4f, 7.5f, 9f, 40f}) {
                    ItemStack stack = stack(id);
                    host.slots.clear();
                    host.slots.put(equippable.slot(), stack);
                    level.random = new LegacyRandomSource(0L);
                    doHurtEquipment.invoke(host, source, amount, armour);
                    line("E " + id + " " + type + " " + Float.floatToRawIntBits(amount) + " => " + damageOf(stack));
                }
            }
        }

        host.slots.clear();
    }

    static void mending() throws Exception {
        Method repairPlayerItems = ExperienceOrb.class.getDeclaredMethod("repairPlayerItems", ServerPlayer.class, int.class);
        repairPlayerItems.setAccessible(true);
        ExperienceOrb orb = allocate(ExperienceOrb.class);
        host.creative = false;

        EquipmentSlot[] slots = {EquipmentSlot.MAINHAND, EquipmentSlot.OFFHAND, EquipmentSlot.FEET, EquipmentSlot.LEGS,
            EquipmentSlot.CHEST, EquipmentSlot.HEAD};
        String[][] setups = {
            {"minecraft:diamond_pickaxe,d=50,e=minecraft:mending/1", "-", "-", "-", "-", "-"},
            {"minecraft:diamond_pickaxe,d=1,e=minecraft:mending/1", "-", "-", "-", "-", "-"},
            {"minecraft:diamond_pickaxe,d=3,e=minecraft:mending/1", "minecraft:shield,d=7,e=minecraft:mending/1", "-", "-", "-", "-"},
            {"minecraft:iron_sword,d=40,e=minecraft:mending/1", "minecraft:shield,d=7",
                "minecraft:iron_boots,d=30,e=minecraft:mending/1+minecraft:unbreaking/2", "-",
                "minecraft:iron_chestplate,d=0,e=minecraft:mending/1", "minecraft:iron_helmet,d=100,e=minecraft:mending/1"},
            {"minecraft:iron_sword,d=40,e=minecraft:mending/1,u", "-", "-", "-", "-", "-"},
            {"minecraft:iron_sword,d=40", "-", "-", "-", "-", "-"}
        };

        for (String[] setup : setups) {
            for (int xp : new int[] {1, 2, 3, 7, 20, 100}) {
                for (int n = 0; n < 4; n++) {
                    long seed = seed(n);
                    host.slots.clear();
                    List<ItemStack> stacks = new ArrayList<>();
                    for (int i = 0; i < slots.length; i++) {
                        ItemStack stack = setup[i].equals("-") ? ItemStack.EMPTY : stack(setup[i]);
                        stacks.add(stack);
                        host.slots.put(slots[i], stack);
                    }

                    host.random = new LegacyRandomSource(seed);
                    level.random = new LegacyRandomSource(seed + 100);
                    int remaining = (int) repairPlayerItems.invoke(orb, host, xp);

                    StringBuilder line = new StringBuilder("R " + xp + " " + seed);
                    for (String spec : setup) {
                        line.append(' ').append(spec);
                    }

                    line.append(" => ").append(remaining);
                    for (ItemStack stack : stacks) {
                        line.append(' ').append(stack.isEmpty() ? "-" : Integer.toString(damageOf(stack)));
                    }

                    line.append(' ').append(host.random.nextInt());
                    line(line.toString());
                }
            }
        }

        host.slots.clear();
    }

    static void repairRecipe() {
        String[][] pairs = {
            {"minecraft:wooden_pickaxe,d=10", "minecraft:wooden_pickaxe,d=50"},
            {"minecraft:wooden_pickaxe,d=0", "minecraft:wooden_pickaxe,d=0"},
            {"minecraft:wooden_pickaxe,d=58", "minecraft:wooden_pickaxe,d=58"},
            {"minecraft:wooden_pickaxe,d=30", "minecraft:wooden_pickaxe,d=29"},
            {"minecraft:netherite_sword,d=1000", "minecraft:netherite_sword,d=1500"},
            {"minecraft:elytra,d=400", "minecraft:elytra,d=400"},
            {"minecraft:wooden_pickaxe,d=10", "minecraft:stone_pickaxe,d=10"},
            {"minecraft:iron_sword,d=10,c=2", "minecraft:iron_sword,d=10"},
            {"minecraft:iron_sword,d=10,u", "minecraft:iron_sword,d=200,u"},
            {"minecraft:iron_sword,d=10,m=100", "minecraft:iron_sword,d=200"},
            {"minecraft:iron_sword,d=200", "minecraft:iron_sword,d=10,m=100"},
            {"minecraft:iron_sword,d=100,e=minecraft:sharpness/5+minecraft:vanishing_curse/1",
                "minecraft:iron_sword,d=100,e=minecraft:unbreaking/3"},
            {"minecraft:iron_boots,d=100,e=minecraft:binding_curse/1",
                "minecraft:iron_boots,d=100,e=minecraft:vanishing_curse/1+minecraft:mending/1"},
            {"minecraft:stick", "minecraft:stick"},
            {"minecraft:stick,m=10,d=5", "minecraft:stick,m=10,d=5"},
            {"minecraft:stick,m=10", "minecraft:stick,m=10"},
            {"minecraft:enchanted_book,m=10,d=2", "minecraft:enchanted_book,m=10,d=3"}
        };

        for (String[] pair : pairs) {
            // Both orders, and spread over the grid with a gap, since the order the two are read in is
            // which one's item the result takes.
            for (int layout = 0; layout < 3; layout++) {
                ItemStack a = stack(pair[0]);
                ItemStack b = stack(pair[1]);
                List<ItemStack> cells = switch (layout) {
                    case 0 -> List.of(a, b, ItemStack.EMPTY, ItemStack.EMPTY);
                    case 1 -> List.of(b, ItemStack.EMPTY, ItemStack.EMPTY, a);
                    default -> List.of(a, ItemStack.EMPTY, b, ItemStack.EMPTY);
                };
                CraftingInput input = CraftingInput.of(2, 2, cells);
                boolean matches = RepairItemRecipe.INSTANCE.matches(input, null);
                StringBuilder line = new StringBuilder("C " + layout + " " + pair[0] + " " + pair[1] + " => "
                    + (matches ? 1 : 0));
                if (matches) {
                    line.append(' ').append(describe(RepairItemRecipe.INSTANCE.assemble(input)));
                }

                line(line.toString());
            }
        }

        // Three items is never a repair, even with two of them a pair.
        ItemStack a = stack("minecraft:wooden_pickaxe,d=10");
        ItemStack b = stack("minecraft:wooden_pickaxe,d=20");
        ItemStack c = stack("minecraft:wooden_pickaxe,d=30");
        CraftingInput three = CraftingInput.of(2, 2, List.of(a, b, c, ItemStack.EMPTY));
        line("C3 => " + (RepairItemRecipe.INSTANCE.matches(three, null) ? 1 : 0));
    }

    /**
     * Seeds spread apart, since LegacyRandomSource's first draw barely moves between neighbouring seeds:
     * seeds 0 to 7 all open with a float near 0.73, which would test one side of a 0.75 chance only.
     */
    static long seed(int i) {
        return i * 0x9E3779B97F4A7C15L + 0x2545F4914F6CDD1DL;
    }

    // ---------------------------------------------------------------- stacks

    static ItemStack stack(String spec) {
        String[] parts = spec.split(",");
        Item item = BuiltInRegistries.ITEM.getValue(Identifier.parse(parts[0]));
        ItemStack stack = new ItemStack(item);
        for (int i = 1; i < parts.length; i++) {
            String part = parts[i];
            if (part.equals("u")) {
                stack.set(DataComponents.UNBREAKABLE, Unit.INSTANCE);
            } else if (part.startsWith("d=")) {
                stack.set(DataComponents.DAMAGE, Integer.parseInt(part.substring(2)));
            } else if (part.startsWith("m=")) {
                stack.set(DataComponents.MAX_DAMAGE, Integer.parseInt(part.substring(2)));
            } else if (part.startsWith("c=")) {
                stack.setCount(Integer.parseInt(part.substring(2)));
            } else if (part.startsWith("e=")) {
                for (String entry : part.substring(2).split("\\+")) {
                    String[] pair = entry.split("/");
                    Holder<Enchantment> enchantment = registries.lookupOrThrow(Registries.ENCHANTMENT)
                        .getOrThrow(ResourceKey.create(Registries.ENCHANTMENT, Identifier.parse(pair[0])));
                    // A book stores its enchantments rather than having them.
                    if (stack.has(DataComponents.STORED_ENCHANTMENTS)) {
                        ItemEnchantments.Mutable stored = new ItemEnchantments.Mutable(
                            stack.getOrDefault(DataComponents.STORED_ENCHANTMENTS, ItemEnchantments.EMPTY));
                        stored.upgrade(enchantment, Integer.parseInt(pair[1]));
                        stack.set(DataComponents.STORED_ENCHANTMENTS, stored.toImmutable());
                    } else {
                        stack.enchant(enchantment, Integer.parseInt(pair[1]));
                    }
                }
            } else {
                throw new IllegalArgumentException(spec);
            }
        }

        return stack;
    }

    /** The raw component, not getDamageValue, so an out of range write would show. */
    static int damageOf(ItemStack stack) {
        return stack.getOrDefault(DataComponents.DAMAGE, 0);
    }

    /**
     * A result as its item, count, damage, maximum, enchantments sorted by id, and the components its
     * patch names, sorted, with a removal marked by a leading bang.
     */
    static String describe(ItemStack stack) {
        StringBuilder text = new StringBuilder(BuiltInRegistries.ITEM.getKey(stack.getItem()).toString());
        text.append(' ').append(stack.getCount()).append(' ').append(damageOf(stack)).append(' ').append(stack.getMaxDamage());

        TreeSet<String> enchantments = new TreeSet<>();
        for (DataComponentType<ItemEnchantments> type : List.of(DataComponents.ENCHANTMENTS, DataComponents.STORED_ENCHANTMENTS)) {
            ItemEnchantments present = stack.getOrDefault(type, ItemEnchantments.EMPTY);
            for (Holder<Enchantment> enchantment : present.keySet()) {
                enchantments.add(enchantment.unwrapKey().orElseThrow().identifier() + "/" + present.getLevel(enchantment));
            }
        }

        text.append(' ').append(enchantments.isEmpty() ? "-" : String.join("+", enchantments));

        TreeSet<String> patch = new TreeSet<>();
        DataComponentPatch.SplitResult components = stack.getComponentsPatch().split();
        components.added().keySet().forEach(type -> patch.add(BuiltInRegistries.DATA_COMPONENT_TYPE.getKey(type).toString()));
        components.removed().forEach(type -> patch.add("!" + BuiltInRegistries.DATA_COMPONENT_TYPE.getKey(type)));
        text.append(' ').append(patch.isEmpty() ? "-" : String.join("+", patch));
        return text.toString();
    }

    // ---------------------------------------------------------------- reflection

    static sun.misc.Unsafe unsafe() throws Exception {
        Field f = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
        f.setAccessible(true);
        return (sun.misc.Unsafe) f.get(null);
    }

    @SuppressWarnings("unchecked")
    static <T> T allocate(Class<T> type) throws Exception {
        return (T) unsafe().allocateInstance(type);
    }

    static void setField(Class<?> owner, Object target, String name, Object value) throws Exception {
        Field field = owner.getDeclaredField(name);
        sun.misc.Unsafe unsafe = unsafe();
        unsafe.putObject(target, unsafe.objectFieldOffset(field), value);
    }
}
