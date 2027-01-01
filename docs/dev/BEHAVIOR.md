# How Lonapse behaves

When the radio plays, how stress works and what the crew does in the different parts of a flight. Planes have [their own page](PLANES.md). Back to the [developer notes](../DEVELOPMENT.md).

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

## How it behaves

- **Callouts come first.** Staging, parachutes, full throttle, throttle cutoff and docking distances have their own
  channel. Any chatter that is playing fades out in 0.15 s and waits until the callout is done. Warnings (a hard dock,
  a burn coming up) also cut the chatter, but never a callout.
- **One kerbal on the radio.** In a talk with Mission Control one crew member speaks. Intercom chats use two.
- **Panic stays special.** At most one panic line every `panicMinGap` seconds, and one per kerbal per `panicCooldown`,
  with a cap of 12 s (`PanicMaxCooldown`). The radio amount divides that last one, so 2x is 6 s.
  Every panic line also makes the next one a little harder (`panicEscStep`). A token bucket (`talkBurst`,
  `talkPerMinute`) stops the radio from flooding.
- **No broken record.** Once the crew has talked about a cause (like vibration, spin or heat), they don't bring up the
  same cause again for 10 s (`causeRepeatGap`), or 45 s for pressure, heat, G force and plasma. The same line also waits 45 s. This holds at any radio amount, so a high setting at max Q doesn't
  turn into "this is shaking a lot" over and over.
- **No jokes in danger.** `DangerWatch` tells real danger from a rough ride. In danger, scenes with `danger=0` in `when` and
  intercom chats don't play, and news about the battery, the signal or science waits. The crew, Mission Control and the probe
  talk about the worst problem first: the ground, a spin, heat, a dead engine, then fuel. The talk about falling without fuel
  (`fuel_out_fall`) still has jokes.
- **The first words about a spin come at once**, 2 s after `DangerWatch` sees it. After that the normal talk goes on about it. Talk about the low flight,
  cabin talk and calls to the tower wait until the danger of the spin is over. A helicopter counts as spinning from about 90 degrees per second
  (`StressModel.HeliSpin`), other ships from 130. A probe has the same with Mission Control. Not tested in game, and the limits are guesses.
- **Maintenance takes a while.** On EVA `HullWatch` allows lines about work on the ship (`inspect=1`) after 15 s beside the ship,
  and then once per 3 minutes. Going in and out again does not skip that wait.
- **The suit is one subject of many.** On EVA at most one in four talks is about the suit (`suit_talk=1`, `SuitTalk`). It counts talks, so the radio
  amount doesn't change the share.
- **Science by hand.** On EVA the ships within 500 m are searched for data too, so an experiment that a kerbal runs from outside no longer
  counts as reset. An experiment within 8 m that goes from used up to usable was restored (`on=restore`). Resets and restores share one
  talk per 30 s. Not tested in game.
- **Small talk outside.** Calm talk on EVA is suit chats, Mission Control remarks (`trigger=eva`), check-ins (`flight.eva_check`) and
  `flight.chatter` with `on_eva=1`. A kerbal alone gets about 55 % remarks, 27 % chatter and 18 % check-ins. Not tested in game.
- **A new name in flight** (`RenameWatch`) gives one reaction through the mod event queue, `lonapse.renamed` for a crew and `probe.renamed` for a
  probe, with `{x_old}` and `{x_new}`. KSP renames a vessel by itself when it docks or splits, so a name that changes around that is ignored.
- **Only real danger is scary.** `StressModel.realDanger` is on for a spin, heat, a fall, crushing G, a dead engine on the way
  down, no fuel left, wild driving, suit trouble, a lost part or a hard dock, and 3 s after it. Without it a kerbal is tense at most. A tense
  line that was made scared is made again when the danger is over before its turn, and a panic line is dropped then.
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
  kerbal screams about a spin or a broken part at most once every 30 s (`screamCooldown`), and a badass never does.
  A spin of 10 s gets one long scream of at most 6 s from everybody else aboard, at most once a minute (`LongSpin`). It ends a
  second after the spin stops or the stress goes down. It does not cut off the talk like a crash does, and it waits for a
  mayday. A probe strings its trills together for as long.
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

## How stress works

Stress is what makes the crew go from calm to tense to panic. Every physics tick the plugin looks at the vessel and
works out these parts, each between 0 and 1:

