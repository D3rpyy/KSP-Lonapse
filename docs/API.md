# Lonapse API and dialogue format

If you want Lonapse to talk about something your mod does, copy [LonapseWrapper.cs](api/LonapseWrapper.cs)
into your mod and change its namespace. You can then call it when something happens. Your mod does not need
`Lonapse.dll` as a reference. If Lonapse is missing, the wrapper returns false and your mod keeps working.

New to the tables? Start with [Writing your own lines](WRITING_LINES.md).

The API version is still **1**. For probe parts, voices and Module Manager patches, see
[ModuleLonapse](ModuleLonapse.md).

## Calling the API

The calls below work with [example_mod.tsv](api/example_mod.tsv). Copy that file to
`GameData/YourMod/Lonapse/example_mod.tsv` and import `System.Collections.Generic` in your code.
The [examples README](api/README.md) has the setup notes for each file.

```csharp
LonapseWrapper.Trigger("examplemod.repair_done", vessel, kerbal,
    names: new Dictionary<string, string> { { "x_part", "la antena|the antenna" } });

LonapseWrapper.Trigger("examplemod.supplies_low", vessel, kerbal,
    numbers: new Dictionary<string, double> { { "x_days", 4 } });
```

The first call reports a repair and gives the part a Spanish and English name. The second reports how many days
of supplies are left. Replace `examplemod` in both the code and the table when you use this for your own mod.

An event name has the form `yourmod.event`, in lowercase, with letters, digits and underscores on either side
of the dot. `vessel` is where it happened. Pass null to use the active vessel. `kerbal` is the
`ProtoCrewMember` who did it. Pass null if Lonapse should choose someone.

Numbers and names are optional. Their keys start with `x_`, like `x_days` and `x_part`. The TSV uses those values
as `{x_days}` and `{x_part}`. Numbers are spoken in Spanish and shown as digits. A name can be `"English"` or
`"Spanish|English"`. The pipe here separates the two languages in an API value. Each dialogue alternative in a
TSV still needs its own row.

Call the wrapper from the main thread. `Trigger` returns true when Lonapse accepts the event. It can then wait
for a free radio turn, up to 90 seconds. A false result means Lonapse cannot take it, for example because it is
unavailable, the lines are missing, the event is muted or cooling down, or the vessel is too far away.

Only the active vessel and vessels or crew within 2.3 km take part. If you give a specific kerbal and that kerbal
becomes unavailable, another kerbal does not take over their conversation. Mission Control can still answer.
Experiments, deployed devices and contracts registered in a table play through their own events. Do not call
`Trigger` for those registered topics.

The wrapper also gives you these checks:

- `Installed` tells you whether Lonapse is installed.
- `Available` tells you whether it is running in flight and enabled.
- `ApiVersion` returns 1, or 0 when Lonapse is missing.
- `HasLines(eventId)` checks whether lines for that event have loaded. Use it after the first flight scene loads.
- `Cancel(eventId)` removes an event that is still waiting. It does not cut off speech or start a cooldown.

You can find accepted and dropped events in `KSP.log` under `[Lonapse] Mod event`.

## File locations

All dialogue uses the same TSV format. Put your files in the folder that fits them:

- `GameData/Lonapse/Phrases/Crew/*.tsv` contains the shipped crew and Mission Control lines.
- `GameData/Lonapse/Phrases/Probe/*.tsv` contains the shipped probe lines and crew conversations with probes.
- `GameData/YourMod/Lonapse/*.tsv` is for your mod's events, conversations, replies, registrations and settings.
- `GameData/YourMod/Lonapse/Probe/*.tsv` is for your mod's probe dialogue.

The filename helps you find the lines. The fields inside decide when and how they play. The shipped files use
`intercom_chatter.tsv` and `radio_chatter.tsv` for routine conversations, `events.tsv` for event conversations,
`eva_flag.tsv` for everything outside on EVA, and `docking.tsv` and `landing.tsv` for those parts of the flight. Replies sit beside the reports they answer.
Shared replies are in `reports.tsv` and still use `trigger=reply`.

## Emotions

A kerbal shows an emotion while it says a line, and the others aboard show a softer one that fits. They also react to
what Mission Control says. You don't have to do anything for that. Lonapse picks an emotion from the trigger, the `band`
and a `?` or `!` in the English text.

To choose it yourself, add a column `emotion` at the end of your header. Every alternative can have its own:

- `happy`, `excited`, `relieved`, `doubtful`, `focused`, `bored`, `worried`, `scared`, `sad` or `angry`
- `none` keeps the plain face
- empty lets Lonapse pick

A probe has no face, so leave it empty on `probe` rows. A file without the column works like before. A wrong name is
reported in `KSP.log` and the line then gets the automatic emotion.

## One alternative per row

Use a UTF-8 file with tabs between the columns and a header on the first data row. A line starting with `#` is a
comment. The reader finds columns by name. Your mod can leave out optional columns, but it needs `id`, `line`,
`scene`, `seq`, `speaker`, `trigger`, `when`, `spanish` and `english`.

Each row is one Spanish line with its English subtitle. If you want another way to say the same thing, give it
another row with the same `line`, `scene` and `seq`, and a different `id`. The conditions in `when` belong to
that alternative. Do not put several alternatives in one cell with pipes.

This Mission Control report has three ways to say it. The example includes all 28 normal columns, in the same order
as the files in `docs/api`. Keep the tabs for empty cells when copying it into a TSV:

```tsv
id	line	scene	seq	speaker	trigger	channel	on	to	when	prefer	spanish	english	band	type	gender	phase	cause	job	trait	topic	core	beep	body	who	cooldown	priority	registration
home_soon	home_report	home_exchange	1	mission_control	report	radio				0	Pronto. Más o menos.	Soon. Roughly.	calm	chatter	both	any	any	any	any	any	any						
home_here	home_report	home_exchange	1	mission_control	report	radio			kerbin	1	Sigues en Kerbin. Paciencia.	You're still at Kerbin. Patience.	calm	chatter	both	any	any	any	any	any	any						
home_ground	home_report	home_exchange	1	mission_control	report	radio			landed	1	Primero tienes que despegar.	You have to take off first.	calm	chatter	both	any	any	any	any	any	any						
```

Lonapse chooses one of these rows for `home_report`. A longer conversation has more lines, played in `seq` order.
The order starts at 1 and has no gaps.

These are the fields you can use:

- `id` is the unique name of this alternative.
- `line` is the name of the line it belongs to. Replies and repetition memory use this name, so keep it stable.
- `scene` groups the lines into a conversation.
- `seq` is the position in that conversation. Alternatives of the same line have the same position.
- `speaker` is `kerbal_a`, `kerbal_b`, `mission_control` or `probe`. Settings and registration rows leave it empty.
- `trigger` says when Lonapse should ask for the conversation. The triggers are listed below.
- `channel` is `intercom`, `radio` or `auto`. The default is `auto`, which chooses from the participants.
  Mission Control uses the radio.
- `on` lists the events or topics the line is for, separated by spaces. Write `examplemod.repair_done` here,
  without `on=`.
