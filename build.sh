#!/usr/bin/env bash
# Build Lonapse and install it into the KSP instance: the DLL and every other file players get (the same files and
# sources package.sh puts in the zip). The runtime voice goes to PluginData/Runtime from audio/build/runtime/Runtime
# (./fetch_runtime.sh). The rest of PluginData (settings.cfg, played.txt) is never touched.
# Usage: ./build.sh [--compile-only] [--no-sounds]
# The KSP install comes from $KSP_DIR, or from the first line of .ksp_dir in the repo root (a local file, not in git).
#   KSP_DIR=/path/to/ksp ./build.sh
set -euo pipefail

REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
if [[ -z "${KSP_DIR:-}" && -f "$REPO/.ksp_dir" ]]; then
  KSP_DIR="$(grep -m1 -v '^[[:space:]]*$' "$REPO/.ksp_dir" | sed 's/[[:space:]]*$//')"
fi
if [[ -z "${KSP_DIR:-}" ]]; then
  echo "ERROR: no KSP install given. Set KSP_DIR or write its path into $REPO/.ksp_dir" >&2
  exit 1
fi
COMPILE_ONLY=0
NO_SOUNDS=0

for arg in "$@"; do
  case "$arg" in
    --compile-only) COMPILE_ONLY=1 ;;
    --no-sounds) NO_SOUNDS=1 ;;
    -h|--help) sed -n '2,4p' "$0"; exit 0 ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done

# The plugin is built for KSP 1.12. A newer game in KSP_Data has a netstandard.dll, then the 1.12 DLLs in
# KSP_x64_Data are used when they are there. KSP_MANAGED picks another folder.
MG="${KSP_MANAGED:-$KSP_DIR/KSP_Data/Managed}"
if [[ -z "${KSP_MANAGED:-}" && ( ! -f "$MG/Assembly-CSharp.dll" || -f "$MG/netstandard.dll" ) ]]; then
  ALT="$KSP_DIR/KSP_x64_Data/Managed"
  if [[ -f "$ALT/Assembly-CSharp.dll" && ! -f "$ALT/netstandard.dll" ]]; then MG="$ALT"; fi
fi
if [[ ! -f "$MG/Assembly-CSharp.dll" ]]; then
  echo "ERROR: Assembly-CSharp.dll not found in: $MG" >&2
  exit 1
fi
command -v mcs >/dev/null || { echo "ERROR: mcs not found (install mono)" >&2; exit 1; }

refs=()
for a in Assembly-CSharp Assembly-CSharp-firstpass UnityEngine UnityEngine.CoreModule \
         UnityEngine.AudioModule UnityEngine.IMGUIModule UnityEngine.InputLegacyModule \
         UnityEngine.PhysicsModule UnityEngine.AnimationModule UnityEngine.TextRenderingModule UnityEngine.UIModule UnityEngine.UI; do
  refs+=("-r:$MG/$a.dll")
done