| Component | Rises with | Weight |
|---|---|---|
| spin | angular velocity, 1 to 5 rad/s | 1.00 |
| gforce | G load, 2.5 to 8 g | 0.85 |
| q | dynamic pressure, 15 to 45 kPa | 0.60 |
| ground | descending fast close to the ground (time to impact under 25 s) | 0.90 |
| heat | the part that worries the crew most, see below | 0.80 |
| plasma | reentry plasma, same model as the CommNet blackout | 0.35 |
| fuel | under 10% fuel while the throttle is up (see below) | 0.40 |
| impulse | short kicks from staging, liftoff and parts exploding | 1.00 |

Heat starts where KSP shows its heat bar, at 62.5% of the limit of a part, or higher when the part has its own number. A part that is hot
but stays that way is at most 0.3, because engines and reactors are made for it. A part with crew in it goes to 0.5. Only a part
that glows and reaches its limit within 30 s is a danger, and from 92% it always is. The skin of a heat shield doesn't count while it has
ablator left. Lines that say the cabin or the hull is hot only come when the hot part has crew in it, or when the air heats the ship.
KSP.log names the part, how hot it is and how long it has left. A probe uses the same numbers. None of this is tested in game yet.

Spin doesn't count when the ship turns to make gravity, see [Centrifuges](#centrifuges).

Spin, G force and impulse are ignored while the vessel is on rails and for 3 s after loading or switching vessels,
because the physics jump around a bit then.

Fuel only counts for the propellants your running engines actually burn. Liquid fuel and oxidizer count as one group.
An empty solid booster never counts, so a spent SRB, sepratron or escape tower doesn't scare anyone. The vessel is only
low on fuel when every group that counts is low.

Planes count differently. On a plane in an atmosphere a roll around the nose counts for 35% (`planeRollFactor`), and
only the strongest of spin, G, pressure, heat and plasma counts, like in a reentry. In steady flight the crew gets used
to pressure and plasma: their weight drops to 20% (`planeSteadyFactor`) over about 12 s (`planeSteadyTau`).

A helicopter has no engine that KSP counts as one. [RotorWatch.cs](../../src/Flight/RotorWatch.cs) sees that a rotor carries the ship when it hangs
in the air for half a second without an engine or a parachute. From then on the crew trusts the rotor to stop a fall until it stops
turning, and nobody says that there is no engine. How much it can lift is not known, so twice the gravity is a guess (`Lift`).
KSP's own spin is the average of all parts, also blades and gravity rings, so for every ship the spin of the part it is flown from
counts. A ship that is flown from a part on the ring itself still spins. Leaving the ground on a rotor gives no liftoff kick, because a soft landing often bounces.
A helicopter gets no stall warning or stick rattle. It counts as one when the rotor carries it and turns around the up axis of the ship,
so a plane with propellers keeps both. `RotorReader` finds the rotors. It knows the Breaking Ground ones and the engine of Firespitter, which
Airplane Plus uses too. The other mods with rotors use the normal engine of KSP. There it is a helicopter when most of the thrust lifts
the ship by its back, which also counts for a jump jet in a hover.
A plane needs no list of engines. A glider always loses height or speed, so a plane that keeps both has something that pushes it
(`PushWatch`).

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
  A brave kerbal has later thresholds, so it keeps a calm face longer. A badass never looks scared. In trouble it
  looks focused, and past its own `panicAt` it grins.
  A line does not change a worried, scared, sad or angry face, unless it is a bad one itself or a relieved one that is strong
  enough to end the mood (`Emotions.Under`, `Mood.Relief`). After a sad or worried line the good mood waits for 12 to 25 s, or half
  of that for who only heard it, and then comes back slowly (`Mood.Paused`). Good news or an own joke ends that sooner.
- **Mission Control**: gets calmer and slower the more stressed the crew is, at a steady volume.
- **Every kerbal is different**: the name sets a fixed pitch, wobble and timbre, so Jeb always sounds like Jeb.
  Courage and stupidity change how strongly a kerbal reacts and when they move to tense or panic. Badass kerbals
  never panic. They have the same stress, but say everything in the calm voice, without the pitch, shake and grit of
  stress (`VoiceStress`). In danger they use their own lines from `Phrases/Crew/badass.tsv`. Those have the
  same waits as panic lines (`panicCooldown`, `panicMinGap`). After a danger that ended well they also only use their own lines, and after a
  crash they leave the lines with the emotion `scared` to the others (`SuitsPair`).
  A kerbal alone without a signal has lines for all of that too, the rows with `link=0 crew<=1` are only for them. Kerbals that black out from G stay silent.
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

## After a crash or a death

[Aftermath.cs](../../src/Director/Aftermath.cs) replaces the normal chatter with lines that fit. The lines are in `Phrases/Crew/events.tsv`.

