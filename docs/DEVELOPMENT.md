# Lonapse: developer notes

This is the technical side of Lonapse. If you just want to play, the [README](../README.md) in the repo root is all
you need. This page is for people who want to build the mod themselves, tweak the settings file or find out why the
crew does what it does.

Lonapse plays radio chatter that reacts to what happens to your vessel. A calm orbit is nearly silent. A tumbling
capsule gets a loud, fast crew talking over each other. It is inspired by the Chatterer mod, but it contains none of
its code or sounds.

All voices speak loñapsE, the language of the kerbals. That is Spanish with the letters of every word reversed
("Separación" becomes "nóicarapeS"). The lines are rendered with the Piper text to speech and pitched up so they sound
like kerbals. How that works is in [audio/lonapse/README.md](../audio/lonapse/README.md). The credits for the voices
are in [audio/CREDITS.md](../audio/CREDITS.md).

See [Unified dialogue](API.md#one-alternative-per-row) for the canonical alternative-row category tables and optional structural columns.
The fields are `speaker` (who speaks), `job` (profession), `trait` (personality) and `type` (delivery category).
See the [field explanations](API.md#jobs-traits-and-speaker-identities) for conditions, defaults and reply routing,
and [ModuleLonapse](ModuleLonapse.md) for MM part integration. The old speech
rendering sources remain as legacy fixtures and supply the twelve fixed countdown clips. Other dialogue is synthesized
during play. Releases do not ship the old `Sounds/crew` or `Sounds/control` folders, `phrases.tsv` or `pools.tsv`.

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
that means WSL or Git Bash with Mono. Module Manager, RasterPropMonitor and DeepFreeze are optional, only for testing
the patches and the compat code.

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
`audio/quantize_runtime_voices.py`. The source of Piper, piper-phonemize and espeak-ng is not zipped: the docs
link it at the pinned commits (`runtime/licenses/README.md`).

When a GitHub release is published, `.github/workflows/release.yml` does the same on its own: it installs the
packages in `runtime/requirements.txt`, runs `fetch_runtime.sh` (Piper and the original voices are downloaded and every
file is checked against the pinned sha256), packs the zip with `pack_zip.sh` and uploads `Lonapse-<version>.zip` to
the release. That zip is the only file on the release, so CKAN always picks it. Locally `package.sh` uses the same
`pack_zip.sh`. It stops when an English voice ends up in the zip.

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

## Audio folders

The sounds live in `GameData/Lonapse/Sounds/<folder>/`. The plugin finds them by folder. "What Lonapse is
doing now" in the Debug tab names the folders with fewer clips than their target.

| Folder | Target | Used for |
|---|---|---|
| `countdown` | 12 | ten numbers, liftoff and launch cancellation, available without Piper |
| `beeps/ping`, `beeps/descent`, `beeps/stage` | 3, 2, 2 | telemetry, descent blips, stage tone |
| `beeps/landing`, `beeps/splashdown` | 1 each | optional touchdown tones |
| `beeps/quindar_in`, `beeps/quindar_out` | 1 each | MC transmission tones |
| `sfx/burst`, `sfx/loop`, `sfx/squelch` | 6, 2, 2 | blackout static, MC bed, squelch tail |
| `beeps/click_desk` | 1 | station and base radio key click |
| `beeps/headset_open`, `beeps/headset_close` | 1 each | ship and EVA radio key-up and key-down (short squelch noise) |
| `sfx/breath_loop` | 1 | helmet breathing on EVA |
| `sfx/cabin_loop`, `sfx/cabin_power_down`, `sfx/cabin_rattle` | 1 each | cabin fans and hum in IVA, power down, and panel rattling under engine thrust |
| `sfx/control_room_loop` | 1 | quiet room pickup mixed into the Mission Control mic before the radio filters |
| `beeps/roger` | 1 | roger beep at the end of a crew transmission |
| `beeps/master_alarm` | 1 | soft caution loop at high stress |
| `beeps/probe_<core>_<mood>` | 3 each | probe beeps, one folder per stock core and mood (bored, curious, happy, offended, proud, scared, sleepy) |
| `beeps/probe_data` | 3 | data stream beeps while an antenna sends science |
| `sfx/cabin_separation` | 1 | metal clunk on separation stages in IVA |
| `sfx/airlock_dock`, `sfx/airlock_undock`, `sfx/hatch_open`, `sfx/hatch_close` | 1 each | docking, undocking and EVA hatch |
| `sfx/jetpack_on`, `sfx/jetpack_off`, `sfx/jetpack_loop` | 1 each | EVA jetpack |
| `sfx/footstep`, `sfx/thud_heavy`, `sfx/thud_light`, `sfx/flag_plant` | 1 each | EVA steps, falls and planting a flag |
| `sfx/soi_change` | 1 | entering another sphere of influence |
| `sfx/contact_light`, `sfx/fuel_light`, `sfx/program_alarm` | 1 each | a landing that is read aloud: contact, low fuel (also the jetpack) and the 1202 alarm |
| `screams/<kind>_<m\|f>` | 1 each | recorded screams of the crew: `yelp`, `spin`, `fall` and `impact`, and also `gasp` and `whimper`, men and women |
| `sfx/data_saved` | 1 | a probe stores an experiment, or the crew does with the short line |

Speech is generated in game from the alternative-row category tables and optional structural columns in `Phrases/Crew` and `Phrases/Probe`.
Scene selectors in `when` preserve conversations, speaker roles, core/lineset targeting, and eligibility.
Runtime speech goes through `RadioDsp` at playback time.
With compression enabled, the ship and Mission Control microphones catch brief peaks between compressor updates.
The peak gain follows both channels together and recovers with a 4 ms time constant.
The crew gets a steep 320 to 3000 Hz band, a gentle headset capsule peak, compression and soft saturation. The cabin loop
is mixed in at -30 dB before these filters, so it stays behind the voice even when the compressor lifts the gaps
between words. The control room pickup is reduced by 12 dB. EVA uses short helmet reflections
instead of the cabin pickup. Mission Control has its own 300 to 3000 Hz receiver band, a little warmth and the quiet
control room. A weak signal moves it towards 400 to 2500 Hz with stronger compression. The room and cabin pickup
only run on a playing voice, with its volume, pause and fade. Plain intercom chats keep their cabin preset. Fan
pickup stops when the cabin has no power, also outside IVA. The existing `useDsp = False` setting falls back to
the Unity filters without the microphone pickup.

"Cabin fan noise (IVA)" adjusts the fans and power down. "Cabin thrust noise (IVA)" adjusts the engine rattle
independently. Both follow Sound effects. The rattle follows actual engine thrust,
including solid motors, and fades out after shutdown or leaving IVA. "Cabin separation noise (IVA)" controls
the metal clunk on separation stages. It plays independently of radio callouts and stops on leaving IVA. Microphone pickup has its own quieter level.
Lonapse observes the game's listener volume but never changes it when speech starts or stops.

Audio volume sliders display 0 to 100% over a saved linear gain of 0 to 2. Old saved gains are retained, so
existing audio stays at its previous level at a lower displayed percentage. Source gains above unity go through
the final soft-limited sample gain stage on every channel, after the voice effects. Fixed signal and probe chat
share remain ordinary 0 to 100% controls.

"Radio static" in Sound is the volume for all radio hiss, bursts and crackle, from the crew and Mission Control.
It works while a line plays, and 0% silences that noise. A weak signal can still make the radio sound narrower or
give it dropouts. Settings from before the single slider have their two static values combined on load.

The old `crew` and `control` clip folders remain supported for compatibility but are not shipped.

## When does it play

Only in flight. A crewed vessel gets the crew and Mission Control. An uncrewed vessel with a probe core gets probe mode,
where the probe beeps and Mission Control talks to it.

On EVA your kerbal has a suit radio to Mission Control (`evaRadio`, on by default). You get a few check-ins, soft
breathing in the helmet and the headset squelch. It stays calm unless something is really wrong, like running out of
jetpack fuel far from any ship. The suit has no antenna of its own, so it relays through the best ship nearby
(`evaRelay`). That ship needs a command pod or probe core. A powered empty ship can relay through its antennas
even when stock CommNet disables its command connection for lack of crew. Antenna range, body occlusion and
the remaining route to KSC still apply. Relay changes appear in `KSP.log`. The kerbal gets the ship's signal, full up to 1 km
(`evaRelayFullKm`) and gone at 2.3 km (`evaRelayZeroKm`). So a weak ship signal means a weak suit radio too.

The breathing has brighter air resonances and a faint voiced exhale in the Kerbal register. Each loop keeps two
breaths over eight seconds with a short helmet echo. The loop goes silent while the active kerbal speaks
and fades back in over 0.35 seconds. Mission Control and nearby kerbals can speak without interrupting it.
The breathing speeds up when your kerbal runs. Running builds exertion over about 20 s (`evaExertRise`) and it fades
over 30 s (`evaExertFall`). At its peak the breathing is 1.4x as fast (`evaBreathRate`) and 1.5x as loud
(`evaBreathGain`). Hops and falls never count as a landing or as something hitting the kerbal. Tumbling on the
ground doesn't count as spinning, also not in the first 3 s after a fall (`evaSettleTime`). When your kerbal falls over, they have a short talk with
Mission Control about it, at most once every 45 s (`evaFallCooldown`). Falls in a row count as one. The talk waits until the kerbal has been calm for 1.5 s (`evaFallSettle`), and starts anyway 12 s after the first fall (`evaFallMaxWait`).

When nobody is left on board (EVA, a crew transfer, switching to another vessel) everything fades out within 0.3 s.
When the vessel is destroyed the sound stops at once. The pause menu pauses all sounds. Map view keeps playing.

During time warp on rails the calm talk goes on ("Chatter during time warp", on by default). The radio and the
intercom keep their normal pace in real seconds. Events wait until the warp ends, and the alarm and the rover moments
stay off. With the runtime voice on, Mission Control often talks about the warp itself: the hours to the next burn and
the hours to the next body (`Phrases/Crew/warp.tsv`). A few crew chats there only fit in warp.
With the setting off, warp on rails is silent as before. When you come out of warp a short ping tells you the radio
is back, and the voices follow a few seconds later. If you tap warp on and off a lot, the ping waits at least 15 s
between two warps (`warpPingCooldown`). Physics warp plays normally. All timers run in real time, so warp can never
cause a burst of calls.

## Settings

Click the antenna button on the toolbar at the Space Center, in flight or in map view. The tabs are at the left, and the options of a tab are
grouped in cards. The bar at the bottom explains the option under the mouse. A card with a `+` starts closed and holds
the fine tuning.

`LonapseAddon` shows the window in a flight and `SpaceCenterTalk` at the Space Center, both through
[ISettingsHost](../src/UI/SettingsHost.cs). Without a flight the voice of one probe, the countdown button and the tests for lines and
faces are not there. Code that runs at the Space Center takes its settings from `SpaceCenterTalk.Live()`. A second copy would undo a
change when it saves.

- **General**: on or off, mute, English or loñapsE, who talks (radio, intercom, beeps, nearby kerbals), how much they
  talk, time warp, the launch countdown with its hotkey, which lines they pick, and a button that puts the fine tuning
  back to normal.
- **Sound**: the volumes, the radio (static, roger beep, master alarm, tones), the sounds in the cabin and on EVA, each
  with its switch and volume in one row, and the crew voice modifier.
- **Crew**: the topics, the callouts, what Mission Control reacts to and the lines for action groups.
- **Kerbals**: personality, screams, and the faces: mouths, expressions, eyelids, blinking, eyelashes, the head turn and
  the arms.
- **Planes**: the V1 and rotate callouts, the airfield towers and the cockpit computer.
- **Probes**: probe mode, what a probe reacts to, sleepy on low power, chats with the crew and the voice of the probe.
- **Signal**: the signal mode, noise and dropouts on a weak signal, the light delay and the suit radio.
- **Subtitles**: on or off, speaker name, colour per speaker, a preview, position, size, background and time on screen.
- **Contracts**: your own lines for contracts.
- **Mods** lists mods that supply dialogue, with a toggle for each one and tools to reload and test lines.
- **Debug**: the log, the readouts, buttons to hear a line or see a face, and what Lonapse is doing now.

"No Lonapse lines in KSP.log" in the Debug tab (`quietLog`) is for developers who want a clean log. It is saved, and
`LogStart` reads it while KSP is still loading. Warnings and errors still come through (`Log.Warn`, `Log.Error`,
`Log.Exception`), and so does what a button writes on purpose (`Log.Always`).

The axes and speeds of the mouth and the head turn (`mouthAxis`, `headTurnAxis`, `headTurnSpeed` and so on) have no
slider. They are still read from the `TUNING` node in `settings.cfg`. The windows share one look, `Look` in
`src/UI/Look.cs`, which is the window skin of KSP with dark cards and calmer text.

While your mouse is over the window, clicks and scrolling don't reach the game, so you won't move the camera or drag a
maneuver node by accident.

Everything is saved in `GameData/Lonapse/PluginData/settings.cfg`. If that file is broken, the plugin starts with the
defaults and keeps the broken file as `settings.cfg.bad`.

When an update changes a default, your file is updated when the game loads. Only values you never changed are moved to
the new default. Everything you set yourself is kept, and a copy of the old file is saved as `settings.cfg.v<N>.bak`.

These keys are not all in the window, but you can edit them in the file:

| Key | Default | Meaning |
|---|---|---|
| `radioEnabled` | `True` | Crew <-> Mission Control radio |
| `intercomEnabled` | `True` | Crew-to-crew intercom chats |
| `beepsEnabled` | `True` | Pings, descent blips, stage tones |
| `landingTones` | `False` | Landing and splashdown tones |
| `stageTone` | `False` | Stage tone besides the pilot callout |
| `intercomVolume` | `0.8` | Volume of intercom chats |
| `muteKey` | `Y` | Unity KeyCode name of the mute hotkey |
| `muteModifier` | `LeftAlt` | KeyCode that must be held, or `None`. Left/right variants both count |
| `countdownKey` | `C` | KeyCode of the launch countdown hotkey (start on the pad, press again to stop), `None` = off. "Set key" in the window |
| `countdownModifier` | `LeftAlt` | KeyCode that must be held for the countdown hotkey, or `None` |
| `weakSignalVolume` | `0.4` | How loud the extra static, bursts and grit on Mission Control get at a weak signal, linear gain 0 to 2 |
| `masterAlarm` | `True` | Soft two-tone caution loop far in the background when the stress reaches `alarmStress` (0.9) |
| `useGameVolume` | `True` | Scale by the stock Voice volume (and Master, if KSP does not apply it already) |
| `useDsp` | `True` | Tremolo in an audio filter. Set `False` if you hear crackle, tremolo then runs on the volume |
| `maxCrewVoices` | `2` | Maximum overlapping crew voices (1 to 3) |
| `verboseLog` | `False` | Log every line that plays |
| `calloutVolume` | `1.0` | Extra gain on callouts, 0 to 2 |
| `screams` | `True` | Recorded screams, gasps and whimpers of the crew |
| `screamVolume` | `1.0` | Extra gain on the screams, gasps and whimpers, 0 to 2 |
| `voiceBoostDb` | `6` | Gain on every voice after the compressor, 0 to 12 dB |
| `voiceCompressor` | `True` | Compressor on crew and MC voices |
| `throttleCallouts` | `True` | Full throttle and throttle cutoff callouts |
| `roverStress` | `True` | Rover component in the stress model |
| `stationStyle` | `auto` | Stations and bases: `auto` (MC check-ins at low stress, exchanges at high), `check`, `exchange` |
| `radioProfile` | `auto` | Force `station`, `ship` or `eva` keying and band-pass (debug) |
| `evaRadio` | `True` | EVA suit radio |
| `evaRadioVolume` | `0.8` | Volume of everything on EVA, linear gain 0 to 2 |
| `evaRelay` | `True` | The EVA suit radio reaches Mission Control through a nearby ship with a control point |
| `probeHail` | `True` | Probe mode: the probe calls Mission Control on its own, about every `hailInterval` (120 s) divided by `rateMultiplier` |
| `probeCallouts` | `True` | Probe mode: the probe beeps at staging, chutes and throttle, MC answers now and then (`probeCalloutMcChance` 0.35, at most once per `probeCalloutMcGap` 20 s) |
| `probePlanTalk` | `True` | Probe mode: MC tells the probe about a new maneuver node and the burn warning |
| `probeStressTalk` | `True` | Probe mode: under stress MC calms the probe about the main cause (heat, spin, g, fuel, ...) |
| `probeSayAgain` | `True` | Probe mode: below `sayAgainSignal` (0.35) MC sometimes asks "say again?" and the probe beeps again (`sayAgainChance` 0.35, `sayAgainCooldown` 120 s) |
| `probeMilestones` | `True` | Probe mode: mission day 1, 10, 100 and 365, first orbit per body and the first landing on a body. Kept in the save. The days and orbits count per probe. A landing is only a first when no crew and no other probe of this save landed there |
| `roverTalk` | `True` | The crew talks about driving a rover ("Driving a rover" in the window) |
| `probeRover` | `True` | Probe mode: the same moments for a probe rover. `roverMomentCooldown` (180 s) is the pause between two moments on the road, also for a crew |
| `probeTransmit` | `True` | Probe mode: data stream beeps while an antenna sends science (`dataBeepGap` 12 s, at most `dataBeepMax` 4 per send) |
| `planChatter` | `True` | Pre-planning exchange after a node change, warning before a burn |
| `fuelTalk` | `True` | Talk about fuel that goes to another docked ship or another tank |
| `groundTalk` | `True` | Mission Control names the body after a first landing, the celebrations and the talk when a ship leaves again |
| `signalMode` | `auto` | `auto` (CommNet, RemoteTech, distance to KSC), `off` (static ignores the signal), `fixed`. With CommNet off in the game (and no RemoteTech) the signal is full everywhere, like the game. The distance fallback only runs when CommNet is on but unreadable |
| `signalFixed` | `0.7` | Signal value for `fixed`, 0 to 1 |
| `signalOcclusion` | `True` | Distance fallback: no signal when Kerbin blocks the line to KSC |
| `subtitles` | `True` | Show an English subtitle for each line ("Show subtitles" in the window) |
| `countdownAutoStage` | `False` | Launch countdown: activate the next stage on the liftoff call |
| `rogerBeep` | `True` | Short beep when the crew lets go of the key |
| `lightDelay` | `False` | MC answers later far from Kerbin. `lightDelayMax` (1 to 30 s, default 10) is reached near the outer planets, Duna gets about 80% of it and the Mun under 10%. A faint hiss fills waits from 1.5 s, and from 3 s scenes with one round trip are preferred |
| `signalDropouts` | `True` | Weak signal: MC lines get short gaps and a bit of crunch |
| `TUNING { ... }` | | Every threshold, weight and time constant, see below |

The `TUNING` block holds all the numbers behind the behaviour. They are my own starting values from playing, not
measured ones. If something feels off, this is where you can change it. The tuning tips further down help with that.
Nearby suit-to-suit and ship-to-ship conversations use only the normal conversational pause, without the KSC light delay. Only Mission Control lines wait for the light delay. A crew or probe line that answers MC comes right away, because the ship hears MC the moment the call arrives.

## How it behaves

- **Callouts come first.** Staging, parachutes, full throttle, throttle cutoff and docking distances have their own
  channel. Any chatter that is playing fades out in 0.15 s and waits until the callout is done. Warnings (a hard dock,
  a burn coming up) also cut the chatter, but never a callout.
- **One kerbal on the radio.** In a talk with Mission Control one crew member speaks. Intercom chats use two.
- **Panic stays special.** At most one panic line every `panicMinGap` seconds, and one per kerbal per `panicCooldown`.
  Every panic line also makes the next one a little harder (`panicEscStep`). A token bucket (`talkBurst`,
  `talkPerMinute`) stops the radio from flooding.
- **No broken record.** Once the crew has talked about a cause (like vibration, spin or heat), they don't bring up the
  same cause again for 45 s (`causeRepeatGap`). This holds at any radio amount, so a high setting at max Q doesn't
  turn into "this is shaking a lot" over and over.
- **Launches are tense, not panicky.** Up to `launchCapAlt` the crew stays at tense at most, unless something is really
  wrong: heat, losing control for 2 s, or an engine flameout with fuel left.
- **Hard docks.** Touching faster than `dockHardSpeed` gives a stress kick and a warning from Mission Control.
- **Touchdown.** The descent blips stop when you land, then the crew and Mission Control talk about the landing.
- **The radio clicks.** A desk click on stations and bases, a short headset squelch in ships and on EVA.
- **Static follows your signal.** With CommNet on and no link, Mission Control can't hear you and stays silent.
- **Panic sounds like panic.** The crew shouts in broken pieces with ragged pauses in between. Mission Control answers slowly
  and calmly.
- **Screams have a reason.** They are recordings, and `ScreamRules` decides when one plays: a part that breaks off, 2 s out
  of control, a fall that nothing can stop anymore, and the last 0.9 s before the crash. Static cuts that last one off at the first part that hits the ground. A
  kerbal screams about a spin or a broken part at most once a minute (`screamCooldown`), and a badass never does.
  When the crash is certain the talk stops and everybody aboard screams, up to six at once. For a plane
  that is also a mountain or a building 1.1 s ahead. A badass waits for the last
  second. A
  probe shrieks with its own beeps.
- **Doomed means doomed.** `ScreamRules.CanStop` works out the latest burn that still lands softly and checks the height, the
  thrust and the delta-v for it, also for the speed the ship still gets on the way down. The engines of the next stage count.
  A parachute only helps on a world with air, and an open one only as much as it really brakes (`ChuteWatch`).
- **Mission Control keeps talking.** While they scream it finishes its sentence and goes on calling them (`scream_mc`, for a
  probe `probe_scream_mc`), as long as there is a signal. The crew reads no landing numbers then, and no ping or blip plays.
- **One long scream.** The `fall` recordings are held for about 10 s and the `impact` ones for 3 s, built from pieces of the
  same recording. A kerbal who screams in a fall goes on until the crash cuts it off, the last second does not start it again.
  When the ship is saved it fades out a second later. Who passes out stops too. A probe strings its trills together.
- **They show it.** `ScreamPose` gives every scream, gasp and whimper its own face, jaw and head movement. It uses the same
  switches as the normal faces, jaw and head turn. In a scream the arms flail too (`armFlail`), but not on a ladder or in
  ragdoll. The arms are aimed by direction, so the local axes of the bones do not matter. You can try each one in the Debug tab.
- **It went well after all.** When they screamed and nothing crashed, `ReliefWatch` waits for 3 calm seconds and then
  somebody talks about it (`scare_over`, for a probe `probe_scare_over`). At most once a minute.
- **Gasps and whimpers are for the cabin.** `GaspRules` picks the moments: a dead engine, a stall, a close call, a hard landing or a
  hard dock gives a gasp. After a lost part, a spin or a crash, or in long stress without talk, someone whimpers once it is
  quiet. Only the survivors of a crash do that on the radio. A badass never whimpers.
- **The master alarm is for real trouble.** A soft alarm plays far in the background only when the stress of the
  vessel reaches 0.9 (`alarmStress`). A nervous kerbal panicking at low stress doesn't set it off.
- **The staging callout knows what you staged.** A decoupler or fairing gives a separation line, an engine an
  ignition line, and anything else (like only parachutes) a plain "Stage!".
- **Launch countdown.** On the pad, press "Start countdown" in the window or Alt+C. Launch control counts in loñapsE,
  so it counts up: "onU, soD, serT ... zeiD", one number per second, then "¡eugepseD!" (liftoff). Staging on or after
  "zeiD" is a normal launch. Staging earlier, or pressing stop, ends the count with "Launch cancelled."
  The ten numbers, liftoff and cancellation use fixed clips without waiting for Piper. With
  `countdownAutoStage` the next stage fires on the liftoff call. Chatter and throttle callouts wait during the count.
- Source gains above 1 use the final soft limiter, including with `useDsp = False`.

## Eyelids

The lids are modelled after the kerbals of KSP2: a soft rim around the eye that flows into the face, an upper and a lower lid
that come out from under it, edges that can slant, and lashes. Women have a dark line with long lashes at the outer corner. Men
have a thin smooth line with very short lashes.

- [LidMesh.cs](../src/Kerbals/LidMesh.cs) works out the shape for a pose. No KSP code. The numbers of the two stock heads are in it.
  The rim lies on the real skin of the head, with its light, texture and bones, so there is no visible line and it moves with the cheeks.
- [HeadSkin.cs](../src/Kerbals/HeadSkin.cs) is that skin. It is read from the head mesh in the game. The slim suits have a mesh a mod
  can not read, those use the numbers in [HeadSkinData.cs](../src/Kerbals/HeadSkinData.cs). `KSP.log` says which one was used.
- [LidPose.cs](../src/Kerbals/LidPose.cs) decides what the eyes do. No KSP code either.
- [Eyelids.cs](../src/Kerbals/Eyelids.cs) makes the meshes on the model. A model with other eyes gets none, and `KSP.log` says so.
- `FaceDriver.TickLids` feeds it.

| What | Eyes |
| --- | --- |
| Passed out | shut, wins from everything |
| Yelp, spin, fall, gasp | wide open |
| Impact | squeezed shut |
| Whimper | half shut and sad, fast blinks |
| High G | both lids squeeze, the lower one comes up early |
| Falls over on EVA | half shut, and every bump shuts them further. After getting up three or four quick blinks (`EvaBumps`) |
| Main menu | only blinks (`MenuEyelids`) |
| Emotion of a line | see below, for the speaker. Who hears it has an own reaction or none (`Emotions.Reaction`) |
| Mood of the face (lines, stress, stock grin) | a smile changes little, fear pulls the outer corners down |
| Mourning | sad, slow blinks |
| Sun in the face on EVA, an orbital sunrise | squint with both lids, not behind a lowered visor |
| Badass | normal in rest, but only half as scared |
| Three to seven minutes without talk or stress | drowsy, any news or jolt wakes them up |

`EyeReactions.For` gives an event a short reaction: startled, bad news, relief or good news. It is asked twice. `PlayEvent` asks it when
the event happens, also when the line has to wait or never plays. `FaceDriver.HearLine` asks it when the first line of a scene starts
to play, also one from Mission Control, but only for a shock or bad news. The same reaction does not come twice within 8 seconds.

[Emotions.cs](../src/Kerbals/Emotions.cs) gives every line an emotion for the eyes and the mouth. The optional column `emotion` at the
end of a table names it per wording. Empty means automatic, and `Emotions.Auto` has the rules. `VoiceChannel.SetLine` works it out
once when the line starts, so a line made during the flight has one too.

Tense talk looks worried, with three exceptions that look focused. The ground comes closer, Mission Control speaks (the crew reacts to
what it hears), or the line belongs to a badass, brave or veteran kerbal. A plain answer like "Copy, saving every drop." has `focused` in the
column. The jokes while the crew is stranded have `none`, so the worry of the mood stays visible.

| Emotion | Eyes | Listeners |
| --- | --- | --- |
| happy | open, a little lid from above | happy |
| excited | wide open, big pupils | happy |
| relieved | one long blink, then soft | relieved |
| doubtful | one eye narrow, the other a third down, the inner corners go up a bit, and the head leans to one side when they do not talk | nothing |
| focused | level lids a third down, few blinks | focused |
| bored | both upper lids three quarters down, slow blinks | nothing |
| worried | outer corners far down, smaller pupils, fast blinks | worried |
| scared | wide open, tiny pupils, fast blinks | worried |
| sad | low and sad, slow blinks | sad |
| angry | inner corners far down, smaller pupils, few blinks | worried |

A listener who reacts shows it softer and starts 0.4 to 1.8 s later, and at most one of them goes along with the speaker. The emotion comes up in 0.35 s, stays while the line plays and at least 1.2 s,
and fades in 0.9 s. It is below mourning, a reaction, high G, a scream and passing out. Stress fades the good ones.

`FaceStyle` gives every emotion its own stock mouths. Stock KSP chooses one with the Animator values Expression, Variance and
SecondaryVariance, and lets the last two wander. We hold them while the emotion shows (`MouthState`). Inside a ship KSP also puts the
Animator in an idle state after 10 calm seconds, and there the expression does nothing. `FaceDriver.Wake` keeps a face with an emotion
out of it. After the line the stock face takes over again. Below 0.2 stress a calm kerbal can frown, but the whole scared mouth needs
real stress. The test in the Debug tab does not have that limit.

The lower lid stays low in every emotion, because a high one looks like bags under the eyes. The pupils hang on two bones of ours under
the stock one (`Eyelids.Pupil`), so they can change size while the Animator turns them. A line without
sound, only as a subtitle, does not move the face. `emotionStrength` is in the Kerbals tab and the test buttons are in the Debug tab.

### Moods

After the voice a speaker holds the emotion for 2.5 to 4 seconds, and then the face glides to the mood in about three seconds. [Moods.cs](../src/Kerbals/Moods.cs) keeps how somebody feels after that, and it needs no line.
`FaceDriver.Happened("land")` tells it that something happened. The flight log and `GameEventHub` do that, also when the lines about it
are switched off. `Phrases/moods.tsv` says which feelings an event gives, how strong, for how long, and which later event ends them. Rows
with a trait replace the ones without. For a new event, add its name to `MoodTable.Events`, call `Happened` and add rows.

Every kerbal keeps one level per emotion and the strongest shows. Good news pushes bad feelings away and the other way round, but sorrow
goes slowly. A line leaves a weaker feeling behind (`Mood.Line`). A coast works
differently. After 3.5 to 7.5 minutes without news the event `quiet` comes, and after 11 to 25 minutes `long_quiet`. That feeling comes up
slowly, lies under the others and stays until something happens or stress comes. Talk does not end it, a line only breaks it for less than
a minute. Work on the ship does end it: an engine that starts after 10 seconds of rest, staging, a new maneuver, or one that is a minute
away (`WorkWatch`). `descent` and `entry` come again every 3 seconds, so they hold until the ground and stop soon after it. `tipped` is
a ship that falls over after the landing: worried for about 40 seconds and then excited. `land` stays away then.
With the mod DeepFreeze `comatose` holds the worry until `revived` (`DeepFreezeBridge.Worry`). The long one also makes them tired, with heavier lids and slower blinks. Time warp counts up to 20 times. While a line gives an emotion, that one shows. Stress, screams, G and mourning still win.

The `Wide` mouths of `FaceStyle` only show in the first seconds of something big. The voice moves the jaw on top of the mouth, so
somebody who talks gets a `Talk` mouth. A longer mood has the `Quiet` ones. Every 26 seconds the mouth lets go for four, and then the
idle animations of KSP come by, but only with a good feeling. A mood shows for a part and the stock face fills the rest, so under a
feeling that is not good `FaceMath.NoGrin` takes the stock grin away. While the crew mourns every mouth is sad, whatever the mood was. A probe has a mood too. It has no face, but it picks beeps that fit. Inside a ship KSP picks
the head pose with the same numbers as the mouth, so `FaceDriver.Steady` lets the head follow at a normal speed. Nothing is saved. After a load, a
revert or a scene change a `start_` event gives everybody a feeling that fits the place of the ship. `moodStrength` is in the Kerbals tab, and you can try every event in the Debug tab.

A crew must not look like copies. Every emotion has three to five mouths, everybody has a favourite, and nobody takes the one somebody
else with that emotion wears while there is another. A long mood takes another mouth after each breather. Kerbals also differ in how much
they show, how soon they react, how long it lasts and a little in their lids. One in four events gets a neighbouring feeling, like happy where
the table says excited (`Mood.OwnTake`). It all comes from the name, so a kerbal stays the same kerbal.

`lidCalm` is how far the lids hang in a calm face. A probe has no eyes, so nothing changes there. How it looks in the game is not tested yet.

## Flight log

[FlightLog.cs](../src/Flight/FlightLog.cs) keeps one trip per kerbal and one per probe. It is meant for the debriefs at the Space Center.
`FlightLogWatcher` writes it during a flight and `FlightLogModule` keeps it in the save. It must never live anywhere else: a revert
or a quickload then takes the log back together with the rest of the game.

Only a recovery or a death finishes a trip for a debrief. Going to the Space Center does not. When KSP clears the launch site for a new
launch the trip ends without one. From the Space Center itself KSP sends the same event for both, so there it counts as a recovery.
A probe that docks gets another vessel id sometimes, and then its trip ends as gone.

### Talk at the Space Center

[SpaceCenterTalk.cs](../src/Director/SpaceCenterTalk.cs) plays the debriefs and the contract results. `LonapseAddon` only exists in a
flight, so this addon has its own voice channels and subtitles. It looks in the flight log once a second and never starts because
the player arrives at the Space Center. A flight that still goes on has no finished trip, and a trip that was talked about has `told`
in the save. KSP saves at the recovery, before the talk, so the heard flights are also in `PluginData/played.txt`. Otherwise a player who
quits after the talk hears it again.

[Debrief.cs](../src/Director/Debrief.cs) is pure code. It decides which flight is next, what of it is worth talking about, and picks
the lines. A talk has at most two topics, ten lines and one number. Everybody who came home in one recovery shares one talk. A probe
without a crew gets topics of its own (`probe_...`). When somebody of the crew died, the talk is only about them. A loss without a
recovery gets two lines of Mission Control, and it waits as long as crew mates still fly.

`Judge` gives everything that happened a score:

- How new it is. The first time ever counts for more than the first crew after a probe, and that for more than the first time for one
  kerbal. After that it counts for less every time.
- How big it is. g, distance from home and flight time are compared with the player's own flights. A record needs three flights to
  compare with. There are no names or sizes of worlds in the rules, so modded systems work the same way. OPM and RSS are not tested.
- What it cost, like lost parts and fainting. What goes wrong on every flight counts for less.
- The plan. Contract goals are the only plan the log really knows. A world that was a target or the end of a maneuver is a guess, so
  Mission Control only asks about it. Without both there is no plan to talk about.
  A contract that was not met or a target nobody reached is the last pick, after everything they did do.

The highest score is the main topic. The second one is drawn by score, with a better chance for another side of the flight.

[FlightHistory.cs](../src/Flight/FlightHistory.cs) keeps the counts and bests, in the same save node as the log. The last flights stay in
the list, and older ones only count in the history. A flight is compared with the ones before it, so a talk that plays again says the
same.

An older save gets a head start from KSP's `ProgressTracking` and the careers of the kerbals. That says if something happened and not how
often. These rules keep the talk true in such a save:

- KSP misses things, like the flyby of a world where a ship landed. `Hinted` finds those, and then nobody calls it a first or old news.
- Without progress, or when the kerbals did more than the progress knows, nothing is called a first.
- A distance record has to beat the farthest world somebody was at, and a time record the age of the save at the head start. g is not
  known at all, so that record waits for ten flights.
- Crew that was already on the way gets the first part of the flight from KSP's own log of that kerbal. A probe has no such log. Without
  anything to tell, Mission Control says that the notes start halfway (`late`).

KSP says why a part broke before it dies for heat, g and pressure, and after it for a crash. The log handles both. Ships that nobody was
flying are not watched, so the log only knows that they are gone.

The lines are in `Phrases/SpaceCenter/debrief.tsv`, in the same format as the other tables. The trigger is `center.` and a topic of
`Debrief.Topics`. A topic without a fitting scene falls back to a more general one. A scene only plays when every line in it can be
filled in, so a line with `kerbal_b` needs a second kerbal. `trip_g`, `trip_min`, `trip_days` and `trip_ratio` (times the old record) only
have a value here.

To test it, open the flight log window with its switch in the Debug tab. At the Space Center it has a button that plays the last debrief again.
The window also lists the scores of the last recovered flight.

## Rovers

[RoverWatch.cs](../src/Flight/RoverWatch.cs) is pure code. It knows when a ship is a rover, measures the drive and says when something
happened. [RoverReader.cs](../src/Flight/RoverReader.cs) reads the ship for it, and `ChatterDirector.Rover.cs` picks the lines.

A ship of the type Rover always counts. A Ship, Lander or Probe counts after 100 m on motor wheels without an engine, until it takes off.
Landing legs are not wheels here, and planes keep their own rules. A drive starts after 50 m and ends after a minute without moving.

- Setting off, a broken wheel, a repair, a rollover, the distance (1, 5, 10, 25, 50 and 100 km) and arriving go to Mission Control when
  there is a signal. Without one the crew says it to each other, or the driver says it alone.
- Bumps, jumps, slopes, speed and sliding stay in the cabin. So does the small talk.
- A probe has the same moments with beeps and Mission Control. A bump or a jump is a topic of `probe_rover`, the rest has its own event.

`RoverPace` keeps it from getting too much. There are at most 6 moments on the road per drive with a pause of `roverMomentCooldown` between
them, and at most 3 exchanges about the same trouble. The radio amount does not change that. Nothing new starts in time warp.

Most small talk was written for a ship, so `RoverWords` leaves out lines about flying in a rover and lines about a window or a cabin in an
open command seat. Calls about the flight itself are never left out. In a command seat the intercom always sounds like the suit radio.
Somebody who is thrown out of the seat gets one exchange (`rover_fall`), and one when they climb back in (`rover_seat`). `SeatFalls` counts
two who go off together as one fall, with 40 s between two exchanges and at most 6 per flight. Stepping out on purpose gets none.
KSP couples a kerbal to a seat like a ship to a port, so `SeatedKerbal.Is` keeps the docking sounds and lines away from it.

A crew that lost its ship on another world looks for a place to go (`ChatterDirector.Haven.cs`, the rules are `HavenRules`). It takes the
best one within 10 km that has room for all of them. A ship that can take off is a way home, so nobody calls for a rescue. When their own ship lost parts but can still
take off, there is no talk about another place at all. A cabin with
electricity is a place to wait (`haven_base`), one without gets lines about the power (`haven_dark`). Climbing in gives one more line
(`haven_in_ride`, `haven_in`, `haven_in_dark`). KSP does not load ships that far away, so those are read from the saved game. Not checked are
the fuel for the whole trip home, closed tanks, boosters, food and life support mods. Command seats do not count as room. A probe has no use for a cabin and keeps the old rule,
any ship within 500 m is help.

A ship that comes in from above 1000 m or from another world and lands within 1 km of kerbals without a way home gets one exchange
(`rescue`, or `probe_rescue` for a ship without a crew). When the player is already with somebody who waits, a ship without a crew gets
`rescue_empty` from Mission Control. That also works when the player switches before the ship stands still (`TakeArrival`). It needs a free seat and an engine that works.
Without that engine it is a place to wait, and they get `haven_base` or `haven_dark` instead.
That one also comes when a cabin already stands within 10 km, for a kerbal who did not climb out of a cabin since the scene was loaded.
After a load a stranded kerbal starts worried (`start_stuck` in moods.tsv), or focused with a cabin with power in reach (`roof`). Nobody is greeted twice in a
flight, and kerbals with another ship that flies within 10 km or out for a walk at their base are not greeted. In the game I have seen the greeting of a
ship with a crew and the lines about a base with and without power. The greeting of a ship without a crew is not tested yet.

What a rover did is in the save with the flight log, for the last 40 rovers. The distance starts at zero for a rover that is older than
this log, so the lines say "on the counter" and never that it is everything it ever drove. The debrief can talk about the drive, a
broken wheel and a rollover. "Back" is only said when the log knows where the drive began.

The Debug tab shows what the watch sees under the flight log, and every moment is in KSP.log with the speed, the slope and how rough it
was. The limits for a bump, a slide and too fast are guesses until I have driven enough. Wheels of other mods, robotic parts and a
rover that is carried by another ship are not tested.

## Hotkeys

Alt+Y mutes and unmutes and shows a short message on screen. Alt+C starts the launch countdown on the pad and stops it
while it runs. You can pick other keys with "Set key" in the window (Esc cancels, Del clears). The hotkeys do nothing
while you are typing in a text field. Some Linux window managers grab Alt combinations. If a hotkey does nothing, set
`muteModifier = None` or pick another key.

## How stress works

Stress is what makes the crew go from calm to tense to panic. Every physics tick the plugin looks at the vessel and
works out these parts, each between 0 and 1:

| Component | Rises with | Weight |
|---|---|---|
| spin | angular velocity, 1 to 5 rad/s | 1.00 |
| gforce | G load, 2.5 to 8 g | 0.85 |
| q | dynamic pressure, 15 to 45 kPa | 0.60 |
| ground | descending fast close to the ground (time to impact under 25 s) | 0.90 |
| heat | hottest part relative to its max temperature, 55 to 92% | 0.80 |
| plasma | reentry plasma, same model as the CommNet blackout | 0.35 |
| fuel | under 10% fuel while the throttle is up (see below) | 0.40 |
| impulse | short kicks from staging, liftoff and parts exploding | 1.00 |

Spin, G force and impulse are ignored while the vessel is on rails and for 3 s after loading or switching vessels,
because the physics jump around a bit then.

Fuel only counts for the propellants your running engines actually burn. Liquid fuel and oxidizer count as one group.
An empty solid booster never counts, so a spent SRB, sepratron or escape tower doesn't scare anyone. The vessel is only
low on fuel when every group that counts is low.

Planes count differently. On a plane in an atmosphere a roll around the nose counts for 35% (`planeRollFactor`), and
only the strongest of spin, G, pressure, heat and plasma counts, like in a reentry. In steady flight the crew gets used
to pressure and plasma: their weight drops to 20% (`planeSteadyFactor`) over about 12 s (`planeSteadyTau`).

The parts combine as `1 - product(1 - weight * component)`. So one strong part is enough, and several medium ones add
up. The result is smoothed: it rises over about 3 s (`attackTau`, 0.35 s for sudden events), holds 1.5 s and then
slowly drops off (9 s). These are real seconds, also during physics warp.

What stress changes:

- **How often they talk**: from about once every 110 s at stress 0 to once a second at stress 1 (10.5 s at 0.5),
  with some randomness on top.
- **How the crew sounds**: calm, tense or panic lines. Under stress the crew gets a little louder (about 2 dB from
  calm to full stress) and rougher. Stress no longer raises the pitch by default (`crewStressSemitones = 0`).
  Tense and panic delivery instead speaks a little faster. Above personal
  stress 0.85 other lines can get cut off a bit. At most 2 crew voices overlap (`maxCrewVoices`).
- **Faces**: they follow the kerbal's own thresholds, the same that switch the voice. Below `tenseAt` the face is
  free, from there it gets more and more scared, clearly scared at `panicAt` and full fear at stress 1, also between
  lines. Below 0.2 stress, faces stay neutral or happy, with fear easing in above that point.
  A brave or badass kerbal has later thresholds, so it keeps a calm face longer.
- **Mission Control**: gets calmer and slower the more stressed the crew is, at a steady volume.
- **Every kerbal is different**: the name sets a fixed pitch, wobble and timbre, so Jeb always sounds like Jeb.
  Courage and stupidity change how strongly a kerbal reacts and when they move to tense or panic. Badass kerbals stay
  steadier. Kerbals that black out from G stay silent.
- **G strain**: high G makes the crew voices lower, muffled and shaky.

Beeps: slow telemetry pings in orbit and while coasting. Soft descent blips below 500 m while you come down
(`descentMaxH`), getting faster from one every 5 s to one every 1.5 s (`descentSlow`, `descentFast`). Landing and
splashdown tones exist but are off by default (`landingTones`).

Callouts: one kerbal says one word, preferably the first pilot on board. They use their own voice, and stress changes
the pitch and volume like any other line. Callouts happen:

- **on staging**, right from the launch, without waiting for the chatter to start. If there are no callout clips, or
  the radio is off, the stage tone plays instead. Every stage logs the callout, or why it was skipped.
- **on parachutes**. The first chute opening gets a callout. Full deployment gets another one only if it comes more
  than 3 s later (`chuteFullMinGap`). Chutes within 5 s of each other count as one (`chuteGroupCooldown`).
  Drogues are a group of their own, so the main chutes still get their callout right after them. `ChuteReader` reads the
  parachutes of KSP, RealChute and the RealChute inside FAR. The last two go through reflection and are not tested in the game yet.
- **at the docking distances** 30, 15 and 5 m (see Docking).

Staging and parachute callouts share a 1.5 s cooldown (`calloutCooldown`), so staging that opens the chutes gives one
word, not two.

Reentry blackout: strong plasma first gives static and chopped up talk. Then Mission Control loses you completely.
The crew keeps talking on the radio, and staging and other callouts still work, but Mission Control can't hear them
and never answers. Telemetry pings stop too. When the blackout ends (after at least 3 s), you hear a static burst and a
relieved crew. A probe has nobody on board to talk, so for probes the radio goes fully silent.

## Docking

When you come in to dock, the crew makes a short call and Mission Control answers. That happens when all of these hold
for 1 s (`dockApproachHold`):

- your target (or a docking port on it) is closer than 50 m (`dockApproachDist`),
- you are slower than 2 m/s relative to it (`dockApproachSpeed`),
- you are closing in at more than 0.05 m/s (`dockClosingRate`),
- the target was further than 50 m away earlier in this approach.

So you don't get a call when you load next to your target, switch between two parked ships, drift away after undocking
or just sit still close by. The call comes once per approach. It only comes back after you go beyond 100 m again
(`dockRearmDist`), or after a new target, a vessel switch, an undock or a dock.

Close in, within 30 m (`dockCloseDist`), the crew and Mission Control talk every 8 to 15 s (`dockCloseMin`,
`dockCloseMax`). The crew is calm, or tense when you close faster than 0.4 m/s (`dockTenseClosing`). Crossing 30, 15
and 5 m gives a short callout. This ends when you dock (with a relieved call) or back out beyond 40 m
(`dockCloseExit`).

A gentle docking doesn't stress anyone. While the docking ports are closer than 3 m (`dockGuardDist`) at low speed,
spin, G and small bumps are ignored, for at most 5 s per approach (`dockGuardMax`). After contact this lasts another
2 s (`dockQuietTime`). Parts breaking always count, and they end the guard right away.

## Planes

When you set a vessel's type to Plane, Lonapse treats it as a plane. The stock cockpits set that type by themselves. A
Ship or Probe also counts as a plane when it has wings and jets and lies on the ground, takes off along the ground, or
flies level for 10 s. Rovers, landers, stations and the other types never do.

A plane with wings or jets can lift off slowly or vertically with its nose level. Moving it straight up from the runway
also keeps it in plane mode. A nose-up launch from the pad still counts as a rocket launch, even for the Plane type. That ends when it flies level in the air
for 5 s with the engines off, with a jet running, or after it has been in space. So a rocket with a cockpit on top launches like any other rocket, and a shuttle is a plane on the way back.
One cockpit is enough for KSP to call the craft a Plane. When the root part is a capsule or a lander cabin the type says nothing, and then
only wings and jets count. That is also so when you set the type yourself, because Lonapse cannot see the difference.

- Stress works differently, see "How stress works".
- In the air the phase is `cruise` instead of ascent or descent, except for a fast climb to orbit, a real entry and the
  approach to land.
- The launch cap holds after every takeoff along the ground.
- Scenes with the topic `rocket` don't play in an atmosphere. They talk about the pad, the tower, a rocket or being in
  space.

The debug overlay shows `mode: plane`. The rules are in [PlaneWatch.cs](../src/Flight/PlaneWatch.cs).

## Cockpit warnings

[PlaneWarnings.cs](../src/Flight/PlaneWarnings.cs) decides what a plane says and has no KSP code, so the tests fly simulated
planes through it. [CockpitWarnings.cs](../src/Flight/CockpitWarnings.cs) reads the vessel and plays the sounds. The limits are
reasoned starting values.

| Warning, most urgent first | When |
|---|---|
| Pull up | Too low to stop the descent with 1.5 s to react and a pull of 1 G more than level flight, or a slope or wall less than 4 s ahead |
| Stall | Nose more than 27 degrees above the flight path (18 with FAR), sinking, and no extra G. The rattle starts at 20 (14 with FAR) |
| Terrain | A slope or wall 4 to 8 s ahead. Not below 150 m with the wheels down |
| Sinking | The same as pull up with more margin. With the wheels down both wait longer and need more than 10 m/s of sink |
| Wheels | All retractable wheels up, below 150 m and about to touch land. Three times at most |
| Bank angle | Below 300 m, more than 35 degrees near the ground up to 60 degrees from 150 m. Three times at most |
| Traffic | Another vessel passes within 150 m in the next 20 s. Once per encounter |
| Heights | Passed on the way down with the wheels down or fixed. One that falls under another warning or height waits 1 s, and a newer one replaces it. In meters or feet (`heightsInFeet`), with the same sounds |

- G limits use the local gravity, so a plane on Duna gets its pull up earlier than on Kerbin.
- The height comes from KSP's own ray to the ground, which also hits buildings and statics. It is measured from the wheels.
- Silent for 3 s after a load and 2 s after a takeoff or bounce, and always on the ground, on rails and in rockets.
- Landing on engines, on the tail or under a parachute gives no pull up, stall or sinking. Without air there is no
  stall, wheels, bank angle or traffic warning. Pull up, terrain and sinking stop there once the engines slow the fall.
- Stall and bank need a known nose. After a change of the control point the plane first has to fly along its nose for 2 s.

A more urgent warning cuts off a less urgent one. KSP's default volume sliders leave the sound at a quarter, so `Boost`
makes the warnings up to four times louder. The debug overlay shows the values, and every warning is logged with them.
`audio/build_warnings.sh` renders the sounds, which are committed in `Sounds/warnings` as `<name>_lo` and `<name>_en`.
Own sounds live in `GameData/LonapseCustom/Warnings` as `<name>.wav` or `.ogg`, outside the Lonapse folder so an update
does not delete them.

## After a crash or a death

[Aftermath.cs](../src/Director/Aftermath.cs) replaces the normal chatter with lines that fit. The lines are in `Phrases/Crew/events.tsv`.

- A wreck is at least 4 parts lost on or near the ground, or at least half of the craft in the air. It plays `crash` in place of
  `part_lost`, then `after_wreck` for 4 minutes, or 75 s when the craft still flies.
- A kerbal in another piece of the wreck talks over the radio with the one in the active piece (`after_split`).
- A dead kerbal plays `crew_lost`, then `after_loss` for up to `somberTime`. This outweighs the wreck.
- It works the same for rockets and planes. The `when` column picks lines for the ground and the pad, the air or space.
- No scene plays twice in one aftermath. Reports, power and signal calls, tower calls and the welcome home wait or are left out.
- Action groups and staging still get their lines, the player asked for those. 
- There is a maximum, also at a high radio amount: 6 exchanges about a wreck, 5 about a death, 4 for a probe and 3 about damage.
  When it gets worse they get 3 more. Crew chatter can resume when the last exchange finishes or three attempts find no
  suitable dialogue. A crew death skips the survival reaction. Rescue calls can resume once mourning ends.
- After a wreck the exchanges start about 8 s apart, and the last ones are 30 to 45 s apart. A death starts at 11 s. The gaps are
  divided by the square root of the radio amount, and are never under 6 s.
- A wreck on the ground stays a wreck after the aftermath, until it flies above 100 m again. Rows with `wreck=0` in `when` are left
  out for it and for its crew outside. Touchdown, welcome home and a new takeoff clearance are skipped.
- When the tower had the air at the crash it keeps it until the aftermath ends, also when the wreck no longer counts as a plane.
  `PlaneRadio.ForTower` then changes "Control," to "Tower," in the lines, so they need no second version.
- A probe is a wreck from 3 lost parts. It plays `probe_crash`, then `probe_wreck` for 2 minutes, or 75 s in the air or in space.
  It needs the link. A probe that is gone gets `vessel_lost`, and 6 times out of 10 a `probe_goodbye`.

## Plane radio

[PlaneRadio.cs](../src/Flight/PlaneRadio.cs) decides when a plane calls: takeoff, handoff, approach, final and go-around. It has no KSP code and
the tests fly it. [ChatterDirector.Planes.cs](../src/Director/ChatterDirector.Planes.cs) plays the exchange from
`Phrases/Crew/planes.tsv`. The tower has a radius of 16 km around the space center, up and sideways, and lets go at 18 km. Inside it
the tower plays `tower_*`, speaks every other line Mission Control would have (`RuntimeDelivery.TowerOnAir`), and small talk with
Mission Control and its reports stop. Leaving the radius plays `tower_handoff`, then the same
pilot calls Mission Control with the altitude (`plane_checkin`). The tower keeps the air until that call. Outside it is all Mission Control with
`plane_*`. `towerRadio` off gives everything to Mission Control.
On the way in it goes the other way around: `control_handoff`, then `tower_checkin`, and Mission Control keeps the air until that.
The approach and "runway in sight" calls wait for that first call (`CheckingIn`), unless the plane is already below 300 m.
A plane that flies toward the space center calls earlier: about 3 minutes out, so 25 to 50 km depending on its speed. If it turns
away for 4 km, the tower lets go again.

[AirFieldFinder.cs](../src/Flight/AirFieldFinder.cs) lists the airfields of the home world: the space center, KSP's launch sites with an airfield
and the open Kerbal Konstructs sites of the category Runway, read through reflection. [AirFields.cs](../src/Flight/AirFields.cs) picks the
closest one for a plane. A small field only counts below about 5 km, so a cruising plane is left alone, and another one has to be 3 km
closer before it takes over. Two radii that touch give a `tower_transfer`. All towers share one voice, with a small step in pitch.
Other planets have no towers. Tested with Kerbal Konstructs' source only, not with the mod in the game.

- A landing is wheels down, low and sinking. It does not look for a runway, so it also works at a base or on another planet.
- Near a tower a plane with its wheels up only asks to land when its descent ends below 500 m over the field. A shallow descent
  that passes high over it stays quiet.
- A go-around is a steady climb after the plane was below 100 m on an approach, or after the final call.
- A plane that asked to land and then flies on tells the tower (`tower_passing`). That is 5 km further away than its closest point,
  at least 8 km from the field and with the wheels not down, so a normal circuit does not trigger it.
- A touch and go is a touch followed by a climb, or a takeoff after a landing without a stop in between.
- After a landing the tower clears the plane again once it stood still on the runway for 20 s, once per landing. This also works
  after an EVA. A quickload forgets it.
- The landing is called when the wheels stayed down for 3 s without a break. Every bounce starts that again, and new chatter
  waits for it. KSP's own touchdown comes at the first touch, so planes do not use it for the radio.
- The runway is in sight between 8 and 3 km out, flying toward it on an approach. Lines about seeing the ground are for rockets.
- After a takeoff there are four exchanges in the climb, the tower and the crew in turn. Circling near the tower gives a rare one.
- A call waits up to 8 s for a free radio and is dropped after that.
- The tower is the voice of Mission Control at a lower pitch, with its own radio sound (`RadioVoice.Tower`) and no quindar
  tones. It needs one more Piper process.

### Outside the airfield

`AirFields.Outside` tells a landing on the airfield from one next to it. KSP names the structure a vessel stands on and leaves the name
empty on open ground, and a ray down tells whether that is the planet itself. A Kerbal Konstructs runway can be grass, so there
everything within 2.5 km counts as the airfield. The ray looks for KSP's own terrain. A mod that replaces the terrain colliders may
hide it, then the landing counts as normal. Not tried in the game.

### Probe planes

A probe has nobody who can call a tower. [ChatterDirector.ProbePlanes.cs](../src/Director/ChatterDirector.ProbePlanes.cs) uses the same
`PlaneRadio`, but Mission Control stays the one who talks and speaks for the tower. There are no handoffs and no final call.

### Landing rating and mayday

[PlaneMoments.cs](../src/Flight/PlaneMoments.cs) decides both, for a crew and for a probe. [ChatterDirector.Moments.cs](../src/Director/ChatterDirector.Moments.cs)
plays them.

- The rating uses the sink speed just before the wheels touched, the hardest touch when the plane bounced: below 1.5 m/s, 3.5 m/s,
  7 m/s and harder. It comes when the plane has slowed down. A wreck gets none.
- A mayday for an engine: a jet without fuel, a failed engine, or nothing left that can push. Not for a jet that only lacks air, a burnt out
  solid booster, above 15 km or for a plane that already glided. It can not tell a planned landing without fuel from an emergency.
- A mayday for damage: a part broke off and the vessel lost parts within a second of it. A wing, a control surface or an engine is
  enough, of other parts it takes three. A decoupler breaks nothing, so it should not count. That is not tried in the game.
- The mayday goes before the other calls of the plane and waits up to 25 s for a free radio. Once per flight.

### Crew callouts

[ReadoutRules.cs](../src/Flight/ReadoutRules.cs) has one reader for each part and no KSP code, so the tests can fly them. Each gets the state of the
ship every frame and answers with calls. [ChatterDirector.Readout.cs](../src/Director/ChatterDirector.Readout.cs) reads the ship, picks who says it and
plays it.

| Part | When | What |
|---|---|---|
| Landing | below 1500 m, falling, with an engine that has fuel, also when it is still off, and no open parachute. With the engine off and a packed parachute over a body with air it is a capsule and nothing is read. A plane only over a body without air, then the cockpit voice leaves the heights to the reader | height and speed, drift, legs, a slope of 12 degrees or more where it comes down (below 300 m), hover time, too fast, contact, engine stop |
| Docking | from 200 m to the target port | distance and closing speed, too fast, off to the side, crooked, drifting away |
| Burns | ten, five and two minutes before a burn, all of the last minute, and orbits without a node | the time to the burn and to the node, countdown, ignition, the node, speed to go, cut, a word when it is done or what is left when you stop early, the orbit after it |
| Entry | fast, inside the atmosphere | kilometers, G load, shield, steep, parachute |
| EVA | outside on the jetpack | distance to the ship, jetpack fuel, too fast, heights in a fall |
| Science | an experiment is stored or sent | one exchange for a whole batch, only when the experiment gets no science talk of its own |

- Two kerbals: one flies and one reads, over the radio with one open key (`QueueOpenMic`). Without a signal they use the intercom. One kerbal: Mission Control, or the kerbal alone without a signal or with
  `lightDelay` on and more than 1.5 s of delay. With `lightDelay` off Mission Control reads everywhere it has a signal. A probe: Mission
  Control, and the probe beeps. With the same long delay a probe gets one line before it starts and beeps alone after that.
- A number is rendered a little ahead and thrown away when it comes too late. Numbers have at least 2.5 s between them, so a fast descent
  skips some.
- Urgent calls go before numbers, and numbers go before talk. Small talk waits for all of them. The legs and the slope
  (`ReadRank.After`) wait at least 2 s after a number, and after 4 s without a gap they take the place of the next one. They never cut into one.
- A probe shows the step in its subtitle, `[beeps 500]`, in feet when that is on. With Mission Control reading, a step without a mood
  of its own only gets a beep when the next one is more than 4.5 s away. With a long light delay every step gets one.
- The height is measured from the lowest collider of the ship. The hover time assumes that all engines drink from the same tanks.
- It calls a hover when the ship stays within 3 to 5 m for 4 s, below 500 m. The height for that is added up from the vertical speed, so a
  slope under the ship does not count.
- After a slope warning a landing there anyway ends with `land_slope_done` in place of `land_done`. A ship that falls more than 40 degrees
  after the touch gets neither, and no celebrations.
- The opening comes once per descent, also when a time warp interrupts it. A ship that was read down to this body before opens with
  `land_again`, from 60 m.
- The countdown to a burn goes on after a time warp, and says how much is left when it jumped. Below 5 s between the start of the burn and
  the node only the burn is named.
- A count is one sound, but `CountSteps` gives every word its own subtitle in the same place. It follows the time in the clip, so it holds in
  a pause and stops when the count is cut off. `subtitleHold` only counts for the last word.
- The suicide burn flies the fall and the burn in steps, with gravity that grows on the way down. A test does that on 26 bodies, from
  Phobos to Earth. Drag is left out.
- `PathAhead` reads the height of the ground in 28 spots along the way of the ship, most of them around the place where it stops. The
  fall and the burn both have to stay above it, so a hill on the path makes "now" come earlier. Between two spots the ground counts as
  a straight line, so a narrow peak can be missed. It reads the terrain only, no buildings. A test flies 240 falls over hills, plateaus
  and valleys. The reading of the terrain itself is not tested in the game.
- The 1202 alarm is a joke, in one of ten landings.
- The lines are in `Crew/readout.tsv` and `Probe/readout.tsv`. A test counts them: 30 for every opening, ending and exchange.

### After the landing and the next takeoff

[GroundWatch.cs](../src/Flight/GroundWatch.cs) says when a ship has landed (it was above 200 m and stands still for 5 s) and when it left
(it stood there for 10 s, is 80 m up and its path goes higher than 2 km). Falling again makes it a hop, and a jump in height is a teleport. [ChatterDirector.Ground.cs](../src/Director/ChatterDirector.Ground.cs) plays `land_party`,
`land_home` and `land_leave`. Both also work with the numbers off.

- A first landing on a body gets three celebrations, or two with a radio amount under 0.75x. A later one gets one. A higher radio amount
  does not add any. They are at least 12 s apart, the last one starts within 48 s of the first, and a takeoff, a crash or a ship that falls
  over ends them. With two aboard every second one is for Mission Control.
- At home the lines are `land_home`, also in the water and under a parachute. There are two at most. After a trip to space they wait for
  the welcome home. Home is the home body of the game, so the lines never say Kerbin.
- A ship that bobs in the water is flying and splashed in turns for KSP. `WaterWatch` keeps it in the water until it is 25 m up or 10 s in
  the air, so a splashdown is said once. Lines about solid ground have `splashed=0`.
- After the first landing of a ship on another body Mission Control names it with `land_body`, before the celebrations and in place of
  the first one. That also goes for planes, rovers and a splashdown. It waits up to 10 minutes for a signal, and it is left out when a
  line of Mission Control after the touch had the name in it. A ship that fell over or crashed gets none.
- On the home world only a landing on the engines counts, a capsule under a parachute has `welcome_home`. `land_leave` never plays there.
  Planes in the air and rovers have neither.

### Pumping fuel

KSP has no event for a fuel transfer. [PumpWatch.cs](../src/Flight/PumpWatch.cs) compares the tanks twice a second: one goes up while another
goes down by at least as much. An engine, a drill or a launch pad that fills the ship never looks like that.
[ChatterDirector.Fuel.cs](../src/Director/ChatterDirector.Fuel.cs) plays `refuel_open`, `refuel_done` and `tanks_move`.

- Another ship begins at a docked port or a claw. Ports that were put together in the editor are one ship, and so is a docked stage that
  never came loose. Two modules of a station that docked to each other count as two ships.
- Filling one tank after another is one refueling. It ends after 12 s without any flow. After that nobody talks about it for 3 minutes.
- The talk waits 20 s for free air and is dropped near a burn, while the crew reads numbers, in a time warp and after a crash.
- A hose of a mod that doesn't dock the ships is not seen. Nothing happens for the fuel pack of a kerbal outside either.

### Talk about the flight

[FlightWatch.cs](../src/Flight/FlightWatch.cs) and [LateBurn.cs](../src/Flight/LateBurn.cs) have the rules and no KSP code.
[ChatterDirector.FlightTalk.cs](../src/Director/ChatterDirector.FlightTalk.cs) reads the ship and plays the lines. All limits are reasoned, they are not
tuned in the game.

| Event | When |
|---|---|
| `land_tipped` | more than 40 degrees away from how it touched down, within 300 s after the landing. One call and two more. Not a rover or a capsule that came down on a parachute |
| `fuel_short` | there is fuel, but not enough thrust or delta-v to stop (`FallWatch`). It works out the speed at the ground from the measured drag, so it knows before the ship is that fast. Not with a parachute, a later stage or a solid motor still to come. After it the talk of `fuel_out_fall` and `fuel_out_last`, only the lines without a `no_engine` check |
| `fuel_out`, `fuel_out_fall` | no engine in any stage has fuel, no orbit that holds, not on the ground. Once at once with the fuel light sound, then every 18 to 28 s, 12 s in the last minute, and rarer on a long fall. Never with a parachute on a body with air, and not for a plane in the air, that has its mayday. A ship without any engine gets the same on the way down (`no_engine=1` in its rows), when it would hit at more than 15 m/s and its RCS can not carry it |
| `engine_wait` | a stage was dropped, an engine with fuel is off for 4.5 s and the ship falls or the throttle is open. Three times at most |
| `low_climb`, `low_fall` | under 10 km above the ground and no orbit that holds, every 14 to 42 s, depending on the radio amount |
| `land_late_open`, `land_late_now`, `land_late_done` | a late landing burn, see below |

- While one of them has the flight there is no small talk, no reports and no pings (`FlightOnly`).
- Solid motors that add less than 150 m/s in total are separation motors or an escape tower. They do not count as an engine.
- Without fuel the Fuel part of the stress is at least 0.6 and grows to 1 in the last 300 s before the ground or the air. It lifts the launch cap.
- `SteadyPlane` lets a plane in cruise keep its small talk under 10 km. It flies at least 150 m up for 10 s, climbs or sinks less than 5 m/s or
  6% of its speed, banks less than 30 degrees, pulls 0.6 to 1.5 G, has thrust and more than 10% fuel, no warning and no approach. A bump of less
  than 4 s does not end it. A warning, a dive, an engine out or the approach does at once.
- A late burn is a plan when the engine is off, the throttle is closed, the engine points within 25 degrees of where the ship falls, the ground is solid, the engine can
  stop the ship and has to start within 25 s at 25 m/s or more. That has to hold for 3 s. Then comes the warning
  ("Suicide burn in twenty seconds."), which cuts into other talk, and `land_late_open` when there is 16 s or more. The count ("Suicide burn in. Five. Four ...") ends with
  "now" 0.7 s before the last safe moment, with a tenth to spare. With little time left it starts at four or three, and at last without the first words. Heights, the legs and
  action group lines wait or stay away, and it stops when the engine comes more than a second early. `land_late_now` follows when the
  engine is still off after it, or 1.8 s before the last safe moment when there was no count. `land_late_done` takes the place of `land_done` when the engine was lit in the last 5 s or after the call.
- A line about the time warp needs 25 real seconds of warp, and 90 s since the one before (`WarpTalk`).
- One kerbal aboard talks on an open radio microphone (`SoloOnAir`), also without a signal. The `_alone` rows keep the channel `intercom`,
  that only says that Mission Control has no line in them. With the radio off in the settings the cabin voice is used.
- With one kerbal there, in a ship or outside with no crew near, no wording says "we" (`LoneWords`). It looks at the English of each
  wording. Scenes with `crew=1`, an `_alone` trigger or a number reader for one are written for that and may say it.

### Slow frames

[FrameWatch.cs](../src/Core/FrameWatch.cs) logs `Slow frames:` at most every 15 s when a frame in flight took more than 50 ms. The line has the
time that Lonapse used in the worst one and whether the game collected garbage. The audio threads and Piper are not in that time.

### How scary the ground is

`StressModel.StopDanger` compares the height with what full thrust needs to stop the ship, plus one second. Below half of the height there
is no fear, at 95% it is complete. Without a lit engine, with too little thrust or too little fuel the old rule counts alone. Open
parachutes change nothing here. `DcMath.StressRate` lowers a radio amount above 1x to its square root when the stress rises to 0.6.

### Critical phases

`CriticalNow` in [ChatterDirector.Rocket.cs](../src/Director/ChatterDirector.Rocket.cs) is true for the takeoff roll and the first 12 s in the
air, a landing below 600 m with the wheels down, the roll after it, the first seconds of a launch and the last 15 s before a rocket
touches down. There is no small talk and there are no reports then. A chat that runs into it stops after its line. Radio calls,
callouts and warnings go on.

### The crew during a launch

[LaunchCalls.cs](../src/Flight/LaunchCalls.cs) decides the calls of a rocket from the pad: clear of the tower, Mach 1, past max Q and out of
the atmosphere. Before that comes the pad exchange, then `rocket_ready`, then `rocket_poll`. A countdown pauses it, and
a liftoff ends it. `launchCalls` off turns all of it off.

### The crew during a takeoff

[TakeoffCalls.cs](../src/Flight/TakeoffCalls.cs) decides the calls, [ChatterDirector.Takeoff.cs](../src/Director/ChatterDirector.Takeoff.cs) speaks them on
the intercom when a second eligible kerbal can call the speeds. Tourists do not count. A lone pilot reads them aloud
on an open microphone. Mission Control calls them for a probe with a working radio link and at most 1.5 s of light delay.

The checklist (`ReadList`) is there for everybody. Two kerbals read `crew_ready` in a plane and `rocket_ready` in a rocket. A kerbal alone
reads it and answers it on an open microphone (`crew_ready_alone`, `rocket_ready_alone`). Mission Control reads `probe_checklist` to a probe.
When the ship still stands there 60 to 100 s later they go over it again, with the rows that have `list_again=1`, three times at
most. There is no small talk while a checklist waits for free air. A takeoff roll or a liftoff ends it.

- KSP does not know the takeoff speeds of a plane. The first time V1 comes at 50 m/s and rotate when the nose comes up 2.5 degrees.
- After that the rotation speed is known per craft name, until KSP closes. Then V1 comes at 85% of it and rotate just before it.
- A nose that comes up early skips V1. A takeoff that is broken off resets everything. A touch and go has no calls.
- The calls are rendered at the start of the roll, so they play at once. V1 and rotate cut off other talk.
- `takeoffCalls` switches the speed calls off. Without a saved `launchCalls` that one follows `takeoffCalls`.

## Stations and bases

When you set a vessel's type to Station or Base (in the rename dialog, this works for ground bases too):

- The crew talks half as often (`stationRateFactor`).
- The crew is more relaxed: below high stress, a line is one band calmer 60% of the time (`stationCalmBias`).
- Mission Control checks in on its own every 120 s by default. The General tab's "Station and base check-ins" slider sets 15 to 180 s (`stationMcMin`, `stationMcMax`), and the crew answers.
- Telemetry pings come half as often (`stationPingFactor`).

The debug overlay shows when station mode is on.

## Crew intercom chats

With at least two kerbals awake on board, two of them sometimes chat over the cabin intercom: 2 to 4 lines back and
forth, without Mission Control. It sounds different from the radio on purpose. The radio has a narrow band of about
300 Hz to 4 kHz, plus cabin echo and some distortion under stress. The intercom has no quindar tones and no static. It
has a wide band of 100 Hz to 8 kHz and a small room reverb (`intercomRoomAtten`, `intercomReverbAtten`). A short push
to talk click plays at the start of every line and once at the end. If two kerbals sound too much alike (base pitches
closer than `intercomMinPitchGap`), the second voice is moved a bit so you can tell them apart.

- On a normal ship at low stress they chat about every 300 s (`intercomInterval`). On long quiet coasts it is twice
  as often (`intercomQuietBoost`), and on stations and bases 2.5x as often (`intercomStationBoost`).
- They talk more as stress rises, down to every 25 s at stress 0.6 (`intercomStressPeak`). On a ship that is 300 s at
  stress 0, about 87 s at 0.3 and 25 s at 0.6.
- The radio amount slider doesn't change the intercom. It has its own setting.
- Every kerbal speaks in their own stress band. So a brave kerbal can stay calm while a nervous one is already
  panicking.
- Above stress 0.7 (`intercomMaxStress`) no new chats start and the radio takes over. If stress goes above 0.78
  (`intercomAbortStress`) during a chat, or one of the two blacks out or leaves, the rest of the chat is dropped. Chats
  also pause during a reentry blackout.

## Tuning tips

Turn on the debug overlay first. It shows every stress part, the total stress, the plasma values, the blackout state,
each kerbal's own stress and band, the time to the next call and what is playing right now.

- Too chatty in quiet flight: raise `tQuiet` in TUNING, or lower the radio amount.
- Not panicky enough when spinning: lower `spinHi` (for example 1.8).
- Stays stressed too long after something happens: lower `decayTau` or `holdTime`.
- Blackout starts too early or never: watch `p`, `qv` and `shockTemp` in the overlay during a reentry and change
  `blackoutEnter` and `blackoutExit`.
- Landings feel too stressful: raise `groundVsLo` (the descent speed where it starts to count).
- Crackle on the voices: set `useDsp = False`.
- Docking call too early or too late: change `dockApproachDist` and `dockApproachSpeed`.
- Intercom chats too rare or too often: change `intercomInterval`, or turn them off in the window.
- Intercom reverb too strong or too weak: change `intercomRoomAtten` and `intercomReverbAtten` (higher is quieter).
- Crew radio voices too thin: lower `crewHp` or raise `crewLpCalm`.

## Tests

`tests/run.sh` compiles the logic that doesn't need the game and runs it with plain Mono. You don't need KSP or Unity
for it. It covers the stress model, the kerbal profiles, the settings and their migration, the fuel rules, docking,
warp, the intercom, the phrase table, probe mode, the subtitles and more.

`tests/ShipTests.cs` runs the code that reads a real ship (parachutes, stages, joints, nodes and docking ports) against a
small stand-in for KSP, RealChute and FAR. It also reads our own source, for example to check that everything that cuts off
talk looks for a mayday first. It can't show that KSP behaves like the stand-in, only a test flight
does that.

## What is untested

The offline tests pass and the plugin compiles against the KSP 1.12.5 DLLs. I play-test in game, but I haven't tried
these yet:

- RemoteTech.
- Rough driving with a rover, see [Rovers](#rovers).
- Debriefs with OPM, RSS or another planet pack.
- The crew that reads the numbers. Open questions are whether the numbers come in time on a slower computer, whether left, right, up
  and down fit while docking, and whether a number every 2.5 s is too busy.

If you try any of these, I would love to hear how it went!

### Toolbar icon

`GameData/Lonapse/Icons/button.png` is the transparent 38×38 stock launcher icon, loaded by
`SettingsWindow.GetIcon`. The editable source is `docs/images/lonapse-toolbar.svg`, adapted from the existing
orange antenna logo with a shorter mast and heavier arcs for small sizes. Regenerate it with ImageMagick:

```sh
magick -background none -density 768 docs/images/lonapse-toolbar.svg -resize 38x38 -strip PNG32:GameData/Lonapse/Icons/button.png
```

The PNG is committed, copied by `build.sh`, and checked in the release ZIP by `pack_zip.sh`.

### Unified dialogue tables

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
