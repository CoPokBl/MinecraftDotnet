using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using ManagedServer.Spawning;
using ManagedServer.Terrain.Biomes;
using ManagedServer.Terrain.Features.Values;
using ManagedServer.Terrain.Structures;
using ManagedServer.Testing.Terrain;
using ManagedServer.Worlds;
using Minecraft.Data.Attributes;
using Minecraft.Data.Enchantments;
using Minecraft.Data.Entities;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using ManagedServer.Terrain.Data;
using Minecraft.Implementations.Storage;
using NBT;
using NBT.Tags;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Testing.Spawning;

/// <summary>
/// Replays <c>Conformance/naturalspawning.sh</c>: the port of <c>NaturalSpawner</c> as
/// <c>ServerChunkCache.tickChunks</c> drives it, every type's spawn facts and placement, and
/// <c>Mob.checkDespawn</c>, against what the real code decided.
/// </summary>
/// <remarks>
/// A trial is one tick over a built scene: the state counted from the trial's entities, the categories
/// its caps leave, and a few chunks spawned in order, with the level random seeded as vanilla's was. Every
/// mob is compared whole, in the order vanilla added it to the level: where it stands, which way it
/// faces, and everything its <c>finalizeSpawn</c> decided, equipment and enchantments included. A mob
/// another's <c>finalizeSpawn</c> built (a jockey, a rider) had an unseeded random of its own, so what it
/// draws from that is left out of its comparison.
/// </remarks>
[TestFixture]
public class NaturalSpawningConformanceTest {
    private const string FixtureName = "vanilla-natural-spawns.bin.gz";

    private static readonly Lazy<Fixture> Loaded = new(() =>
        Read(Path.Combine(TestContext.CurrentContext.TestDirectory, "Spawning", FixtureName)));

    private static MinecraftRegistry Registry => VanillaRegistry.Data;

    [Test]
    public void EveryTypeHasVanillasSpawnFacts() {
        List<string> failures = [];
        foreach (TypeFacts facts in Loaded.Value.Facts) {
            if (!Registry.EntityTypes.Contains(facts.Id)) {
                failures.Add($"{facts.Id}: not in the registry");
                continue;
            }

            IEntityType type = Registry.EntityTypes[facts.Id];
            SpawnRules.Placement placement = SpawnRules.For(type);
            string ours = $"{Category(type.Category())} peaceful={type.IsAllowedInPeaceful()} far={type.CanSpawnFarFromPlayer()} "
                          + $"summon={type.CanSummon()} scale={R(type.SpawnDimensionsScale())} "
                          + $"placement={(SpawnRules.IsRegistered(type) ? Placement(placement.Type) : "none")} heightmap={Heightmap(placement.Heightmap)}";
            string theirs = $"{facts.Category} peaceful={facts.Peaceful} far={facts.Far} summon={facts.Summon} scale={R(facts.Scale)} "
                            + $"placement={facts.Placement} heightmap={facts.Heightmap}";
            if (ours != theirs) {
                failures.Add($"{facts.Id}:\n  vanilla {theirs}\n  ours    {ours}");
            }
        }

        foreach (string failure in failures.Take(20)) {
            TestContext.Out.WriteLine(failure);
        }

        Assert.That(failures, Is.Empty);
    }

    [Test]
    public void EveryTrialSpawnsWhatVanillaSpawned() {
        Fixture fixture = Loaded.Value;
        VanillaSpawnData data = VanillaSpawnData.Load(VanillaPack.Source, Registry);
        int trials = 0, mobs = 0;
        List<string> failures = [];
        Dictionary<string, int> byType = [];

        foreach (Scene scene in fixture.Scenes) {
            foreach (Trial trial in scene.Trials) {
                trials++;
                List<string> expected = [];
                for (int i = 0; i < trial.Spawned.Count; i++) {
                    Recorded recorded = trial.Spawned[i];
                    expected.Add(Describe(recorded));
                    string id = recorded.Tag["id"].GetString();
                    byType[id] = byType.GetValueOrDefault(id) + 1;
                }

                mobs += expected.Count;
                (List<string> actual, int[] counts) = Replay(scene, trial, data);
                List<string> countDiffs = [];
                for (int c = 0; c < counts.Length; c++) {
                    if (counts[c] != trial.Counts[c]) {
                        countDiffs.Add($"{(MobCategory)c} {trial.Counts[c]} vs {counts[c]}");
                    }
                }

                if (!expected.SequenceEqual(actual) || countDiffs.Count > 0) {
                    int first = Enumerable.Range(0, Math.Max(expected.Count, actual.Count))
                        .FirstOrDefault(i => i >= expected.Count || i >= actual.Count || expected[i] != actual[i]);
                    failures.Add($"{scene.Name} trial {trial.Seed} (first difference at {first}, counts {string.Join(", ", countDiffs)}):\n"
                                 + $"  vanilla {string.Join("\n          ", expected.Skip(first).Take(3))}\n"
                                 + $"  ours    {string.Join("\n          ", actual.Skip(first).Take(3))}");
                }
            }
        }

        TestContext.Out.WriteLine($"{trials} trials, {mobs} mobs, {failures.Count} trials differ");
        TestContext.Out.WriteLine(string.Join(", ", byType.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));
        foreach (string failure in failures.Take(8)) {
            TestContext.Out.WriteLine(failure);
        }

        foreach (string failure in failures.Skip(8)) {
            TestContext.Out.WriteLine(failure[..failure.IndexOf('\n')]);
        }

        Assert.That(failures, Is.Empty);
    }

