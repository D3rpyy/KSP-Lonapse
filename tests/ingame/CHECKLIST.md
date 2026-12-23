# Test flights for the flight log and the eyelids

Tick a box when it works. If it doesn't, write down what you did and keep `KSP.log`.

## Eyelids

Debug tab, Eyelids. Do it with a man and a woman aboard.

- [ ] A calm face has a soft rim around the eyes. No seam, jagged edge or gap where it meets the face, also from the side.
- [ ] The rim goes along with the cheeks in a big grin and a scream. The rim and lids are not stretched to another place.
- [ ] The same with a slim suit, in the ship and on EVA. `KSP.log` says "is the baked one" for that suit.
- [ ] Women have winged lashes, men a thin smooth line. No painted lash of the stock texture shows next to them.
- [ ] Test every pose. The name of the pose is in the status line, and the eyes fit it.
- [ ] Hold the lids at 1. No white or pupil shows, and the green matches the head, in light and in shadow.
- [ ] Look through the eyes of a kerbal (IVA) with the lids held at 1. Nothing floats in front of the camera, and the other kerbals still have lids.
- [ ] EVA with the helmet on and off, a kerbal in a command seat, and another suit.
- [ ] Two kerbals on EVA. Both have lids, also after switching between them. `grep "Eyelids: outside" KSP.log` says what is shown.
- [ ] A badass looks cool in rest and not angry.
- [ ] Turn a kerbal on EVA to the sun without a helmet. They squint.
- [ ] A real flight: a stern squint at high G, wide eyes in a fall, shut eyes after passing out.
- [ ] Lose a part, and lose a kerbal. The others blink and stare, or shut their eyes for a moment and look sad.
- [ ] Land well. The crew gives a long blink of relief.
- [ ] Turn Eyelashes off and on, then Eyelids. The stock face comes back.
- [ ] Switch ships, stage and dock a few times. No errors from Eyelids in `KSP.log`.

## Flight log

Debug tab, Show the flight log window. It stays open at the Space Center and in the Tracking Station.
`grep "Flight log" KSP.log` shows every start, end and load.

- [ ] On the pad there is no trip. After the launch everybody aboard has one.
- [ ] Reach orbit, go back to the Space Center. The trip is still going on. Fly the ship again and it continues.
- [ ] Revert to launch. The trip is gone until you launch again.
- [ ] Revert to the VAB and leave to the Space Center. The trip is gone.
- [ ] Quicksave, land, load the quicksave. The landing is gone from the log.
- [ ] Quicksave, quit the game in the flight, start it again and load the quicksave. The log is as it was in that save.
- [ ] Recover a ship from the flight, and one from the Tracking Station. Both show up under finished as recovered.
- [ ] Leave a ship on the runway, launch another one from the SPH and let KSP clear it. No finished trip for the first one.
- [ ] Kill one of two kerbals. That trip is finished as lost, the other one goes on with mate_lost. Revert, and both are back.
- [ ] EVA to another ship and board it. The trip goes on with the new ship.
- [ ] Fly a probe and recover it. The probe has its own trip.

# Test flights for 1.2.0

- Experiments callouts run twice

- When the craft is definitely about to crash it still tries to run numbers

- Female voices sound deeper on intercom than radio

- During a  maneuver burn, no jokes should be made, this also goes for slightly before the burn as to not have any overlap

- The orbit callouts seem broken? Sometimes they play multile times

- Timewarp may break the maneuver countdown

- The docking speed callout seems wrong, speed was 2.1 but said closing at 0.5

- If the docking port is not directly infront of the aircraft, the move to the right might be meant as backward/forward. I didnt see any backward/forward lines playing. There should be a clea check that checks whether the target docking port is left/right front/back based on any rotation of the source docking port.

- There seems to be no lines for a good dock, capture clamp doesnt play

- Switching to another vessel mid-docking sequence breaks all the lines, and instead other chatter plays

- They seem to think they are maneuvering when switching back from another vessel

