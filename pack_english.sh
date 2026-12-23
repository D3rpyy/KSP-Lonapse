#!/usr/bin/env bash
# Zips the separate mod Lonapse - English Voices: the two voices of English mode from
# audio/build/runtime/LonapseEnglishVoices (./fetch_runtime.sh) plus README.md and LonapseEnglishVoices.version from
# a checkout of https://github.com/D3rpyy/KSP-Lonapse-EnglishVoices. Used locally and by the release workflow of
# that repo, so both make the same zip.
# Usage: ./pack_english.sh <version> <path to the KSP-Lonapse-EnglishVoices checkout> [out dir]
#   writes <out dir>/LonapseEnglishVoices-<version>.zip, out dir defaults to dist/
set -euo pipefail
REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
VERSION="${1:?usage: pack_english.sh <version> <pack repo> [out dir]}"
PACK_REPO="$(cd "${2:?usage: pack_english.sh <version> <pack repo> [out dir]}" && pwd)"
OUT_DIR="$(mkdir -p "${3:-$REPO/dist}" && cd "${3:-$REPO/dist}" && pwd)"
STAGED="$REPO/audio/build/runtime/LonapseEnglishVoices"
VERSION_FILE="$PACK_REPO/GameData/LonapseEnglishVoices/LonapseEnglishVoices.version"

# the voices Lonapse asks for (RuntimeDelivery.AllEnglish) must be the voices in the pack
WANT="$(sed -n '/AllEnglish = {/,/};/s/.*Voice = "\([^"]*\)".*/\1/p' "$REPO/src/Runtime/RuntimeSpeech.cs" | sort -u)"
[[ -n "$WANT" ]] || { echo "ERROR: no English voices found in src/Runtime/RuntimeSpeech.cs" >&2; exit 1; }
HAVE="$(cd "$STAGED/PluginData/voices" 2>/dev/null && ls *.onnx | sed 's/\.onnx$//' | sort -u || true)"
if [[ "$WANT" != "$HAVE" ]]; then
  echo "ERROR: Lonapse asks for these English voices:" >&2; echo "$WANT" >&2
  echo "but $STAGED/PluginData/voices has:" >&2; echo "${HAVE:-(nothing, run ./fetch_runtime.sh first)}" >&2
  exit 1
fi
for v in $WANT; do
  [[ -f "$STAGED/PluginData/voices/$v.onnx.json" ]] || { echo "ERROR: $v.onnx.json is missing" >&2; exit 1; }
done
[[ -f "$STAGED/LICENSES/README.md" ]] || { echo "ERROR: $STAGED/LICENSES is missing, run ./fetch_runtime.sh first" >&2; exit 1; }
[[ -f "$PACK_REPO/README.md" && -f "$VERSION_FILE" ]] || { echo "ERROR: README.md or the .version file missing in $PACK_REPO" >&2; exit 1; }

AVC="$(python3 -c 'import json,sys;v=json.load(open(sys.argv[1]))["VERSION"];print("%d.%d.%d"%(v["MAJOR"],v["MINOR"],v["PATCH"]))' "$VERSION_FILE")"
if [[ "$AVC" != "$VERSION" ]]; then
  echo "ERROR: LonapseEnglishVoices.version says $AVC but the release is $VERSION" >&2; exit 1
fi

STAGE="$(mktemp -d "$OUT_DIR/english_stage.XXXXXX")"
trap 'rm -rf "$STAGE"' EXIT
GD="$STAGE/GameData/LonapseEnglishVoices"
mkdir -p "$GD"
cp -r "$STAGED/PluginData" "$STAGED/LICENSES" "$GD/"
cp "$PACK_REPO/README.md" "$GD/README.md"
cp "$VERSION_FILE" "$GD/"

ZIP="$OUT_DIR/LonapseEnglishVoices-$VERSION.zip"
rm -f "$ZIP"
(cd "$STAGE" && zip -qr -X "$ZIP" GameData)

LIST="$(unzip -Z1 "$ZIP")"
for f in README.md LonapseEnglishVoices.version LICENSES/README.md LICENSES/CC-BY-4.0.txt; do
  grep -qx "GameData/LonapseEnglishVoices/$f" <<<"$LIST" || { echo "ERROR: $f is missing from the zip" >&2; exit 1; }
done
if grep -vqE '^GameData/(LonapseEnglishVoices/.*)?$' <<<"$LIST"; then echo "ERROR: a file outside GameData/LonapseEnglishVoices" >&2; exit 1; fi
if grep -qE '\.(dll|cfg|exe)$' <<<"$LIST"; then echo "ERROR: the pack holds only data, no .dll, .cfg or .exe" >&2; exit 1; fi
echo "Packed: $ZIP ($(stat -c %s "$ZIP") bytes)"
