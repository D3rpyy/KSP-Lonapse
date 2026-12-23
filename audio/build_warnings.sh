#!/usr/bin/env bash
# Renders the cockpit warnings into GameData/Lonapse/Sounds/warnings. The files are committed, a build does not need this.
# Needs ./fetch_runtime.sh (Piper and the voices), mono, ffmpeg and numpy in audio/.venv.
# Usage: audio/build_warnings.sh [output folder]
set -euo pipefail
REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="${1:-$REPO/GameData/Lonapse/Sounds/warnings}"
TMP="$(mktemp -d)"
trap 'rm -rf -- "$TMP"' EXIT
mkdir -p "$OUT"
# the pure sources of the offline tests, without the tests
mapfile -t SRC < <(sed -n '/DcTests.exe/,/^mono/p' "$REPO/tests/run.sh" | grep -oE 'src/[A-Za-z./]+\.cs' | sort -u)
mcs -sdk:4.x -define:DC_OFFLINE_TEST -out:"$TMP/build.exe" "${SRC[@]/#/$REPO/}" "$REPO/audio/warnings/BuildWarnings.cs"
mono "$TMP/build.exe" "$REPO" "$TMP"
for f in "$TMP"/*_lo.wav "$TMP"/*_en.wav; do
  ffmpeg -hide_banner -nostdin -loglevel error -y -i "$f" -map_metadata -1 -c:a libvorbis -q:a 5 "$OUT/$(basename "${f%.wav}").ogg"
done
"$REPO/audio/.venv/bin/python" -I "$REPO/audio/warnings/stall_rattle.py" "$OUT/stall_rattle.wav"
echo "Warnings written to $OUT"
