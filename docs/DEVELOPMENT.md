# Lonapse: developer notes

This is the technical side of Lonapse. If you just want to play, the [README](../README.md) in the repo root is all
you need. This page is for people who want to build the mod themselves, tweak the settings file or find out why the
crew does what it does.

Lonapse plays radio chatter that reacts to what happens to your vessel. A calm orbit is nearly silent. A tumbling
capsule gets a loud, fast crew talking over each other. It is inspired by the Chatterer mod, but it contains none of
its code or sounds.

All voices speak loñapsE, the language of the kerbals. That is Spanish with the letters of every word reversed
("Separación" becomes "nóicarapeS"). The lines are rendered with the Piper text to speech and pitched up so they sound
like kerbals. How that works is in [audio/legacy/lonapse/README.md](../audio/legacy/lonapse/README.md). The credits for the voices
are in [audio/CREDITS.md](../audio/CREDITS.md).

See [Unified dialogue](API.md#one-alternative-per-row) for the canonical alternative-row category tables and optional structural columns.
The fields are `speaker` (who speaks), `job` (profession), `trait` (personality) and `type` (delivery category).
See the [field explanations](API.md#jobs-traits-and-speaker-identities) for conditions, defaults and reply routing,
and [ModuleLonapse](ModuleLonapse.md) for MM part integration. The old speech
rendering sources remain as legacy fixtures and supply the twelve fixed countdown clips. Other dialogue is synthesized
during play. Releases do not ship the old `Sounds/crew` or `Sounds/control` folders, `phrases.tsv` or `pools.tsv`.

## More pages

| Page | What it covers |
|---|---|
| [How Lonapse behaves](dev/BEHAVIOR.md) | When the radio plays, stress, docking, rovers, stations, debriefs and Director Mode |
| [Planes](dev/PLANES.md) | The tower, the cockpit warnings and the crew of a plane |
| [Eyelids and moods](dev/FACES.md) | How the eyes and the moods work |
| [Settings and tuning](dev/SETTINGS.md) | The settings file and what to change when something feels off |
| [Audio folders](dev/AUDIO.md) | Which sound folder is used for what |

## Building

Run `python3 tools/check_dialogue_context.py --review` to find wording that may need a crew, location or equipment condition. The checker scans English text and scene metadata. It cannot infer every flight condition from code or tell a reference to a place from a claim about the current location. The test suite runs the stricter checks automatically.

Validate category dialogue with `python3 tools/validate_dialogue.py`; `bash tests/run.sh` includes this check.
Each Crew and Probe category needs at least 200 distinct authored sentence templates before phrase expansion.
Shared paired fragments live in `GameData/Lonapse/Phrases/choices.tsv` and load before the category tables.
The validator checks their translations and variables as well as the category minimum.

You need your own KSP 1.12 install, because the plugin compiles against the game's DLLs in `KSP_Data/Managed/`.
When those are the newer `netstandard` ones and `KSP_x64_Data/Managed/` has the 1.12 DLLs, the scripts use that
folder. Set `KSP_MANAGED` to pick a folder yourself.
Those can't be in the repo. The scripts are bash and need Mono (`mcs` and `mono`), Python 3 and `zip`. On Windows
that means WSL or Git Bash with Mono. RasterPropMonitor and DeepFreeze are optional, only for testing the compat code.

Module Manager is a recommended dependency, not a required one. Without it Lonapse gives the stock probe cores their
voices and the command parts their voicelines by itself. You only miss the Comms page on RasterPropMonitor screens and
patches of your own or from other mods that use Module Manager. CKAN installs it together with Lonapse, so test with it.

First tell the scripts where your KSP install is. You can set `KSP_DIR`, or write the path into a file called
`.ksp_dir` in the repo root (one line, it stays out of git).

`Lonapse.sln` and `Lonapse.csproj` are there for the editor (Visual Studio, Rider, VS Code or Codium with
OmniSharp). The csproj finds the game the same way `build.sh` does. It gives you IntelliSense and a quick compile
check, but it builds into `bin/` and installs nothing. The real build is `build.sh`.

```bash
./build.sh                                  # compile and install the DLL into your game
./build.sh --compile-only                   # compile only, into build/
KSP_DIR=/path/to/KSP ./build.sh             # use another install just this once
python3 -I audio/build_clips.py --install   # build the sounds and copy them into your game
./fetch_runtime.sh                          # runtime voice: download Piper, check it, stage it with the voices
./package.sh                                # refresh GameData/Lonapse in the repo and make the release zip in dist/
```

`fetch_runtime.sh` puts the runtime voice together in `audio/build/runtime/Runtime` (not in git): Piper 1.2.0 for
Windows and Linux from the pinned release, one shared `espeak-ng-data` with only the Spanish and English files
(`ESPEAK_KEEP` in the script), the three loñapsE voices and the licence texts from `runtime/licenses`. A voice whose
espeak language is not in `ESPEAK_KEEP` stops the script.
The two English voices go to `audio/build/runtime/LonapseEnglishVoices` with the licence texts from
`runtime/licenses-english`, laid out as the separate mod Lonapse - English Voices. Every
download and every voice is checked against a pinned sha256. The voices come from `audio/build/runtime_voices`. When
they are missing, pass `--python <python with onnx and onnxruntime>` and the script makes them with
`audio/quantize_runtime_voices.py` from the originals in `audio/voices`. The English originals are downloaded. The loñapsE voices
are trained for Lonapse and not in git. When they are missing, the script downloads the finished files from
[D3rpyy/lonapse-voices](https://huggingface.co/D3rpyy/lonapse-voices) at the commit in `OWN_URL`. The source of Piper, piper-phonemize and espeak-ng is not zipped: the docs
link it at the pinned commits (`runtime/licenses/README.md`).

When a GitHub release is published, `.github/workflows/release.yml` does the same on its own: it installs the
packages in `runtime/requirements.txt`, runs `fetch_runtime.sh` (Piper and the original voices are downloaded and every
file is checked against the pinned sha256), packs the zip with `pack_zip.sh` and uploads `Lonapse-<version>.zip` to
the release. That zip is the only file on the release, so CKAN always picks it. Locally `package.sh` uses the same
`pack_zip.sh`. It stops when an English voice ends up in the zip.

After that it uploads the same zip to SpaceDock with `tools/spacedock_upload.py`, together with the Markdown of that
version from `CHANGELOG.md`. CKAN reads both sites and gives an inflation error while their newest versions differ.
Only the latest full release goes to SpaceDock, and a version that is already there is skipped. The login comes from
the repository secrets `SPACEDOCK_USERNAME` and `SPACEDOCK_PASSWORD`.

The English voices are a separate mod with its own repo, https://github.com/D3rpyy/KSP-Lonapse-EnglishVoices.
`pack_english.sh <version> <checkout of that repo>` zips them with the README and `.version` file of that repo. Its
release workflow checks out this repo at the ref in its `LONAPSE_REF` file and runs `fetch_runtime.sh` and
`pack_english.sh`. The pack only needs a release when the English voices change. When they do, release the pack
first and Lonapse after it. `build.sh` installs the pack into `GameData/LonapseEnglishVoices` of the test install.

`GameData/Lonapse/Lonapse-Changelog.cfg` is the in-game changelog for the Kerbal Changelog mod. It is generated from
`CHANGELOG.md` by `tools/changelog_cfg.py`, which `build.sh` and `package.sh` run. Never edit it by hand. Edit
`CHANGELOG.md` and run `./package.sh`. The release workflow regenerates it and stops when the committed file differs.

`build.sh` compiles with `mcs` against the game's own DLLs in `KSP_Data/Managed/` and copies the result to
`GameData/Lonapse/Plugins/Lonapse.dll`. It also installs every other file players get: the phrase tables, the docs,
the sounds and the runtime voice in `PluginData/Runtime` (when `fetch_runtime.sh` has run). It only writes inside
`GameData/Lonapse/`, and it never overwrites your `PluginData/settings.cfg` or `played.txt`. It also refuses to install while KSP is running, because replacing a
loaded DLL breaks the running game.

If an old `GameData/Quindar/` install is found, `build.sh` copies its settings over and removes it. The plugin itself
stays silent while `Quindar.dll` is still loaded, so the two never talk at the same time.

This is what ends up in the game:

```
GameData/Lonapse/
  Plugins/Lonapse.dll
  Sounds/...                (from the audio pipeline)
  Sounds/countdown/*.ogg    (twelve fixed launch control clips)
  Fonts/                    (RPM Unicode glyphs and license notices)
  Phrases/moods.tsv         (how the crew feels after something happens)
  Phrases/subtitles_es.tsv  (Spanish for beeps, telemetry and warnings in the subtitles)
  Phrases/choices.tsv       (shared paired Spanish and English fragments)
  Phrases/Crew/*.tsv        (crew and Mission Control dialogue)
  Phrases/Probe/*.tsv       (probe dialogue, linesets and contextual exchanges)
  Phrases/SpaceCenter/*.tsv (debriefs and contract results at the Space Center)
  Patches/*.cfg             (Module Manager patches: ModuleLonapse on the stock cores, optional MM)
  PluginData/Runtime/       (runtime voice: windows/, linux/, voices/, LICENSES/)
  PluginData/settings.cfg   (written by the plugin on first start)
```

Runtime dialogue needs Piper and its voices. Fixed countdown clips, beeps and effects load separately from `Sounds`.
Missing audio folders are logged, and unavailable clips stay silent. You can find
everything the mod logs in `KSP.log` on lines starting with `[Lonapse]`.

## Tests

`tests/run.sh` compiles the logic that doesn't need the game and runs it with plain Mono. You don't need KSP or Unity
for it. It covers the stress model, the kerbal profiles, the settings and their migration, the fuel rules, docking,
warp, the intercom, the phrase table, probe mode, the subtitles and more. `.github/workflows/tests.yml` runs it on every
pull request and every push to `main`. It does not compile the plugin, because that needs the DLLs of the game.

`tests/ShipTests.cs` runs the code that reads a real ship (parachutes, stages, joints, nodes and docking ports) against a
small stand-in for KSP, RealChute and FAR. It also reads our own source, for example to check that everything that cuts off
talk looks for a mayday first. It can't show that KSP behaves like the stand-in, only a test flight
does that.

## What is untested

The offline tests pass and the plugin compiles against the KSP 1.12.5 DLLs. I play-test in game, but I haven't tried
these yet:

- RemoteTech.
- Rough driving with a rover, see [Rovers](dev/BEHAVIOR.md#rovers).
- Debriefs with OPM, RSS or another planet pack.
- What tourists say about their flight, and whether it comes at a good moment.
- The crew that reads the numbers. Open questions are whether the numbers come in time on a slower computer, whether left, right, up
  and down fit while docking, and whether a number every 2.5 s is too busy.

If you try any of these, I would love to hear how it went!

## Toolbar icon

`GameData/Lonapse/Icons/button.png` is the transparent 38×38 stock launcher icon, loaded by
`SettingsWindow.GetIcon`. The editable source is `docs/images/lonapse-toolbar.svg`, adapted from the existing
orange antenna logo with a shorter mast and heavier arcs for small sizes. Regenerate it with ImageMagick:

```sh
magick -background none -density 768 docs/images/lonapse-toolbar.svg -resize 38x38 -strip PNG32:GameData/Lonapse/Icons/button.png
```

The PNG is committed, copied by `build.sh`, and checked in the release ZIP by `pack_zip.sh`.

## Unified dialogue tables

All shipped probe dialogue synthesized in game is under `GameData/Lonapse/Phrases/Probe/`.
Crew categories use the identical header under `Phrases/Crew/`. `DialogueTable` parses both into ordered logical
lines with typed alternatives. Every alternative has its own row, paired text, `when` and `prefer`; probe beep
captions use the same model. `Matching` checks conditions and variable availability before selecting the highest
eligible preference. There are no parallel condition strings or positional pipe placeholders.

The existing event schedulers consume projections of this common model: `flight.*` hooks use `PhraseTable`,
while reports, chats, science talks and contextual probes use `RuntimeTemplate`. Both retain the typed dialogue
line and delegate alternative selection to the same engine. Speaker roles and channels are explicit.
`ContextExchange` renders every speech row before queueing the script and preserves its beep order/mood.
The report, science, contracts, docking, and warp tables each provide one contextual scene for every stock
probe core; stress remains separate and is balanced by cause and delivery band.
Mod files may use `GameData/<Mod>/Lonapse/Probe/`. Legacy loaders remain available; canonical shipped
files suppress their obsolete installed copies. The build copies the new folder without deleting user files.
