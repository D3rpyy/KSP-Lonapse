# Changelog

## 1.5.1

### Added

- **Centrifuges.** Crews and probes react when part of a ship, or the whole ship, spins to create gravity.

  - Supports player-built rings, ships that spin as a whole, and Station Parts Expansion Redux centrifuges.
  - Dialogue for spin-up, steady rotation, and spin-down, with occasional small talk in between.

- **Helicopters.** Crews recognize helicopters as their own kind of craft, with every vessel type except Station and Base.

  - Tower communication, including departures from launch pads and rooftops near an airfield.
  - Dedicated dialogue for checklists, takeoff, hovering, and landing, without mentions of wings, runways, or V1.
  - Crews react to rotor failure and uncontrolled spins in flight, and are told to land after losing rotor blades (Breaking Ground blades only).
  - Probe helicopters get matching dialogue with Mission Control.

- **Science on EVA.** Kerbals talk about experiments they run or restore by hand.

  - Dialogue for running a ship's experiments from outside, and for scientists restoring used Mystery Goo or Materials Bay experiments.
  - Dialogue for the EVA Experiments Kit, including golf, frozen bananas, and spinning parts.

### Changed

- Debriefs at the Space Center start 3 seconds later, so the scene can finish loading.

- Crews only panic about overheating when a part is close to failure, not over stable engines and reactors or functioning heat shields.

- Crews and probes respond quickly to an uncontrolled spin, while routine tower calls and cabin talk wait.

- Crews and probes can mention an ongoing danger, such as a spin, again after 10 seconds instead of 45. Max Q, heat, G-force, and plasma keep the longer wait.

- Kerbals look sad for about three minutes after losing a crew member, instead of seven or more.

- Less talk about the suit on EVA, with new small talk about the surroundings, home, and life at Mission Control, including lines for orbit, water, low gravity, and other worlds.

- Maintenance dialogue on EVA starts after some time beside the ship, with a few minutes between lines.

### Fixed

- Arms clipping through helmets during EVA scream animations.
- Repeated radio checks after a crash. Mission Control, Tower, and probe dialogue now include at most one.
- Sad Kerbals looking angry when facing the sun.
- Gap between eyelids and eyelashes on female Kerbals with half-closed eyes.
- Constant fear reactions on rockets with vessel type Rover.
- Missing landing callouts, fuel warnings, and landing dialogue on landers and rockets with vessel type Rover.
- Constant fear and false hard landing reactions in helicopters using Breaking Ground, Firespitter, or Airplane Plus rotors.
- False stall warnings and stick shaker in helicopters, including craft with modded rotors.
- Planes using Breaking Ground propellers or Firespitter engines were treated as having no thrust.
- Rotating parts, such as heavy gravity rings, no longer trigger spin reactions for the whole ship.
- Steady centrifuge rotation no longer scares crews.

## 1.5.0

### New

- **Spanish subtitles.** You can now read the Spanish that loñapsE is made of instead of English. Switch it on in the Subtitles tab.

- **Dialogue for renaming**. Rename a vessel in flight and the crew, Mission Control or the probe reacts, with the old and the new name.

- **MechJeb support.** The crew, Mission Control and the probe know when a MechJeb autopilot flies. MechJeb beeps itself when it burns, stages, plans a maneuver, warps, steers or opens the gear, with its own voice and subtitle. Crew & probes react to what it is doing. Thanks to 10restart.

- **Crashes get noticed.** When an empty ship crashes close to kerbals on another world, they say something about it when you switch to them. They also know when it was their ride home.

### Changed

- The crew calms down more smoothly after danger. They go from scared to tense to calm, and don't stay scared long after it is over.

- Badass kerbals can't be scared anymore. They keep a calm voice and a cool face in every danger, joke about it afterwards, and have more than 800 lines and conversations of their own, mostly jokes.

- A kerbal alone without a signal now also says something after a close call, a crash or a loss.

- Kerbals inside a ship have a crooked smile less often.

- Long spins are scarier. After 10 seconds of spinning everybody aboard but the badasses screams together with a long scream, until they calm down. 

- The Radio amount slider now also changes how often a kerbal can say a panicked line.

- The cooldown where the crew talks about pumping fuel went down to 90s from 180s.

- The RC guidance units (snob category) are no longer treated like royalty. They are now strict little flight directors who want a go or no-go for everything.

- Rocket launches no longer talk about a tower, now that planes have a real one.

- The tower no longer claims things it can't know, like clear airspace, calm wind or a ready ground crew.

### Fixed

- Nervous kerbals no longer look worried about a maneuver node that is already burned or deleted.
- The tower no longer clears you for takeoff because you stand still on the runway or taxi away after a landing.
- Some subtitles had "HECS", "MPO" or another stock name of a probe hardcoded. 
- The heads of the crew twitched in the portraits on KSP Retooled, mostly when their expression changed.
- A ship without fuel on its way out of the Mun didn't count as stranded when there was a bit of RCS fuel left. Lonapse now works out if that is enough to get home, and if the path already leads there. This also works at other (modded) planets
- A worried kerbal looked happy during a calm line and worried again right after it. They now stay worried, and a few good lines take the worry away.
- A happy kerbal said something sad and grinned again a few seconds later. The good mood now waits a while.
- When a probe came to rescue a crew, only the probe heard about it. The crew now gets a call from Mission Control too when you switch to them.
- A stranded crew could look very happy after loading a save or going on EVA. They stay worried now until help is there.
- Kerbals outside their own ship thought it was a new shelter after loading a save.
- On EVA, a kerbal in another ship could call out the distance to an empty ship. Now only somebody aboard that ship does it, or else Mission Control.
- Women could still sound very low with more than one of them aboard, mostly on the intercom.
- The head of a kerbal could stay stuck in one position for as long as a mood lasted. They now look around a bit.
- Nervous kerbals could sound scared in a normal flight, for example after a few stages in a row.
- A line could still sound scared when the danger was already over.

## 1.4.0

### New

- **Director Mode.** Write a custom dialogue scene and play it line by line, with buttons, hotkeys or autoplay. You can pick who talks, the emotion on the face, the voice and when a line starts. You can save the subtitles as an `.srt` for your video editor.
- **Three new voices, made for loñapsE.** Noiro for the men, Seratna for the women and Lortnoc for Mission Control and the tower. These new models are trained on loñapsE itself natively, so it sounds more natural. English mode keeps its own voices.
- **Voices with a mood.** The crew now really sounds calm, tense, scared or sad, instead of the same voice at another speed, because of the new voice models.
- **Debriefs for tourists.** Tourists now have their own talk with Mission Control after a flight.
- **More tourist reactions to the flight.** They now have something to say about the liftoff, space, an orbit, another world, docking, a lost part and the landing.
- **Spatial sound in IVA.** In IVA you can now hear the crew from where they sit. A voice moves when you turn your head, and gets softer and duller further away in a big ship or station. Works with FreeIVA too.

### Changed

- There are many more debrief scenes for the crew and the probes, so you hear the same one less often.
- Telemetry pings no longer take the place of a talk. In calm flight almost a third of the radio turns of the crew was only a ping, so they talk more often now.
- Jokes get less priority when something dangerous is happening
- A kerbal who panics keeps sounding scared until it is over.
- Different expressions. Every emotion now has four to six mouths with slightly other eyes, so a crew with the same mood looks less alike.
- The crew voice modifier moved from the Sound tab to the modifiers in the Kerbals tab. The tabs of the settings window now also say what is in them when you point at them.

### Fixed

- Tourists got questions for the crew in a debrief, like how the docking went. Their answers could also be missing when their contract was done.
- Small talk could claim things that were not true.
- Mission Control told a probe to line up and slow down after it had already docked. Those lines now come during the approach.
- Mission Control could ask for a deorbit maneuver in any orbit, also with another burn planned.
- Male kerbals inside a ship kept bobbing their heads while they were in a mood, and rocked them from side to side when scared.
- A happy kerbal sometimes had a creepy smile, with only a flat row of teeth and wide open eyes.
- Kerbals on EVA squinted at the sun with a ship, a building or a hill in front of it, and at every sunrise in orbit, also when they looked away.

