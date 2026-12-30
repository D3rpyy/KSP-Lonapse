#!/usr/bin/env bash
# Zips the release: the committed GameData/Lonapse (without PluginData) plus the runtime voice from
# audio/build/runtime/Runtime (./fetch_runtime.sh) as GameData/Lonapse/PluginData/Runtime.
# Used by package.sh and by the release workflow, so both make the same zip.
# Usage: ./pack_zip.sh <version>   writes dist/Lonapse-<version>.zip
set -euo pipefail
REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$REPO"
VERSION="${1:?usage: pack_zip.sh <version>}"
RUNTIME="$REPO/audio/build/runtime/Runtime"
for f in windows/piper.exe linux/piper voices/lonapse-noiro-medium.onnx voices/lonapse-seratna-medium.onnx \
         voices/lonapse-lortnoc-medium.onnx LICENSES/README.md; do
  [[ -f "$RUNTIME/$f" ]] || { echo "ERROR: $RUNTIME/$f is missing, run ./fetch_runtime.sh first" >&2; exit 1; }
done
[[ -f GameData/Lonapse/Plugins/Lonapse.dll ]] || { echo "ERROR: GameData/Lonapse/Plugins/Lonapse.dll is missing" >&2; exit 1; }

mkdir -p dist
ZIP="$REPO/dist/Lonapse-$VERSION.zip"
rm -f "$ZIP"
zip -qr -X "$ZIP" GameData/Lonapse -x 'GameData/Lonapse/PluginData/*' 'GameData/Lonapse/Sounds/crew/*' 'GameData/Lonapse/Sounds/control/*'
STAGE="$(mktemp -d "$REPO/dist/runtime_stage.XXXXXX")"
trap 'rm -rf "$STAGE"' EXIT
mkdir -p "$STAGE/GameData/Lonapse/PluginData"
cp -r "$RUNTIME" "$STAGE/GameData/Lonapse/PluginData/Runtime"
# a table that is open in LibreOffice has a lock file with the name of the user and the computer
find "$STAGE" -name '.~lock.*' -type f -delete
(cd "$STAGE" && zip -qr -X "$ZIP" GameData)

# read the listing once (grep -q on a pipe closes it early, and with pipefail that looks like a failure)
LIST="$(unzip -Z1 "$ZIP")"
n=$(grep -cE '\.(wav|ogg)$' <<<"$LIST" || true)
r=$(grep -c 'PluginData/Runtime/' <<<"$LIST" || true)
for f in Icons/button.png Plugins/Lonapse.dll LICENSE-UNICODE.txt Fonts/unicode.bin Fonts/OFL-1.1.txt Fonts/Jigmo-CC0.txt Fonts/README.md Lonapse-Changelog.cfg \
         PluginData/Runtime/windows/piper.exe PluginData/Runtime/linux/piper \
         PluginData/Runtime/espeak-ng-data/phondata PluginData/Runtime/espeak-ng-data/es_dict PluginData/Runtime/espeak-ng-data/en_dict \
         Phrases/choices.tsv Phrases/Crew/reports.tsv Phrases/Crew/launch.tsv Phrases/Probe/personalities.tsv \
         Phrases/Crew/intercom_chatter.tsv Phrases/Crew/radio_chatter.tsv Phrases/Crew/badass.tsv \
         Phrases/Probe/reports.tsv Phrases/Probe/science_talk.tsv \
         Phrases/Probe/science_contracts.tsv Phrases/Probe/docking.tsv \
         Phrases/Probe/warp.tsv Phrases/Probe/stress.tsv \
         Patches/Lonapse_StockCores.cfg Compat/DeepFreeze/deepfreeze.tsv Compat/MechJeb2/mechjeb.tsv \
         Phrases/action_groups.tsv Phrases/english_spanish.tsv Phrases/subtitles_es.tsv Patches/Lonapse_Voicelines.cfg \
         Sounds/sfx/control_room_loop/sfx_control_room_loop_000.wav \
         Sounds/sfx/cabin_rattle/sfx_cabin_rattle_000.wav \
         Sounds/sfx/cabin_separation/sfx_cabin_separation_000.wav \
         Sounds/sfx/contact_light/sfx_contact_light_000.wav \
         Sounds/sfx/fuel_light/sfx_fuel_light_000.wav \
         Sounds/sfx/data_saved/sfx_data_saved_000.wav \
         Sounds/sfx/program_alarm/sfx_program_alarm_000.wav \
         Phrases/Crew/readout.tsv Phrases/Probe/readout.tsv Phrases/SpaceCenter/debrief.tsv; do
  grep -qx "GameData/Lonapse/$f" <<<"$LIST" || { echo "ERROR: $f is missing from the zip" >&2; exit 1; }