mkdir -p "$REPO/build"
OUT="$REPO/build/Lonapse.dll"
shopt -s nullglob globstar
SRC=("$REPO"/src/**/*.cs)
shopt -u nullglob globstar
if [[ ${#SRC[@]} -eq 0 ]]; then echo "ERROR: no sources in $REPO/src" >&2; exit 1; fi

echo "Compiling ${#SRC[@]} source files against: $MG"
mcs -target:library -nostdlib -noconfig \
    -r:"$MG/mscorlib.dll" -r:"$MG/System.dll" -r:"$MG/System.Core.dll" "${refs[@]}" \
    -optimize+ -warn:4 -out:"$OUT" "${SRC[@]}"
echo "Compiled: $OUT ($(stat -c %s "$OUT") bytes)"

# the API wrapper for other mods must compile on its own, without Lonapse.dll (it proves there is no dependency).
# The result is thrown away, it is never installed.
WRAP="$REPO/docs/api/LonapseWrapper.cs"
if [[ -f "$WRAP" ]]; then
  mkdir -p "$REPO/build/api-check"
  mcs -target:library -nostdlib -noconfig \
      -r:"$MG/mscorlib.dll" -r:"$MG/System.dll" -r:"$MG/System.Core.dll" "${refs[@]}" \
      -warn:4 -out:"$REPO/build/api-check/LonapseWrapper.dll" "$WRAP"
  echo "API wrapper compiles without Lonapse.dll: docs/api/LonapseWrapper.cs"
fi

if [[ $COMPILE_ONLY -eq 1 ]]; then
  echo "Compile only, nothing installed."
  exit 0
fi

# ---- install (only inside GameData/Lonapse) ----
if [[ ! -d "$KSP_DIR/GameData/Squad" ]]; then
  echo "ERROR: $KSP_DIR/GameData/Squad not found, refusing to install" >&2
  exit 1
fi
GD="$KSP_DIR/GameData/Lonapse"
case "$GD" in
  */GameData/Lonapse) ;;
  *) echo "ERROR: install path sanity check failed: $GD" >&2; exit 1 ;;
esac

# Mono maps the loaded DLL from disk. Overwriting it while KSP runs corrupts the running game.
if pgrep -f "KSP_x64.exe" >/dev/null 2>&1 || pgrep -x "KSP.x86_64" >/dev/null 2>&1; then
  echo "ERROR: KSP is running. Installing over a loaded Lonapse.dll corrupts the running game." >&2
  echo "Close KSP first, or use --compile-only." >&2
  exit 1
fi
mkdir -p "$GD/Plugins" "$GD/PluginData"

# Rename from Quindar: keep the old settings, then remove the old folder (both DLLs would load and play at once).
OLD="$KSP_DIR/GameData/Quindar"
if [[ -d "$OLD" && ! -L "$OLD" && -f "$OLD/Plugins/Quindar.dll" ]]; then
  if [[ -d "$OLD/PluginData" ]]; then
    cp -n "$OLD"/PluginData/* "$GD/PluginData/" 2>/dev/null || true
    echo "Rename: copied the old settings from $OLD/PluginData (existing files kept)"
  fi
  rm -rf -- "$OLD"
  echo "Rename: removed the old install $OLD"
fi

# Atomic replace: write a new file, then rename it over the old one (new inode).
cp -f "$OUT" "$GD/Plugins/Lonapse.dll.tmp"
mv -f "$GD/Plugins/Lonapse.dll.tmp" "$GD/Plugins/Lonapse.dll"
echo "Installed: $GD/Plugins/Lonapse.dll ($(stat -c %s "$GD/Plugins/Lonapse.dll") bytes)"

# ---- the rest of what players get, from the same sources as package.sh ----
# Toolbar artwork is committed; installing does not require an SVG renderer.
mkdir -p "$GD/Icons"
cp -f "$REPO/GameData/Lonapse/Icons/button.png" "$GD/Icons/button.png"
mkdir -p "$GD/Fonts"
cp -f "$REPO"/GameData/Lonapse/Fonts/* "$GD/Fonts/"
# Category dialogue is authored directly in Crew/ and Probe/. Extra is a legacy mod adapter.
# Existing custom category files are preserved; the repo's category files are replaced.
mkdir -p "$GD/Phrases" "$GD/Phrases/Crew" "$GD/Phrases/Extra" "$GD/Phrases/Probe" "$GD/Phrases/SpaceCenter"
shopt -s nullglob
for f in "$REPO"/GameData/Lonapse/Phrases/*.tsv; do
  cp -f "$f" "$GD/Phrases/"
  echo "Installed: $GD/Phrases/$(basename "$f")"
done
for f in "$REPO"/GameData/Lonapse/Phrases/Crew/*.tsv; do
  cp -f "$f" "$GD/Phrases/Crew/"
  echo "Installed: $GD/Phrases/Crew/$(basename "$f")"
done
for f in "$REPO"/GameData/Lonapse/Phrases/Extra/*.tsv; do
  cp -f "$f" "$GD/Phrases/Extra/"
  echo "Installed: $GD/Phrases/Extra/$(basename "$f")"
done
# Unified probe scene tables. Old shipped copies may remain; the loader prefers these canonical files.
for f in "$REPO"/GameData/Lonapse/Phrases/Probe/*.tsv; do
  cp -f "$f" "$GD/Phrases/Probe/"
  echo "Installed: $GD/Phrases/Probe/$(basename "$f")"
done
for f in "$REPO"/GameData/Lonapse/Phrases/SpaceCenter/*.tsv; do
  cp -f "$f" "$GD/Phrases/SpaceCenter/"
  echo "Installed: $GD/Phrases/SpaceCenter/$(basename "$f")"
done
# Retired shipped categories were consolidated into docking/landing, intercom/radio chatter, and events.
for retired in dock_land.tsv dock_close.tsv undock.tsv chats.tsv chatter.tsv cabin.tsv radio_chats.tsv eva_chats.tsv event_chats.tsv replies.tsv; do
  if [[ -f "$GD/Phrases/Crew/$retired" ]]; then rm -f "$GD/Phrases/Crew/$retired"; fi
done
# lines Lonapse ships for other mods, read only when that mod is installed
for d in "$REPO"/GameData/Lonapse/Compat/*/; do
  m="$(basename "$d")"
  mkdir -p "$GD/Compat/$m"
  for f in "$d"*.tsv; do
    cp -f "$f" "$GD/Compat/$m/"
    echo "Installed: $GD/Compat/$m/$(basename "$f")"
  done
done
# Module Manager patches (stock cores get ModuleLonapse). Optional for players: without MM they do nothing.
mkdir -p "$GD/Patches"
for f in "$REPO"/GameData/Lonapse/Patches/*.cfg; do
  cp -f "$f" "$GD/Patches/"
  echo "Installed: $GD/Patches/$(basename "$f")"
done
shopt -u nullglob
# The DeepFreeze lines moved to Compat/DeepFreeze
if [[ -f "$GD/Phrases/Crew/deepfreeze.tsv" ]]; then rm -f "$GD/Phrases/Crew/deepfreeze.tsv"; echo "Removed old: $GD/Phrases/Crew/deepfreeze.tsv"; fi
# Tables of older installs that moved: runtime.tsv is now Phrases/Crew, slots_es.tsv is the spanish_rt column and pools.tsv
for old in runtime.tsv slots_es.tsv; do
  if [[ -f "$GD/Phrases/$old" ]]; then rm -f "$GD/Phrases/$old"; echo "Removed old: $GD/Phrases/$old"; fi
done


# Remove the retired generated tables; canonical category files have already been installed.
for retired in phrases.tsv pools.tsv; do
  if [[ -f "$GD/Phrases/$retired" ]]; then rm -f "$GD/Phrases/$retired"; fi
done

# docs and the version file, as in the zip
cp -f "$REPO/LICENSE" "$GD/LICENSE.txt"
cp -f "$REPO/LICENSE-CC-BY-4.0" "$GD/LICENSE-CC-BY-4.0.txt"
cp -f "$REPO/LICENSE-UNICODE" "$GD/LICENSE-UNICODE.txt"
cp -f "$REPO/docs/LICENSING.md" "$GD/LICENSING.md"
cp -f "$REPO/README.md" "$REPO/CHANGELOG.md" "$GD/"
python3 -I "$REPO/tools/changelog_cfg.py" "$REPO/CHANGELOG.md" "$GD/Lonapse-Changelog.cfg" >/dev/null
cp -f "$REPO/audio/CREDITS.md" "$GD/CREDITS.md"
cp -f "$REPO/GameData/Lonapse/Lonapse.version" "$GD/Lonapse.version"
echo "Installed: LICENSE.txt, LICENSE-CC-BY-4.0.txt, LICENSE-UNICODE.txt, LICENSING.md, README.md, CHANGELOG.md, Lonapse-Changelog.cfg, CREDITS.md, Lonapse.version"

# runtime voice: Piper and the voices, as in the zip. --delete only inside PluginData/Runtime.
RT_SRC="$REPO/audio/build/runtime/Runtime"
if [[ -f "$RT_SRC/windows/piper.exe" ]]; then
  case "$GD/PluginData/Runtime" in */GameData/Lonapse/PluginData/Runtime) ;; *) echo "ERROR: runtime path sanity check failed" >&2; exit 1 ;; esac
  mkdir -p "$GD/PluginData/Runtime"
  rsync -a --delete "$RT_SRC/" "$GD/PluginData/Runtime/"
  echo "Installed runtime voice from: $RT_SRC"
