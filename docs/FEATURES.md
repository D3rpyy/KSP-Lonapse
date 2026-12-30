# Everything Lonapse does

The [README](../README.md) has the short version.

- **Crew and Mission Control talk.** Each kerbal has a voice and a temperament. This is a new mechanic called stress. Stress comes from G force, spin,
  heat, fuel, a hard landing and so on, and every kerbal reacts in their own way. A brave pilot can stay calm while a
  nervous scientist panics easily.
- **Callouts.** The crew will call out when staging, parachutes, full throttle or throttle cutoff happens. They will also call out during docking maneuvers or when they do a science experiment.
- **Mission moments.** Mission Control and the crew talk on the launch pad, right after liftoff, when you reach a stable orbit, when the last stage runs low on fuel, when the heat of an entry builds up and when you are back home after a trip to space. When your probe crashes, Mission Control notices that too.
- **Cabin intercom.** With two or more kerbals aboard they chat among themselves now and then with some jokes. Jokes about floating around the cabin only come up in space.
- **The radio sounds like a radio.** Quindar tones on Mission Control, static that follows your CommNet signal (or
  RemoteTech), reentry blackout, a delay on the answers far from Kerbin and dropouts on a weak link. The crew sounds like they are talking through a headset, with a little cabin noise behind the mic. On EVA you hear the short resonance of the helmet. Mission Control has a fuller voice with the quiet control room behind it, and a narrower sound when the link gets weak. You can set the hiss and crackle with "Radio static" in the Sound tab. At 0% the static is silent. This way the radio follows your connection with the KSC.
- **Probes.** Each (vanilla) probe core has its own beep voice with moods (happy, curious, scared, sleepy and more). Mission
  Control checks in, reacts to staging, burns, landings and docking, and notices when the batteries run low.
- **Probes and crew together.** A crewed vessel with a probe core gets small cabin chats: the probe beeps a report and
  a kerbal answers, often in their own way (the engineer checks the wiring, the scientist wants the data again). This
  also works with only one kerbal aboard. You can turn it off in the Probes tab.
- **EVA suit radio.** Breathing in the helmet that speeds up when you run, short check-ins with Mission Control and a
  few words when your kerbal falls over. The suit relays through a ship nearby.
- **Cabin sound in IVA.** Fans and a soft hum in the cabin while you look through a kerbal's eyes. The cabin rattles while the engines thrust. When the batteries run flat, the fans power down.
- **Cabin stereo.** In IVA you can hear the crew from where they sit, also while you float around with FreeIva. You can turn it off in the Sound tab. It works best with headphones.
- **Animated talking kerbals.** Jaws move when a Kerbal talks and the others turn their heads to the speaker. This is visible in EVA, IVA, in
  command seats and in the portraits while flying.
- **Animated faces with eyelids and expressions.** Kerbals have eyelids and eyelashes. They blink, squint and look scared, bored or happy, depending on what they say and what happens in the flight. Every kerbal shows it in their own way.
- **Debriefs at the Space Center.** After a recovery the crew and Mission Control talk about what was special about that flight, like a first landing or a record. Probes get one too.
- **Rovers.** The crew or the probe reacts to bumps, jumps, broken wheels, rollovers and the distance you drove.
- **Stranded crews.** Kerbals who lost their ship look for another ship or a base nearby, and greet the ship that comes to pick them up.
- **Launch countdown.** Press Alt+C on the pad and launch control counts you down (well, up. It is reversed after all). If you want a real countdown from 10, pick Down in the General tab.
- **Director Mode.** Write a custom dialogue scene and play it line by line. See [Director Mode](DIRECTOR.md).
- **Planes.** Mark a vessel as a Plane and the crew stays relaxed in normal flight, without the rocket talk. Most planes are recognised by themselves.
- **A tower for planes.** It clears you for takeoff and landing, and takes a go-around calmly. The airfields on Kerbin and the runways of Kerbal Konstructs have their own.
- **Cockpit warnings.** Planes call pull up, stall, wheels and more, and read out the height on landing. You can use your own sounds.
- **The crew reads the numbers.** An engineer reads the numbers when available. Otherwise, a second kerbal reads the height and speed while the first flies, like on Apollo. They do it for landings, suicide burns, docking, maneuvers, reentry and EVA. Mission Control reads for probes and for a lone kerbal who isn’t an engineer.
- **Real screams.** The crew screams, gasps and whimpers with recorded voices when it goes wrong, and you see it on their faces. After a crash the survivors and Mission Control talk about what happened.
- **Stations and bases.** These get regular check-ins from mission control on a larger interval. The crew will still joke on the intercom though.
- **Runtime dialogue.** Piper speaks crew and Mission Control dialogue while you play, including names and live values. Category tables in `Phrases/Crew` and `Phrases/Probe` contain the dialogue. The launch countdown uses twelve pre-generated clips so it can start immediately and keep its timing. Runtime speech runs on Windows and Linux.
  - **Names.** Mission Control ends a line with the name of the kerbal who just spoke or with your vessel's name, and kerbals on the intercom call each other by name. A planet from a mod is called by its real name.
  - **Real numbers.** Now and then Mission Control reports your orbit, altitude, speed, fuel, battery, the next burn, the mission day, funds, science or reputation. Low over the ground it reads your height and descent speed, on a docking approach the distance to the target. After science it says the points, after a contract the funds.
  - **Crew history.** Mission Control knows your kerbals' careers: a first flight, the tenth mission, a first time at Duna, a landing here before, or their level. Two kerbals can chat about it too.
  - **Crew chats with live values**, some only for the right jobs, like a pilot and an engineer talking about the fuel.
  - **The voice says what the subtitle shows.** For lines whose subtitle fills in a word (a lost thing, a food, a part, a name), the voice speaks that exact version.
  - **Your own lines.** Add a category file under `Phrases/Crew/` or `Phrases/Probe/`, or a mod table under `GameData/YourMod/Lonapse/`. Both use the [same format](API.md#one-alternative-per-row). Use Reload lines after editing. Speech waits briefly for synthesis and skips a line if it cannot be prepared.
- **English or Spanish subtitles** with a colour per speaker. Each alternative row pairs the spoken line with its subtitle. The number of subtitle lines, their size, width and position are fully customizable. Turn on **Avoid stock flight UI** under Subtitles and they move down when you close the navball and back up when you open it.
- **RPM Comms screens** show the subtitle log, including Cyrillic and Chinese names. Chinese glyphs use two character cells to stay readable. The ENTER button starts or stops the launch countdown.
- **Lots of dialogue.** Every Crew and Probe category has at least 200 distinct sentence templates, with paired spoken alternatives and contextual conversations. Shared bilingual fragments add more variations. The mod remembers which ones you heard, also after a restart, so you hear the rest before one comes back.

## Good to know about the settings

- Volume sliders run from 0 to 100%. The maximum gives twice the gain of the 100% from older versions.
- Settings are saved in `GameData/Lonapse/PluginData/settings.cfg`.
