#!/usr/bin/env bash
# Rolls the vanilla entity loot tables over a grid of deaths (seed, burning, killed by a player,
# looting level, fire aspect, and for a sheep every colour shorn and not) and writes what came out
# into the fixture EntityLootConformanceTest replays, along with which items each farm animal eats.
#
#   Conformance/entityloot.sh [version]
#
# Only needed when the fixture is being regenerated, ie. on a version bump. The test itself just reads
# the committed file. Needs the server jar the CodeGen project downloads, so run CodeGen for the
# version first; JARS points at another CodeGen output directory holding it.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Animals/vanilla-entity-loot.txt.gz"

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    echo "Run 'cd CodeGen/bin/Debug/net10.0 && ./CodeGen $version' first." >&2
    exit 2
fi

mkdir -p "$work" "$(dirname "$fixture")"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/entityloot-classes" "$repo/Conformance/EntityLootHarness.java"
java -cp "$cp:$work/entityloot-classes" EntityLootHarness "$fixture"
