# Eyelids and moods

How the eyes work and how a mood shows on a face. Back to the [developer notes](../DEVELOPMENT.md).

## Eyelids

The lids are modelled after the kerbals of KSP2: a soft rim around the eye that flows into the face, an upper and a lower lid
that come out from under it, edges that can slant, and lashes. Women have a dark line with long lashes at the outer corner. Men
have a thin smooth line with very short lashes. The lid is thick because the pupil has to fit under it, so the line of the women also goes around
its edge to the eyeball. Otherwise a strip of skin shows under the lashes.

- [LidMesh.cs](../../src/Kerbals/LidMesh.cs) works out the shape for a pose. No KSP code. The numbers of the two stock heads are in it.
  The rim lies on the real skin of the head, with its light, texture and bones, so there is no visible line and it moves with the cheeks.
- [HeadSkin.cs](../../src/Kerbals/HeadSkin.cs) is that skin. It is read from the head mesh in the game. The slim suits have a mesh a mod
  can not read, those use the numbers in [HeadSkinData.cs](../../src/Kerbals/HeadSkinData.cs). `KSP.log` says which one was used.
- [LidPose.cs](../../src/Kerbals/LidPose.cs) decides what the eyes do. No KSP code either.
- [Eyelids.cs](../../src/Kerbals/Eyelids.cs) makes the meshes on the model. A model with other eyes gets none, and `KSP.log` says so.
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
| Sun in the face on EVA, an orbital sunrise | squint with both lids, with the slant of the mood so a sad kerbal stays sad. On EVA not behind a lowered visor, and not when a planet, a hill, a building or a part blocks the sun |
| Badass | never scared. Worried and scared become focused, and real danger gives a grin |
| Three to seven minutes without talk or stress | drowsy, any news or jolt wakes them up |

`EyeReactions.For` gives an event a short reaction: startled, bad news, relief or good news. It is asked twice. `PlayEvent` asks it when
the event happens, also when the line has to wait or never plays. `FaceDriver.HearLine` asks it when the first line of a scene starts
to play, also one from Mission Control, but only for a shock or bad news. The same reaction does not come twice within 8 seconds.

[Emotions.cs](../../src/Kerbals/Emotions.cs) gives every line an emotion for the eyes and the mouth. The optional column `emotion` at the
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

In a scream the arms go up (`ScreamPose.Arm`). On EVA the helmet is much bigger than in the cabin, so `FaceDriver.KeepOffHelmet` turns first the
upper arm and then the forearm out of the sphere that KSP has around it. The thickness of the sleeve and the length of the hand are guesses,
and it is not tested in the game.

## Moods

A happy or excited line does not break through a bad mood (`Emotions.Under`). A worried kerbal looks focused while they say or hear it, and every such line takes some of the worry away.
After the voice a speaker holds the emotion for 2.5 to 4 seconds, and then the face glides to the mood in about three seconds. [Moods.cs](../../src/Kerbals/Moods.cs) keeps how somebody feels after that, and it needs no line.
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
idle animations of KSP come by, but only with a good feeling. A mood shows for a part and the stock face fills the rest. That is only for how strong the
mouth is (`MouthState.Weight`). Which mouth it is stays ours (`MouthState.Shape`), because a mix with the random stock mouth turned a closed
smile into a creepy row of teeth. Under a
feeling that is not good `FaceMath.NoGrin` takes the stock grin away. While the crew mourns every mouth is sad, whatever the mood was. After a death that takes half of `somberTime`, 90 s. Then `crew_lost` in `moods.tsv` still keeps them sad, for about two to three minutes in total before it fades. A probe has a mood too. It has no face, but it picks beeps that fit. Inside a ship KSP picks
the head pose with the same numbers as the mouth. The poses of the men repeat without end and those of the women play once, so men with a
feeling kept bobbing their heads. `FaceDriver.Steady` lets the head only drift along, too slow for a bob. That also
left the head in one pose until the mood was over, so `HeadLooks` turns it a few degrees every 2.5 to 7 seconds. A scared man keeps
the shaking, but `FaceMath.Level` takes the lean to the sides out of it. `Emotions.LidLimit` keeps bored and doubtful lids off the pupils. Nothing is saved. After a load, a
revert or a scene change a `start_` event gives everybody a feeling that fits the place of the ship. `moodStrength` is in the Kerbals tab, and you can try every event in the Debug tab.

A crew must not look like copies. Every emotion has four to six mouths with slightly other lids (`FaceStyle.Eyes`), everybody has a favourite, and nobody takes the one somebody
else with that emotion wears while there is another. A long mood takes another mouth after each breather. Kerbals also differ in how much
they show, how soon they react, how long it lasts and a little in their lids. One in four events gets a neighbouring feeling, like happy where
the table says excited (`Mood.OwnTake`). It all comes from the name, so a kerbal stays the same kerbal.

`lidCalm` is how far the lids hang in a calm face. A probe has no eyes, so nothing changes there. How it looks in the game is not tested yet.