## 1.3.1

### Changed

- When you reset an experiment, the crew now says that they reset it.
- The radius of the tower handoff is now wider on a bigger home planet. It is about 26 km with JNSQ and 52 km with RSS, the stock 16 km stays.

### Fixed

- The crew talked about the result of a Mystery Goo or materials experiment that you had just reset.
- The mouths of talking kerbals moved much too fast in the crew portraits on KSP Retooled.
- The countdown and mute keys did nothing while any single control was locked, for example when stages were locked.
- The crew of a plane or shuttle could scream about an impact right after you boarded or switched to it, also in orbit. Probes did the same.
- The crew and the probe talked over each other in the room of Probe Control Room. You now only hear the radio there, not the cabin.
- The pilot sometimes called an ignition when a stage was dropped.
- Eyelids got the colour of the hair with some faces of TextureReplacer.
- Flag lines could play without a flag being planted or not on EVA at all.

## 1.3.0

Kerbals finally now have eyelids! Lonapse uses this to convey more emotion to the Kerbals animations when delivering lines. Lonapse now also talks at the Space Center and in your rovers. Your settings stay as they are when you update.

### New

- **Debriefs at the Space Center.** Recover a flight and the crew talks with Mission Control about how it went. They pick what was special about it, like a first landing, a new record, the parts you lost or the contract you flew for. Lonapse compares it with the earlier flights in your save, and in an older save it starts from what KSP remembers. Probes get their own debriefs.

- **Contract results at the Space Center.** Mission Control also tells you about a contract that finishes or fails outside a flight, like when you recover a ship. Your own contract lines work there too.

- **Crewed rovers.** The crew talks about the drive, with bumps, jumps, slopes, broken wheels, rollovers and the distance on the counter.

- **Eyelids and eyelashes.** Kerbals blink, squint into the sun and at high G, open their eyes wide when they get scared and shut them when they pass out or are about to crash. The kerbals in the main menu blink too. You can switch off the eyelids, the blinking and the eyelashes separately.

- **Emotions and moods.** Every line has an emotion that shows in the eyes and the mouth, and the others react to it. What happens in a flight also leaves a mood for a while. Crew can get bored on a long coast, focus up on a landing and mourn a lost kerbal by looking very sad. Every kerbal shows it in their own way based on their stats from the Astronaut Complex. Probes pick beeps that fit their mood. There are 10 emotions in total.

- **Safe havens** A crew that lost its ship on another world looks for another ship that can fly or a base within 10 km. This must have electricity and enough available seats for the Kerbal to join. If there is no base/ship or it has no electricity, the Kerbals wil look worried or sad and ask about a rescue.