- A wreck is at least 4 parts lost on or near the ground, or at least half of the craft in the air. It plays `crash` in place of
  `part_lost`, then `after_wreck` for 4 minutes, or 75 s when the craft still flies.
- Mission Control or the tower asks at most once if anybody is still there (`RadioCheck` in [Aftermath.cs](../../src/Director/Aftermath.cs)). When
  the crew or the probe already talked in the `crash` exchange nobody asks at all. A new line that asks for an answer has to be in the list there.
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

## Rovers

[RoverWatch.cs](../../src/Flight/RoverWatch.cs) is pure code. It knows when a ship is a rover, measures the drive and says when something
happened. [RoverReader.cs](../../src/Flight/RoverReader.cs) reads the ship for it, and `ChatterDirector.Rover.cs` picks the lines.

A ship of the type Rover always counts. A Ship, Lander or Probe counts after 100 m on motor wheels without an engine, until it takes off.
Its air time, tilt and shaking only count as stress on the ground and in a jump. `RoverAir` calls it a flight when an engine or a rotor lifts it in the
air, after a minute, or when it was never on the ground, and that lasts until it lands. So a rocket with the type Rover is as calm as any
other rocket, and it has the launch cap too.
A ship of the type Rover that flew for more than 2 s is no rover until it has driven 20 m or a part came off on the ground (`RoverAir.Ship`). So a
lander stage with a rover on it gets the landing callouts, the fuel warnings and the landing talk of a lander. Not tested in game.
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
`rescue_empty` from Mission Control. After a `probe_rescue` they get it too, when the player switches to them within 5 minutes (`TellWaiting`). That also works when the player switches before the ship stands still (`TakeArrival`). It needs a free seat and an engine that works.
Without that engine it is a place to wait, and they get `haven_base` or `haven_dark` instead.
That one also comes when a cabin already stands within 10 km, for a kerbal who did not climb out of a cabin since the scene was loaded.
Their own ship never counts as a new place. KSP saves the mission number of the ship they came out of (`CameFrom`).
A ship without a crew that crashes within 2300 m of kerbals on another world gives them one exchange (`rescue_crash`), when the player is with
one of them within 3 minutes. The lines about a lost ride home only come when it had room and could fly, and nothing else there can.
A ship without engine fuel is not stranded in space when its path already leads into the air of home, or when its RCS fuel gives enough
speed to get there (`WayHome`). Fuel for less than 30 m/s in the engine counts like RCS fuel. At another planet or around the sun no small push helps, only
a path that already leads home.
After a load a stranded kerbal starts worried (`start_stuck` in moods.tsv), also inside their own ship that can not take off, or focused with a cabin with power in reach (`roof`). Nobody is greeted twice in a
flight, and kerbals with another ship that flies within 10 km or out for a walk at their base are not greeted. In the game I have seen the greeting of a
ship with a crew and the lines about a base with and without power. The greeting of a ship without a crew is not tested yet.

What a rover did is in the save with the flight log, for the last 40 rovers. The distance starts at zero for a rover that is older than
this log, so the lines say "on the counter" and never that it is everything it ever drove. The debrief can talk about the drive, a
broken wheel and a rollover. "Back" is only said when the log knows where the drive began.

The Debug tab shows what the watch sees under the flight log, and every moment is in KSP.log with the speed, the slope and how rough it
was. The limits for a bump, a slide and too fast are guesses until I have driven enough. Wheels of other mods, robotic parts and a
rover that is carried by another ship are not tested.

## Centrifuges

Lonapse doesn't know which ships have a centrifuge. It looks at every cabin with crew in it and measures how much gravity the turning gives.
That works for a ring on a rotor of any mod and for a ship that turns as a whole. The centrifuges of Station Parts Expansion Redux only turn
their model, so those are read by name. Centrifuges of other mods that do the same are not seen.

It is a centrifuge after 20 s of steady turning around one axis, with 0.1 to 2 g for the crew, in space. A spin that begins
within 30 s after a crash or a lost part never is, until the ship stood still. A ship that suddenly spins faster or starts to wobble is scary
again. So is every spin in an atmosphere. A little roll around the long side of a ship that spins end over end doesn't matter. A long ship that tumbles very steadily without a crash still looks like a centrifuge.

- The crew talks when a ring begins to turn, when the spin is steady and when it stops. A ship that turns as a whole only has the last two.
- Each of those comes at most once per minute. While it turns there are at most 4 small talks per spin. The radio amount doesn't
  change that.
- The first small talk comes 30 s after the spin counts, the next ones 3 to 4 minutes apart. Time warp hides the spin, but when it is
  back within 5 minutes the wait and the maximum go on. News waits up to 45 s for free air (`SpinWait`).
