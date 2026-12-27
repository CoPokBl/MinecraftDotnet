#!/usr/bin/env bash
# Runs the vanilla block tick, random tick and bone meal code over generated scenes and writes every
# block write each call made into the fixture GrowthConformanceTest replays: crops, farmland, stems,
# sugar cane, cactus, berries, cocoa, nether wart, bamboo, the growing plants, mushrooms, saplings, leaf
# distance and grass spreading, and which tree each sapling's grower picks.
#
#   Conformance/growth.sh [version]
#
# Only needed when the fixture is being regenerated, ie. on a version bump. The test itself just reads
# the committed file. Needs the server jar the CodeGen project downloads, so run CodeGen for the
# version first; JARS points at another CodeGen output directory holding it.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Ticking/vanilla-growth.txt.gz"

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    echo "Run 'cd CodeGen/bin/Debug/net10.0 && ./CodeGen $version' first." >&2
    exit 2
fi

mkdir -p "$work" "$(dirname "$fixture")"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/growth-classes" "$repo/Conformance/GrowthHarness.java" "$repo/Conformance/Harness.java"
java -cp "$cp:$work/growth-classes" GrowthHarness "$fixture"
