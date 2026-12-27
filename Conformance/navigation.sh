#!/usr/bin/env bash
# Runs the vanilla PathFinder over the swim, fly and amphibious node evaluators on built scenes and
# writes the routes into the fixture NavigationConformanceTest replays.
#
#   Conformance/navigation.sh [version]
#
# Only needed when the fixture is being regenerated. Needs the server jar the CodeGen project
# downloads; set JARS to a CodeGen output directory to use another checkout's.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Pathfinding/vanilla-navigation.bin.gz"

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    exit 2
fi

mkdir -p "$work/navigation-classes"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/navigation-classes" "$repo/Conformance/NavigationHarness.java" \
    "$repo/Conformance/SpawningHarness.java" "$repo/Conformance/Harness.java"
java -cp "$cp:$work/navigation-classes" NavigationHarness "$fixture"
