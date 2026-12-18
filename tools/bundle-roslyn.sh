#!/usr/bin/env bash
set -euo pipefail

# Rebuild the Roslyn copy bundled in the server package for Eval.
# Downloads the netstandard2.0 builds from nuget.org, renames each assembly to "UniCli.<name>"
# with tools/bundle-roslyn, and copies the result next to the existing .meta files.
# Each entry is "<id>/<version>/<sha256 of the .nupkg>"; a download that does not match is rejected.

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
DEST="${ROOT_DIR}/src/UniCli.Unity/Packages/com.yucchiy.unicli-server/Editor/Plugins/Roslyn"

PACKAGES=(
  "microsoft.codeanalysis.common/3.11.0/94e5b9ab5900024f96a7079bf53699d4bced5b300e0edf7264a7ba48de6b915f"
  "microsoft.codeanalysis.csharp/3.11.0/01516fd5ce9e322e4973a197c8bd8fdd64acf584ceb3784f3bb886abdb5926c0"
  "system.collections.immutable/5.0.0/19dc122232cc334b957c4e7a55448b54d8295b407ffe809e4858fcfe14a56ccf"
  "system.reflection.metadata/5.0.0/5a8f8c8aa85c3fd750e8db851ab413c3a8696c9391170a7e4c1353ab6ca11a9f"
  "system.runtime.compilerservices.unsafe/5.0.0/9de0114a92cf5333f110a849470a01ce13f12be70a222b4bc7b58162772c620a"
)

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
mkdir -p "$WORK/in" "$WORK/out"

for entry in "${PACKAGES[@]}"; do
  IFS=/ read -r id version sha256 <<< "$entry"
  curl -sfL "https://api.nuget.org/v3-flatcontainer/${id}/${version}/${id}.${version}.nupkg" -o "$WORK/${id}.nupkg"
  echo "${sha256}  $WORK/${id}.nupkg" | shasum -a 256 -c - > /dev/null
  unzip -q -o "$WORK/${id}.nupkg" 'lib/netstandard2.0/*.dll' -d "$WORK/${id}"
  cp "$WORK/${id}"/lib/netstandard2.0/*.dll "$WORK/in/"
done

dotnet run --project "$SCRIPT_DIR/bundle-roslyn" -- "$WORK/in" "$WORK/out" "UniCli."

mkdir -p "$DEST"
cp "$WORK"/out/*.dll "$DEST/"
echo "Updated $DEST"
