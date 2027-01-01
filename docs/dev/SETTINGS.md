# Settings and tuning

What is in the settings file, and what to change when something feels off. Back to the [developer notes](../DEVELOPMENT.md).

## Settings

Click the antenna button on the toolbar at the Space Center, in flight or in map view. The tabs are at the left, and the options of a tab are
grouped in cards. The bar at the bottom explains the option under the mouse. A card with a `+` starts closed and holds
the fine tuning.

`LonapseAddon` shows the window in a flight and `SpaceCenterTalk` at the Space Center, both through
[ISettingsHost](../../src/UI/SettingsHost.cs). Without a flight the voice of one probe, the countdown button and the tests for lines and
faces are not there. Code that runs at the Space Center takes its settings from `SpaceCenterTalk.Live()`. A second copy would undo a
change when it saves.

- **General**: on or off, mute, English or loñapsE, who talks (radio, intercom, beeps, nearby kerbals), how much they
  talk, time warp, the launch countdown with its hotkey, which lines they pick, and a button that puts the fine tuning
  back to normal.
- **Sound**: the volumes, the radio (static, roger beep, master alarm, tones), the sounds in the cabin and on EVA, each
  with its switch and volume in one row.
- **Crew**: the topics, the callouts, what Mission Control reacts to and the lines for action groups.
- **Kerbals**: personality, screams, and the faces: mouths, expressions, eyelids, blinking, eyelashes, the head turn and
  the arms. The modifiers for the faces and for the pitch, speed and sound of the crew voices are here too.
- **Planes**: the V1 and rotate callouts, the airfield towers and the cockpit computer.
- **Probes**: probe mode, what a probe reacts to, sleepy on low power, chats with the crew and the voice of the probe.
- **Signal**: the signal mode, noise and dropouts on a weak signal, the light delay and the suit radio.
- **Subtitles**: on or off, speaker name, colour per speaker, a preview, position, size, background and time on screen.
- **Contracts**: your own lines for contracts.
- **Director**: the scenes of Director Mode with their editor, the buttons and the keys.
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
| `directorNext`, `directorPrevious`, `directorRepeat`, `directorPause`, `directorStop`, `directorAuto` | `LeftAlt+O`, the rest `None` | Keys of Director Mode, a KeyCode with an optional modifier before a `+`. The key of a line is in its scene |
| `directorGap` | `0.5` | Seconds of silence between the steps of autoplay |
| `directorSubtitles` | `False` | The subtitles of a scene stay on the screen with F2 |
| `directorScene` | empty | The folder of the scene that was open last |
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
| `spinTalk` | `True` | Talk about a spin that makes gravity, for crews and probes ("Centrifuges" in the window) |
| `roverTalk` | `True` | The crew talks about driving a rover ("Driving a rover" in the window) |
| `probeRover` | `True` | Probe mode: the same moments for a probe rover. `roverMomentCooldown` (180 s) is the pause between two moments on the road, also for a crew |
| `probeTransmit` | `True` | Probe mode: data stream beeps while an antenna sends science (`dataBeepGap` 12 s, at most `dataBeepMax` 4 per send) |
| `planChatter` | `True` | Pre-planning exchange after a node change, warning before a burn |
| `fuelTalk` | `True` | Talk about fuel that goes to another docked ship or another tank |
| `groundTalk` | `True` | Mission Control names the body after a first landing, the celebrations and the talk when a ship leaves again |
| `signalMode` | `auto` | `auto` (CommNet, RemoteTech, distance to KSC), `off` (static ignores the signal), `fixed`. With CommNet off in the game (and no RemoteTech) the signal is full everywhere, like the game. The distance fallback only runs when CommNet is on but unreadable |
| `signalFixed` | `0.7` | Signal value for `fixed`, 0 to 1 |
| `signalOcclusion` | `True` | Distance fallback: no signal when Kerbin blocks the line to KSC |
| `subtitles` | `True` | Show a subtitle for each line ("Show subtitles" in the window) |
| `spanishSubtitles` | `False` | The subtitles are in Spanish instead of English ("In Spanish") |
| `countdownAutoStage` | `False` | Launch countdown: activate the next stage on the liftoff call |
| `rogerBeep` | `True` | Short beep when the crew lets go of the key |
| `lightDelay` | `False` | MC answers later far from Kerbin. `lightDelayMax` (1 to 30 s, default 10) is reached near the outer planets, Duna gets about 80% of it and the Mun under 10%. A faint hiss fills waits from 1.5 s, and from 3 s scenes with one round trip are preferred |
| `signalDropouts` | `True` | Weak signal: MC lines get short gaps and a bit of crunch |
| `TUNING { ... }` | | Every threshold, weight and time constant, see below |

The `TUNING` block holds all the numbers behind the behaviour. They are my own starting values from playing, not
measured ones. If something feels off, this is where you can change it. The tuning tips further down help with that.
Nearby suit-to-suit and ship-to-ship conversations use only the normal conversational pause, without the KSC light delay. Only Mission Control lines wait for the light delay. A crew or probe line that answers MC comes right away, because the ship hears MC the moment the call arrives.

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

## Hotkeys

Alt+Y mutes and unmutes and shows a short message on screen. Alt+C starts the launch countdown on the pad and stops it
while it runs. You can pick other keys in the window (Esc cancels, Del clears). Director Mode has its own keys in the Director tab. The hotkeys do nothing
while you are typing in a text field. Some Linux window managers grab Alt combinations. If a hotkey does nothing, set
`muteModifier = None` or pick another key.
