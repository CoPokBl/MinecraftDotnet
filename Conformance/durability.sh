#!/usr/bin/env bash
# Runs vanilla's item durability over a corpus and writes what it decided into the fixture
# DurabilityConformanceTest replays: hurtAndBreak and hurtWithoutBreaking, Unbreaking's draws through
# processDurabilityChange, mineBlock per tool and block, a weapon's wear per hit, armour's wear per
# damage type, Mending's repairPlayerItems and the repair recipe.
#
#   Conformance/durability.sh [version]
#
# Only needed when the fixture is being regenerated, ie. on a version bump. The test itself just
# reads the committed file. Needs the server jar the CodeGen project downloads, so run CodeGen for
# the version first; JARS points at another CodeGen output directory holding it.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Items/vanilla-durability.txt.gz"

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    echo "Run 'cd CodeGen/bin/Debug/net10.0 && ./CodeGen $version' first." >&2
    exit 2
fi

mkdir -p "$work" "$(dirname "$fixture")"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/durability-classes" "$repo/Conformance/DurabilityHarness.java" \
    "$repo/Conformance/Harness.java"
java -cp "$cp:$work/durability-classes" DurabilityHarness "$fixture"