- **Greetings from your own stations and bases.** Arrive at a world where you already have a crew or a probe and Mission Control passes on their greeting. There are 120 scenes for crews and probes. Thanks to 10restart (#30).

- **Settings at the Space Center.** The antenna button also works there, so you don't need a flight to change something.

### Changed

- The settings window has a new look with the tabs at the left, clearer names and an explanation of the option under your mouse.
- The launch calls of a rocket and the V1 and rotate calls of a plane now have their own switch.
- Kerbals in command seats talk over their suit radio instead of a cabin intercom.
- The Debug tab can switch off the Lonapse lines in `KSP.log`. Warnings and errors still show.

### Fixed

- A ship that bobs in the water could get the splashdown lines more than once.
- The crew talked about the heat at the top of the atmosphere, long before the ship got hot.
- A kerbal who got in or out of a command seat could trigger the docking and undocking lines.
- A rocket with a capsule and a plane cockpit could be treated as a plane, with the tower on the radio.
- Launch clamps that disappeared from a ship counted as lost parts.
- Every new probe called its landing the first one on that world, also when you had been there many times.
- A kerbal on their own could still talk about "we" in some lines.
- Subtitles at a custom position still moved out of the way of the flight UI.
- The crew and Mission Control now also celebrate a landing or splashdown at home. Probes do too.

### For modders

- Tables can have an optional `emotion` column at the end to choose the face of a line. Without it Lonapse picks one. See `docs/API.md`.
- There are new events for rovers, stranded crews and rescues. They are listed in `docs/API.md`.

## 1.2.2

This patch fixes long silences after crashes and crew losses, gives kerbals more to say on EVA and adds more ways to celebrate a successful landing.

### New

- **More EVA chatter.** Mission Control check-ins, situational reports, suit radio conversations and EVA departures now have 120 scenes each.
- **First spacewalks.** The crew and Mission Control celebrate the program's first orbital EVA together. Later, a kerbal on their own first spacewalk can still be amazed by the view. Lonapse tracks both milestones per save, starting with the first orbital EVA it sees after the update.
- **Landing celebrations.** Added 60 additional scenes.
- **Back to normal chatter.** Added 24 exchanges after a crash and 36 ways to wind down rescue talk, including lines for a kerbal waiting alone.

### Changed

- Helmet breathing goes quiet while your kerbal speaks and fades back in after the line.
- EVA voices have a narrower frequency range, faster compression and a little distortion on loud syllables to make the helmet microphone easier to distinguish from the ship radio.
- Kerbals only comment on close-up details when they are within 2 metres of a solid part of the ship.
- Kerbals can treat surface outings and repeat spacewalks around it as routine after a while.
- After a crash, the crew can express relief once safely on the ground or in the water. They skip that reaction if someone died.
- Stranded crews can take some comfort in having landed while they wait for rescue. Mission Control skips the usual landing celebrations during a rescue.

### Fixed

- Loud syllables on the ship radio and at Mission Control could sound clipped. The compressor now catches sudden peaks earlier.
- Radio and intercom chatter could go silent for minutes after a rocket or spaceplane crash. Normal chatter and rescue calls can now resume once the last damage, wreck or crew loss exchange finishes, or after three attempts find no suitable dialogue. The mourning timer sets an upper limit.
- Kerbals who run out of fuel on a long fall through space away from home can call for rescue before the final descent. On the surface, weak RCS thrusters no longer count as a way home. A rescue call that fails to queue gets another chance.
- Losing a part no longer cuts off a scream while the crew is still falling or the wreck is sliding at speed. A fast runway crash can also trigger a sustained scream.
- Kerbals now yelp instead of reading "Aaaah!" aloud when they run out of fuel.
- High stress could cut the ends off radio lines. Spoken callouts now get time to finish, and short gasps and yelps no longer interrupt the same kerbal mid-sentence.

### For modders

- Use `eva_first` for a kerbal's first orbital EVA and `eva_program_first` for the program's first. Both apply during the first 90 seconds outside. Use `eva_wonder` for reactions to unfamiliar surroundings away from home or during that first spacewalk opening.

## 1.2.1

This patch focuses on mostly bugs and adds 89 scenes and gives more of the existing dialogue a chance to play. There is also now more interaction from MC after a crash.

### New

- **Global contract lines.** At the top of the Contracts tab, write one line for completed contracts and one for failed contracts. Mission Control can use them for every contract.
- **89 new scenes.** There are 39 for crashes and crew losses, 28 for kerbals on EVA or in nearby vessels, 18 for stations and bases and 4 for docking. Park two ships next to each other and the crews might chat about who picked the parking spot.
- **Subtitles avoid stock flight UI setting.** On by default under Subtitles. The subtitles move down when you close the navball and back up when you open it. On custom it won't move from the position you set it.

### Changed

- Landing calls now include the height unit, like "500 meters. Down 20." The second number is vertical speed in meters per second, or feet per second with heights set to feet.
- Crew chats, reports and replies now remember their turns between game sessions, including lines from mods. Lonapse picks unused conversations that fit the flight first, then draws from the ones you heard longest ago. If only one fits, it can still play.
- An engineer who can speak reads the flight numbers whenever one is aboard, including takeoff speeds and maneuver countdowns. The crew also varies the wording of contact and ignition calls more often.
- Control can now follow up on a survivor's reply or refer back to a mayday that Control or the tower answered shortly before the crash.
- When the last kerbal dies, Mission Control calls for a response, waits a few seconds and then confirms whether one kerbal or several were lost.
- Stations and bases can talk to nearby kerbals between check-ins. Brave, nervous and veteran kerbals and tourists have their own replies to Control.

### Fixed

- A suicide burn countdown or a busy radio could leave the crew quiet until the next height call. Once there is room, the reader gives a fresh height and descent rate.
- Descent rates above 20 were rounded to the nearest five and never went above 100. The reader now gives whole numbers at high speeds and tenths below 3.
- Cutting thrust during "Three, two, one, cut" now stops the countdown. If you stop the burn early, the reader calls out how much delta-v is left. A quick throttle correction gets no warning.
- After an air launch in RP-1 or a move through the air by another mod, Lonapse could mistake the drop height for the height of the plane on its wheels. That could throw off tower calls and landing heights and make "Pull up!" play all the way down.
- A plane taking off slowly or vertically with its nose level could be mistaken for a rocket.
- The crew could scream even when the plane was already pulling out of a dive in time.
- The tower could take over a probe's lines. A handoff could also give a queued line the wrong radio effects.
- Radio static still played with Master volume at zero. It now follows the Master volume, the channel volume and the game volume.
- Routine station calls and docking celebrations could get in the way after a crash.
- Mission Control could tell a lone survivor to bring the others home or call a base a station.
- Kerbals in separate pieces of a wreck could describe a hatch, a seat or a view of the other piece that didn't fit what happened.
- Some landing calls mentioned landing legs on craft without them.
- A lone pilot  now also calls out the speeds, V1 and rotate over the radio. Mission Control makes the calls for a probe when the link is good and the light delay is short.

### For modders

- Use `is_station` and `is_base` to check the active vessel. For nearby radio chats, `pair_station` and `pair_base` check the other vessel, `pair_target` checks whether the first vessel targets it, and `pair_parked` checks whether both vessels are at rest on land or water.
- Keep dialogue IDs stable between updates so existing lines keep their place in the rotation. See `docs/API.md` for details.

## 1.2.0

Many new features, changes and fixes with this update! The spaceplane experience of Lonapse has been overhauled with new chatter and a new Tower controller, your crew calls out many different numbers during critical phases of flight, and when it goes wrong they now really scream! Probes get their own version of nearly all of this.

### New

- **Planes.** Lonapse now knows when you fly a plane. The crew stays calm in normal flight and hard turns, and has its own talk for the takeoff, the climb, the cruise and the landing. Most planes are recognised by themselves (crafts with cockpits/wings/jet engines), or set the vessel type to Plane.
- **Real screams.** The crew screams, gasps and whimpers with recorded voices using free samples, with scared faces and waving arms for animation. When a crash is certain they all scream until the end, while Mission Control keeps calling them.
- **Cockpit warnings.** Planes warn you with their own voice, like "pull up", "stall", "terrain" and "bank angle", and read out the height on landing. You can replace every sound with your own.
- **Airfield towers.** The space center, the other airfields on Kerbin and Kerbal Konstructs runways on the home world have a tower that clears you for takeoff and landing. Mission Control takes over when you fly away. I haven't tested it with Kerbal Konstructs installed yet.
- **Landing ratings and maydays.** The crew rates every plane landing, from barely noticing it to losing a tooth. When an engine quits or a wing breaks off in the air, the pilot calls a mayday.
- **Launch checklists.** Planes and rockets have a chance to go through a short checklist before they leave. Rockets also get a go or no go round, and calls for Mach 1, max Q and space.
- **The crew calls out more things.** One kerbal flies and the other reads the height and speed out loud, like on Apollo. They do it for landings, suicide burns, docking, maneuvers, reentry and EVA. Mission Control reads for a kerbal who flies alone, and for probes.
- **Trouble in flight.** The crew notices when the fuel is gone or not enough to stop, when nobody lit the next engine, when the lander tips over and when there is no way home.
- **After a crash.** The survivors and Mission Control talk about the wreck or the kerbals they lost, instead of going on with their jokes. After a while it will return to regular chatter though.
- **Celebrations.** The crew celebrates a good landing on another planet or moon, and says goodbye when you leave again.
- **Fuel transfers.** The crew talks about it when you pump fuel to another ship or between your own tanks.

### Changed

- With two or more kerbals aboard, the crew reads the docking distance and announces burns. Mission Control used to do that.
- A kerbal who flies alone says everything over the radio instead of the intercom.
- There is less small talk when it matters. The crew skips it during a takeoff or landing, around a maneuver burn and below 10 km, except in a plane that cruises.
- The crew of a rocket stays calm on the way down as long as the engines can still stop it.
- With a high radio amount, a scared crew no longer talks nonstop.
- The crew waits about 25 seconds before talking about time warp, and does it less often.
- Action group voicelines play right away. Other talk makes room for them.
- The women sound one semitone lower, and the lowest male voices can go lower.

### Fixed

- The crew could panic right after a runway takeoff, and the liftoff lines never played there.
- Rockets on KSP Retooled could miss the liftoff lines.
- A jet that ran out of air high up was called an engine failure.
- Kerbals in external command seats didn't move their mouths and faces. Thanks to R-T-B (#23).
- About three in ten women had exactly the same pitch, and women sounded deeper on the intercom than on the radio.
- Parachutes of RealChute, also the version inside FAR, got no callouts.
- The main parachutes got no callout when they opened right after the drogues.
- The docking speed read too low, most of all at a high frame rate.
- Over the sea the height was counted to the bottom instead of the water.
- "Fuel is fine" could play with an empty stage, and the low fuel call could stay away when small separation motors were still aboard.
- The pilot could brag about a maneuver that never happened.
- A maneuver node you flew past could hide the next one, and probes were told that their node was gone.
- Deleting one of several nodes started a talk about a new plan.
- The crew could say that the power was back when nobody had said it was low.
- A kerbal on EVA who stood on top of a ship got lines about being on the ground.
- Picking a new countdown key also pressed that key in the game, so space staged the ship.
- A small game stutter could happen right before a conversation.
- Brought indexing lines through the script down to 1ms from 30ms.

### For modders

- There are 283 flight triggers now, up from 46. The new ones cover planes, towers, checklists, crew callouts, trouble in flight, crashes, screams and fuel transfers. Probes have their own version of many of them. No trigger was removed. See `docs/API.md`.
- New phase `cruise` for a plane in the air. It is part of the `idle` group, so your `idle` lines can play there too.
- Many new `when` conditions, like `plane`, `has_air`, `has_chute`, `no_engine`, `engine_on`, `slope`, `wreck`, `screamed` and `home_tower`. Use `wreck=0` for a line that praises a landing.
- The slots `{height_m}` and `{vspeed_ms}` now work in every line, not only in the landing report. `{vspeed_ms}` only has a value while the ship comes down.
- `eva_grounded=1` no longer holds for a kerbal who stands on top of a ship.
- `fuel` is 0 as soon as the burning stage is empty, also with fuel in a later stage.
- Your own cockpit warnings go in `GameData/LonapseCustom/Warnings` as `<name>.wav` or `.ogg`. An update of Lonapse doesn't delete them.

## 1.1.0

Your kerbals can now speak English! Install the new [Lonapse - English Voices](https://github.com/D3rpyy/KSP-Lonapse-EnglishVoices) pack and the crew and Mission Control say their lines in English, countdown included. The voices also got some work in both languages to make them sound a bit livelier. Additionally, you can now enter your own custom lines for any contract!

### New

- **English mode.** With [Lonapse - English Voices](https://github.com/D3rpyy/KSP-Lonapse-EnglishVoices) installed, the kerbals and Mission Control say the subtitle text with English voices, still pitched up like kerbals, and the launch countdown counts in English. Lonapse switches it on by itself the first time it finds the pack. After that "Speak English instead of loñapsE" in the General tab switches between the two, and your choice sticks. Only one language is loaded at a time, so switching takes a few seconds, and the game audio can crackle briefly while the voices load. Vessel and part names in Russian or Chinese are spelled out so the English voices can say them.
- **Lines for contracts.** When you accept a contract, Lonapse asks what Mission Control should say when it's finished or fails. Type `<funds>`, `<science>` or `<rep>` in a line and Mission Control says what the contract pays, or in a failure line what it costs. The window lists every value you can use, and Save tells you when a line would never play. The crew answers those lines like the usual contract lines, and has 14 new answers for finished and failed contracts. Change your lines later in the new Contracts tab during a flight, try them with Test, or turn the question off there. Contract packs, Contract Configurator ones included, can ship lines per contract type with a short `LONAPSE_CONTRACT_LINE` node. Both only need English, Lonapse makes the loñapsE.
- **Kerbal Changelog support.** With the Kerbal Changelog mod installed, you can read what changed in Lonapse in game. Thanks to 10restart (#15).

### Changed

- Tense lines sound livelier, the intonation varies more. This goes for loñapsE and English.
- The English switch is the first setting under Chatter, and the time warp sliders now sit under the intercom gap slider.
- The English voices are a separate download of about 128 MB. They have their own folder, so replacing `GameData/Lonapse` on an update keeps them.
- The men sound about two semitones higher, in loñapsE and English, at the same speed. The lowest voices are shifted up to sound more like a Kerbal for low-pitch Kerbals.
- The download is smaller, about 83 MB instead of 100 MB. Windows and Linux now share one copy of the espeak-ng data, and it only holds Spanish and English.

### Fixed

- The radio squelch, the quindar tone and the intercom click no longer play a moment before the voice. They now wait until the line is ready.
- The game audio could crackle while the voices loaded and right after a line. The voices now load one at a time, Piper leaves a quarter of the CPU cores to the game, and switching the language no longer holds up the game while the old voices stop.
- Switching to a vessel that already stands on the ground no longer plays the touchdown lines.
- KSP.log now lists the Lonapse DLL with its version instead of v0.0.0.0.

### For modders

- Lines added through the API work in English mode as they are. The english text you already give is what gets spoken.
- Contract packs can give each contract type its own lines with a `LONAPSE_CONTRACT_LINE` node (`contract`, `on = completed` or `failed`, `english`, optional `spanish`). See `docs/api/example_contract_lines.cfg`. A line with an unknown value is left out with an error in KSP.log.
- A `contract` registration in a table also takes the contract type name of a Contract Configurator contract. Before, every Contract Configurator contract had the same class name, `ConfiguredContract`, so they could not be told apart.
- `audio/build_countdown_en.py` renders the English countdown, and the release workflow checks that the Kerbal Changelog file matches CHANGELOG.md.

## 1.0.1

A small update that focuses on fixing bugs where the crew were announcing landings that never happened and stops clicks from falling through the Lonapse windows. It also aims to fix "generic" body callouts when around a modded planet. And orbiting Earth in RSS should say Earth and not Kerbin anymore.

### Changed

- **Lines that fit the world.** Some recovery and space center lines now only play at your home world. Some cloud, max Q and air pressure lines need a body with an atmosphere, so they can still play at places like Eve, Duna and Laythe. Thanks to 10restart.

### Fixed

- Clicks on a Lonapse window no longer reach the game's UI under it, like part menus, staging, the navball, the toolbar and the editor tabs. Thanks to Clayell.
- Lines about a modded planet say its real name instead of "Generic". A probe's first orbit and landing also count per modded planet now, instead of once for all of them.
- With a modded home world, lines about home name that world instead of Kerbin, and lines for at home play there too. Jokes about the Mun and Moho only play when home is Kerbin.
- Biome names read better in English subtitles. Lines like "a walk in South Pole" are reworded so they fit any biome name.
- Staging off a descent stage that stays on the ground no longer counts as a touchdown. Thanks to 10restart.

### For modders

- New `when` condition `air`. It holds when the vessel's body has an atmosphere.
- `kerbin` and `away` now follow the home world, also a modded one. New condition `stock` holds when home is Kerbin, and the new slot `{home}` gives the name of the home world.
- The repo now has a `Lonapse.csproj` and `Lonapse.sln`, so you can build from Visual Studio or Rider. `build.sh` still works and now references `UnityEngine.UIModule`. It picks the KSP 1.12 DLLs when a newer game sits next to them, or the folder in `KSP_MANAGED`.

## 1.0.0

Lonapse hits 1.0! Your kerbals now talk through the big moments of a flight, from the pad all the way back home. You can also give your own craft custom voicelines for action groups, right in the VAB or SPH, and your probes can beep for them too. Probes got a lot more personality, with more science talk, relief after a scare and nervous beeps in a reentry blackout. There's a ton of new dialogue on top, and the faces and the audio got a good round of fixes.

### New

- **Mission moments.** Mission Control and the crew now talk on the launch pad, right after liftoff, when you reach a stable orbit, when the last stage runs low on fuel, when the entry heat starts to build and when you're back home after a trip to space. Each one has plenty of versions, so you won't hear the same exchange every flight.

- **Probe crash.** When your probe crashes, Mission Control notices.

- **Action group voicelines.** Click the antenna button on the toolbar in the VAB or SPH to give a craft its own lines for Abort, Gear, Lights, Brakes, RCS, SAS and Custom 1 to 10. Per line you pick who says it and if it goes over the radio or the intercom. Mission Control can reply too. Type your lines in English and Lonapse turns them into rough Spanish for the voice. The lines are saved in the craft. A craft you never set up uses the built-in lines for Abort, Gear and Lights.

- **Probes in a blackout.** A probe in a reentry blackout beeps to itself through the plasma, nervous or about the heat. When it comes out, Mission Control finds it again and it beeps back.

- **Probe relief.** When a probe calms down after a tense moment, Mission Control tells it things have settled down.

- **Welcome note.** The first time you visit the Space Center a short note shows where the settings live, how to mute, and where to look when something sounds off.

- **Lots more dialogue.**

  - 50 calm and tense chatter scenes for launch and the pad, and 50 more for reentry.
  - Science talk knows when it's the first result in a new situation.
  - Tense lines per cause of stress, and new relief lines when things calm down.
  - Mission Control has 12 new ways to open a relief call.
  - More biome replies, EVA, flag, docking and chatter lines.
  - Probes have more science talk. There are lines for the seismic scan, atmosphere analysis, infrared telescope and magnetometer, more lines for the stock experiments, and lines for orbit, landing, flight, water, big and small points, far from home and data kept aboard. Every stock core got one more.
  - A capsule with one kerbal gets lines that fit a solo pilot, so no more "we" with nobody else aboard.

### Changed

- **Faces show fear earlier.** Above the tense point the grin fades fast and fear builds up to the panic point. The stock grin no longer waters it down. A kerbal at 0.8 stress with panic at 0.69 now really looks scared.

- **Fewer audio cut-outs.** Every voice now loads at the Space Center and the panic voice shares the process of the tense voice. Before, a voice could load in the middle of a flight and stutter the audio.

- **Throttle callouts wait their turn.** "Full throttle" and "throttle cut" no longer cut into someone who is talking. When the radio is busy the callout is skipped.

- **Entry warnings come earlier.** The heat exchange starts when you hit the top of the atmosphere at entry speed, instead of when the plasma is already glowing.

- **Calmer reentries.** Spin, G-force, pressure, heat and plasma used to stack up during reentry. Now the strongest one counts, so a normal descent doesn't send the crew into a panic.

- **Blackout timing.** The crew says the radio is gone a few seconds into the static, after the current line ends. The blackout static has its own sound channel now.

- **Panic lines play in full.** A panicked line is no longer cut short by static.

- **Voice mixer.** The pitch ceiling can't go below 1.12 anymore, so it never squashes the normal spread of voices. More stress never makes a voice brighter. Bad numbers in settings.cfg fall back to the defaults. The hint under the slider explains how stress, gender, speed and the ceiling add up.

- **Light delay is off by default.** Long silences before Mission Control answered sounded like a bug to most players. You can switch it on in the Crew tab, with a new slider for the longest wait, up to 30 s. A faint hiss now fills the wait while the call travels, and far from Kerbin the talk keeps to shorter exchanges so you don't sit through a pile of delays. The update switches it off for everyone, so turn it back on if you liked it.

- **Telemetry pings are just sound effects now.** No radio clicks around them, and they no longer hold up the crew or Mission Control. A ping only waits while somebody is actually talking, so you hear them again during a busy launch.

- **Debug overlay.** It shows the tense point, the escalated voice panic and the face limit of every stressed kerbal.

### Fixed

- A probe stayed quiet about science during launch, ascent, reentry and descent. It now reacts to every experiment.
- Lines about one experiment, like the goo or the thermometer, never played for the stock probe cores. Now they mix with the core's own lines.
- Drogue chutes no longer get a "staging" callout. They have their own line now.
- Resetting Mystery Goo or a materials bay no longer starts a science line.
- The crew no longer says "again" about a report in a new situation.
- "Very pretty, very brown" isn't picked every single time anymore.
- The relief call "So good to hear you" no longer repeats over and over.
- One-kerbal capsules used to get only a few launch and heat lines.
- The blackout notice no longer shows up twice.
- A kerbal alone in a capsule no longer talks over themselves.
- Far from Kerbin, the crew used to wait out the light delay again before answering Mission Control. Now only the trip to KSC is delayed, so a reply to MC comes right away. Probes work the same way.

### For modders

- New triggers `orbit_reached`, `fuel_low`, `welcome_home`, `vessel_lost`, `chute_drogue`, `blackout_enter` and `probe_blackout`. There are 46 flight triggers now. See `docs/API.md`.
- New slots `{climb_ms}`, `{sci_new}` and `{sci_sit}`.
- With one kerbal aboard, scenes with plural crew wording are filtered out. `docs/API.md` lists the words it checks.
- Craft voicelines live in `ModuleLonapseVoicelines`, added to command parts by `Patches/Lonapse_Voicelines.cfg`. The word list for the Spanish lives in `Phrases/english_spanish.tsv`.
- `Phrases/action_groups.tsv` has a new `beep` column. A row with speaker `probe` is a built-in probe beep, with the mood in `beep` and the subtitle `[beeps ...]` in `english`. A group can have several, `default` and the reply columns work like for a voiceline, and a `custom` row is a preset.
- Probe science lines can use the new topics `probe.science_seismicscan`, `probe.science_atmosphereanalysis`, `probe.science_infraredtelescope` and `probe.science_magnetometer`.
- Probe report lines with a `core` now win over lines for any core half the time instead of always. Lines from a mod with a `core` still always win.

## 0.9.0

Most voicelines are now generated at runtime! This will open up possibilities for even more dynamic voicelines in the future! Also Russian and Chinese names are now supported! And for those of you that play IVA or in VR, Lonapse has RasterPropMonitor support too! You can find the page by pressing the "Sci/Comms" button! Additionally, the radio sound FX have been reworked to make it sound like the Kerbals are using a worse headset.

### New

- **More dialogue in every category.** Each Crew and Probe category now has at least 200 distinct authored sentence templates before phrase expansion. Shared Spanish and English fragments add more paired alternatives while keeping speech and subtitles together.

- **Probe beeps can be louder.** The "Beeps" slider is now called "Probe beeps". Its maximum gives twice the old maximum gain, with a soft limiter. It only changes probe answers, hails and beeps in a crewed cabin.

- **Russian and Chinese names keep the Kerbal accent.** Russian Cyrillic and Chinese names are respelled for the existing Spanish voices, instead of being read as individual letters.

- **Comms page on RasterPropMonitor screens.** With RasterPropMonitor installed, the stock MFD and the ASET ALCOR MFDs get a Comms page with the subtitles of the last lines. ENTER starts or stops the countdown, UP and DOWN scroll the log. Roger beeps and SOI changes show as short notes.

- **Telemetry pings in the subtitles.** A telemetry ping now shows a short line from "Telemetry", like "Downlink ping. Link at 87%." With CommNet or RemoteTech it reads the real link strength.

- **Cabin sound in IVA.** In IVA you hear the cabin: fans, a soft hum and a faint whine. When the batteries run flat a relay clunks and the fans and the motor spin down until the cabin is quiet. When the power comes back the fans spin up again. You can also hear  metal rattling/creaking sound effects when your thrusters are firing! It has its own toggle and volume slider in the Sound tab and follows Sound effects.

### Changed

- Spoken ship names no longer have a word or character limit.

- Separation stages play the owner-provided metal clunk in IVA. Ignition-only stages and undocking do not play it. It has its own "Cabin separation noise (IVA)" volume slider.

- All audio volume sliders now show 0 to 100% with twice the gain of the old 100% setting at the top. Saved audio levels are retained at lower slider positions. Extra gain works on voices, beeps, static and sound effects, with a final soft limiter.

- Undocking no longer triggers a false staging callout when KSP renumbers the stages. Docking changes reset the fallback observations while the vessel settles. Actual stage activations still call out immediately, for probes and crew.

- The General tab has an "MC check-in gap" slider from 15 to 180 seconds. Station check-ins default to two minutes, including the first wait. Changing the slider starts a new wait immediately.

- Game audio stays at its normal volume while kerbals speak. The audio ducking and its slider have been removed.

- EVA breathing has brighter resonances and a faint voiced exhale to try and fit the Kerbal voices. Its pace and volume stay the same.

- Telemetry pings wait until conversations finish, including crew radio lines, queued replies and the gaps between turns. This also applies to the ping after time warp.

- EVA reports say "outside the ship" in orbit. Walking lines require the kerbal to be on the ground, and reports have new lines for firing the jetpack in orbit around any body.

- Water has its own EVA reports and surface sample exchanges. Dry ground and rock lines no longer play while splashed.

- Below 0.2 vessel or personal stress, kerbal faces stay neutral or happy. Fear eases in above that point.

- The crew sounds like they are talking through a headset now, with faint cabin noise behind the mic. The radio effect is softer when they shout. On EVA you hear the short resonance of the helmet. Mission Control has a fuller desk mic sound, with quiet fans and console hum behind it. When the link gets weak, the radio band gets narrower and the voice gets squeezed more.

- The separate "Static" slider is gone. "Radio static" now sets all hiss, bursts and crackle for the crew and Mission Control, also on a weak link. It responds while a line plays, and at 0% the static is silent. Mission Control's hiss used to follow only its voice volume. Your two old static settings are combined when you update.

- Launch control used to yell "Aaaaaaah!" when you stopped the count. It is a calm call now, with the subtitle "Launch cancelled."

- The call gap for probes to call MC now defaults to 2 minutes and goes from 1 to 10 minutes (before 6 minutes, 1 to 30). A gap you saved yourself stays, unless it is over 10 minutes.

- The key-up and key-down sounds of the radio, the roger beep, the squelch and the tones of Mission Control used to follow the Static slider. They follow Sound effects now, and at the default setting they are as loud as before.

- The pings, the descent beeps, the stage tone and the landing tones no longer follow the Beeps slider. They keep the old default level.

### Fixed

- Nearby kerbals and ships no longer add the KSC light delay to their conversations. Suit-to-suit and ship-to-ship chats also use only the normal conversational pause. Messages to and from Mission Control retain their light delay.
- **Mission Control static no longer stays on after a line.** The loop follows actual MC speech and probe transmissions, then fades out when they end. Interrupted exchanges, dropped queue items and an empty or frozen ship cannot leave the loop running.
- **EVA radio works when everyone is outside.** Nearby kerbals can use a powered empty ship's antennas even when stock KSP disables its command connection for lack of crew. The radio still respects suit range, antenna range, body occlusion and the remaining route to KSC. Relay changes are logged in KSP.log.

### For modders

- Paired fragments in `Phrases/choices.tsv` expand into ordinary dialogue alternatives when tables load. Both languages use the same choice, with up to 256 combinations per authored alternative. See `docs/API.md` for the format and limits.
- Probe line files of a mod go in `GameData/<Mod>/Lonapse/Probe/*.tsv`, using the same alternative-row schema as the shipped Crew and Probe categories. The core column may name a registered lineset. An unknown core is still refused.
- `ModuleLonapse` has a new field `lines`, and a `LONAPSE_PROBE_VOICE` may name a lineset in `lines`. The module wins over the voice, except for a voice the player picked in the window.
- New slot `{probe}` (a flight value, only in probe mode).

## 0.8.2

### New

- **Airlock sounds.** Docking and undocking have an airlock sound now. It plays on contact when you dock and when you undock.
- **Undocking talks.** About five seconds after an undock, when the airlock sound is done, a kerbal says a line over the radio. A probe does this too, with beeps.
- **A calm docking is no longer silent.** A slow close approach, under 0.4 m/s, used to get no lines at all. Now a kerbal calls the distance and Mission Control answers. A fast, tense approach still plays the recorded scenes.
- **Distance callouts.** At 500, 250 and 100 m, and again at 30, 15 and 5 m, a kerbal calls the distance and Mission Control answers. The same goes for probes. Before, a probe was silent until the dock itself.
- **Other chatter waits during a docking approach.** From the approach call until the dock, an undock, a lost target or at most 240 s, no other chatter, chat, report or event call starts. Crew lost and parts lost still come through, and so does everything once the crew gets stressed.
- **The mod checks that you mean to dock.** Before the docking calls start, you must target another ship. The mod looks for three signs: the target has a free port of the same size, you fly from one of your ports (Control From Here) or target a port, and the two ports face each other. With two of them the docking call always comes, so a normal docking needs no Control From Here. With one it often comes. Going up on debris or an asteroid now rarely gets a docking call.
- Added new settings under Sounds to toggle the new sound effects.
- **Flag sound.** Planting a flag has its own sound.
- **Enter and exit sounds.** Entering and exiting the ship now have sounds too.
- **Jetpack sounds.** Switching the EVA jetpack on or off has a click and a hiss. While the thrusters fire, a soft hiss loops under the radio and fades out when you let go.
- **Ground thuds.** A kerbal who falls over on the ground gets a heavy thud, at the same moment as the fall lines. Landing after a jump or a jetpack flight gets a lighter one.
- **Footsteps.** An EVA kerbal makes footsteps. Walking, running, backwards and sideways follow the playing walking animation.
- **Volume sliders for the sound effects.** Hatch, airlock, jetpack (switch and thrusters together), helmet breathing, ground thud and footsteps each have a slider to adjust the volume.
- **Science talk is spoken live now.** The lines can say what really was tested by the player. Every stock experiment has 28 to 31 talks of its own, and 29 more fit any experiment. There are 535 total talks. If you do multiple experiments at the same time, they will be sent as 1 batched radio message instead of separate radio messages.
- **More probe talk.** Every probe core has 10 new scenes with Mission Control: chats, hails and sleepy moments, in the character of that core. These are done on runtime.

### Changed

- **The settings window is wider.** The name column is wider too, so long names fit and the value at the right of a slider stays in view.

### Fixed

- **Fall lines wait until the kerbal is calm.** After a fall, the talk starts when the kerbal has not been tumbling for 1.5 s, and at the latest 12 s after the first fall. Before, it could start in the middle of a second fall.

- **Kerbals no longer sometimes sound very deep and slow.** Each kerbal plays at their own pitch, pushed apart from the rest of the crew and lowered a little under G. For a low-voiced kerbal this could undo the whole Kerbal shift. It happened most on stations with many kerbals, in intercom chats and under high G. The pitch now has a floor, so every kerbal keeps the Kerbal sound. On a big station the voices sit a bit closer together because of this. G strain lowers the voice by at most 6% instead of 12%.

- **Tense and panicking kerbals no longer sound like chipmunks.** Under stress the crew voice went up in pitch, in the recordings and again in game. That is gone. A tense or panicking kerbal now has their normal voice and only talks a bit faster.

- **Reset data gets no report.** The talk waits until the results dialog is closed. An experiment you reset or discard there is left out. Data you keep or transmit still gets its report.

### For modders

- The runtime tables have three new kinds, `undock`, `dock_close` and `dock_callout`, and three new events for `on=`, `undock`, `dockclose` and `dockcallout`. The lines are in `Phrases/Runtime/undock.tsv` and `dock_close.tsv`.
- New runtime kind `science_talk`: a kerbal and Mission Control after an experiment, in `Phrases/Runtime/science_talk.tsv`. New values `{temp_c}`, `{press_kpa}`, `{grav_g}`, `{sci_flight}` and `{exp_runs}`. See docs/API.md.

## 0.8.1

**Tourists get their own voice, DeepFreeze is supported and the runtime voice no longer cuts the audio or crashes the game.** Most of this version comes from your feedback on 0.8.0. Thanks for the reports!

### New

- **Tourists.** Tourists have their own lines. They chat with the crew, with each other and on the radio, and they sound like what they are: passengers who never trained. Under stress they panic and ask silly questions instead of reporting like a pilot. Mission Control no longer talks to them about a career they don't have. 60 new chats: a tourist talking to the crew, the crew talking to a tourist and two tourists together.
- **Tourist ships with a probe core.** A ship with only tourists and a probe core runs in probe mode, with the probe as the crew. Now and then a tourist calls a stage and the probe answers.
- **DeepFreeze.** Freezing a kerbal no longer makes Mission Control think they died. The crew and Mission Control talk about it instead: a freeze, a thaw (the thawed kerbal speaks first) and a kerbal who came out comatose after a power failure. Two kerbals get one line with both names, three or more a line for the whole group. If everyone aboard is frozen, Mission Control still calls the freezer. A kerbal who dies frozen is still reported. The lines only load when DeepFreeze is installed, and they have their own switch in the Mods tab. Tested with DeepFreeze Updated 1.33.0.3.

### Changed

- **Voices load with the save.** The Piper voices load once when a save opens and stay loaded for the whole session. The flight start no longer cuts the audio.
- **Panic sounds less harsh.** Panic clips are never cut off, get no extra stress pitch or distortion and play a little softer. Mission Control stays steady.
- **Faces follow the stress.** Faces get more scared step by step, at each kerbal's own stress levels. A kerbal who listens shows no more fear than they feel themselves.
- **Lines fit the ship.** Lines about solar panels, RCS, landing legs, chutes and the heat shield only play when the ship has that part, in the right state.
- **More answers.** 14 Mission Control lines that had no reply now have one, and a kerbal that Mission Control calls by name answers more often.
- **Planet packs.** The mission day follows the game clock, so packs with their own day length (JNSQ, RSS, Kronometer) get the right day. KSP.log says which day length is used. Sunrises use the star the planet goes around, for packs with more than one star.
- **The runtime voice runs below the game** in priority, so it takes less from the game.

### Fixed

- A crash in flight: a log line from the runtime voice reached the KSP debug console from another thread.
- A cabin with a tourist no longer goes quiet when the tourist has nothing to say. The rest of the crew chats instead.

### For modders

- **Compat lines.** Lonapse can now ship lines for another mod in `GameData/Lonapse/Compat/<Assembly>/`. They load only when that plugin is loaded, and they count as lines of that mod in the Mods tab. A mod's own row with the same id wins.
- **The named kerbal.** When `Trigger` names a kerbal and that kerbal is gone or out cold by the time the line plays, nobody else says their chat. Only the Mission Control line can still play.

## 0.8.0

**Your kerbals talk more, and with each other.** They answer Mission Control, talk over the radio between ships and on EVA, keep talking without a signal, and chat during time warp. Additionally, I spent some time trying to improve the talking animations the kerbals have. Most new lines need the runtime voice, so "Speak names and new lines at runtime" in the General tab should be on.

### New

- **Chatter during time warp.** Time warp is no longer silent. The crew and Mission Control keep talking, also about the next burn or the next body. The faster the warp, the more they talk and the faster their voices sound. "Chatter during time warp" in the General tab turns it off, and two sliders under it set how much.
- **Replies on reports.** Now and then a kerbal replies to Mission Control's reports, mostly with a joke.
- **Radio between ships and on EVA.** Kerbals on EVA nearby and the crews of other vessels within 2.3 km join the radio. A kerbal outside talks with the ship, a lander talks with the mothership, and two kerbals on EVA chat over their suit radio. "Nearby kerbals join the radio" in the General tab turns it off.
- **Talk without a signal.** Without a link to Mission Control, the kerbals still talk to each other during EVA about everything EVA.
- **More to say on EVA.** New lines about the jetpack, the distance to the ship, the time outside and the place. The radio is busier on EVA, like a real spacewalk.
- **Science with the place.** EVA reports and surface samples now say where they were taken: "Control, Midlands sample in the bag." Deploying a Breaking Ground part gets a line with its name.
- **Flags.** Mission Control says something when you plant a flag, and the kerbal who planted it answers.
- **Biomes and sunrises.** Lines can say the biome below you, planet packs included. In orbit, Mission Control now and then counts the sunrises.
- **Personalities in chats.** New chats for a dim kerbal, a nervous one, a brave one and a veteran.
- **Faces and mouths.** The mouth follows the words better and closes in the pauses. A scared kerbal no longer grins while saying a calm line. Kerbals nod a little when they talk or listen.
- **Lines from other mods.** Other mods can now add their own lines to Lonapse. The new Mods tab lists them, with a switch for each mod.
- **Subtitle time.** A "Stay on screen" slider sets how long a subtitle stays after its line.

### Changed

- **More variety.** Mission Control's reports, science and contract lines and the crew chats have many more wordings and topics, so they repeat less. More recorded chats say the other kerbal's name, and the word lists are longer.
- **Real numbers in more lines.** With the runtime voice, Mission Control also says real values in ordinary lines: the battery, the fuel after a cutoff, the delta-v of a new maneuver node.
- **Fewer names.** Kerbals and Mission Control say names less often. Mission Control no longer picks a kerbal at random to talk to.
- **The right kerbal speaks.** The pilot talks while flying, the engineer about power and broken parts, the scientist about science.
- **Warp talk fits the warp.** During time warp most lines are about the warp, and a line about the warp never plays after it ends.
- **Right click goes back.** Buttons that step through a list go back with a right click.

### Fixed

- On EVA, lines about the ship now name the ship, not the kerbal outside. Lines about the hatch only play right after you leave, and only near the ship.
- Switching vessels while someone talks no longer gives the line to the wrong kerbal.
- The voice now says the same name or value as the subtitle, in every line.
- Changing the stage order in flight no longer gives a staging callout.
- The voice no longer tries to say vessel names in another alphabet. The subtitle still shows them.
- A fresh rocket no longer reports the wrong fuel percentage. Fuel lines count the next stage, and none play on the launch pad.

### For modders

- **An API for other mods.** Give the events of your mod a voice: ship lines in `GameData/<YourMod>/Lonapse/` and call `Trigger` through a small wrapper file. There is no dependency either way, and Module Manager is not needed. Your mod can also name its own experiments, Breaking Ground parts and contract types. Everything is in `docs/API.md` on GitHub, with an example in `docs/api` and a test mod in `tests/ingame`. I tested the functionality with a made-up mod, not with a real one yet. If you do, please provide feedback on what could be improved!
- **Tools in the Mods tab.** "Show the tools for modders" reloads all lines without a restart, tests each event and lists the last ones. Made so that you won't have to restart KSP every time you want to add a new line.
- **Probe cores.** The stock probe cores get `ModuleLonapse` through an optional Module Manager patch. A patch of your own can change them with `:AFTER[Lonapse]`. If MM is not installed, it falls back to the default.
- **Runtime lines.** `Phrases/runtime.tsv` is now the folder `Phrases/Runtime/`. Every `.tsv` in it is read, so your own lines can go in a file of your own. `Phrases/slots_es.tsv` is gone, the Spanish is now the `spanish_rt` column. The install removes the old files.
- **New kinds and slots.** New kinds `warp`, `sunrise`, `reply`, `event`, `meta`, `experiment`, `device` and `contract`. Chats can ask for a persona, and play on an event with `on=`. The slots are listed at the top of `Phrases/Runtime/reports.tsv`.

## 0.7.0 (2026-11-06)

**Kerbals now say your names, and Mission Control reads your real numbers.** Until now every line was a recording made before release, so the voice could never say the name of your kerbal, your vessel or the place you are at. This version ships a small speech engine (Piper) with the same three voices, and it speaks new lines while you play. That adds 53 Mission Control lines and 22 crew chats (56 lines) with real values, on top of 6478 new subtitle versions, 29 scenes with subtitle slots and 138 new probe scenes. The voice still speaks loñapsE. Only names are said as they are.

### New

- **Runtime voice.** It is on by default. Turn it off with "Speak names and new lines at runtime" in the Crew tab, then only the recorded lines play. Piper runs as a separate program next to KSP. A line that is not ready within a second plays as before, without the name, so nothing ever waits for it.
  - **Names.** Mission Control sometimes ends a line with the name of the kerbal who just spoke, or with the name of your vessel. On a probe it uses the vessel name. In crew chats on the intercom, a kerbal sometimes says the other one's name. On a planet from a mod, lines about "the planet" say its real name.
  - **Reports with real numbers.** Now and then Mission Control reports your orbit, altitude, speed, fuel of the burning stage, battery, the next burn, the mission day, funds, science or reputation. Low over the ground it reads your height and descent speed, and on a docking approach the distance to the target. Big numbers are said short, in thousands, millions and billions. The numbers are spoken in loñapsE, the subtitle shows them in digits. Turn this off with "Mission Control reports with numbers".
  - **Science and contracts.** After some science reactions Mission Control says the experiment, the body and the science points. A finished contract gets its funds, a failed one a short line. Turn this off with "Science points and contract funds".
  - **Crew history.** Mission Control knows your crew's career. It can tell a kerbal that this is their first flight or their tenth, their first time at Duna, that they landed here before, or what level they are. Two kerbals in a chat can talk about it too.
  - **Crew chats with values.** 22 intercom chats use real values and the names of the two kerbals. Some only play with the right jobs, like a pilot and an engineer talking about the fuel.
  - **The voice says what the subtitle shows.** For 65 lines with subtitle versions and slots, every version has its own Spanish. The voice speaks the version you see, with the word that was filled in: the thing that is lost, the food, the part, the vessel or the name of the other kerbal. Before, these lines always played the same recording, whatever the subtitle said. The Spanish is in `GameData/Lonapse/Phrases/slots_es.tsv` (65 lines and 172 values). The other subtitle versions still play their recorded clip.
  - **Same sound as the recordings.** Runtime lines use the same voice, pitch and delivery as the recorded lines around them. A kerbal keeps their own voice, and a tense or panicked line is as fast and high as the recorded ones.
- **Write your own lines, no audio needed.** The runtime lines are templates in `GameData/Lonapse/Phrases/runtime.tsv`. Add a row and restart KSP to give Mission Control something new to say. The file explains the columns, the values you can use and the checks (like `fuel<25` or `orbit`). A chat can ask for jobs: `a=pilot` for the kerbal who starts, `b=scientist` for the one who answers. You can also put rows in `GameData/Lonapse/Phrases/Extra/*.tsv` in the format of the tables in the repo. These lines are only heard with the runtime voice on.
- **Subtitles with versions.** Most lines now have several English subtitles for the same audio: 6478 new versions on 3186 of the 3849 lines. You see a new wording first, the original comes later. So a line you heard before can still read differently.
- **Subtitle slots.** 29 template scenes fill in things from your flight: the mission day, the planet, the vessel, the altitude, parts of your vessel and the names of the crew in a chat. A subtitle only names parts your vessel has, and some versions only show in the right place, like on the ground or at Kerbin.
- **More probe voices.** QBE, Mk2 Drone Core, MPO and MTM have their own probe voices and 138 scenes of their own lines.
- `ModuleLonapse` takes a `displayName`, so a probe from a mod shows its own name in the subtitles.
- **"Light delay"** in the Crew tab. Turn it off and Mission Control answers right away, also far from Kerbin.

### Fixed

- The same lines came back too often for kerbals with a personality or a job. Their own scenes are a small list, and now they wait like every other scene before they come back.
- Mission Control said the name of one kerbal and another one answered. It now talks to the kerbal who answers.
- A subtitle showed the vessel name, but nobody said it. With the runtime voice on, the name is now spoken too.
- Some lines made no sense at Kerbin, like "Remember: you can't take Kerbin home." They no longer play there.
- Without a link the crew kept calling Control and got no answer. Now they only talk to each other until the link is back, like in a radio blackout.
- Two kerbals of the same gender aboard could sound almost the same. Their voices are now kept at least 1.5 semitones apart.
- Vessel names from KSP's localization (like `#autoLOC_...`) are shown and spoken as the real name.

### Notes

- The download is about 80 MB bigger: Piper for Windows and Linux and the three voices, in `GameData/Lonapse/PluginData/Runtime`. The voices are smaller copies of the build voices (int8 weights, decoder kept at full precision), and they sound the same.
- There is no runtime voice on macOS yet. The macOS build of Piper is missing its libraries. On a Mac only the recorded lines play. The Linux build is not tested in the game.
- Piper, espeak-ng, ONNX Runtime and the voices come with their own licences, see the licence files in that folder and "Runtime voice files" in the readme. The readme also lists the sha256 of every file, if your virus scanner asks.
- The scene variants test from the development builds is gone. Its lines are now subtitle versions.

## 0.6.0 (2026-11-05)

**738 new interactions with 1514 new lines.** That is 233 radio chats with Mission Control, 76 crew chats on the intercom, 141 scenes for tense moments, launch and reentry, 121 for flight events like staging, landing, docking and EVA, 99 chats between a probe and the crew and 68 probe events. Lonapse now has 1729 interactions in total.

### New

- Probes and crew together. A crewed vessel with a probe core now gets small cabin chats. The probe beeps and a kerbal answers, often in their own way. This also works with only one kerbal aboard. Turn it off with "Probe talks with the crew" in the Probes tab.
- Probe voices you can change. Fly a probe, open the Probes tab, pick another voice for that core part, change its sound with the sliders and press Play to hear a mood. This is saved in `settings.cfg` and needs no config files.
- Mods can add probe voices. A voice is only text: a few values like pitch, wave and rhythm. Lonapse makes the sound in the game, so a mod ships one `.cfg` file and no audio. The voice borrows the lines and subtitles of a stock core or of the generic probe (`lines = okto`).
  - A `LONAPSE_PROBE_VOICE` block in any `.cfg` in GameData adds a voice. A block named after a stock core (like `okto`) replaces that core's voice.
  - To give a part a voice, add `ModuleLonapse` to it. A part author can put it in the part's own config. Module Manager is only needed to add it to a part from another mod, or to add it only when Lonapse is installed (`:NEEDS[Lonapse]`).
  - See Probe voices in the readme for an example.
- Mission Control sounds livelier. The voice is a bit higher, calm lines are a bit faster and less flat, and there are many more excited and silly Mission Control lines.
- Lines remember when they were last played, also between game sessions (`PluginData/played.txt`). A scene doesn't come back until most of the other scenes that fit have played. Delete the file to start fresh.
- A real countdown from 10 if you want one. Pick Down in the General tab.
- Radio static under every radio transmission, also with a full signal. It is on by default at 50 %. Set it with the Radio static slider in the Sound tab, 0 % turns it off.
- "Radio sound effects on the intercom" makes the crew chats sound like the radio instead of a voice in the cabin.
- Subtitle width slider.

### Changed

- Subtitles are on by default.
- The crew chats on the intercom more often: about every minute on a calm flight instead of every 5. Stations and quiet coasts no longer get extra chats on top, so it is about a minute everywhere.
- Full throttle and throttle cut callouts can come 5 s apart instead of 20 s.
- The Intercom gap slider goes up to 15 minutes instead of 30.
- Probes talk as often as crews. Before, the gap between probe calls was 1.5 times as long.
- When you update, these settings move to the new defaults only if you never changed them. Your own values are kept. Subtitles were off by default before, so they get turned on. You can turn them off again in the window.

### Fixed

- Science experiments run right after each other no longer lose their lines. They wait in a short queue (up to 3) and the crew talks about them one by one, 30 s apart. The same experiment type gets a new line after 60 s instead of 5 minutes, so a crew report in a new biome is mentioned.
- A science line during launch, ascent, reentry or descent now waits until things calm down (up to 10 minutes) instead of being dropped after 90 s.
- A waiting science line is no longer lost when a kerbal goes out on EVA or climbs back in.
- A calm chat with two or more lines doesn't come back within 10 minutes.
- A generic tense line no longer repeats as often when nothing else fits.
- Removed lines where kerbals talk about their helmet inside the cabin. Kerbals don't wear one in IVA.
- Lines about floating around the cabin now only play in orbit or while coasting, not on the pad or after landing.

## 0.5.3 (2026-11-03)

- Mission Control no longer keeps saying "Keep an eye on the data" while the craft spins or pulls heavy g's. Its short answer to a crew line now fits the crew line, like a spin answer to a spin line.
- Tense and panic radio lines don't repeat within 45 s. A generic line that fits any situation plays at most once in that time. When nothing new fits, the radio stays quiet.
- Radio and intercom now take turns. Once the crew starts a chat on the intercom, radio chatter and events wait until the chat is over instead of cutting in between two lines. A new chat doesn't start when the radio is about to talk. Urgent calls (a lost part or kerbal) still end the chat, and short callouts like staging still come in between two lines.

## 0.5.2 (2026-11-03)

- On EVA, falling over or lying on the ground no longer counts as spinning. The kerbal also gets about 3 s to get up after a fall (`evaSettleTime`).
- On EVA, hops and bumps no longer count as something hitting the kerbal.
- Mission Control questions like "Station check. Please confirm." now get an answer from the crew. Mission Control no longer acknowledges a crew line with a question nobody answers, and "Confirm status, please." is gone.
- Every crew and Mission Control line now shows its subtitle. When no line from the phrase table fits, the radio stays quiet instead of playing a random clip without a subtitle.

## 0.5.1 (2026-11-03)

- The crew keeps talking during a reentry blackout. Staging and other callouts still work. Only Mission Control drops out and doesn't answer.
- The crew no longer repeats the same stress topic (like "this is shaking a lot") over and over. Each cause comes up at most once every 45 s, at any radio amount.
- The master alarm only plays at very high stress (0.9), not as soon as one nervous kerbal panics.
- Removed chatter that claimed things that may not have happened, like "Booster separation", "Fairing away", "Main engine cutoff" and altitude callouts.
- Mission Control no longer says "Throttle down now" during heavy vibration, and the crew no longer claims to throttle down or open chutes.

## 0.5.0 (2026-11-03)

First public release. The mod was called Quindar during development.

- Crew and Mission Control radio in Lonapse, with stress per kerbal, callouts, cabin intercom and English subtitles.
- Probe mode with a beep voice per probe core, moods and Mission Control talking to the probe.
- EVA suit radio with breathing that speeds up while running, a relay through a nearby ship and lines for falls.
- Signal from CommNet or RemoteTech: static, blackout, answer delay and dropouts.
- Talking kerbals in IVA and in the portraits, with head turns to the speaker.
- Launch countdown, station and base mode, master alarm during panic.
- Old Quindar settings are picked up automatically.
