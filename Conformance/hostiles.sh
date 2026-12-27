#!/usr/bin/env bash
# Drives the real spider, cave spider, slime, magma cube and enderman classes over built scenes and
# writes what they did into the fixture HostileConformanceTest replays.
#
#   Conformance/hostiles.sh [version]
#
# Only needed when the fixture is being regenerated, ie. on a version bump or when a scene changes. The
# test itself just reads the committed file. Needs the server jar the CodeGen project downloads, so run
# CodeGen for the version first; JARS points at another CodeGen output directory holding it.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Monsters/vanilla-hostiles.txt.gz"

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    echo "Run 'cd CodeGen/bin/Debug/net10.0 && ./CodeGen $version' first." >&2
    exit 2
fi

mkdir -p "$work" "$(dirname "$fixture")"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/hostiles-classes" "$repo/Conformance/HostileMobHarness.java"
java -cp "$cp:$work/hostiles-classes" HostileMobHarness "$fixture"