    [Test]
    public void EveryDespawnCaseDecidesWhatVanillaDecided() {
        List<string> failures = [];
        foreach (DespawnCase c in Loaded.Value.Despawns) {
            IEntityType type = Registry.EntityTypes[c.Type];
            DespawnSubject subject = new(type) { PersistenceRequired = c.Persistent, HasCustomName = c.Named, TickCount = c.TickCount };
            SpawnPlayer? player = c.PlayerPresent ? new SpawnPlayer(new Vec3<double>(16.5, 70, 16.5), false, false) : null;
            MobSpawnChecks.Despawn decision = MobSpawnChecks.CheckDespawn(subject, (Difficulty)c.Difficulty, c.Position, player,
                c.NoActionTime, new LegacyRandomSource(c.Seed));
            bool removed = decision == MobSpawnChecks.Despawn.Discard;
            int idleAfter = decision == MobSpawnChecks.Despawn.KeepAndResetIdle ? 0 : c.NoActionTime;
            if (removed != c.Removed || !removed && idleAfter != c.NoActionTimeAfter) {
                failures.Add($"{c.Type} at {c.Position} idle {c.NoActionTime} difficulty {c.Difficulty} persistent {c.Persistent} named {c.Named} "
                             + $"ticks {c.TickCount}: vanilla removed={c.Removed} idle={c.NoActionTimeAfter}, ours removed={removed} idle={idleAfter}");
            }
        }

        TestContext.Out.WriteLine($"{Loaded.Value.Despawns.Count} despawn cases, {Loaded.Value.Despawns.Count(c => c.Removed)} removed, {failures.Count} differ");
        foreach (string failure in failures.Take(20)) {
            TestContext.Out.WriteLine(failure);
        }

        Assert.That(failures, Is.Empty);
    }

    /// <summary>One trial through the port, the spawned mobs described in vanilla's add order, and the counts after.</summary>
    private static (List<string> Mobs, int[] Counts) Replay(Scene scene, Trial trial, VanillaSpawnData data) {
        FixtureLevel level = new(scene, trial, data);
        foreach (Placed placed in trial.Existing) {
            level.Entities.Add(new FixtureEntity(Registry.EntityTypes[placed.Type], placed.Position, null));
        }

        // Boxed once, since the calculator counts per player by reference.
        object[] boxed = trial.Players.Select(p => (object)p).ToArray();
        LocalMobCapCalculator localCaps = new((chunkX, chunkZ) => PlayersNear(trial.Players, boxed, chunkX, chunkZ));
        SpawnState state = SpawnState.Create(trial.SpawnableCount, trial.Existing.Select(p => {
                IEntityType type = Registry.EntityTypes[p.Type];
                Vec3<int> pos = new((int)Math.Floor(p.Position.X), (int)Math.Floor(p.Position.Y), (int)Math.Floor(p.Position.Z));
                return new SpawnState.Counted(type, pos, EntityClasses.Is(type.Identifier, EntityClass.Mob), p.Persistent,
                    scene.Contains(pos.X, pos.Z));
            }), localCaps,
            (type, pos) => data.For(level.DimensionType, level.GetBiome(pos.X, pos.Y, pos.Z)).Spawns.SpawnCost(type));
        List<MobCategory> categories = NaturalSpawner.FilteredSpawningCategories(state, trial.Difficulty != (int)Difficulty.Peaceful,
            trial.SpawnPersistent);

        Queue<long> seeds = new(trial.Spawned.Where(s => s.Seeded).Select(s => s.Seed));
        NaturalSpawner.Context context = new(level, data, () => seeds.Count > 0 ? new LegacyRandomSource(seeds.Dequeue()) : new LegacyRandomSource(0)) {
            NewCompanionRandom = () => new LegacyRandomSource(0)
        };

        List<(SpawnedMob Mob, bool Seeded)> added = [];
        foreach (Vec2<int> chunk in trial.Chunks) {
            NaturalSpawner.SpawnForChunk(context, chunk.X, chunk.Y, state, categories, mob => {
                foreach (SpawnedMob entity in NaturalSpawner.AddOrder(mob)) {
                    added.Add((entity, ReferenceEquals(entity, mob)));
                    level.Entities.Add(new FixtureEntity(entity.Type, entity.Position, entity));
                }

                foreach (SpawnedMob entity in NaturalSpawner.AddOrder(mob)) {
                    if (entity.RidingExisting is FixtureEntity existing) {
                        existing.Ridden = true;
                    }

                    if (entity.Riding is { } vehicle && level.Entities.FirstOrDefault(e => e.Spawned == vehicle) is { } made) {
                        made.Ridden = true;
                    }
                }
            });
        }

        List<SpawnedMob> order = added.Select(a => a.Mob).ToList();
        List<string> described = added.Select(a => Describe(a.Mob, a.Seeded, order)).ToList();
        int[] counts = Enum.GetValues<MobCategory>().Select(state.Count).ToArray();
        return (described, counts);
    }

