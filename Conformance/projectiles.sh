#!/usr/bin/env bash
# Drives vanilla's projectiles, bow and undead arithmetic and writes what they did into the fixture
# ProjectileConformanceTest replays: Projectile.shoot's inaccuracy draws, shootFromRotation, the bow's
# power curve, a mob arrow's base damage, arrows, tridents and snowballs ticked through scenes with
# every hit, a skeleton's RangedBowAttackGoal, the sun burn decision, a mob's experience with
# equipment and its equipment drops. None of them a test written from the same reading would catch.
#
#   Conformance/projectiles.sh [version]
#
# Only needed when the fixture is being regenerated, ie. on a version bump. The test itself just
# reads the committed file. Needs the server jar the CodeGen project downloads, so run CodeGen for
# the version first.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Projectiles/vanilla-projectiles.txt.gz"

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    echo "Run 'cd CodeGen/bin/Debug/net10.0 && ./CodeGen $version' first." >&2
    exit 2
fi

mkdir -p "$work"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/projectile-classes" "$repo/Conformance/ProjectileHarness.java" "$repo/Conformance/Harness.java"
java -cp "$cp:$work/projectile-classes" ProjectileHarness "$fixture"