else
  echo "Runtime voice not installed: no $RT_SRC, run ./fetch_runtime.sh first"
fi

# Lonapse - English Voices, the separate mod with the voices of English mode, from audio/build/runtime/LonapseEnglishVoices
# (./fetch_runtime.sh). Only the voices and their licences, --delete only inside its PluginData/voices.
EN_SRC="$REPO/audio/build/runtime/LonapseEnglishVoices"
EN_GD="$KSP_DIR/GameData/LonapseEnglishVoices"
if [[ -d "$EN_SRC/PluginData/voices" ]]; then
  case "$EN_GD" in */GameData/LonapseEnglishVoices) ;; *) echo "ERROR: English voices path sanity check failed" >&2; exit 1 ;; esac
  mkdir -p "$EN_GD/PluginData/voices" "$EN_GD/LICENSES"
  rsync -a --delete "$EN_SRC/PluginData/voices/" "$EN_GD/PluginData/voices/"
  rsync -a "$EN_SRC/LICENSES/" "$EN_GD/LICENSES/"
  echo "Installed Lonapse - English Voices from: $EN_SRC"
else
  echo "Lonapse - English Voices not installed: no $EN_SRC, run ./fetch_runtime.sh first"
fi

if [[ -f "$GD/PluginData/settings.cfg" ]]; then
  echo "Kept existing user settings: $GD/PluginData/settings.cfg"
