# Test flights for the flight log and the eyelids

Tick a box when it works. If it doesn't, write down what you did and keep `KSP.log`.

## Eyelids

Debug tab, Eyelids. Do it with a man and a woman aboard.

- [x] A calm face has a soft rim around the eyes. No seam, jagged edge or gap where it meets the face, also from the side.

- [x] The rim goes along with the cheeks in a big grin and a scream. The rim and lids are not stretched to another place.

- [ ] The same with a slim suit, in the ship and on EVA. `KSP.log` says "is the baked one" for that suit.

- [x] Women have winged lashes, men a thin smooth line. No painted lash of the stock texture shows next to them.

- [x] Test every pose. The name of the pose is in the status line, and the eyes fit it.

- [x] Hold the lids at 1. No white or pupil shows, and the green matches the head, in light and in shadow.

- [x] Look through the eyes of a kerbal (IVA) with the lids held at 1. Nothing floats in front of the camera, and the other kerbals still have lids.

- [x] EVA with the helmet on and off, a kerbal in a command seat, and another suit.

- [x] Two kerbals on EVA. Both have lids, also after switching between them. `grep "Eyelids: outside" KSP.log` says what is shown.

- [x] A badass has normal eyes in rest and looks less scared than the others.

- [x] EVA: the lids show while standing, walking, on a ladder and after falling over. A man and a woman.

- [x] Turn a kerbal on EVA to the sun without a helmet. They squint.

  A real flight: a stern squint at high G, wide eyes in a fall, shut eyes after passing out.

- [ ] Lose a part, and lose a kerbal. The others blink and stare, or shut their eyes for a moment and look sad.

- [ ] Land well. The crew gives a long blink of relief.

- [ ] Debug tab, Test every emotion. All ten look different, also in a small portrait. Doubtful looks clever and not broken. Focused looks calm and angry looks angry.

- [ ] The same test in a quiet ship on the pad. The mouth moves in the portrait and in IVA too, not only on EVA.

- [ ] The mouth glides in and out without a snap, and closes again after the line.

- [ ] The pupils get tiny for scared and big for excited, and stay on the eyeball when the kerbal looks around.

- [ ] No bags under the eyes in any emotion.

- [ ] Watch the portraits for some minutes with talk and moods. No head jumps from one side to the other.
- [ ] High G. Both lids squeeze and the lower one closes too.
- [ ] A rocket with a capsule as root and a cockpit under it, launch and come down. No tower and no cockpit warnings.
- [ ] Somebody excited talks. The mouth does not open too wide.

- [ ] After a happy line the face stays happy for a while, and the same for worried, sad and angry.

- [ ] Debug tab, pick an event under 'Something happens' and let it happen. The face changes without a line and stays that way.

- [ ] Launch, reach orbit and land with the radio off. The crew still shows it.

- [ ] Let the power run low. They stay worried until it is back. A badass gets angry.

- [ ] Coast for about eight minutes, or warp. Most of them look bored. A chat cheers them up for a moment and then they look bored again.

- [ ] Coast much longer. Their eyes almost fall shut. Start the engine, stage, or plan a maneuver, and they wake up.

- [ ] Warp to a maneuver. They look focused about a minute before it.

- [ ] A probe that lost parts beeps scared for a while.

- [ ] The same test with 'Show the test like a listener'.

- [ ] Listen to a few chats on the pad and in orbit. The eyes fit the line, and the Debug tab says 'table' or 'automatic' for each.

- [ ] Plain lines have a small smile, not the big grin of before.

- [ ] Mission Control says something good or bad. The whole crew shows it, also in an EVA suit.

- [ ] A probe that talks changes nothing for the probe. A kerbal who talks to it shows the emotion of its own line.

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

# T
