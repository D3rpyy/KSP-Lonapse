# Writing your own lines

Lonapse reads its dialogue from `.tsv` files. That is a table in a text file, with a tab between the columns. This page
walks through the three example tables in [docs/api](api). For every column, trigger and condition there is the
[API guide](API.md).

You don't need any of this for a line you type in the game. For those, see [Director Mode](DIRECTOR.md) and
[Action groups and contracts](VOICELINES.md).

## Which example do I need?

| You want | Start with | Copy it to |
|---|---|---|
| Lines for a probe of your own | [example_lineset.tsv](api/example_lineset.tsv) with [example_lineset.cfg](api/example_lineset.cfg) | `GameData/YourMod/Lonapse/Probe/lineset.tsv` |
| A probe that talks about its battery or another reading | [example_probe_lineset.tsv](api/example_probe_lineset.tsv) | `GameData/YourMod/Lonapse/Probe/power.tsv` |
| Lines for things your mod does | [example_mod.tsv](api/example_mod.tsv) | `GameData/YourMod/Lonapse/example_mod.tsv` |

You can open a `.tsv` in a spreadsheet program. Keep the tabs when you save, and save it as UTF-8. Leave the first row
as it is, because Lonapse finds the columns by their names.

## How a table works

One row is one way to say one line. These columns matter most, the rest can stay like in the examples:

| Column | What you put in it |
|---|---|
| `id` | A name for this row that nothing else uses |
| `line` | The name of the line. Rows with the same `line` are different ways to say the same thing |
| `scene` | The name of the conversation |
| `seq` | The place in the conversation, 1, 2, 3 and so on |
| `speaker` | `kerbal_a`, `kerbal_b`, `mission_control` or `probe` |
| `trigger` | When Lonapse asks for this conversation |
| `on` | Which event or topic it is for |
| `when` | Conditions for this row. Empty always fits |
| `prefer` | A higher number wins when more rows fit |
| `spanish` | What the voice says. It becomes loñapsE |
| `english` | The subtitle |

## example_lineset.tsv, a small conversation

The first scene is `pip_chat_01`. It has three rows, so three lines after each other:

| seq | speaker | english | beep |
|---|---|---|---|
| 1 | `mission_control` | Hello {probe}, how's the view today? | |
| 2 | `probe` | [beeps happily] | `happy` |
| 3 | `mission_control` | Glad to hear it. Keep it up. | |

- `trigger` is `flight.probe_chat`, so it plays as small talk with a probe.
- `phase` is `idle`, so it only comes in the quiet parts of a flight.
- `core` is `pip`. That is the set of lines that `example_lineset.cfg` registers. Only a probe that uses `pip` says them.
- `{probe}` becomes the name of the probe. Use it in the lines of one core too, because a player or a mod can give that core another name.
- The probe row has no Spanish, because a probe doesn't speak. `beep` picks the mood of the sound and `english` is what
  the subtitle shows.

To write your own scene, copy the three rows and change `id`, `line`, `scene` and the texts.

## example_probe_lineset.tsv, with a real number

This one only plays when something is true. Its first row has `ec<15` in `when`, so the battery has to be under 15
percent. The text says "battery at {ec} percent", and Lonapse fills in the real value. The `trigger` is `probe` and `on` is
`probe.power`, which is the topic. It uses the same `pip` set.

## example_mod.tsv, lines for a mod

A mod calls Lonapse when something happens, like `examplemod.repair_done`. This table has the lines for that. Its rows
come in a few kinds, and `trigger` tells them apart:

| `trigger` | What the row does |
|---|---|
| `meta` | Settings of an event, like how long it stays quiet afterwards. Nobody says it |
| `chat` | The kerbals talk about it |
| `event` | Mission Control says something about it |
| `reply` | A kerbal answers. `to` holds the name of the line it answers |
| `experiment`, `device`, `contract` | Gives something from your mod a name that the lines can use |
| `science`, `contract_funds`, `contract_done`, `contract_failed` | Mission Control about that experiment or contract |

The repair conversation, `chat_examplemod_repair`, shows how one line gets more versions. Its first line has three rows
with `seq` 1:

| `when` | `prefer` | english |
|---|---|---|
| `job_a=engineer` | 0 | {other}, I tested {x_part}. The repair checks out. |
| `job_a!=engineer` | 0 | {other}, I think {x_part} works now. I followed the manual. |
| `job_a!=engineer trait_a=nervous` | 1 | {other}, I followed the manual to repair {x_part}. Can you check it? |

An engineer always gets the first one. Somebody else gets the second. A nervous kerbal fits the second and the third,
and gets the third because its `prefer` is higher.

`{other}` is the name of the other kerbal. A name that starts with `x_`, like `{x_part}`, comes from the mod itself. The
code that sends it is in [LonapseWrapper.cs](api/LonapseWrapper.cs), and [Calling the API](API.md#calling-the-api)
explains it.

When you copy this table, replace `examplemod` everywhere, in the table and in your code.

## Try it

1. Turn on **Show the tools for modders** in the Mods tab.
2. Save your file and press **Reload lines**. After a change in a `.cfg`, restart KSP.
3. Fly something that fits. For the event of a mod you can press **Test mod event** in a flight.
4. Nothing happens? Look in `KSP.log` for lines with `[Lonapse]`. A row with a mistake is named there.

Don't edit the files in `GameData/Lonapse`. You lose those changes with the next update.