- When the crew sits in the hub, the empty cabins of the ring are measured. The spin doesn't scare anybody then, and the crew talks about
  what they see and not about gravity (`spin_hub_*`). A steady tumble with the crew in the middle and an empty cabin far out looks the same.
- A probe has the same moments with beeps and Mission Control. There its own core or an empty cabin is measured.

KSP.log says when Lonapse sees a centrifuge, of which kind and with how much gravity. It also says once why a spin with enough
gravity doesn't count, after 40 s. The limits are guesses until they are flown.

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

## Tourists about their flight

[TouristWatch.cs](../../src/Flight/TouristWatch.cs) picks the moments: a liftoff, space, an orbit, another world, a docking, a lost part and a
landing or splashdown. [ChatterDirector.Tourists.cs](../../src/Director/ChatterDirector.Tourists.cs) plays one `tour_...` scene for it.

- One moment waits at a time and the newest one wins. The same kind of moment rests 180 s, and the radio amount does not change that.
- The calls of the crew come first. A moment that waits too long, or that is no longer true, is dropped with a line in the log.
- After a landing the scene takes the place of one celebration, so there is not more talk with tourists aboard.
- With a crew aboard a tourist talks to the crew, or the other way around. Two tourists can also talk to each other.
- A ship with only tourists and a probe uses `probe_crew` with the name of the event as topic. A probe without tourists says nothing extra.

## Flight log

[FlightLog.cs](../../src/Flight/FlightLog.cs) keeps one trip per kerbal and one per probe. It is meant for the debriefs at the Space Center.
`FlightLogWatcher` writes it during a flight and `FlightLogModule` keeps it in the save. It must never live anywhere else: a revert
or a quickload then takes the log back together with the rest of the game.

Only a recovery or a death finishes a trip for a debrief. Going to the Space Center does not. When KSP clears the launch site for a new
launch the trip ends without one. From the Space Center itself KSP sends the same event for both, so there it counts as a recovery.
A probe that docks gets another vessel id sometimes, and then its trip ends as gone.

## Talk at the Space Center

[SpaceCenterTalk.cs](../../src/Director/SpaceCenterTalk.cs) plays the debriefs and the contract results. `LonapseAddon` only exists in a
flight, so this addon has its own voice channels and subtitles. It looks in the flight log once a second and never starts because
the player arrives at the Space Center. A flight that still goes on has no finished trip, and a trip that was talked about has `told`
in the save. KSP saves at the recovery, before the talk, so the heard flights are also in `PluginData/played.txt`. Otherwise a player who
quits after the talk hears it again.

[Debrief.cs](../../src/Director/Debrief.cs) is pure code. It decides which flight is next, what of it is worth talking about, and picks
the lines. A talk has at most two topics, ten lines and one number. Everybody who came home in one recovery shares one talk. A probe
without a crew gets topics of its own (`probe_...`). When somebody of the crew died, the talk is only about them. A loss without a
recovery gets two lines of Mission Control, and it waits as long as crew mates still fly.

Tourists did not fly the ship, so they never get a question for the crew. The crew talk leaves them out, and one tourist gets a word
instead of the second topic (`tour_guest`, or `tour_faint` and `tour_panic`). A flight with only tourists uses the `tour_...` topics.
What only a crew does, like an experiment or a record, has no version for them. KSP takes a tourist off the roster when the contract is
done, and the talk comes after that. So the trip keeps the job, gender and character of a kerbal, and the voice comes from there.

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

[FlightHistory.cs](../../src/Flight/FlightHistory.cs) keeps the counts and bests, in the same save node as the log. The last flights stay in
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

## Director Mode

What a player can do with it is in [DIRECTOR.md](../DIRECTOR.md). The code is in `src/Studio` and
`src/UI/SettingsWindow.Director.cs`.

- `SceneStage` plays a scene. It lives outside `LonapseAddon`, because a quickload, a revert and a switch to a far vessel
  destroy the addon. It keeps the sound of every line, so all takes sound the same.
- A scene that is on closes the gate of the normal talk. Ship sounds, suit sounds and cockpit warnings go on.
- `SceneTiming` works out when the lines of a step start, and `SceneScript` holds the lines. Both are tested offline.
- `SceneSubtitles` makes the `.srt` of a take. `SceneStage` keeps when every line was really heard.
- `SceneLibrary` reads and writes the scene files in `LonapseDirector`.
- A line with an emotion sets `directed` on the face in `FaceDriver`. Stress, G force, a mood and mourning then don't
  change that face.
