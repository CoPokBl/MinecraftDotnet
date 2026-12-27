#!/usr/bin/env bash
# Runs the vanilla portal code over generated scenes and writes the scenes and what it decided into the
# fixture PortalConformanceTest replays: PortalShape, PortalForcer.createPortal, the rectangle and
# relative position an exit is worked out from, the free position search, the end portal frame
# pattern, where fire goes, and the flammability table.
#
#   Conformance/portal.sh [version]
#
# Only needed when the fixture is being regenerated, ie. on a version bump. The test itself just reads
# the committed file. Needs the server jar the CodeGen project downloads, so run CodeGen for the
# version first; JARS points at another CodeGen output directory holding it.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
fixture="$repo/ManagedServer.Testing/Portals/vanilla-portals.txt.gz"

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    echo "Run 'cd CodeGen/bin/Debug/net10.0 && ./CodeGen $version' first." >&2
    exit 2
fi

mkdir -p "$work" "$(dirname "$fixture")"
cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/portal-classes" "$repo/Conformance/PortalHarness.java"
java -cp "$cp:$work/portal-classes" PortalHarness "$fixture"
