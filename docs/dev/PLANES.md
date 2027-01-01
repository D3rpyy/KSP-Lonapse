# Planes

The tower, the cockpit warnings and the crew of a plane. Back to the [developer notes](../DEVELOPMENT.md).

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

The debug overlay shows `mode: plane`. The rules are in [PlaneWatch.cs](../../src/Flight/PlaneWatch.cs).

## Helicopters

A helicopter has the radio and the tower of a plane, but it can't glide and needs no runway. [HeliWatch.cs](../../src/Flight/HeliWatch.cs) decides
which one it is and doesn't look at the vessel type, because KSP picks that by the cockpit and players change it. Only a Station or a Base never is one.

- On the ground it is a helicopter when a rotor with blades points up, also before the motor is on. In the air it also becomes one after its rotor
  carried it for 2 s. A tiltrotor is a plane again 2 s after its rotors point forward.
- Breaking Ground rotors and the ones of Firespitter and Airplane Plus are read by what they are. A rotor that uses the normal engine of KSP is only known by
  the words rotor, heli or copter in its name, title or tags. Without one of those it stays a plane, like a jump jet.
- With other engines that can push more than 30% of the weight it has to fly on its rotor first. So a rocket with a small helicopter aboard stays a rocket.
- A Rover, Lander or Relay that has wheels with a motor has to fly on its rotor first too, because a rover can carry a small helicopter. After a
  landing it is a rover again when the rotor stands still.
- Anywhere within 3 km of the middle of an airfield counts as the airfield, so the launch pad and the roof of the VAB too.
- No V1, no rotate, no stall warning and no lines about wings or runways. Those have `heli=0`.
- When its rotor stops in the air the crew reacts as in a ship without an engine, with lines of its own (`no_engine=3`). A tail rotor that still turns
  doesn't count. A rotor without blades doesn't either.
- A probe helicopter has the same with beeps and Mission Control.

KSP.log says "Helicopter mode on", and the debug overlay shows `mode: helicopter`. None of this is tested in game, and all the limits are guesses.

[BladeWatch.cs](../../src/Flight/BladeWatch.cs) follows the blades of the rotors that point up. Only a blade that KSP reports as broken or destroyed
counts as lost, so folding and undocking do not. A lost blade is no mayday. The crew says it (`blade_lost`), and Mission Control or the tower tells
them to land. That happens at most twice per ship. With at least half of the blades gone the rotor only counts as dead while the ship falls faster than
8 m/s for a second, because some helicopters still fly then (`no_engine=4`). This only works for Breaking Ground, where every blade is a part.
A Firespitter rotor is one part with its blades.

## Cockpit warnings

[PlaneWarnings.cs](../../src/Flight/PlaneWarnings.cs) decides what a plane says and has no KSP code, so the tests fly simulated
planes through it. [CockpitWarnings.cs](../../src/Flight/CockpitWarnings.cs) reads the vessel and plays the sounds. The limits are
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

## Plane radio

[PlaneRadio.cs](../../src/Flight/PlaneRadio.cs) decides when a plane calls: takeoff, handoff, approach, final and go-around. It has no KSP code and
the tests fly it. [ChatterDirector.Planes.cs](../../src/Director/ChatterDirector.Planes.cs) plays the exchange from
`Phrases/Crew/planes.tsv`. The tower has a radius of 16 km around the space center, up and sideways, and lets go at 18 km. Inside it
the tower plays `tower_*`, speaks every other line Mission Control would have (`RuntimeDelivery.TowerOnAir`), and small talk with
Mission Control and its reports stop. Leaving the radius plays `tower_handoff`, then the same
pilot calls Mission Control with the altitude (`plane_checkin`). The tower keeps the air until that call. Outside it is all Mission Control with
`plane_*`. `towerRadio` off gives everything to Mission Control.
On the way in it goes the other way around: `control_handoff`, then `tower_checkin`, and Mission Control keeps the air until that.
The approach and "runway in sight" calls wait for that first call (`CheckingIn`), unless the plane is already below 300 m.
A plane that flies toward the space center calls earlier: about 3 minutes out, so 25 to 50 km depending on its speed. If it turns
away for 4 km, the tower lets go again.

[AirFieldFinder.cs](../../src/Flight/AirFieldFinder.cs) lists the airfields of the home world: the space center, KSP's launch sites with an airfield
and the open Kerbal Konstructs sites of the category Runway, read through reflection. [AirFields.cs](../../src/Flight/AirFields.cs) picks the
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

A probe has nobody who can call a tower. [ChatterDirector.ProbePlanes.cs](../../src/Director/ChatterDirector.ProbePlanes.cs) uses the same
`PlaneRadio`, but Mission Control stays the one who talks and speaks for the tower. There are no handoffs and no final call.

