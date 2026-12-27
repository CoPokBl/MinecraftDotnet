#!/usr/bin/env bash
# What the real NaturalSpawner and Mob.checkDespawn decide over built scenes in all three dimensions, as
# the fixture NaturalSpawningConformanceTest replays.
#
#   Conformance/naturalspawning.sh [version]
#
# Only needed on a version bump, or when the natural spawner, a spawn rule or a finalizeSpawn it reaches
# changes. Needs the server jar the CodeGen project downloads, so run CodeGen for the version first.
#
# The scenes are built by the harness rather than generated, so what is measured is the spawner, the spawn
# rules and the finalizers, over the same blocks, light, biomes and structures vanilla saw. Run it outside
# October 20th to November 3rd: vanilla reads the clock for Halloween, and the fixture records no pumpkins.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Spawning/vanilla-natural-spawns.bin.gz"

seed=1234567890

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    echo "Run 'cd CodeGen/bin/Debug/net10.0 && ./CodeGen $version' first." >&2
    exit 2
fi

mkdir -p "$work"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/natural-classes" "$repo/Conformance/NaturalSpawningHarness.java" "$repo/Conformance/Harness.java"
java -cp "$cp:$work/natural-classes" NaturalSpawningHarness "$fixture" "$seed"
