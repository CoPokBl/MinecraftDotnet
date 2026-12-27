#!/usr/bin/env bash
# Ticks the vanilla SmoothSwimmingMoveControl, FlyingMoveControl and fish move control over seeded
# states and writes what each wrote into the fixture SwimFlyControlConformanceTest replays.
#
#   Conformance/swimflycontrols.sh [version]
#
# Only needed when the fixture is being regenerated. Needs the server jar the CodeGen project
# downloads; set JARS to a CodeGen output directory to use another checkout's.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Ai/vanilla-swimfly-controls.bin.gz"

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    exit 2
fi

mkdir -p "$work/swimfly-classes"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/swimfly-classes" "$repo/Conformance/SwimFlyControlHarness.java" \
    "$repo/Conformance/SpawningHarness.java" "$repo/Conformance/Harness.java"
java -cp "$cp:$work/swimfly-classes" SwimFlyControlHarness "$fixture"
