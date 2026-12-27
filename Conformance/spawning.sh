#!/usr/bin/env bash
# The mobs the real NaturalSpawner.spawnMobsForChunkGeneration places over a grid of built scenes, with
# the scenes, as the fixture ChunkGenerationSpawnConformanceTest replays.
#
#   Conformance/spawning.sh [version]
#
# Only needed on a version bump, or when the spawner or a finalizeSpawn it reaches changes. Needs the
# server jar the CodeGen project downloads, so run CodeGen for the version first.
#
# The scenes are built by the harness rather than generated, so the port is measured over the same
# blocks, light and biomes vanilla saw and nothing about terrain parity enters into it. See
# SpawningHarness.java for what the scenes hold and what the level behind them answers.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Spawning/vanilla-spawns.bin.gz"

# The seed every worldgen test in the tree uses, and how many chunks square the grid is.
seed=1234567890
size=80

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    echo "Run 'cd CodeGen/bin/Debug/net10.0 && ./CodeGen $version' first." >&2
    exit 2
fi

mkdir -p "$work"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/classes" "$repo/Conformance/SpawningHarness.java" "$repo/Conformance/Harness.java"
java -cp "$cp:$work/classes" SpawningHarness "$fixture" "$seed" "$size"