Tick a box when it works. If it doesn't, write down what you heard and the time in the flight, and keep `KSP.log`.
Everything that `tests/run.sh` can check is off this list, see the bottom. What is left needs the real game.
Flight 1 to 4 matter most.

After each flight, this shows what was said and what was skipped:

```sh
grep "Readout:" KSP.log
```

## Screams

`grep "Scream" KSP.log` shows every scream, how high it was and who did it.

- [x] Drop a capsule without a parachute. Everybody aboard screams on the way down, nobody says a normal line anymore, and static cuts the last one off.
- [x] That scream is one long one per kerbal. No silence and no restart before the ground, also from high up. It does not sound like a loop.
- [x] Open the parachute while they scream. The screams fade out after about a second.
- [x] The same with a parachute that opens in time. Nobody screams.
- [x] Land with a late burn that works. Nobody screams.
- [x] Fall on the Mun with a working engine and far too little fuel to stop. They scream, also while the engine burns.
- [x] The same with armed parachutes on the Mun. They still scream.
- [x] Fall with engines that work and a low throttle. No "Brake now" cuts the screams off, and no ping or blip plays through them.
- [x] Mission Control keeps calling while they scream, and can be heard over it. Without a signal it is silent. The same with a probe.
- [x] Fall from high up with a little fuel left and no parachute. They say high up that it is not enough, keep talking about it, and scream in the last seconds. The same with a probe. With enough fuel they do not say it.
- [x] Hang a heavy ship under one small parachute. They scream before it hits the ground. Under enough parachutes they stay quiet.
- [x] Fall at Kerbin with an engine that is too weak to stop and no parachute. They scream.
- [x] Let a ship tumble out of control for a few seconds. One shaky scream.
- [x] Break off a part in flight. One yelp, and the mayday or the talk about the part still comes.
- [x] The same fall with only Jeb aboard. He stays cool and only screams in the last second.
- [ ] Let a probe fall to its crash. One "[beeps in panic]" subtitle that stays, and the lines of Mission Control can be read next to it.
- [x] Crash a probe. It shrieks with its own beeps.
- [x] Let them scream and then save the ship, for example with the parachute at the last moment. After a few calm seconds somebody says that it was scary. After a real crash nobody does.
- [x] The same with a probe.
- [x] Land without a scream, and land after one. The talk after it fits what happened.
- [x] Fly a plane into a mountain. The whole crew screams in the last second. Turn away in time and they stay quiet.
- [x] Land at the KSC between the buildings. Nobody screams.
- [x] Stall a plane high up. One gasp, also with the cockpit warnings off.
- [x] Crash with six aboard and the volume low. Nobody is louder than the rest, and all of them stop at the crash.
- [x] Stop a landing burn at the last moment. Somebody gasps in the cabin.
- [x] Land hard without breaking anything. A gasp. A normal parachute landing gives none.
- [x] Break off a part and fly on. After a few quiet seconds somebody whimpers.
- [x] Crash with survivors. A whimper on the radio, before they talk about it.
- [x] Do the hard landing with a probe. One startled chirp.
- [x] Debug tab, the six scream buttons, with the portraits and in IVA. The mouth opens wide without going through the chin, the face is scared and the head goes back. With a whimper it goes down. Afterwards everything goes back to normal.
- [x] The same four scream buttons, now the arms. They go up and wave, do not go through the helmet and come back down. Also on EVA. On a ladder the hands keep holding on. With "Flail the arms while screaming" off they stay still.
- [x] The men, the women and different kerbals sound like themselves, and not too loud next to the normal voices.

## Flight 1. To orbit, with two kerbals