### Landing rating and mayday

[PlaneMoments.cs](../../src/Flight/PlaneMoments.cs) decides both, for a crew and for a probe. [ChatterDirector.Moments.cs](../../src/Director/ChatterDirector.Moments.cs)
plays them.

- The rating uses the sink speed just before the wheels touched, the hardest touch when the plane bounced: below 1.5 m/s, 3.5 m/s,
  7 m/s and harder. It comes when the plane has slowed down. A wreck gets none.
- A mayday for an engine: a jet without fuel, a failed engine, or nothing left that can push. Not for a jet that only lacks air, a burnt out
  solid booster, above 15 km or for a plane that already glided. It can not tell a planned landing without fuel from an emergency.
- A mayday for damage: a part broke off and the vessel lost parts within a second of it. A wing, a control surface or an engine is
  enough, of other parts it takes three. A decoupler breaks nothing, so it should not count. That is not tried in the game.
- The mayday goes before the other calls of the plane and waits up to 25 s for a free radio. Once per flight.

### Crew callouts

[ReadoutRules.cs](../../src/Flight/ReadoutRules.cs) has one reader for each part and no KSP code, so the tests can fly them. Each gets the state of the
ship every frame and answers with calls. [ChatterDirector.Readout.cs](../../src/Director/ChatterDirector.Readout.cs) reads the ship, picks who says it and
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

[GroundWatch.cs](../../src/Flight/GroundWatch.cs) says when a ship has landed (it was above 200 m and stands still for 5 s) and when it left
(it stood there for 10 s, is 80 m up and its path goes higher than 2 km). Falling again makes it a hop, and a jump in height is a teleport. [ChatterDirector.Ground.cs](../../src/Director/ChatterDirector.Ground.cs) plays `land_party`,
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

KSP has no event for a fuel transfer. [PumpWatch.cs](../../src/Flight/PumpWatch.cs) compares the tanks twice a second: one goes up while another
goes down by at least as much. An engine, a drill or a launch pad that fills the ship never looks like that.
[ChatterDirector.Fuel.cs](../../src/Director/ChatterDirector.Fuel.cs) plays `refuel_open`, `refuel_done` and `tanks_move`.

- Another ship begins at a docked port or a claw. Ports that were put together in the editor are one ship, and so is a docked stage that
  never came loose. Two modules of a station that docked to each other count as two ships.
- Filling one tank after another is one refueling. It ends after 12 s without any flow. After that nobody talks about it for 3 minutes.
- The talk waits 20 s for free air and is dropped near a burn, while the crew reads numbers, in a time warp and after a crash.
- A hose of a mod that doesn't dock the ships is not seen. Nothing happens for the fuel pack of a kerbal outside either.

### Talk about the flight

[FlightWatch.cs](../../src/Flight/FlightWatch.cs) and [LateBurn.cs](../../src/Flight/LateBurn.cs) have the rules and no KSP code.
[ChatterDirector.FlightTalk.cs](../../src/Director/ChatterDirector.FlightTalk.cs) reads the ship and plays the lines. All limits are reasoned, they are not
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

[FrameWatch.cs](../../src/Core/FrameWatch.cs) logs `Slow frames:` at most every 15 s when a frame in flight took more than 50 ms. The line has the
time that Lonapse used in the worst one and whether the game collected garbage. The audio threads and Piper are not in that time.

### How scary the ground is

`StressModel.StopDanger` compares the height with what full thrust needs to stop the ship, plus one second. Below half of the height there
is no fear, at 95% it is complete. Without a lit engine, with too little thrust or too little fuel the old rule counts alone. Open
parachutes change nothing here. `DcMath.StressRate` lowers a radio amount above 1x to its square root when the stress rises to 0.6.

### Critical phases

`CriticalNow` in [ChatterDirector.Rocket.cs](../../src/Director/ChatterDirector.Rocket.cs) is true for the takeoff roll and the first 12 s in the
air, a landing below 600 m with the wheels down, the roll after it, the first seconds of a launch and the last 15 s before a rocket
touches down. There is no small talk and there are no reports then. A chat that runs into it stops after its line. Radio calls,
callouts and warnings go on.

### The crew during a launch

[LaunchCalls.cs](../../src/Flight/LaunchCalls.cs) decides the calls of a rocket from the pad: clear of the tower, Mach 1, past max Q and out of
the atmosphere. Before that comes the pad exchange, then `rocket_ready`, then `rocket_poll`. A countdown pauses it, and
a liftoff ends it. `launchCalls` off turns all of it off.

### The crew during a takeoff

[TakeoffCalls.cs](../../src/Flight/TakeoffCalls.cs) decides the calls, [ChatterDirector.Takeoff.cs](../../src/Director/ChatterDirector.Takeoff.cs) speaks them on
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