    private static IReadOnlyList<object> PlayersNear(IReadOnlyList<SpawnPlayer> players, object[] boxed, int chunkX, int chunkZ) {
        bool near = players.Any(p => Math.Max(Math.Abs(((int)Math.Floor(p.Position.X) >> 4) - chunkX),
            Math.Abs(((int)Math.Floor(p.Position.Z) >> 4) - chunkZ)) <= NaturalSpawner.SpawnDistanceChunk);
        return near
            ? boxed.Where(p => LocalMobCapCalculator.PlayerCloseEnoughForSpawning((SpawnPlayer)p, chunkX, chunkZ)).ToArray()
            : [];
    }

    // ------------------------------------------------------------------------------------------ descriptions

    private static string R(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string R(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static readonly Identifier RandomSpawnBonus = "minecraft:random_spawn_bonus";

    /// <summary>The fields a mob drawing from an unseeded random of its own has no fixed answer for.</summary>
    private static bool OwnRandomField(string type, string field) {
        bool zombie = EntityClasses.Is(Identifier.Parse(type), EntityClass.Zombie);
        return field switch {
            "modifiers" or "minecraft:spawn_reinforcements" or "CanBreakDoors" => zombie,
            "mainhand" => type == "minecraft:piglin",
            "type" => type == "minecraft:salmon",
            _ => false
        };
    }

    /// <summary>
    /// The types whose <c>finalizeSpawn</c> rolls <c>CanPickUpLoot</c>. Others keep what their constructor set
    /// (a fox or a dolphin picks things up), which is the class's and not the spawn's.
    /// </summary>
    private static bool LootRolled(string type) {
        Identifier id = Identifier.Parse(type);
        return EntityClasses.Is(id, EntityClass.Zombie) || EntityClasses.Is(id, EntityClass.AbstractSkeleton);
    }

    private sealed class Description(string id, bool seeded) {
        private readonly SortedDictionary<string, string> _fields = new(StringComparer.Ordinal);

        public void Set(string field, string? value) {
            if (value != null && (seeded || !OwnRandomField(id, field)) && (field != "loot" || LootRolled(id))) {
                _fields[field] = value;
            }
        }

        /// <summary>
        /// A cube that grows faces its head yaw, which its constructor drew from its own random before any
        /// spawn check, so its yaw is nobody's to compare.
        /// </summary>
        public void DropGrownCubeYaw() {
            if (_fields.TryGetValue("size", out string? size) && size != "1") {
                _fields.Remove("yaw");
            }
        }

        public override string ToString() => id + " " + string.Join(" ", _fields.Select(f => $"{f.Key}={f.Value}"));
    }

    private static string Describe(Recorded recorded) {
        CompoundTag tag = recorded.Tag;
        string id = tag["id"].GetString();
        IEntityType type = Registry.EntityTypes[Identifier.Parse(id)];
        Description d = new(id, recorded.Seeded);
        ListTag pos = tag["Pos"].GetList();
        d.Set("pos", $"{R(pos.Tags[0].GetDouble())},{R(pos.Tags[1].GetDouble())},{R(pos.Tags[2].GetDouble())}");
        d.Set("yaw", R(tag["Rotation"].GetList().Tags[0].GetFloat()));
        d.Set("vehicle", recorded.Vehicle.ToString());
        d.Set("left", Flag(tag["LeftHanded"]));
        d.Set("persistent", Flag(tag["PersistenceRequired"]));
        d.Set("loot", Flag(tag["CanPickUpLoot"]));
        d.Set("baby", (tag["Age"] is IntegerTag { Value: < 0 } || tag["IsBaby"] is ByteTag { Value: not 0 }) ? "1" : "0");

        List<string> modifiers = [];
        if (tag["attributes"] is ListTag attributes) {
            foreach (INbtTag entry in attributes.Tags) {
                CompoundTag attribute = entry.GetCompound();
                string attributeId = attribute["id"].GetString();
                IAttribute att = Registry.Attributes[Identifier.Parse(attributeId)];
                double baseValue = attribute["base"].GetDouble();
                if (baseValue != type.DefaultAttributeValue(att)) {
                    d.Set(attributeId, R(baseValue));
                }

                if (attribute["modifiers"] is ListTag list) {
                    foreach (INbtTag m in list.Tags) {
                        CompoundTag modifier = m.GetCompound();
                        string modifierId = modifier["id"].GetString();
                        double amount = modifier["amount"].GetDouble();
                        if (modifierId.StartsWith("minecraft:effect.", StringComparison.Ordinal)) {
                            continue;
                        }

                        if (modifierId == RandomSpawnBonus.ToString() && attributeId == Attribute.FollowRange.Identifier.ToString()) {
                            d.Set("bonus", R(amount));
                        } else {
                            modifiers.Add($"{attributeId}:{modifierId}:{R(amount)}:{modifier["operation"].GetString()}");
                        }
                    }
                }
            }
        }

        d.Set("bonus", d.ToString().Contains(" bonus=") ? null : "0");
        d.Set("modifiers", string.Join(",", modifiers.OrderBy(m => m, StringComparer.Ordinal)));

        if (tag["equipment"] is CompoundTag equipment) {
            foreach ((string slot, INbtTag item) in equipment.Children) {
                d.Set(slot, DescribeItem(item.GetCompound()));
            }
        }

        if (tag["drop_chances"] is CompoundTag drops) {
            d.Set("drops", string.Join(",", drops.Children.OrderBy(c => c.key, StringComparer.Ordinal).Select(c => $"{c.key}:{R(c.child.GetFloat())}")));
        }

        if (tag["active_effects"] is ListTag effects) {
            List<string> described = [];
            foreach (INbtTag entry in effects.Tags) {
                CompoundTag effect = entry.GetCompound();
                described.Add($"{effect["id"].GetString()}:{effect["amplifier"]?.GetByte() ?? 0}:{effect["duration"]?.GetInteger() ?? 0}");
            }

            d.Set("effects", string.Join(",", described));
        }

        if (tag["Brain"] is CompoundTag brain && brain["memories"] is CompoundTag memories) {
            foreach ((string key, INbtTag memory) in memories.Children) {
                CompoundTag m = memory.GetCompound();
                d.Set(key, m["ttl"] is { } ttl ? ttl.GetLong().ToString() : m["value"] is IntegerTag value ? value.Value.ToString() : null);
            }
        }

        d.Set("CanBreakDoors", Flag(tag["CanBreakDoors"]));
        d.Set("size", tag["Size"] is { } size ? (size.GetInteger() + 1).ToString() : null);
        d.Set("villager", tag["VillagerData"] is CompoundTag villager ? villager["type"].GetString() : null);
        d.Set("Variant", tag["Variant"] is IntegerTag variant ? variant.Value.ToString() : null);
        d.Set("type", tag["type"] is StringTag salmon ? salmon.Value : null);
        d.Set("variant", tag["variant"] is StringTag registryVariant ? registryVariant.Value : null);
        d.Set("sound", tag["sound_variant"] is StringTag sound ? sound.Value : null);
        d.Set("leader", Flag(tag["PatrolLeader"]) == "1" ? "1" : null);
        d.Set("patrolling", Flag(tag["Patrolling"]) == "1" ? "1" : null);
        d.Set("raid", tag["CanJoinRaid"] is { } raid ? Flag(raid) : null);
        d.Set("jockey", Flag(tag["IsChickenJockey"]) == "1" ? "1" : null);
        d.Set("Color", tag["Color"] is { } color ? color.GetByte().ToString() : null);
        d.Set("RabbitType", tag["RabbitType"] is { } rabbit ? rabbit.GetInteger().ToString() : null);
        d.DropGrownCubeYaw();
        return d.ToString();
    }

    private static string? Flag(INbtTag? tag) => tag is ByteTag b ? b.Value != 0 ? "1" : "0" : "0";

    private static string DescribeItem(CompoundTag item) {
        StringBuilder text = new(item["id"].GetString());
        int count = item["count"]?.GetInteger() ?? 1;
        if (count != 1) {
            text.Append($"x{count}");
        }

        if (item["components"] is CompoundTag components && components["minecraft:enchantments"] is CompoundTag enchantments) {
            CompoundTag levels = enchantments["levels"] as CompoundTag ?? enchantments;
            text.Append('[').Append(string.Join(",", levels.Children.OrderBy(c => c.key, StringComparer.Ordinal)
                .Select(c => $"{c.key}:{c.child.GetInteger()}"))).Append(']');
        }

        return text.ToString();
    }

    private static string Describe(SpawnedMob mob, bool seeded, List<SpawnedMob> order) {
        string id = mob.Type.Identifier.ToString();
        Description d = new(id, seeded);
        d.Set("pos", $"{R(mob.Position.X)},{R(mob.Position.Y)},{R(mob.Position.Z)}");
        d.Set("yaw", R(mob.Yaw));
        d.Set("vehicle", (mob.Riding is { } riding ? order.FindIndex(m => ReferenceEquals(m, riding)) : mob.RidingExisting != null ? -2 : -1).ToString());
        d.Set("left", mob.LeftHanded ? "1" : "0");
        d.Set("persistent", mob.PersistenceRequired ? "1" : "0");
        d.Set("loot", mob.CanPickUpLoot == true ? "1" : "0");
        d.Set("baby", mob.Baby ? "1" : "0");
        foreach ((Identifier attribute, double value) in mob.BaseAttributes) {
            if (value != mob.Type.DefaultAttributeValue(Registry.Attributes[attribute])) {
                d.Set(attribute.ToString(), R(value));
            }
        }

        d.Set("bonus", R(mob.FollowRangeBonus));
        d.Set("modifiers", string.Join(",", mob.Modifiers
            .Select(m => $"{m.Attribute}:{m.Id}:{R(m.Amount)}:{m.Operation.ToProtocolString()}").OrderBy(m => m, StringComparer.Ordinal)));
        foreach ((EquipmentSlot slot, ItemStack item) in mob.Equipment) {
            d.Set(NaturalSpawnApplier.SlotName(slot), DescribeItem(item));
        }

        if (mob.MainHandItem is { } held) {
            d.Set("mainhand", held.ToString());
        }

        if (mob.DropChances.Count > 0) {
            d.Set("drops", string.Join(",", mob.DropChances.Select(p => (NaturalSpawnApplier.SlotName(p.Key), p.Value))
                .OrderBy(p => p.Item1, StringComparer.Ordinal).Select(p => $"{p.Item1}:{R(p.Value)}")));
        }

        if (mob.Effects.Count > 0) {
            d.Set("effects", string.Join(",", mob.Effects.Select(e => $"{e.Effect}:{e.Amplifier}:{e.Duration}")));
        }

        foreach ((Identifier key, int value) in mob.Memories) {
            d.Set(key.ToString(), value.ToString());
        }

        d.Set("CanBreakDoors", mob.CanBreakDoors == true ? "1" : "0");
        d.Set("size", mob.CubeSize?.ToString());
        d.Set("villager", mob.VillagerType?.ToString());
        d.Set("Variant", mob.Type.Identifier == EntityType.Rabbit.Identifier ? null : mob.VariantId?.ToString());
        d.Set("type", mob.SalmonType);
        d.Set("variant", mob.Variant?.ToString());
        d.Set("sound", mob.SoundVariant?.ToString());
        d.Set("leader", mob.PatrolLeader == true ? "1" : null);
        d.Set("patrolling", mob.Patrolling == true ? "1" : null);
        d.Set("raid", mob.CanJoinRaid is { } raid ? raid ? "1" : "0" : null);
        d.Set("jockey", mob.ChickenJockey ? "1" : null);
        d.Set("Color", mob.SheepColor is { } color ? ((int)color).ToString() : null);
        d.Set("RabbitType", mob.Type.Identifier == EntityType.Rabbit.Identifier ? mob.VariantId?.ToString() : null);
        d.DropGrownCubeYaw();
        return d.ToString();
    }

    private static string DescribeItem(ItemStack item) {
        StringBuilder text = new(item.Type.Identifier.ToString());
        if (item.Count != 1) {
            text.Append($"x{item.Count}");
        }

        (IEnchantment, int)[] enchantments = item.GetOrDefault(DataComponent.Enchantments, []);
        if (enchantments.Length > 0) {
            text.Append('[').Append(string.Join(",", enchantments.OrderBy(e => e.Item1.Identifier.ToString(), StringComparer.Ordinal)
                .Select(e => $"{e.Item1.Identifier}:{e.Item2}"))).Append(']');
        }

        return text.ToString();
    }

    private static string Category(MobCategory category) => category switch {
        MobCategory.Monster => "monster",
        MobCategory.Creature => "creature",
        MobCategory.Ambient => "ambient",
        MobCategory.Axolotls => "axolotls",
        MobCategory.UndergroundWaterCreature => "underground_water_creature",
        MobCategory.WaterCreature => "water_creature",
        MobCategory.WaterAmbient => "water_ambient",
        _ => "misc"
    };

    private static string Placement(SpawnPlacementType type) => type switch {
        SpawnPlacementType.InWater => "in_water",
        SpawnPlacementType.InLava => "in_lava",
        SpawnPlacementType.OnGround => "on_ground",
        _ => "no_restrictions"
    };

    private static string Heightmap(HeightmapType type) => type switch {
        HeightmapType.MotionBlocking => "MOTION_BLOCKING",
        HeightmapType.MotionBlockingNoLeaves => "MOTION_BLOCKING_NO_LEAVES",
        HeightmapType.WorldSurface => "WORLD_SURFACE",
        _ => type.ToString()
    };

    // ------------------------------------------------------------------------------------------ the level

    /// <summary>An entity of the trial as the spawner sees it.</summary>
    private sealed class FixtureEntity(IEntityType type, Vec3<double> position, SpawnedMob? spawned) : ISpawnEntity {
        public IEntityType Type => type;

        public Box BoundingBox => spawned?.BoundingBox ?? new Box(position.X - (float)type.Width / 2.0f, position.Y,
            position.Z - (float)type.Width / 2.0f, position.X + (float)type.Width / 2.0f, position.Y + (float)type.Height,
            position.Z + (float)type.Width / 2.0f);

        public bool BlocksBuilding {
            get {
                Identifier id = type.Identifier;
                return EntityClasses.Is(id, EntityClass.LivingEntity) || EntityClasses.Is(id, EntityClass.AbstractBoat)
                       || EntityClasses.Is(id, EntityClass.AbstractMinecart);
            }
        }

        public bool CanBeCollidedWith => EntityClasses.Is(type.Identifier, EntityClass.AbstractBoat)
                                         || EntityClasses.Is(type.Identifier, EntityClass.AbstractMinecart)
                                         || type.Identifier == EntityType.Shulker.Identifier;

        public SpawnedMob? Spawned => spawned;

        public bool Ridden { get; set; }

        public bool NotBeingRidden => !Ridden;
    }

    private sealed class FixtureLevel : INaturalSpawnLevel {
        private readonly Scene _scene;
        private readonly Trial _trial;
        private readonly VanillaSpawnData _data;
        private readonly BiomeZoom.Resolver _resolver;
        private readonly uint[] _states;
        private readonly Identifier[] _biomes;

        public FixtureLevel(Scene scene, Trial trial, VanillaSpawnData data) {
            _scene = scene;
            _trial = trial;
            _data = data;
            _resolver = new BiomeZoom(BiomeZoom.ObfuscateSeed(scene.Seed)).NewResolver();
            _states = scene.States;
            _biomes = scene.BiomeIds;
            Random = new LegacyRandomSource(trial.Seed);
            (MonsterSpawnLightLevel, MonsterSpawnBlockLightLimit) = data.MonsterSpawnLight(scene.DimensionType);
            Players = trial.Players;
            RespawnPosition = trial.Respawn;
            AmbientLight = Registry.DimensionTypes[scene.DimensionType].AmbientLight;
        }

        public List<FixtureEntity> Entities { get; } = [];

        public MinecraftRegistry Registry => VanillaRegistry.Data;
        public Identifier DimensionType => _scene.DimensionType;
        public int MinY => _scene.MinY;
        public int Height => _scene.Height;
        public int SeaLevel => _scene.SeaLevel;
        public bool HasCeiling => false;
        public float AmbientLight { get; }

        public uint GetState(int x, int y, int z) {
            int at = _scene.Index(x, y, z);
            return at < 0 ? Block.Air.StateId : _states[_scene.Blocks(x, z)[at]];
        }

        public int GetHeight(HeightmapType type, int x, int z) {
            byte flag = type switch {
                HeightmapType.MotionBlocking => HeightmapStates.MotionBlocking,
                HeightmapType.MotionBlockingNoLeaves => HeightmapStates.MotionBlockingNoLeaves,
                _ => HeightmapStates.NotAir
            };
            for (int y = MinY + Height - 1; y >= MinY; y--) {
                if ((HeightmapStates.FlagsOf(GetState(x, y, z), Registry) & flag) != 0) {
                    return y + 1;
                }
            }

            return MinY;
        }

        public int GetRawBrightness(int x, int y, int z) {
            return Math.Max(GetBrightness(LightLayer.Sky, x, y, z), GetBrightness(LightLayer.Block, x, y, z));
        }

        public int GetBrightness(LightLayer layer, int x, int y, int z) {
            bool sky = layer == LightLayer.Sky;
            if (!_scene.Contains(x, z) || y >= MinY + Height) {
                return sky && !_scene.Nether ? 15 : 0;
            }

            if (y < MinY) {
                return 0;
            }

            return (sky ? _scene.Sky(x, z) : _scene.BlockLight(x, z))[_scene.Index(x, y, z)];
        }

        public Identifier GetBiome(int x, int y, int z) {
            (int quartX, int quartY, int quartZ) = _resolver.Resolve(x, y, z);
            return GetNoiseBiome(quartX, quartY, quartZ);
        }

        public Identifier GetNoiseBiome(int quartX, int quartY, int quartZ) {
            int cx = Math.Clamp(quartX >> 2, 0, _scene.Size - 1);
            int cz = Math.Clamp(quartZ >> 2, 0, _scene.Size - 1);
            bool inside = quartX >> 2 == cx && quartZ >> 2 == cz;
            int cell = inside ? (quartZ & 3) * 4 + (quartX & 3) : 0;
            return _biomes[_scene.Biomes[cz * _scene.Size + cx][cell]];
        }

        public RandomSource Random { get; }
        public long Seed => _scene.Seed;
        public int SkyDarken => _trial.SkyDarken;
        public Difficulty Difficulty => (Difficulty)_trial.Difficulty;
        public bool IsThundering => _trial.Thundering;
        public int MonsterSpawnBlockLightLimit { get; }
        public IIntProvider MonsterSpawnLightLevel { get; }

        public DifficultyInstance CurrentDifficultyAt(int x, int y, int z) {
            return new DifficultyInstance(Difficulty, _trial.TotalTime, _trial.Inhabited, _trial.Moon);
        }

        public float SurfaceSlimeSpawnChance(int x, int y, int z) => _trial.SlimeChance;

        /// <summary>The harness's level has no timelines, so its moon is the attribute's default, full.</summary>
        public float MoonBrightness(int x, int y, int z) => 1.0f;
        public IReadOnlyList<SpawnPlayer> Players { get; }
        public Vec3<int>? RespawnPosition { get; }

        public bool CanSpawnEntitiesInChunk(int chunkX, int chunkZ) {
            return chunkX >= 1 && chunkZ >= 1 && chunkX < _scene.Size - 1 && chunkZ < _scene.Size - 1;
        }

        public IEnumerable<ISpawnEntity> EntitiesIn(Box box) {
            return Entities.Where(e => e.BoundingBox.Intersects(box)).ToList();
        }

        public IReadOnlyList<SpawnStructureStart> StructureStartsAt(int x, int z) {
            int minX = x >> 4 << 4, minZ = z >> 4 << 4;
            return _scene.Starts.Where(s => s.Box.Intersects(minX, minZ, minX + 15, minZ + 15)).ToList();
        }

        public bool BiomeIn(Identifier tag, Identifier biome) => _data.BiomeIn(tag, biome);
        public bool IsHalloween => false;
    }

    // ------------------------------------------------------------------------------------------ the fixture

    private sealed record TypeFacts(Identifier Id, string Category, bool Peaceful, bool Far, bool Summon, float Scale, string Placement,
        string Heightmap);

    private sealed record Placed(Identifier Type, Vec3<double> Position, bool Persistent);

    private sealed record Recorded(CompoundTag Tag, int Vehicle, bool Seeded, long Seed);

    private sealed record Trial(long Seed, int Difficulty, int SkyDarken, bool Thundering, long TotalTime, long Inhabited, float Moon,
        float SlimeChance, bool SpawnPersistent, Vec3<int>? Respawn, IReadOnlyList<SpawnPlayer> Players, IReadOnlyList<Placed> Existing,
        IReadOnlyList<Vec2<int>> Chunks, int SpawnableCount, int[] Counts, IReadOnlyList<Recorded> Spawned);

    private sealed record DespawnCase(Identifier Type, Vec3<double> Position, bool PlayerPresent, int Difficulty, bool Persistent, bool Named,
        int NoActionTime, int TickCount, long Seed, bool Removed, int NoActionTimeAfter);

    private sealed class Scene {
        public required string Name { get; init; }
        public required Identifier DimensionType { get; init; }
        public required int MinY { get; init; }
        public required int Height { get; init; }
        public required int SeaLevel { get; init; }
        public required int Size { get; init; }
        public required long Seed { get; init; }
        public required uint[] States { get; init; }
        public required Identifier[] BiomeIds { get; init; }
        public required int[][] Biomes { get; init; }
        public required int[][] ChunkBlocks { get; init; }
        public required int[][] ChunkSky { get; init; }
        public required int[][] ChunkBlockLight { get; init; }
        public required List<SpawnStructureStart> Starts { get; init; }
        public List<Trial> Trials { get; } = [];

        public bool Nether => Name.StartsWith("nether", StringComparison.Ordinal);

        public bool Contains(int x, int z) => x >= 0 && z >= 0 && x < Size * 16 && z < Size * 16;

        /// <summary>The cell of a block in its chunk's arrays, or -1 outside the scene.</summary>
        public int Index(int x, int y, int z) {
            if (!Contains(x, z) || y < MinY || y >= MinY + Height) {
                return -1;
            }

            return ((y - MinY) * 16 + (z & 15)) * 16 + (x & 15);
        }

        public int[] Blocks(int x, int z) => ChunkBlocks[(z >> 4) * Size + (x >> 4)];
        public int[] Sky(int x, int z) => ChunkSky[(z >> 4) * Size + (x >> 4)];
        public int[] BlockLight(int x, int z) => ChunkBlockLight[(z >> 4) * Size + (x >> 4)];
    }

    private sealed record Fixture(List<TypeFacts> Facts, List<Scene> Scenes, List<DespawnCase> Despawns);

    private static Fixture Read(string path) {
        using FileStream file = File.OpenRead(path);
        using GZipStream gzip = new(file, CompressionMode.Decompress);
        using BufferedStream buffered = new(gzip, 1 << 16);
        using BinaryReader reader = new(buffered);

        List<TypeFacts> facts = [];
        int typeCount = ReadInt32(reader);
        for (int i = 0; i < typeCount; i++) {
            facts.Add(new TypeFacts(Identifier.Parse(ReadUtf(reader)), ReadUtf(reader), reader.ReadByte() != 0, reader.ReadByte() != 0,
                reader.ReadByte() != 0, ReadFloat(reader), ReadUtf(reader), ReadUtf(reader)));
        }

        List<Scene> scenes = [];
        int sceneCount = ReadInt32(reader);
        for (int s = 0; s < sceneCount; s++) {
            string name = ReadUtf(reader);
            Identifier dimension = Identifier.Parse(ReadUtf(reader));
            int minY = ReadInt32(reader), height = ReadInt32(reader), seaLevel = ReadInt32(reader), size = ReadInt32(reader);
            long seed = ReadInt64(reader);
            string[] blockPalette = ReadPalette(reader);
            string[] biomePalette = ReadPalette(reader);
            int chunks = size * size, cells = height * 256;
            int[][] biomes = new int[chunks][], blocks = new int[chunks][], sky = new int[chunks][], light = new int[chunks][];
            for (int c = 0; c < chunks; c++) {
                biomes[c] = ReadShorts(reader, 16);
                blocks[c] = ReadRuns(reader, cells);
                sky[c] = ReadRuns(reader, cells);
                light[c] = ReadRuns(reader, cells);
            }

            List<SpawnStructureStart> starts = [];
            int startCount = ReadInt32(reader);
            for (int i = 0; i < startCount; i++) {
                Identifier id = Identifier.Parse(ReadUtf(reader));
                BoundingBox box = ReadBox(reader);
                int pieceCount = ReadInt32(reader);
                List<BoundingBox> pieces = [];
                for (int p = 0; p < pieceCount; p++) {
                    pieces.Add(ReadBox(reader));
                }

                starts.Add(new SpawnStructureStart(id, box, pieces));
            }

            Scene scene = new() {
                Name = name, DimensionType = dimension, MinY = minY, Height = height, SeaLevel = seaLevel, Size = size, Seed = seed,
                States = blockPalette.Select(b => BlockStateStrings.Parse(Registry, b)).ToArray(),
                BiomeIds = biomePalette.Select(Identifier.Parse).ToArray(),
                Biomes = biomes, ChunkBlocks = blocks, ChunkSky = sky, ChunkBlockLight = light, Starts = starts
            };

            int trialCount = ReadInt32(reader);
            for (int t = 0; t < trialCount; t++) {
                scene.Trials.Add(ReadTrial(reader));
            }

            scenes.Add(scene);
        }

        List<DespawnCase> despawns = [];
        int caseCount = ReadInt32(reader);
        for (int i = 0; i < caseCount; i++) {
            despawns.Add(new DespawnCase(Identifier.Parse(ReadUtf(reader)), new Vec3<double>(ReadDouble(reader), ReadDouble(reader), ReadDouble(reader)),
                reader.ReadByte() != 0, ReadInt32(reader), reader.ReadByte() != 0, reader.ReadByte() != 0, ReadInt32(reader),
                ReadInt32(reader), ReadInt64(reader), reader.ReadByte() != 0, ReadInt32(reader)));
        }

        return new Fixture(facts, scenes, despawns);
    }

    private static Trial ReadTrial(BinaryReader reader) {
        long seed = ReadInt64(reader);
        int difficulty = ReadInt32(reader), skyDarken = ReadInt32(reader);
        bool thundering = reader.ReadByte() != 0;
        long totalTime = ReadInt64(reader), inhabited = ReadInt64(reader);
        float moon = ReadFloat(reader), slime = ReadFloat(reader);
        bool persistent = reader.ReadByte() != 0;
        Vec3<int>? respawn = reader.ReadByte() != 0 ? new Vec3<int>(ReadInt32(reader), ReadInt32(reader), ReadInt32(reader)) : null;
        List<SpawnPlayer> players = [];
        int playerCount = ReadInt32(reader);
        for (int i = 0; i < playerCount; i++) {
            players.Add(new SpawnPlayer(new Vec3<double>(ReadDouble(reader), ReadDouble(reader), ReadDouble(reader)),
                reader.ReadByte() != 0, reader.ReadByte() != 0));
        }

        List<Placed> existing = [];
        int existingCount = ReadInt32(reader);
        for (int i = 0; i < existingCount; i++) {
            existing.Add(new Placed(Identifier.Parse(ReadUtf(reader)), new Vec3<double>(ReadDouble(reader), ReadDouble(reader), ReadDouble(reader)),
                reader.ReadByte() != 0));
        }

        List<Vec2<int>> chunks = [];
        int chunkCount = ReadInt32(reader);
        for (int i = 0; i < chunkCount; i++) {
            chunks.Add(new Vec2<int>(ReadInt32(reader), ReadInt32(reader)));
        }

        int spawnable = ReadInt32(reader);
        int[] counts = new int[Enum.GetValues<MobCategory>().Length];
        for (int i = 0; i < counts.Length; i++) {
            counts[i] = ReadInt32(reader);
        }

        List<Recorded> spawned = [];
        int spawnedCount = ReadInt32(reader);
        for (int i = 0; i < spawnedCount; i++) {
            CompoundTag tag = (CompoundTag)NbtRoot.Parse(reader.ReadBytes(ReadInt32(reader)));
            spawned.Add(new Recorded(tag, ReadInt32(reader), reader.ReadByte() != 0, ReadInt64(reader)));
        }

        return new Trial(seed, difficulty, skyDarken, thundering, totalTime, inhabited, moon, slime, persistent, respawn, players, existing,
            chunks, spawnable, counts, spawned);
    }

    private static BoundingBox ReadBox(BinaryReader reader) {
        return new BoundingBox(ReadInt32(reader), ReadInt32(reader), ReadInt32(reader), ReadInt32(reader), ReadInt32(reader), ReadInt32(reader));
    }

    private static int[] ReadShorts(BinaryReader reader, int count) {
        int[] values = new int[count];
        for (int i = 0; i < count; i++) {
            values[i] = BinaryPrimitives.ReadInt16BigEndian(reader.ReadBytes(2));
        }

        return values;
    }

    private static int[] ReadRuns(BinaryReader reader, int cells) {
        int[] values = new int[cells];
        int runs = ReadInt32(reader);
        int at = 0;
        for (int run = 0; run < runs; run++) {
            int length = ReadInt32(reader);
            int value = ReadInt32(reader);
            Array.Fill(values, value, at, length);
            at += length;
        }

        if (at != cells) {
            throw new InvalidDataException($"The runs cover {at} cells, not {cells}.");
        }

        return values;
    }

    private static string[] ReadPalette(BinaryReader reader) {
        string[] values = new string[ReadInt32(reader)];
        for (int i = 0; i < values.Length; i++) {
            values[i] = ReadUtf(reader);
        }

        return values;
    }

    private static string ReadUtf(BinaryReader reader) {
        int length = BinaryPrimitives.ReadUInt16BigEndian(reader.ReadBytes(2));
        return Encoding.UTF8.GetString(reader.ReadBytes(length));
    }

    private static int ReadInt32(BinaryReader reader) => BinaryPrimitives.ReadInt32BigEndian(reader.ReadBytes(4));
    private static long ReadInt64(BinaryReader reader) => BinaryPrimitives.ReadInt64BigEndian(reader.ReadBytes(8));
    private static float ReadFloat(BinaryReader reader) => BinaryPrimitives.ReadSingleBigEndian(reader.ReadBytes(4));
    private static double ReadDouble(BinaryReader reader) => BinaryPrimitives.ReadDoubleBigEndian(reader.ReadBytes(8));
}