- [x] Run one experiment, then the same one again, then ten at once. Each time there is one talk, and the second time they know they have it. (they mention it twice now)
- [x] Plan a burn. The countdown fits the start time on the navball, also with the navball folded in. No jokes from about 75 s before it until it is over.
- [x] In the count to the burn the subtitle shows one number at a time, together with the voice. Once with the subtitle time set to 10 s. The numbers don't pile up and the last one stays.
- [x] Run the goo, the barometer and a crew report a few times each. The talk is always a real science talk, never a short line like "Data stored." with a beep. With a probe Mission Control always talks about the experiment too.
- [x] Change the node close to the burn and run an experiment. Both still get their talk.
- [x] Time warp in the middle of the count of five. It stops, and nothing old is said after the warp.
- [x] Warp through a burn and leave the node there. The small talk comes back within a minute.
- [x] Listen to a woman on the intercom and on the radio. She sounds equally high.

## Flight 2. Docking

- [x] The speed they say fits the navball while you fly straight at the port.
- [x] Switch to the other ship halfway and back. The numbers go on and nobody starts small talk.
- [x] Dock softly. "Capture" comes at the clamp, then one talk about it. Also with a probe.
- [ ] Pump fuel to the other ship, two tanks after each other. One talk at the start and one about 12 s after it stops. Once with a probe too.
- [ ] Pump fuel to another tank of your own ship. They say something about it, and nothing about another ship.

## Flight 3. Back home, with RealChute

- [x] Open the drogues and later the main parachutes. Both get a callout, and before the main ones they tell you to open them.
- [x] `KSP.log` has a line "Parachutes of RealChute.Parachute" with three times True. With FAR and without RealChute it has "RealChuteFAR" in it.
- [x] Under the main parachute there is one height line, no countdown.

## Flight 4. Crashes

- [ ] Crash with survivors at a radio amount of 4x and wait four minutes. Six conversations about the wreck at most, then it is quiet. With a probe four at most.
- [x] Run an experiment and crash right after it, so that the ship breaks in pieces. They call the crash and don't talk about the science. Once with a probe too.
- [x] Drop a booster with fins or an engine from a flying plane. No mayday. Break a wing off and there is one.
- [x] Stage and press the gear key during that mayday. The mayday goes on.

## Flight 5. The Mun

- [x] Suicide burn out of a low orbit. Light it on "now" and it stops above the ground.
- [x] The same toward a mountain or a crater wall, still with a lot of sideways speed. "Now" comes earlier and the ship stops above the slope.
- [x] Fall too fast to stop. They shout, but nobody reads heights or speeds anymore.
- [x] Land well. Mission Control says the name of the Mun before or between the celebrations. Once with a probe too.
- [x] Let the ship fall over after the landing. They say something about it, and nobody celebrates.
- [x] Go outside with nobody left inside. Mission Control reads it.

## Short checks

- [x] Fly a probe plane and run out of fuel. It beeps for help and Mission Control answers.
- [x] Land a probe with heights in feet and a long light delay. The subtitle of the beep still shows the number, like "[beeps 500]".
- [x] Pick space as the countdown key in the settings. The ship doesn't stage, and the keys work again after it.

## Covered by tests/run.sh

You don't have to fly these. The tests run our own code with made-up flights and ships. They can't show that KSP gives the
numbers we expect, or how it sounds.

- Docking: left, right, up, down, forward and back for a port that points any way, the speed toward the port, parking next to a station.
- Parachutes: drogues, main ones, armed ones and unsafe ones, of KSP, RealChute and FAR.
- Burns: the countdown, the start time of the navball, a missed node, a second node, a second burn in orbit.
- Plans: deleting a flown node, switching ships and back.
- Falling: too fast to stop, the last moment of a suicide burn on 26 bodies of stock, larger packs and the real solar system, over hills, plateaus and valleys, without pointing retrograde, out of fuel, in an orbit that holds.
- Height: over deep water and on worlds with ground below zero.
- Pumping fuel: which tank is on which ship, when it counts and when it stops.
- Low fuel with separation motors or an escape tower in a later stage.
- Low flight, a ship that fell over, a satellite without an engine.
- Crash calls when the game switches to another piece of the wreck, and everything that has to wait for a mayday.