else
  echo "No settings.cfg yet, the plugin writes defaults on first start."
fi

# sounds: audio/build/Sounds when it is complete (as package.sh), else the committed GameData/Lonapse/Sounds.
# Only audio files: a .cfg under GameData would be parsed by KSP. --delete removes clips that are no longer built.
if [[ $NO_SOUNDS -eq 0 ]]; then
  SND="$REPO/audio/build/Sounds"
  for d in beeps sfx sfx/airlock_dock sfx/airlock_undock sfx/soi_change sfx/hatch_open sfx/hatch_close sfx/flag_plant sfx/jetpack_on sfx/jetpack_off sfx/jetpack_loop sfx/thud_heavy sfx/thud_light sfx/footstep sfx/cabin_rattle sfx/cabin_separation sfx/contact_light sfx/fuel_light sfx/data_saved sfx/program_alarm screams; do [[ -d "$SND/$d" ]] || SND="$REPO/GameData/Lonapse/Sounds"; done
  if [[ -d "$SND" ]]; then
    mkdir -p "$GD/Sounds"
    case "$GD/Sounds" in */GameData/Lonapse/Sounds) ;; *) echo "ERROR: sounds path sanity check failed" >&2; exit 1 ;; esac
    rsync -a --delete --prune-empty-dirs --exclude='/crew/***' --exclude='/control/***' --exclude='/countdown/***' --exclude='/warnings/***' --include='*/' --include='*.wav' --include='*.ogg' --exclude='*' "$SND/" "$GD/Sounds/"
    mkdir -p "$GD/Sounds/countdown"
    cp -f "$REPO"/GameData/Lonapse/Sounds/countdown/*.ogg "$GD/Sounds/countdown/"
    mkdir -p "$GD/Sounds/warnings"
    rsync -a --delete "$REPO/GameData/Lonapse/Sounds/warnings/" "$GD/Sounds/warnings/"
    # Retired stock speech folders are never used by the runtime-only release.
    rm -rf -- "$GD/Sounds/crew" "$GD/Sounds/control"
    echo "Installed sounds from: $SND"
  fi
else
  echo "Sounds skipped (--no-sounds)"
fi

n=0
if [[ -d "$GD/Sounds" ]]; then
  n=$(find "$GD/Sounds" -type f \( -name '*.wav' -o -name '*.ogg' \) | wc -l)
fi
echo "Installed sound files: $n"
echo "Done. After starting KSP, check KSP.log for lines starting with [Lonapse]."