- `to` lists the line names a reply can answer. A name ending in `*` matches that prefix. Leave it empty for a
  shared reply. Write the names themselves, without `to=`.
- `when` holds the conditions for this alternative. Empty means there are no conditions.
- `prefer` defaults to 0. A higher value wins when several alternatives fit. Equal values can all be picked.
- `spanish` is the spoken text and `english` is its subtitle. Both use the same variables. Probe beep rows leave
  Spanish empty and use an English caption.
- `band` controls how the voice sounds. It is `calm` by default, with `tense`, `panic` and `none` also available.
- `type` is `chatter`, `callout` or `warning`. The default is `chatter`.
- `gender` is `m`, `f` or `both`. The default is `both`.
- `phase` limits a flight scene to a stage of flight or a group such as `idle` or `serious`. The default is `any`.
- `cause` limits a flight scene to a stress cause. The default is `any`.
- `job` limits a flight scene by profession, such as `pilot` or `scientist`. The default is `any`.
- `trait` limits a flight scene by personality, such as `brave` or `nervous`. The default is `any`.
- `topic` limits a flight scene to a topic, such as an experiment. The default is `any`.
- `core` selects the probe lineset. The default is `any`. It does not choose the beep sound.
- `beep` gives a probe row its mood, such as `happy` or `offended`.
- `body` limits a flight scene to one body. Leave it empty when the same line can use `{body}` for its name.
- `who`, `cooldown` and `priority` set how a mod event is handled. See Mod event settings below.
- `registration` holds the KSP experiment ID, part name or contract class for a registration row.
- `emotion` is optional and sets the eyes and the mouth while the line plays. See [Emotions](#emotions).

The first row of a scene sets its shared fields. Empty cells in later rows inherit `trigger`, `channel`, `on`,
`band`, `type`, `phase`, `cause`, `job`, `trait`, `topic`, `core`, `who`, `cooldown` and `priority`. A different
scene starts with the defaults again. Each body-specific scene has its own first row.

The speaker, order and routing must agree across alternatives of one line. Keep each chat, science talk or
contextual probe conversation in one file. Flight scenes can share body-independent lines across files, but
each file needs the scene's shared fields on its first row.

### Jobs, traits and speaker identities

`job` is what the kerbal does. The jobs are pilot, engineer, scientist and tourist. `trait` is their personality,
such as badass, brave, nervous, dim or veteran. The columns filter flight scenes. For different wording within a
runtime conversation, use `job_a`, `job_b`, `trait_a` and `trait_b` in `when`.

For example, the repair conversation in [example_mod.tsv](api/example_mod.tsv) gives an engineer confident
wording with `job_a=engineer`. Someone else gets a less certain line with `job_a!=engineer`. A nervous kerbal
outside that job gets another version with `trait_a=nervous` and `prefer=1`. The scene's `job` and `trait`
columns stay `any` so the conversation is available to those other kerbals too.

`kerbal_a` is the first participant and `kerbal_b` is the second. They keep those identities for the whole
conversation, even when one speaks twice in a row. `job_a=scientist` checks A's job. `job_b=tourist` checks B's.
In a science report A is the reporting kerbal. In a Mission Control report A is the kerbal being addressed.
In a reply A is the kerbal answering.

`is_tourist=1` checks that selected kerbal too. It is still used for tourist reports and the tourist reply pool.
It does not search the crew for another tourist. Use `job_b=tourist` to check the second participant.
The older intercom flight-scene values `job=to_tourist` and `job=tourist_pair` are also supported. They mean
working crew talking to a tourist, and two tourists talking to each other.

`gender=both` allows either voice gender. It does not ask for two speakers. Flight scenes use this field when
choosing a speaker. Runtime conversations use the selected kerbal's own voice. Most lines can leave it as `both`.

Blank rows and comments are skipped. An empty `when` has no conditions. Other empty cells use the inheritance
or defaults described above. They do not add a silent turn. Spoken rows need their Spanish and English text.
Probe beep rows only need the caption.

The old `audio/legacy/lonapse/phrases/intercom.tsv` is an archived recording source. Empty pieces in its `spanish_rt`
column reused the main Spanish line. New dialogue goes in `GameData/Lonapse/Phrases/Crew/intercom_chatter.tsv`.

### Phase and band

`phase` describes when a flight scene fits. `band` describes how the voice sounds. For example, `phase=idle`
with `band=calm` gives you a calm voice during the quieter parts of the flight.

The `idle` phase group covers prelaunch, orbit, coast, cruise and landed. `cruise` is a plane in the air. The `serious` group covers launch, ascent,
reentry and descent. Blackout is separate from both. You can also use an individual phase, such as `orbit`.

`when=orbit` checks the vessel's orbital situation for one alternative. Use `phase` for the flight scene's stage
and `when` for conditions on the wording, including live numbers. Older tables with `phase=calm` or
`phase=goofy` still load as `idle`. The voice band is still called `calm`.

### Conditions and preference

You can check numbers with conditions like `fuel<20`, `ec>=25`, `x_repeat=0` or `exp_count>=2`. You can check the
vessel's situation with `orbit`, `flight`, `suborbital`, `landed`, `escape` or `other`. Several situation names
mean any of those situations can match. Other conditions must all match.

Use `crew=1` in `when` for exactly one kerbal aboard the active non-EVA vessel. It works in
`Crew/events.tsv` flight scenes. EVA uses a separate vessel and does not provide the `crew` value.

With one kerbal aboard, a flight scene is skipped when a crew line says "we", "us", "they" or "everyone", or a
Spanish plural like "nos", "estamos" or "vamos". Mission Control lines are skipped for the Spanish plural "os" and
its commands, like "revisad" or "mantened". This holds for every version of a line. Write a few scenes per trigger
in the singular, or a one-kerbal capsule will hear only a small part of them. The check is in
`ChatterDirector.SlotsOk` ([ChatterDirector.cs](../src/Director/ChatterDirector.cs)).

The `air` tag holds when the body has an atmosphere. A star does not count.

Use `job_a=scientist` or `job_b=pilot` to check a participant's job. Use `trait_a=nervous` for a personality
trait. `job_a!=scientist` checks that A has another job. A missing participant does not pass either job check.
These checks also work for the selected kerbal in reports and replies.

Flight and part tags include `prelaunch`, `launch`, `ascent`, `coast`, `reentry`, `descent`, `blackout`, `kerbin`,
`away`, `solar`, `antenna`, `legs`, `ladder`, `docking`, `heatshield`, `chute`, `engine`, `strut`, `probe`, `rcs`,
`goo`, `sciencejr`, `thermometer`, `barometer`, `seismic`, `gravity`, `magnetometer` and `stock`. `kerbin` means at the home world, including orbit and also a modded home
world. It does not mean landed. `away` means anywhere else. `stock` means the home world is Kerbin, so use it for a
line that names a stock body.

Lonapse first checks the conditions and whether the variables are available. It then picks from the matching
rows with the highest `prefer`. If a preferred row needs a missing value, another row can still play. Equal
preferences share the choice, with repetition memory helping avoid lines you just heard. `prefer` does not
change the event's `priority`.

### Dialogue rotation

Keep IDs stable across releases and give new scenes and lines unique names, for example with your mod's prefix.
Flight scenes rotate by scene ID. Runtime chats and science exchanges rotate as a unit using the first line's ID.
Reports and replies each use their own line ID. A wording alternative shares its parent line's turn.

Lonapse keeps the history in `PluginData/played.txt`. Within the eligible choices, unused IDs come first.
Once all have had a turn, Lonapse picks from the oldest quarter, with at least one choice. Adding a pack
brings its new IDs into rotation as soon as their conditions fit. Muting a pack leaves its history in place.
A specific override can still take priority, and conversation timing and event cooldowns still apply.

Use `{body}` for the event's planetary body, `{here}` for the vessel's body, `{home}` for the home world, and `{vessel}`, `{probe}` or `{target}` for
names. Values such as `{ec}`, `{fuel}`, `{height_m}`, `{sci}` and `{funds}` come from the flight. If a value is
missing, an alternative that needs it cannot play. Your mod's values use the `x_` prefix.

### Reusable phrase choices

Repeated sentence fragments live in `GameData/Lonapse/Phrases/choices.tsv`. Each pool has a readable name and
one paired Spanish/English choice per row. For example, the `hiccup_remedy` pool contains remedies such as
`beber boca abajo` / `drinking upside down` and `pensar en los impuestos` / `thinking about taxes`.

The file has four columns, in this order.

```text
pool             id    spanish                    english
hiccup_remedy    v01   beber boca abajo           drinking upside down
hiccup_remedy    v02   pensar en los impuestos    thinking about taxes
```

Use actual tabs between the columns. A dialogue template can then use `Hold your breath. Or try {hiccup_remedy}.`
with the spoken Spanish `Aguanta la respiración. O prueba a {hiccup_remedy}.`. The same pool must appear in both
languages. Repeated occurrences of a pool in one line use the same choice. The words around a pool should fit
every choice grammatically, so fragments can include an article or preposition when Spanish needs one.

Choices expand into ordinary alternatives when the tables load. The existing line selection and repetition
memory choose among the complete alternatives, and Spanish speech stays paired with the English subtitle.
Different lines select their alternatives independently. A pool does not imply a shared choice across an exchange.

Fragments may contain normal flight variables, such as `{body}`, but cannot reference other phrase pools.
Flight variables still need to be available for the resulting alternative to play. Pool names cannot replace
reserved flight variables or use the `x_` prefix. Unknown pools, mismatched language variables and duplicate
choices are errors. Each authored alternative can expand into at most 256 combinations.

The shipped category minimum is **200 distinct sentence templates per Crew or Probe category**, measured before
pool expansion. Pool choices and their combinations do not count as extra authored templates.
Run `python3 tools/validate_dialogue.py` to check the templates, pools and original dialogue identities.

## Triggers

The trigger tells Lonapse when to ask for a line. It keeps that event's timing, queue rules and cooldowns.
All triggers use the same dialogue format.

- `flight.<event>` is a normal flight reaction, such as `flight.chatter`, `flight.soi_enter`, `flight.probe_chat`,
  `flight.probe_crew` or `flight.countdown`. These scenes use the phase, cause, job, trait and lineset fields.
  See [all flight triggers](#all-flight-triggers) below for the full list.
- `probe` is a contextual probe conversation. Its `on` field gives the topic, such as `probe.power`.
- `report` is a scheduled Mission Control report.
- `chat` is a crew conversation. Add `on` to make it happen for a particular event.
- `science_talk` is an experiment report and Mission Control response, with explicit speakers on each line.
- `science` and `science_pts` are science follow-ups without or with known science points.
- `contract_funds`, `contract_done` and `contract_failed` are contract follow-ups.
- `dock`, `dock_close`, `dock_callout` and `undock` are docking and undocking responses.
- `land` is descent telemetry.
- `warp`, `sunrise`, `eva` and `flag` are follow-ups for those moments.
- `arrival` and `arrival_probe` pass greetings to visiting crews. See [Arrival greetings](#arrival-greetings).
- `event` is Mission Control's response to a mod's `Trigger` call. The `on` field names the event.
- `reply` is a crew answer. The `to` field says which lines it can answer.
- `meta` holds mod event settings and has no spoken text.
- `experiment`, `device` and `contract` register an item and give its name in both languages.

One event can have more than one kind of response. For example, `flight.science` is the normal flight reaction
and `science_pts` is the later points report. A reply without `to` can answer reports, warp, sunrise, EVA and
ordinary Mission Control chatter. With `to=orbit*` written as `orbit*` in the cell, it can answer any line whose
name starts with `orbit`. The asterisk is a match rule and is never spoken.

### All flight triggers

There are 283 accepted `flight.*` triggers. The full list is `PhraseTable.Events` in
[PhraseTable.cs](../src/Phrases/PhraseTable.cs). Write the full value, including `flight.`, in the `trigger` column.
The related setting, flight conditions and available speakers still decide whether a line can play.

Routine dialogue:

- `flight.chatter` is ordinary crew or Mission Control chatter.
- `flight.relief` is a relief response after a tense moment.
- `flight.station_check` is a station or base check-in. Use `is_station=1` or `is_base=1` for the active vessel's type.

For nearby radio chats use `trigger=chat`, `channel=radio` and `apart=1`. The conditions
`a_eva` and `b_eva` tell you which speaker is outside. For two loaded vessels, `pair_station=1`
or `pair_base=1` checks the other vessel's type. `pair_target=1` means the first speaker's vessel
targets the other one. This alone does not establish docking intent. `pair_parked=1` requires both
vessels to be landed or splashed and each moving below 0.5 m/s relative to the surface.
Use `{other}` for the other speaker, `{my_ship}` and `{their_ship}` for vessel names when aboard,
and `{pair_m}` for the distance in meters.
- `flight.eva_check` is an EVA radio check-in.
- `flight.chatter` with `band=calm` is also the small talk on EVA. Start `when` with `on_eva=1`, and use `phase` for the
  place, like in every other table. `orbit`, `coast` and `landed` work, and `idle` fits all of them. Chatter without `on_eva=1`
  doesn't play outside.
- `flight.eva_fall` is a response when an EVA kerbal falls over.

Flight actions:

- `flight.staging` is a staging callout.
- `flight.chute_semi` is a partially deployed parachute callout.
- `flight.chute_drogue` is a drogue parachute callout. A drogue has "drogue" in its part name or title, or with RealChute a size under 40% of the largest parachute on the ship.
- `flight.chute_full` is a fully deployed parachute callout.
- `flight.throttle_full` is a full-throttle callout.
- `flight.throttle_cut` is a throttle-cutoff callout.
- `flight.plan_node` is a maneuver-node planning response.
- `flight.burn_soon` is a reminder before a maneuver burn.
- `flight.countdown` is a launch countdown line.
- `flight.launch_pad` is an exchange on the launch pad, once per vessel a few seconds after the scene loads.
- `flight.liftoff` is an exchange right after the vessel leaves the launch pad.
- `flight.orbit_reached` is an exchange when the vessel reaches a stable orbit after an ascent or an aerobrake. It
  plays once per vessel and body, and not after a capture from an escape orbit.
- `flight.fuel_low` is a warning exchange when the burning stage drops to 10% liquid fuel with the throttle open.
  Only the last stage with engines gets it, once per stage. A refuel above 25% allows a new call.
- `flight.reentry_heat` is an exchange at the start of an atmospheric entry: the vessel falls into the top half of
  the atmosphere at 60% of orbit speed or more, or the plasma starts to glow. It comes before the blackout, once per
  entry.
- `flight.tower_ready`, `tower_airborne`, `tower_handoff`, `tower_approach`, `tower_final`, `tower_go_around`,
  `tower_touch_go` and `tower_landed` are exchanges of a
  plane with the tower of an airfield. The speaker `mission_control` is the tower in these rows.
- `flight.control_handoff` is Mission Control sending a plane to the tower, `tower_checkin` the first call to the tower after it.
  `tower_transfer` is one tower sending the plane to the next, and "Tower" in it is that next one. In these rows, `tower_ready`,
  `tower_approach` and `tower_handoff` the first "Tower" gets the name of the airfield. Use `home_tower=1` in `when` for a line
  that only fits the space center.
  `tower_passing` plays when a plane asked to land and flies on. `tower_departure` plays in the climb and `tower_runway` when the plane flies toward the runway.
- `flight.rocket_ready` is the launch checklist of two kerbals on the `intercom`, `rocket_ready_alone` and `crew_ready_alone` the one of a
  kerbal alone, who says every line, and `probe_checklist` the one Mission Control reads to a probe. `list_again` in `when` is 1 when they go
  over it again after a while. `rocket_poll` is the go or no go round on the `radio`.
  `rocket_clear`, `rocket_mach`, `rocket_maxq` and `rocket_space` are the calls on the way up, on the `intercom` with two kerbals
  and on the `radio` with one.
- `flight.crew_ready`, `crew_speed`, `crew_v1`, `crew_rotate`, `crew_climb_out` and `crew_plane` are on the `intercom` and need two
  kerbals. `kerbal_a` flies the plane, `kerbal_b` reads the instruments. The speed calls use the first line of a scene only.
- `flight.landing_rating` plays after a plane landed, on the `intercom` with two kerbals and on the `radio` with one. Use
  `touch_ms` (m/s down at the hardest touch) and `bounces` in `when`. `probe_landing` is the same for a probe.
- `flight.land_`, `dock_`, `burn_`, `orbit_`, `entry_`, `eva_` and `sci_` events are the crew that reads the numbers, see
  `Phrases/Crew/readout.tsv`. The numbers themselves are made in the code. On the `intercom`, `kerbal_a` flies and `kerbal_b` reads. A
  scene on the `radio` with `mission_control` is for a kerbal alone, and the events that end in `_alone` are for one without a signal or with a long light delay.
  On EVA the crew uses the `radio` and `kerbal_a` is the one outside. The same names with `probe_` in front are for a probe.
  `land_again` takes the place of `land_open` when the ship landed on that body before. `land_party` is the celebration after a landing,
  `land_home` the one on the home body,
  and `land_leave` the talk after leaving a planet or moon again. Two kerbals talk over the radio with an open microphone while there is
  a signal, so the `intercom` in these rows only says that both are aboard. `from_pad=1` is a flight that began on the pad or a runway.
  `land_body` is Mission Control after the first landing on a body, its first line has to have `{body}` in it.
  `refuel_open` and `refuel_done` are for fuel that goes to another docked ship, `tanks_move` is for fuel between tanks of one ship.
  `after_burn=1` means this ship made a burn in space in the last five minutes.
  `screamed=1` means somebody aboard really screamed in the last ten minutes, `screamed=0` that nobody did.
  In `scare_over`, `after_spin=1` means the scare was a spin and `after_fall=1` that it was a fall.
  `slope` is the steepest ground in degrees under the ship and along its path down, for example `slope<=5`. It has no value far from the ground.
  `fuel_call=1`, `fast_call=1`, `sunlit=1` and `heat_shield=1` work in `when`.
  `danger=1` means real danger (falling too fast, tumbling, overheating, a dead engine on the way down, or somebody panics). Give a joke
  in the tense band `danger=0`, then it still plays in a rough ride but not in a crash.
  `air_hot=1` means the air around the ship glows in an entry. Use it for lines about heat, fire or shaking, because the top of the
  atmosphere is still cold.
- These are for lines that claim something about the flight, and work in `when` of every crew and probe line. As 1 or 0: `has_node` (a planned
  burn is still to come), `prograde` (the nose points along the orbit), `spinning`, `supersonic`, `blackout_soon`, `blackout_over` (the radio
  came back in the last two minutes), `part_lost` (in the last 30 seconds), `flag_near` (a flag within 3 km), `low_g` (the body pulls with less
  than 0.6 g) and `rookies` (nobody aboard has come back from a flight before). `rolling` is 1 during a roll and 2 just after it. `max_q` is 1
  just before the highest air pressure of a launch and 2 after it. `turn_deg` is how far the path leans away from straight up and `flight_min`
  the length of the flight in minutes. After a landing `land_ms` is the speed down at the contact in m/s, `land_bounces` the number of bounces
  and `land_tries` the number of approaches, 1 when it worked the first time. They have no value without a landing that was seen.
- `mechjeb=1` means a MechJeb autopilot flies the ship, or did its job less than 30 seconds ago (it is 0 without MechJeb).
  `mechjeb_ascent=1`, `mechjeb_burn=1` and `mechjeb_land=1` are the same for the ascent, a burn and the landing. Use those in a
  scene that says what the autopilot did. Scenes that ask for one of these go before the others of the same moment, so the crew
  talks about the autopilot instead of the pilot. Lonapse has them for `orbit_reached`, `burn_done`, `burn_done_alone`,
  `land_done` and `touchdown`, and for a probe for `touchdown`, `probe_burn_done` and `probe_land_done`.
- An autopilot switched on, a rendezvous it finished and a job it left too early are mod events in
  `Compat/MechJeb2/mechjeb.tsv` (`mechjeb.ascent_on`, `mechjeb.ascent_off`, `mechjeb.rdv_on`, `mechjeb.rdv_done`,
  `mechjeb.rdv_off`, `mechjeb.dock_on`, `mechjeb.dock_off`, `mechjeb.land_on`, `mechjeb.land_off` and `mechjeb.node_on`). A probe
  plays `flight.probe_autopilot` for them, with the part after the dot as `topic`, such as `ascent_on`.
- MechJeb beeps itself at everything it does, with its own voice and its name in the subtitle. Those are the lines of
  `flight.probe_autopilot` whose id starts with `mechjeb_says_`. The `topic` is one of the events above, or `burn` (a node or a
  rendezvous), `burn_climb`, `burn_orbit`, `burn_land`, `burn_end`, `stage`, `plan` (a new maneuver node), `warp_on`, `warp_off`,
  `point` (Smart A.S.S.), `gear`, `chute`, `panels`, `plane_on`, `plane_off`, `drive_on` or `drive_off`. The beeps have a sound
  channel of their own and do not wait for the talk. A `LONAPSE_PROBE_VOICE` with the name `mechjeb` changes how it sounds.
- The other lines of such a scene are what a probe and Mission Control say about it. For a crew they are the mod events
  `mechjeb.<topic>` in `Compat/MechJeb2/mechjeb.tsv`. Topic `praise` is talk about how good the autopilot is,
  and `stage_check` is the check after a stage by MechJeb, in place of the staging callout. Every stage gets one. This talk waits for
  free air and plays at most five times per job. `burn_end`, `warp_off`, `panels` and the plane and rover topics get no talk.
- A probe checks what MechJeb does with one beep right after it, the probe line of the same scene, and Mission Control then says
  the last line of that scene. Now and then MechJeb beeps back first. Those are the scenes of topic `answer`: line 1 is MechJeb
  (`mechjeb_says_`), then maybe the probe and Mission Control. That is at most once every 25 s and eight times per job.
- `{computer}` is the name of the autopilot. That is MechJeb, or the name the player gave the MechJeb part with "Configure Vessel
  Naming". Use it in place of the word MechJeb. When that part is the only probe core of a ship, the probe and MechJeb are the same
  computer, so Mission Control answers it with the scenes of topic `computer`.
- `flight.land_tipped`, `fuel_out`, `fuel_out_fall`, `engine_wait`, `low_climb`, `low_fall`, `land_late_open`, `land_late_now` and `land_late_done` are
  talk about the flight itself, with the same `_alone` and `probe_` names. One kerbal aboard says the `_alone` lines on an open radio
  microphone, the channel stays `intercom` in the table. These all work in `when`, as 1 or 0: `has_air` (the body has an atmosphere), `in_air` (the ship is
  inside it), `has_chute` (a packed parachute), `main_chute` (the same, but not a drogue), `no_engine` (it falls and has no engine aboard, 2 when it has one but not enough fuel to stop, 3 for a helicopter whose rotor stopped, 4 when it lost too many blades), `chute_out` (an open one), `engine_on` (an engine pushes now), `plane`, and `late_call` (they
  said that the engine has to be lit now). `tips` is 1, 2 or 3 for the first, second and third line about a ship that fell over.
  `{height_m}` is the height above the ground in whole meters and `{vspeed_ms}` the speed down, only while the ship comes down.
  `fuel` is 0 as soon as the stage that burned is empty, also with fuel in a later stage, until that one is lit or the empty one is gone.
  A line that says the fuel is fine or good only plays with at least 25% in that stage, also without a condition.
- `flight.mayday` is the emergency call of a plane and `mayday_down` the exchange after it landed. Use `engine_out=1` for an engine
  and `engine_out=0` for lost parts, and `tower_air=1` when a tower has the air. A probe has `probe_mayday` and `probe_mayday_down`.
- `flight.tower_parked` plays once when the plane stands still on the runway after a landing, and `tower_again` when the pilot then opens the
  throttle for another flight. A probe has `probe_parked` and `probe_again`.
- `flight.tower_landed_out` takes the place of `tower_landed` when the plane came down near an airfield but not on it.
- `flight.probe_ready`, `probe_takeoff`, `probe_approach`, `probe_go_around`, `probe_touch_go` and `probe_passing` are a probe plane with
  Mission Control. Use `near_field=1` in `when` near an airfield with a tower and `off_runway=1` in `probe_landing` for a landing next to it.
- `flight.plane_checkin` is the first call to Mission Control after the tower handed the plane over.
- `flight.plane_takeoff`, `plane_approach`, `plane_go_around`, `plane_touch_go` and `plane_landed` are the same moments of a plane away from any
  tower, with Mission Control.
- `flight.welcome_home` is an exchange when the vessel rests on the home body after a trip to space or another
  body. It plays once per vessel. Use `when` with `splashed=1` or `splashed=0` for water or land lines.
- `flight.blackout_enter` is the crew line when the radio blackout starts.

Docking and landing:

- `flight.dock_approach` is a docking approach callout.
- `flight.dock_close` is a close-range docking callout.
- `flight.dock_hard` is a final docking approach callout.
- `flight.docked` is a docking-complete response.
- `flight.touchdown` is a landing response.
- `flight.splashdown` is a water-landing response.

Game events:

- `flight.soi_enter` is a response to entering a body's sphere of influence.
- `flight.science` is a science experiment reaction.
- `flight.part_lost` is a response to losing a part.
- `flight.power_low` is a low-power warning.
- `flight.power_ok` is a response when power recovers.
- `flight.signal_lost` is a response to losing the signal.
- `flight.signal_back` is a response when the signal returns.
- `flight.crew_lost` is a response to losing a crew member.
- `flight.crash` is the first call after a crash that wrecks the craft. It replaces `part_lost`.
- `flight.after_wreck` and `after_loss` take the place of normal chatter for a while after a crash or a death. They can be on the
  `radio` or the `intercom`. `after_split` is for two kerbals in different pieces of the wreck, on the radio.
- `flight.scare_over` plays when the crew screamed and it went well after all, on the `radio` or the `intercom`.
  `flight.probe_scare_over` is the same for a probe.
- `flight.scream_mc` is one Mission Control line on the `radio` while the crew screams before a crash.
  `flight.probe_scream_mc` is the same for a probe.
- `flight.probe_crash` and `flight.probe_wreck` are the same for a probe. A `probe_wreck` scene without probe lines plays when
  the probe has no power.
- `flight.probe_goodbye` is one Mission Control line after the call that a probe is lost. Use `topic` `data` when its science came
  in and `away` when it was not at the home world.
- `flight.vessel_lost` is the Mission Control line when the active probe crashes in probe mode. It plays as a
  final call after the vessel is gone, so a scene must have one Mission Control line and no slots.

Science experiments:

Use `trigger=flight.science` and put the experiment name below in `topic`. For a crew science conversation, use
`trigger=science_talk` and put the same experiment name in `on`. For example, a temperature reaction uses
`trigger=flight.science` with `topic=temperaturescan`. Its crew conversation uses `trigger=science_talk` with
`on=temperaturescan`. The `science` and `science_pts` follow-ups also use `on` for the experiment.

An experiment that is reset uses `on=reset`, with `trigger=science_talk` when there is a link and `trigger=chat` with `link=0`
when there is none. Add `exp_count>=2` for a scene about several resets at once.

Two more values of `on` work the same way for a kerbal outside. `on=restore` is for an experiment that was used up and works again
after a scientist cleaned it. `on=evarun` is for an experiment of a ship that a kerbal ran from outside.

- `crewreport` is a crew report.
- `evareport` is an EVA report.
- `mysterygoo` is a Mystery Goo observation.
- `surfacesample` is a surface sample.
- `mobilematerialslab` is a materials study.
- `temperaturescan` is a temperature reading.
- `barometerscan` is a pressure reading.
- `seismicscan` is a seismic reading.
- `gravityscan` is a gravity reading.
- `atmosphereanalysis` is an atmosphere analysis.
- `asteroidsample` is an asteroid sample.
- `cometsample` is a comet sample.
- `infraredtelescope` is an infrared telescope observation.
- `magnetometer` is a magnetic-field reading.
- `evascience` is the EVA science kit. `eva_kit=1` is golf, `eva_kit=2` a frozen banana and `eva_kit=3` a part that spins in space.
- `roc` is a Breaking Ground surface-feature experiment.

These are the experiment-specific values in `PhraseTable.ScienceTopics`. Use `topic=any` for a general flight
science reaction, including unrecognized experiments. A general crew science conversation uses `on=science`
and can say `{exp}` for the experiment's name. Runtime science lines can also use `on=other` specifically for
experiments without a known or registered topic.

Probe dialogue:

- `flight.probe_chat` is routine probe and Mission Control chatter.
- `flight.probe_sleepy` is sleepy probe chatter.
- `flight.probe_hail` is a probe starting a call to Mission Control.
- `flight.probe_stress` is a probe stress response.
- `flight.probe_say_again` is a repeat request on a weak signal.
- `flight.probe_milestone` is a probe milestone response.
- `flight.probe_rover` is a probe rover on the road. The topic is `fast`, `air`, `tilt`, `bump`, `slide` or `idle`.
- `flight.probe_rover_go`, `_wheel`, `_fixed`, `_rolled`, `_upright`, `_mark`, `_arrive`, `_back` and `_talk` are the other moments of a
  probe rover, the same as the ones of a crew below.
- `flight.rover_go`, `rover_wheel`, `rover_fixed`, `rover_rolled`, `rover_upright`, `rover_mark`, `rover_arrive` and `rover_back` are a crew that
  drives. Scenes on the `radio` need a signal. Scenes on the `intercom` are for two kerbals, or for one when they have a single line.
- `flight.rover_fall` is somebody who was thrown out of a command seat. `kerbal_a` is the one who fell. `fell` is how many went off together
  and `falls` which fall of this flight it is. `rover_seat` is getting back in. A probe rover has `probe_rover_fall`.
- `flight.tour_liftoff`, `tour_space`, `tour_orbit`, `tour_arrive`, `tour_docked`, `tour_part_lost`, `tour_landed` and `tour_splashed` are what
  tourists say about their flight, always on the `intercom`. `job=tourist` is a tourist who talks to the crew, `to_tourist` the other way around
  and `tourist_pair` two tourists. A ship with only tourists and a probe also uses `flight.probe_crew` with the same name as `topic`.
- `flight.haven_ride`, `haven_base` and `haven_dark` are a crew that lost its ship with something else in reach. `haven_in_ride`, `haven_in` and
  `haven_in_dark` are for getting inside. `haven` is 0 for nothing, 1 for a cabin without power, 2 with power and 3 for a ship that can fly.
  `haven_km` is the distance, 0 below 1 km. `haven_base` is 1 for a base and `wreck_rover` is 1 when they lost a rover.
- `flight.rescue` is a ship that lands next to kerbals without a way home. `kerbal_a` is its pilot and `kerbal_b` somebody who waits.
  `rescue_crew` is how many wait, `rescue_room` the free seats and `rescue_fits` is 1 when all of them fit. A ship without a crew has
  `probe_rescue`, and `rescue_empty` when the player is with somebody who waits.
- `flight.rescue_crash` is a ship without a crew that crashed close to kerbals on another world. `crash_ride` is 1 when it could have taken
  them home.
- `flight.rover_bump`, `rover_jump`, `rover_slope`, `rover_fast`, `rover_slide` and `rover_talk` are always on the `intercom`.
- These work in `when` and as a variable in the rover events: `drive_km` (the distance that was reached, for `rover_mark`), `jump_s` (whole seconds of the
  last jump) and `wheels_broken`. `rover_said` is 1, 2 or 3 for the first, second and third time about the same trouble, `uphill` is 1 or
  0, and `arrive_kind` is 1 for a ship, 2 for a base and 3 for a flag. `trip_km` is the distance of a drive in a debrief.
- `flight.spin_up`, `spin_steady`, `spin_talk` and `spin_down` are a centrifuge or a ship that spins to make gravity. `spin_talk` is always on
  the `intercom`. A probe has the same ones with `probe_` in front. `spin_kind` is 1 for a ring, 2 for the whole ship and 3 for a ready-made part.
  `spin_g` is the gravity for the crew and only has a value while the spin is steady.
- `flight.spin_hub_up`, `spin_hub_steady`, `spin_hub_talk` and `spin_hub_down` are the same for a crew in the hub, where they see the spin but don't
  feel it. `spin_g` has no value there. Probes don't have these.
- `heli` is 1 for a helicopter, then `plane` is 1 too. `hover` is 1 while it stands still in the air.
  `blades_lost` is how many rotor blades broke off and `blades_half` is 1 when at least half are gone.
- `flight.blade_lost` is a helicopter that lost a blade in the air, and `probe_blade_lost` the same for a probe.
- `hot_cabin` works in every `when`. It is 1 when the crew can feel the heat, and 0 when only something like an engine is hot.
- `flight.probe_data` is a science data transmission response.
- `flight.probe_blackout` is a lone probe beep in a reentry blackout. Nothing gets through the plasma, so it has
  only `probe` rows, one per scene. The probe beeps every 8 to 15 seconds while the blackout lasts.
- `flight.probe_crew` is a conversation between crew and a probe on the same vessel. It has no Mission Control
  lines and needs crew aboard.

Some flight events, such as science, power changes, docking and staging, also have probe versions. The probe-only
events are listed above. The contextual probe topics are listed directly below.

### All probe triggers

For these conversations, put `probe` in the `trigger` column and the topic below in `on`. For example,
`trigger=probe` with `on=probe.power` selects a contextual power conversation. The `flight.probe_*` values above
are the separate flight-scene triggers.

The runtime selects these topics in [ChatterDirector.ProbeContext.cs](../src/Director/ChatterDirector.ProbeContext.cs),
[ProbeContext.cs](../src/Probe/ProbeContext.cs) and
[ChatterDirector.ProbeStress.cs](../src/Director/ChatterDirector.ProbeStress.cs). Conditions and settings still decide
whether a conversation can play.

Routine reports:

- `probe.power` is a low-battery report.
- `probe.recovery` is a report after the battery recovers.
- `probe.spin` is a response to the probe spinning.
- `probe.node` is a report about a planned maneuver.
- `probe.node_finished` is a follow-up when the planned node is gone.
- `probe.contact` is a response when contact returns.
- `probe.relief` is a response after a stressful moment settles down.
- `probe.biome` is a report about the current biome.
- `probe.orbit` is an orbit or general mission-status report.
- `probe.anniversary` is a mission-day milestone.
- `probe.mission` appears in the shipped general-report lines. The current routine selector uses `probe.orbit`
  for general mission status, so `probe.mission` is not scheduled separately.

Other events:

- `probe.contract` is a contract follow-up.
- `probe.docking` is a docking follow-up.
- `probe.warp` is a time-warp report.
- `probe.arrival` and `probe.arrival_peer` greet visiting probes. See [Arrival greetings](#arrival-greetings).

Crew and probe conversations on the same vessel:

- `probe.crew_power` is an engineer and probe talking about power.
- `probe.crew_science` is a scientist and probe talking about the biome or possible measurements.
- `probe.crew_node` is a pilot and probe talking about the next maneuver.

Science and transmission:

- `probe.science_batch` is a report about several experiments together.
- `probe.science_received` confirms that transmitted science data was received.
- `probe.science_interrupted` is a response to an interrupted transmission.
- `probe.science_reset` is a response to experiments that were reset. `{exp_list}` names them.

Individual experiments use `probe.science_<experiment-topic>`. These are the built-in names:

- `probe.science_crewreport` is a crew report.
- `probe.science_evareport` is an EVA report.
- `probe.science_mysterygoo` is a Mystery Goo observation.
- `probe.science_surfacesample` is a surface sample.
- `probe.science_mobilematerialslab` is a materials study.
- `probe.science_temperaturescan` is a temperature reading.
- `probe.science_barometerscan` is a pressure reading.
- `probe.science_seismicscan` is a seismic reading.
- `probe.science_gravityscan` is a gravity reading.
- `probe.science_atmosphereanalysis` is an atmosphere analysis.
- `probe.science_asteroidsample` is an asteroid sample.
- `probe.science_cometsample` is a comet sample.
- `probe.science_infraredtelescope` is an infrared telescope observation.
- `probe.science_magnetometer` is a magnetic-field reading.
- `probe.science_roc` is a Breaking Ground surface-feature experiment.
- `probe.science_other` is an experiment without a known or registered topic.

These names follow the experiment topics in [EventWatchers.cs](../src/Flight/EventWatchers.cs). They describe the data
being reported. The vessel, available instruments and experiment events decide which ones can occur.

Stress responses:

- `probe.stress_q` is a response to high dynamic pressure.
- `probe.stress_heat` is a response to heating.
- `probe.stress_spin` is a response to rotational stress.
- `probe.stress_gforce` is a response to G force.
- `probe.stress_fuel` is a response to fuel stress.
- `probe.stress_ground` is a response to ground proximity or descent stress.
- `probe.stress_plasma` is a response to plasma affecting the link.
- `probe.stress_impulse` is a response to a jolt or impact.
- `probe.stress_engine_out` is a response to an engine flameout.
- `probe.stress_any` is the response when the stress cause has no specific topic.

Use `x_panic=0` for a tense alternative and `x_panic=1` for a panic alternative. Set `band` to `tense` or `panic`
to match the delivery. The [probe dialogue notes](#probe-dialogue) below cover the available stress readings.

## Mod event settings

A `meta` row uses `on` for the event name and can set these fields:

- `cooldown` is the minimum gap before that event can repeat, in seconds. The default is 120.
- `priority` is `low`, `normal` or `high`. The default is `normal`. High priority bypasses the usual 30-second
  gap and allows the response at higher stress.
- `who` is `crew`, `mc` or `any`. The default is `any`. If both a crew conversation and Mission Control response
  fit, `any` chooses the crew conversation 60% of the time. These are event settings, separate from `speaker`.

The [example mod table](api/example_mod.tsv) has settings, conversations, Mission Control responses and replies
for repair, supplies and a custom experiment event.

## Experiments, deployed devices and contracts

These registrations let Lonapse react to the game's own events. Set `on` to a topic such as `yourmod.soil` and
put the item's ID in `registration`:

- `experiment` uses the KSP experiment ID, the part before `@` in a science subject ID. Its text fills `{exp}`.
- `device` uses the Breaking Ground deployable part name. Its text fills `{device}`.
- `contract` uses the C# contract class name, or the contract type name of a Contract Configurator contract. Its
  text fills `{contract}`.

Write one name in Spanish and English, without variables or alternatives. Match the articles to your sentences.
The example soil experiment uses `análisis del suelo` and `soil analysis`, with `el {exp}` in the Spanish lines.
Each registered topic and item ID must be unique. Stock experiments and deployed devices already have their own
names and cannot be registered again.

Add `chat`, `science`, `science_pts` or `science_talk` lines for the same topic. Contracts use `contract_funds`,
`contract_done` and `contract_failed`. Do not call `Trigger` for a registered topic.

A generic talk with `on=science` can use `{exp}` for any experiment. Lonapse uses a registered bilingual name
first, then a stock translation. For an unlisted experiment it uses KSP's display name and adjusts its spelling
for the voice. If no name is available, it says “experiment”. You only need a registration when you want your
own translation or a separate topic for that experiment.

Conditions can use `splashed=1` for water and `splashed=0` for dry ground or flight. Use `wreck=0` for a line that
praises a landing, so a crashed craft does not get it. The `landed` situation
includes splashdown. For EVA, `eva_grounded=1` requires the kerbal to be landed, off ladders, not thrusting and not on top of a ship.
For the first 90 seconds of a Kerbal's first orbital EVA, `eva_first=1`. The program's first orbital EVA also has
`eva_program_first=1`. Lonapse tracks these per save starting with the first outing it observes. Surface walks do not count.
Use `near_hull=1` for EVA inspections within 2 metres of a solid part of the nearby ship. `ship_m` still reports distance to its centre.
Add `inspect=1` when the line is about maintenance. It needs `near_hull=1`, 15 seconds beside the ship and 3 minutes since the last
line with `inspect=1`.
Add `suit_talk=1` when an EVA line is about the suit. It needs three EVA talks about something else since the last one.
Use `eva_wonder=1` for reactions to unfamiliar surroundings. It applies away from home or during that first orbital EVA opening.
Use `orbit eva_thrusting=1` for jetpack lines around any body.

Science talks can also use `{temp_c}`, `{press_kpa}`, `{grav_g}`, `{sci_flight}` and `{exp_runs}`. A talk with
`exp_count>=2` is for a batch of experiments. It can use `{exp_count}`, `{exp_list}` and `{sci}` for the total.
`data_sent=1` means the data was transmitted. `data_sent=0` means it was stored, so the line should not claim
Mission Control received it.

`sci_first=1` is the first data of that experiment anywhere. `sci_new=1` means this subject (experiment, body,
situation and biome) had no science yet. A crew report gets all of its points at once, so `sci_left` is 0 after a
new one too. Use `sci_new=0 sci_left<1` for a real repeat. `sci_sit` is the situation of the subject: 1 landed,
2 splashed, 3 flying low, 4 flying high, 5 in space low, 6 in space high. A talk of the experiment itself with
`sci_new=1` always wins when it fits. So does a talk with `sci_first=1`.

The Surface Scanning Module is a resource scanner. It does not fire the science experiment event. A powered,
enabled scanner on the active landed vessel provides `{resource}` and `{resource_pct}` when its reading is
usable. Those values can be used in reports and intercom lines. Resource scanning does not award science points.

Crew history values include `missions`, `flight_no`, `visits`, `landings` and `stars`. Some values are unavailable
in game modes that do not use them. Contract rewards use `{funds}`, `{con_sci}` and `{con_rep}` when available.
Every Contract Configurator contract has the same class, `ConfiguredContract`. Register its contract type name
instead, so each contract type of a pack gets its own lines.

### Arrival greetings

With SOI reactions, runtime reports and radio enabled, Mission Control can relay a local greeting about
25 seconds after SOI entry away from home. It waits for the welcome, warp and a busy radio to clear for up
to another 120 seconds. Each pairing has 30 scenes.

| Visitor | Resident | Trigger | Topic in `on` | Response |
| --- | --- | --- | --- | --- |
| Crew | Crew | `arrival` | | Crew reply |
| Crew | Probe | `arrival_probe` | | Crew reply |
| Probe | Crew | `probe` | `probe.arrival` | Probe beeps |
| Probe | Probe | `probe` | `probe.arrival_peer` | Probe beeps |

The director prefers a crewed surface base, then a crewed orbiting station. With probe mode enabled,
an uncrewed Probe, Relay or Rover on the surface or in orbit can also greet visitors. Vessels with
unpronounceable names are skipped. The visitor never greets itself.

Use `{base}` for the resident vessel name. For crewed residents, `arrival_base=1` selects a base and
`arrival_base=0` selects a station. `{resident}` requires a usable crew member name. For visiting probes,
`{probe}` names the visitor. Crew replies target one greeting ID in `to` in `Crew/voyage.tsv`.
Visiting probes answer with the second row of their scene in `Probe/reports.tsv`.

## Lines for contract packs

A contract pack doesn't need a table for its lines. A `LONAPSE_CONTRACT_LINE` config node anywhere under
`GameData` is enough. [example_contract_lines.cfg](api/example_contract_lines.cfg) has three of them:

```
LONAPSE_CONTRACT_LINE
{
    contract = MyPack_MunFlyby
    english = The Mun flyby data is in. Nice flying, everyone!
}
```

`contract` is the Contract Configurator contract type, the name of its `CONTRACT_TYPE` node. A contract written in
code uses its C# class name. `on` is `completed`, the default, or `failed`. `english` is what Mission Control
says. Lonapse makes the loñapsE from it with the word list of the action group voicelines. Add `spanish` if you
want to write the Spanish yourself. Several nodes for the same contract are alternatives.

Write values as `<funds>`, not `{funds}`. KSP reads a brace in a config value as the start or end of a node.
`<funds>`, `<science>` and `<rep>` are the rewards of the contract, in a failed line what failing costs.
`<con_sci>` and `<con_rep>` are the same two as in the tables. `<vessel>`, `<body>`, `<day>`, `<contracts>` and
`<funds_total>` work like in the shipped contract lines. Careful, in a contract line `<rep>` is the reward and not the
total reputation like `{rep}` in a table. A line with another value is left out with an error in `KSP.log`. A
line whose value the contract doesn't have is skipped, so give a contract at least one line without values.

A contract with its own lines always plays one of them, never a general contract line. Without a failed line, a
failed contract gets a general one. Lonapse turns the nodes into a contract row and lines like the ones above, so
they show up under the pack's folder in the Mods tab and can be muted there. Bad nodes are listed in `KSP.log`
under `[Lonapse] Contract lines`. Module Manager patches work on these nodes like on any other.

Players can also give one of their own contracts a line for when it's finished and one for when it fails, when
they accept it in Mission Control or in the Contracts tab of the Lonapse window. Those lines beat
the pack's lines and are saved with the game. In a failed line `<funds>` and `<rep>` are what failing costs.
Contracts that accept themselves are not asked about.

Players can also set one finished line and one failed line for every contract. A player's line for the contract
itself always beats them. The pack's lines beat them too, unless the player ticks "Also play these instead of the
lines of contract packs and mods". A value the contract doesn't pay is said as 0 in those lines.

## Probe dialogue

Probe lines use the same fields as crew lines. These examples work together:

1. Copy [example_lineset.cfg](api/example_lineset.cfg) to `GameData/YourMod/`. Replace `myProbeCore` with your
   part's internal name. The part must have `ModuleCommand` with `minimumCrew = 0`. The patch needs Module Manager.
2. Copy [example_lineset.tsv](api/example_lineset.tsv) to `GameData/YourMod/Lonapse/Probe/lineset.tsv`. Its
   `core=pip` matches the lineset registered in the config.
3. Optionally copy [example_probe_lineset.tsv](api/example_probe_lineset.tsv) to
   `GameData/YourMod/Lonapse/Probe/power.tsv` for a contextual power conversation using the same lineset.

`LONAPSE_PROBE_LINES` registers the lineset. A voice can choose it with `lines`, or a part can choose it with
`ModuleLonapse.lines`. The deciding probe core's valid module lineset wins, unless the player has selected a
voice with its own lineset. See [ModuleLonapse](ModuleLonapse.md) for the full selection rules.

Ordinary probe scenes use `flight.*` triggers and `core`. Contextual conversations use `trigger=probe` and a
topic in `on`. The full lists are together under [All flight triggers](#all-flight-triggers) and
[All probe triggers](#all-probe-triggers).

A beep row uses `speaker=probe`, empty Spanish and a caption such as `[beeps happily]`. Put `happy`, `offended`,
`curious`, `scared`, `sleepy`, `proud` or `bored` in `beep`. The caption is text, not a condition. Every line must
have an alternative that fits before the conversation starts, including beep rows with conditions.

The voice lines are prepared before the opening sound plays. A vessel or voice change, or readings that no longer
fit, can cancel a waiting conversation. Radio beeps use the receiver effects. Cabin beeps stay local.

Stress responses use the topics listed under [All probe triggers](#all-probe-triggers). Available readings are
`x_q_kpa`, `x_spin_rpm`, `x_heat_pct`, `x_load_g`, `x_height_m`, `x_descent_ms`, `x_fuel_pct` and `x_stress`.

Probe history belongs to the save and is kept per vessel and science subject. The existing settings for pet
talk, hails, stress, transmission, science and milestones still apply. Turning off calm reports does not turn
off stress conversations. Flight scenes and contextual warnings still share their limits on repeating a cause.

## Compatibility and reload

Use lowercase letters, digits and underscores for new alternative and line IDs. New IDs do not need the old
`rt_` prefix. Keep line IDs stable once you publish them, since replies and repetition memory refer to them.
Older `rt_` names and generated body-specific names still work as aliases. When old names merge, the most recent
saved play time is kept.

Older tables with `role`, `severity`, `trait` for the job and `persona` for personality still load. New tables
use `speaker`, `type`, `job` and `trait`. Do not mix the two sets of column names, since the header decides what
`trait` means. Older `a=` and `b=` conditions, `kind` tables, five-column templates, grouped `chat_` and `st_` IDs,
and fixed probe scene files are also supported.

New tables use one alternative per row, as shown in the examples. The shipped dialogue does not need recorded
speech, `phrases.tsv` or `pools.tsv`. API mod events can still show subtitles if Piper is unavailable.

Use **Reload lines** after changing a TSV. Restart KSP after adding voice or lineset registrations or changing
Module Manager patches. The Mods tab controls API templates and contextual probe templates. Fixed flight scenes
load through the flight-scene reader.
