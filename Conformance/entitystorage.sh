#!/usr/bin/env bash
# Whether vanilla reads back the entities EntityPersistenceFeature saves: an entities/ region folder is
# written through the port, then opened with vanilla's RegionFile and every entity in it loaded with
# EntityType.loadEntityRecursive and compared with what was saved.
#
#   Conformance/entitystorage.sh [version]
#
# There is no fixture: the samples are written fresh each run, as Conformance/anvil.sh's are. Needs the
# server jar the CodeGen project downloads, so run CodeGen for the version first.
set -euo pipefail

version="${1:-26.3}"
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
jars="${JARS:-$repo/CodeGen/bin/Debug/net10.0}"
work="${TMPDIR:-/tmp}/mcdotnet-conformance"
samples="$work/entity-samples"

server_jar="$jars/versions/$version/server-$version.jar"
if [[ ! -f "$server_jar" ]]; then
    echo "No server jar at $server_jar" >&2
    echo "Run 'cd CodeGen/bin/Debug/net10.0 && ./CodeGen $version' first." >&2
    exit 2
fi

mkdir -p "$samples"
ENTITY_SAMPLES_DIR="$samples" MCDOTNET_JAR="${MCDOTNET_JAR:-$server_jar}" \
    dotnet test "$repo/ManagedServer.Testing/ManagedServer.Testing.csproj" \
    --filter "FullyQualifiedName~EntityStorageSamples" > "$work/entity-samples.log"

cp="$server_jar:$(find "$jars/libraries" -name '*.jar' | tr '\n' ':')"
javac -nowarn -cp "$cp" -d "$work/entitystorage-classes" "$repo/Conformance/EntityStorageHarness.java" \
    "$repo/Conformance/SpawningHarness.java" "$repo/Conformance/Harness.java"
java -cp "$cp:$work/entitystorage-classes" EntityStorageHarness "$samples"