done
for kind in yelp spin fall impact gasp whimper sniff; do
  for g in m f; do
    grep -qx "GameData/Lonapse/Sounds/screams/${kind}_$g/screams_${kind}_${g}_000.ogg" <<<"$LIST" || { echo "ERROR: scream $kind ($g) missing from the zip" >&2; exit 1; }
  done
done
for key in pull_up stall terrain sinking wheels bank_angle traffic height_500 height_100 height_50 height_40 height_30 height_20 height_10; do
  for lang in lo en; do
    grep -qx "GameData/Lonapse/Sounds/warnings/${key}_${lang}.ogg" <<<"$LIST" || { echo "ERROR: cockpit warning $key ($lang) missing from the zip" >&2; exit 1; }
  done
done
grep -qx "GameData/Lonapse/Sounds/warnings/stall_rattle.wav" <<<"$LIST" || { echo "ERROR: the stall rattle is missing from the zip" >&2; exit 1; }
for key in countdown_01 countdown_02 countdown_03 countdown_04 countdown_05 countdown_06 countdown_07 \
           countdown_08 countdown_09 countdown_10 countdown_liftoff countdown_abort; do
  for lang in m en; do
    grep -qx "GameData/Lonapse/Sounds/countdown/${key}_${lang}.ogg" <<<"$LIST" || { echo "ERROR: $key recording ($lang) missing from the zip" >&2; exit 1; }
  done
done
# old table locations and schemas must not ship again
for f in Phrases/Crew/chats.tsv Phrases/Crew/chatter.tsv Phrases/Crew/cabin.tsv \
         Phrases/Crew/radio_chats.tsv Phrases/Crew/eva_chats.tsv Phrases/Crew/event_chats.tsv \
         Phrases/phrases.tsv Phrases/pools.tsv Phrases/Extra/probe_runtime.tsv Phrases/Runtime/probe_context.tsv Phrases/Runtime/probe_stress.tsv \
         Phrases/Runtime_Probe/probe_context.tsv Phrases/Runtime_Probe/probe_stress.tsv \
         Phrases/runtime.tsv Phrases/slots_es.tsv Phrases/Runtime/deepfreeze.tsv; do
  if grep -qx "GameData/Lonapse/$f" <<<"$LIST"; then echo "ERROR: old $f is in the zip, remove it from GameData" >&2; exit 1; fi
done
# espeak-ng-data is shared by both platforms, never a copy per platform
if grep -qE '^GameData/Lonapse/PluginData/Runtime/(windows|linux)/espeak-ng-data/' <<<"$LIST"; then
  echo "ERROR: a per-platform espeak-ng-data is in the zip, fetch_runtime.sh makes one shared copy" >&2; exit 1
fi
# the English voices are the separate mod Lonapse - English Voices (pack_english.sh), never in this zip
if grep -qE '/en_[A-Za-z]+-[^/]*\.onnx' <<<"$LIST"; then
  echo "ERROR: an English voice is in the zip, it belongs in Lonapse - English Voices" >&2; exit 1
fi
if grep -qE '^GameData/Lonapse/(Sounds/(crew|control)/|Phrases/(Runtime|Runtime_Probe)/)' <<<"$LIST"; then
  echo "ERROR: retired speech assets or table folders in zip" >&2; exit 1
fi
echo "Packed: $ZIP ($(stat -c %s "$ZIP") bytes, $n sound files, $r runtime voice entries)"
