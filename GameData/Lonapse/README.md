<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/D3rpyy/KSP-Lonapse/main/docs/images/LonapseBannerV2.png">
  <img src="https://raw.githubusercontent.com/D3rpyy/KSP-Lonapse/main/docs/images/lonapse-logo-light.svg" alt="Lonapse" width="100%">
</picture>

[![KSP 1.12.x](https://img.shields.io/badge/KSP-1.12.x-blue)](https://www.kerbalspaceprogram.com/)
[![Version 1.5.1](https://img.shields.io/badge/version-1.5.1-green)](https://github.com/D3rpyy/KSP-Lonapse/blob/main/CHANGELOG.md)
[![Code: MIT](https://img.shields.io/badge/code-MIT-lightgrey)](https://github.com/D3rpyy/KSP-Lonapse/blob/main/LICENSE)
[![Audio: CC BY 4.0](https://img.shields.io/badge/audio-CC%20BY%204.0-lightgrey)](https://github.com/D3rpyy/KSP-Lonapse/blob/main/LICENSE-CC-BY-4.0)
[![Runtime voice: GPL-3.0 and others](https://img.shields.io/badge/runtime%20voice-GPL--3.0%20%2B%20MIT%20%2B%20others-lightgrey)](https://github.com/D3rpyy/KSP-Lonapse/blob/main/runtime/licenses/README.md)
[![CKAN](https://img.shields.io/badge/CKAN-Indexed-green.svg)](https://github.com/KSP-CKAN/CKAN)
[![SpaceDock](https://img.shields.io/badge/SpaceDock-Available-blue.svg)](https://spacedock.info/mod/4786/Lonapse#stats)
[![Downloads](https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FKSP-CKAN%2FCKAN-meta%2Fmaster%2Fdownload_counts.json&query=%24.Lonapse&label=downloads&color=blue)](https://github.com/D3rpyy/KSP-Lonapse/releases)

Radio chatter mod for Kerbal Space Program that reacts dynamically to your flight.

Your crew talks to Mission Control and to each other about what is actually going on. A quiet coast in orbit stays mostly
quiet. A capsule tumbling through space gets a crew shouting over each other while Mission Control tries to keep them
calm. Probes get their own voice too, in beeps.

Everybody speaks loñapsE, the language of the kerbals. Under the hood it is Spanish with every word spelled backwards, so
"Separación" becomes "nóicarapeS". English subtitles show what they say.

## What it does

- **Every kerbal is different.** They all have their own voice, which stays the same after a restart. Their courage,
  stupidity and job change what they say and how fast they panic.
- **They react to your flight.** Staging, landings, docking, maneuvers, reentry, science, lost parts, rovers, EVA and
  much more. After a recovery there is a small debrief about the flight at the Space Center.
- **The radio sounds like a radio.** Sound effects, quindar tones, static that follows your signal strength, blackout static and optional signal delay
- **Animated faces with eyelids and expressions.** Mouths move, heads turn to whoever is talking, and you can see when a
  Kerbal is happy, bored or scared.
- **Probes with moods.** Every stock probe core has its own beeps.
- **Planes.** Tower clears you for takeoff and landing, and the cockpit warns you to pull up.
- **Launch countdown.** Press Alt+C on the pad.
- **Sound in the cabin.** In IVA you hear the crew from where they sit, with the fans and the rattle of the engines.
- **Director Mode.** Write a custom dialogue scene and play it line by line.
- **Your own lines** for action groups, contracts, probes and other mods.

Check out [Everything Lonapse does](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/FEATURES.md) for the full list.

## Install

Install Lonapse with CKAN, or do it by hand:

1. Download `Lonapse-1.5.1.zip` from the [releases page](https://github.com/D3rpyy/KSP-Lonapse/releases) or
   [SpaceDock](https://spacedock.info/mod/4786/Lonapse). Don't copy `GameData` out of this repo, because the voices are
   only in the zip.
2. Copy the `GameData/Lonapse` folder into the `GameData` folder of your KSP install.
3. Install Module Manager if you don't have it yet.

To update, delete the old `GameData/Lonapse` folder first. Keep `GameData/Lonapse/PluginData` if you want to keep your
settings.

**Rather hear English?** Install [Lonapse - English Voices](https://github.com/D3rpyy/KSP-Lonapse-EnglishVoices) too.
Lonapse switches to English the first time it finds the pack. You can switch back at the top of the General tab.

## Settings

Click the antenna button on the toolbar, in flight or at the Space Center. Point at an option to read what it does.

- **Alt+Y** mutes and unmutes.
- **Alt+C** starts or stops the launch countdown on the pad.
- **Alt+O** plays the next line of a scene in Director Mode.

You can change all of these keys in the window.

## Guides

| Guide                                             | Description                                                     |
| ------------------------------------------------- | --------------------------------------------------------------- |
| [Director Mode](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/DIRECTOR.md)                 | Write your own scene before flight or in-game                   |
| [Action groups and contracts](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/VOICELINES.md) | Lines for the gear, the lights, an abort or finished contract   |
| [Probe voices](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/PROBE_VOICES.md)              | Change how a probe beeps or make a new voice                    |
| [Writing your own lines](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/WRITING_LINES.md)   | How the `.tsv` tables work, with the examples explained         |
| [API and dialogue format](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/API.md)            | Every column, trigger and condition and how a mod calls Lonapse |
| [ModuleLonapse](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/ModuleLonapse.md)            | Give a part a voice with Module Manager                         |
| [Runtime voice files](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/RUNTIME_VOICE.md)      | The speech program that Lonapse ships, with hashes              |
| [Developer notes](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/DEVELOPMENT.md)            | Building from source and how everything works                   |

## Compatibility and known limits

- Built and tested on KSP 1.12.5. Other 1.12 versions should work, but I have not tried them.

- The voices work on Windows and Linux. On macOS there is no speech, only beeps, sounds and the launch countdown.

- Don't run it together with Chatterer. Both would talk at the same time.

- A mod that gives kerbals other eyes gets no eyelids.

- Subtitles are English only.

- Lonapse starts `piper.exe` for the voices, and that file is not signed. If your virus scanner blocks it, check the
  [hashes](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/RUNTIME_VOICE.md).

Does something sound wrong? Please open an issue and attach your `KSP.log`. Lines from this mod start with `[Lonapse]`.

Want to help with code, lines or sounds? See [CONTRIBUTING.md](https://github.com/D3rpyy/KSP-Lonapse/blob/main/CONTRIBUTING.md).

## Credits and license

Inspired by [Chatterer](https://github.com/Athlonic/Chatterer). Lonapse contains none of its code or sounds.

The voices are made with [Piper](https://github.com/rhasspy/piper) by Michael Hansen. I trained the voicemodels myself from a Spanish model base. The models are available on [Hugging Face](https://huggingface.co/D3rpyy/lonapse-voices) Everybody else who made them possible
is in [audio/CREDITS.md](https://github.com/D3rpyy/KSP-Lonapse/blob/main/audio/CREDITS.md).

I wrote the mod with help from Claude (an AI assistant) for code and documentation. The design, the testing in game
and the decisions are my own.

The code is MIT licensed ([LICENSE](https://github.com/D3rpyy/KSP-Lonapse/blob/main/LICENSE)). The sounds, the phrase text and the loñapsE voices are CC BY 4.0
([LICENSE-CC-BY-4.0](https://github.com/D3rpyy/KSP-Lonapse/blob/main/LICENSE-CC-BY-4.0)). Piper and the parts it needs keep their own licenses, MIT and
GPL-3.0-or-later. [docs/LICENSING.md](https://github.com/D3rpyy/KSP-Lonapse/blob/main/docs/LICENSING.md) says which part has which license.
