using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Spawning;
using ManagedServer.Worlds;
using Minecraft.Data.GameTests;
using Minecraft.Schemas.Vec;
using NBT.Tags;
using GameMode = Minecraft.Schemas.GameMode;

namespace ManagedServer.Features.Impl;

/// <summary>
/// <c>Mob.checkDespawn</c> for every mob in a chunk whose entities tick: far mobs go, idle ones further
/// than 32 blocks go now and then, and on peaceful every monster goes.
/// </summary>
/// <remarks>
/// World scoped. A mob is kept by <see cref="Mob.PersistenceRequired"/>, which is saved, and by its
/// class's own reasons (<see cref="MobSpawnChecks.RemoveWhenFarAway"/>); a mob with no player in its
/// world is left alone, as vanilla leaves it.
/// <p/>
/// Only mobs within the simulation distance of a player are asked, which is where vanilla's entities
/// tick; a mob in a loaded chunk beyond it stays put until somebody comes back, as one in a chunk vanilla
/// had saved would.
/// </remarks>
public class MobDespawnFeature(Difficulty difficulty = Difficulty.Normal) : ScopedFeature {
    public Difficulty Difficulty { get; set; } = difficulty;

    public override void Register() {
        World world = Scope as World ?? throw new InvalidOperationException(
            $"{nameof(MobDespawnFeature)} is world scoped: register it on a World, not on the server.");

        AddEventHandler<ServerTickEvent>(_ => Tick(world));
    }

    public void Tick(World world) {
        Player[] players = world.Players.Snapshot;
        int simulation = world.BlockTicks.SimulationDistance;
        foreach (Entity entity in world.Entities.GetEntities()) {
            if (entity is not Mob mob || mob.World != world) {
                continue;
            }

            Vec2<int> chunk = World.GetChunkPos(mob.Position);
            if (!players.Any(p => Chebyshev(World.GetChunkPos(p.Position), chunk) <= simulation)) {
                continue;
            }

            SpawnPlayer? nearest = Nearest(players, mob.Position);
            switch (MobSpawnChecks.CheckDespawn(Subject(mob), Difficulty, mob.Position, nearest, mob.NoActionTime, mob.Random)) {
                case MobSpawnChecks.Despawn.Discard:
                    mob.Despawn();
                    break;
                case MobSpawnChecks.Despawn.KeepAndResetIdle:
                    mob.NoActionTime = 0;
                    break;
            }
        }
    }

    private static int Chebyshev(Vec2<int> a, Vec2<int> b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    /// <summary><c>getNearestPlayer(this, -1.0)</c>: any distance, never a spectator.</summary>
    private static SpawnPlayer? Nearest(Player[] players, Vec3<double> position) {
        double best = -1.0;
        SpawnPlayer? result = null;
        foreach (Player player in players) {
            if (player.GameMode == GameMode.Spectator) {
                continue;
            }

            double dx = player.Position.X - position.X, dy = player.Position.Y - position.Y, dz = player.Position.Z - position.Z;
            double dist = dx * dx + dy * dy + dz * dz;
            if (best == -1.0 || dist < best) {
                best = dist;
                result = new SpawnPlayer(player.Position, false, player.GameMode == GameMode.Creative);
            }
        }

        return result;
    }

    /// <summary>A live mob as <see cref="MobSpawnChecks"/> asks it, from what the framework and the spawn data keep.</summary>
    public static DespawnSubject Subject(Mob mob) {
        CompoundTag? natural = mob.HasTag(NaturalSpawnApplier.FinalizedData) ? mob.GetTag(NaturalSpawnApplier.FinalizedData) : null;
        return new DespawnSubject(mob.Type) {
            PersistenceRequired = mob.PersistenceRequired,
            HasCustomName = mob.Meta.CustomName is { Present: true },
            TickCount = mob.TickCount,
            ChickenJockey = natural?["IsChickenJockey"] is ByteTag { Value: not 0 },
            Patrolling = natural?["Patrolling"] is ByteTag { Value: not 0 }
        };
    }
}
