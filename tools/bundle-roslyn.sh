#!/usr/bin/env bash
set -euo pipefail

# Rebuild the Roslyn copy bundled in the server package for Eval.
# Downloads the netstandard2.0 builds from nuget.org, renames each assembly to "UniCli.<name>"
# with tools/bundle-roslyn, and copies the result next to the existing .meta files.

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
DEST="${ROOT_DIR}/src/UniCli.Unity/Packages/com.yucchiy.unicli-server/Editor/Plugins/Roslyn"

PACKAGES=(
  "microsoft.codeanalysis.common/3.11.0"
  "microsoft.codeanalysis.csharp/3.11.0"
  "system.collections.immutable/5.0.0"
  "system.reflection.metadata/5.0.0"
  "system.runtime.compilerservices.unsafe/5.0.0"
)

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
mkdir -p "$WORK/in" "$WORK/out"

for entry in "${PACKAGES[@]}"; do
  id="${entry%/*}"
  version="${entry#*/}"
  curl -sfL "https://api.nuget.org/v3-flatcontainer/${id}/${version}/${id}.${version}.nupkg" -o "$WORK/${id}.nupkg"
  unzip -q -o "$WORK/${id}.nupkg" 'lib/netstandard2.0/*.dll' -d "$WORK/${id}"
  cp "$WORK/${id}"/lib/netstandard2.0/*.dll "$WORK/in/"
done

dotnet run --project "$SCRIPT_DIR/bundle-roslyn" -- "$WORK/in" "$WORK/out" "UniCli."

mkdir -p "$DEST"
cp "$WORK"/out/*.dll "$DEST/"
echo "Updated $DEST"
