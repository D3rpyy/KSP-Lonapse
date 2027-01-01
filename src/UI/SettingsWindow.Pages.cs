// The tabs for the player: General, Sound, Crew, Kerbals, Planes, Signal, Subtitles and Mods.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class SettingsWindow
    {
        private static readonly string[] CountDirections = { "Up (1 to 10)", "Down (10 to 1)" };
        private static readonly string[] SignalModes = { "auto", "off", "fixed" }, SignalNames = { "Real", "Always perfect", "Fixed" };
        private bool resetArmed;   // the first click on the reset button, the second one does it

        private void DrawGeneral(Settings s)
        {
            Tuning tu = s.tuning;
            Card("Lonapse");
            Switch(ref s.enabled, "Lonapse is on");
            Switch(ref s.muted, "Muted", "The hotkey does the same during a flight.");
            Hint(MuteHint());
            bool pack = RuntimeVoice.EnglishPackInstalled;
            bool wasEnglish = s.englishVoice;
            GUI.enabled = pack;
            Switch(ref s.englishVoice, "Speak English instead of loñapsE", "loñapsE is the Kerbal language, and the subtitles show what they say. "
                   + "Switching loads every voice again. The radio is quiet for a moment and the game audio can crackle briefly.");
            GUI.enabled = true;
            if (s.englishVoice != wasEnglish) RuntimeVoice.SetLanguage(RuntimeVoice.EnglishActive(s.englishVoice));
            if (!pack) Hint("For English, install Lonapse - English Voices (CKAN or GitHub).");
            EndCard();

            Card("Who talks");
            Switch(ref s.radioEnabled, "Radio with Mission Control");
            Switch(ref s.intercomEnabled, "Intercom between kerbals", "The crew talks among themselves in the cabin.");
            Switch(ref s.evaGroup, "Nearby kerbals join in", "Kerbals on EVA within 150 m talk with Mission Control too. Kerbals in other vessels within 2.3 km talk with the crew over the radio, also without a link to Mission Control.");
            Switch(ref s.beepsEnabled, "Telemetry beeps");
            EndCard();

            Card("At the Space Center");
            Switch(ref s.debriefs, "Debriefs", "After a recovery the crew and Mission Control talk about what happened on that flight. A probe gets a talk of its own. "
                   + "Going back while a flight is still going on starts nothing.");
            Switch(ref s.centerContracts, "Contract results", "Mission Control says it when a contract is finished or fails while you are at the Space Center, like after a recovery.");
            EndCard();

            Card("How much they talk");
            s.rateMultiplier = Mathf.Round(Row("Radio amount", s.rateMultiplier, 0.25f, 4f, s.rateMultiplier, "0.0#'x'", "How often the crew, the probe and Mission Control talk. 2x is twice as often.") * 20f) / 20f;
            // TUNING/tQuiet, the mean gap at stress 0 before the rate multiplier
            tu.tQuiet = Mathf.Round(Row("Quiet between radio talks", tu.tQuiet, 20f, 600f, Mathf.Round(tu.tQuiet), "0' s'", "Average time between radio talks on a calm flight, before Radio amount. Stress makes it shorter.") / 5f) * 5f;
            // TUNING/intercomInterval in seconds, shown in minutes
            tu.intercomInterval = Mathf.Round(Row("Quiet between crew chats", tu.intercomInterval, 30f, 900f, tu.intercomInterval / 60f, "0.#' min'", "Average time between two chats on the intercom on a calm flight. Stress makes it shorter.") / 10f) * 10f;
            float checkGap = Mathf.Round(Row("Station and base check-ins", tu.stationMcMin, 15f, 180f, tu.stationMcMin, "0' s'", "Time between the check-ins of Mission Control at a station or base. The new wait starts when you change this."));
            if (checkGap != tu.stationMcMin || checkGap != tu.stationMcMax)
            {
                tu.stationMcMin = tu.stationMcMax = checkGap;
                host.settingsDirty = true;
                if (Director != null) Director.ResetStationCheckTimer();
            }
            EndCard();

            Card("Time warp");
            Switch(ref s.warpChatter, "Talk during time warp", "Calm talk goes on in time warp. Events wait until the warp ends.");
            GUI.enabled = s.warpChatter;
            tu.warpRateGain = Mathf.Round(Row("More talk at a faster warp", tu.warpRateGain, 0f, 2f, tu.warpRateGain, "0.00", "How much more they talk for every 10x of warp. 0 turns it off.") * 20f) / 20f;
            tu.warpPitchGain = Mathf.Round(Row("Faster voices", tu.warpPitchGain, 0f, 0.2f, tu.warpPitchGain, "0.00", "How much faster the voices sound for every 10x of warp. 0 turns it off.") * 100f) / 100f;
            GUI.enabled = true;
            EndCard();

            Card("Launch countdown");
            GUILayout.BeginHorizontal();
            bool onPad = flight != null && FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.situation == Vessel.Situations.PRELAUNCH;
            bool running = Countdown != null && Countdown.Running;
            GUILayout.Label(capturing ? "Press a key" : KeyText(), GUILayout.Width(NameWidth));
            if (GUILayout.Button(capturing ? "Cancel" : "Change key")) capturing = !capturing;
            GUI.enabled = Countdown != null && (running || onPad);
            if (GUILayout.Button(running ? "Stop" : "Start now"))
            {
                if (running) Countdown.Stop();
                else Countdown.Start(FlightGlobals.ActiveVessel);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            Tip("The key starts and stops the countdown on the launch pad. While you pick a key, Backspace leaves it without one and Escape keeps the old one.");
            int dir = Choice("Count", s.countdownDown ? 1 : 0, CountDirections, "Up is the Lonapse way. Down is like a real launch. Both end with liftoff.");
            if ((dir == 1) != s.countdownDown) { s.countdownDown = dir == 1; host.settingsDirty = true; pendingSave = true; }
            Switch(ref s.countdownAutoStage, "Stage on liftoff", "The countdown fires the first stage for you.");
            EndCard();

            if (Folded("Which lines they pick", "lines"))
            {
                tu.traitPreference = Mathf.Round(Row("Fit the job", tu.traitPreference, 0f, 1f, Mathf.Round(tu.traitPreference * 100f), "0'%'", "The chance that a kerbal says a line for their job (pilot, engineer, scientist). A higher value makes lines repeat sooner.") * 20f) / 20f;
                tu.personaPreference = Mathf.Round(Row("Fit the character", tu.personaPreference, 0f, 1f, Mathf.Round(tu.personaPreference * 100f), "0'%'", "The chance of a line for their personality (brave, dim, badass). A higher value makes lines repeat sooner.") * 20f) / 20f;
            }
            EndCard();

            if (Folded("Reset", "reset"))
            {
                Hint("Puts the fine tuning back: how much they talk, the pitch and sound of the voices, the faces and the probe limits. Your volumes, switches, subtitles, probe voices and contract lines stay.");
                if (GUILayout.Button(resetArmed ? "Click again to put it back" : "Put the fine tuning back to normal"))
                {
                    if (resetArmed) host.ResetTuning();
                    resetArmed = !resetArmed;
                }
            }
            EndCard();
        }

        // these two only change with the hotkeys, so the texts are not made again every frame
        private string muteHint, muteHintKey, keyText, keyTextKey;

        private string MuteHint()
        {
            string k = host.HotkeyText;
            if (k != muteHintKey) { muteHintKey = k; muteHint = "Hotkey: " + k; }
            return muteHint;
        }

        private string KeyText()
        {
            string k = host.CountdownKeyText;
            if (k != keyTextKey) { keyTextKey = k; keyText = "Hotkey: " + k; }
            return keyText;
        }

        private void DrawSound(Settings s)
        {
            Card("Volume");
            s.masterVolume = Volume("Everything", s.masterVolume, 1f);
            s.controlVolume = Volume("Mission Control", s.controlVolume);
            s.crewVolume = Volume("Crew on the radio", s.crewVolume);
            s.intercomVolume = Volume("Crew on the intercom", s.intercomVolume);
            s.evaRadioVolume = Volume("Crew on EVA", s.evaRadioVolume);
            s.calloutVolume = Volume("Callouts", s.calloutVolume, 2f, "Short calls like staging, chutes and the countdown.");
            s.screamVolume = Volume("Screams and gasps", s.screamVolume, 2f);
            s.beepVolume = Volume("Probe beeps", s.beepVolume, 2f);
            s.sfxVolume = Volume("Sound effects", s.sfxVolume, MixMath.MaxVolume, "All sound effects together. The ones below also have a volume of their own.");
            EndCard();

            Card("Radio");
            s.radioStatic = Volume("Static", s.radioStatic, MixMath.MaxVolume, "All radio hiss, bursts and crackle, for the crew and Mission Control. 0% silences it.");
            s.blackoutStaticVolume = Volume("Static in a reentry blackout", s.blackoutStaticVolume, 1f);
            Switch(ref s.rogerBeep, "Roger beep", "A short beep when somebody is done talking.");
            Switch(ref s.intercomRadioFx, "Intercom sounds like the radio", "Chats between the crew sound like the radio instead of a voice in the cabin.");
            Switch(ref s.masterAlarm, "Master alarm", "A soft alarm in the background at very high stress.");
            Switch(ref s.landingTones, "Tones on landing and splashdown");
            Switch(ref s.stageTone, "Tone on staging");
            EndCard();

            Card("In the cabin");
            Switch(ref s.cabinStereo, "Cabin stereo (IVA)", "In IVA you hear the crew from where they sit, softer when they are far away. Also while you float around with FreeIva. Best with headphones.");
            SwitchVolume(ref s.cabinSfx, ref s.cabinVolume, "Fans and hum (IVA)", "The sound of the cabin from the inside. When the batteries run flat the fans power down.");
            GUI.enabled = s.cabinSfx;
            s.cabinThrustVolume = Volume("Rattle of the engines (IVA)", s.cabinThrustVolume);
            s.cabinSeparationVolume = Volume("Bang of a separation (IVA)", s.cabinSeparationVolume);
            GUI.enabled = true;
            SwitchVolume(ref s.dockingSfx, ref s.dockingVolume, "Airlock", "On docking and undocking.");
            SwitchVolume(ref s.hatchSfx, ref s.hatchVolume, "Hatch", "When a kerbal goes out on EVA or comes back in.");
            Switch(ref s.soiSfx, "Ping in a new sphere of influence");
            EndCard();

            Card("On EVA");
            SwitchVolume(ref s.evaBreathing, ref s.breathVolume, "Breathing in the helmet");
            SwitchVolume(ref s.footstepSfx, ref s.footstepVolume, "Footsteps");
            SwitchVolume(ref s.thudSfx, ref s.thudVolume, "Thuds", "When a kerbal lands hard or falls.");
            Switch(ref s.jetpackSfx, "Jetpack switch");
            Switch(ref s.jetpackLoopSfx, "Jetpack thrusters");
            GUI.enabled = s.jetpackSfx || s.jetpackLoopSfx;
            s.jetpackVolume = Volume("Jetpack volume", s.jetpackVolume, MixMath.MaxVolume, "For the switch and the thrusters.");
            GUI.enabled = true;
            Switch(ref s.flagSfx, "Planting a flag");
            EndCard();
            Hint("For the sounds in the cabin and on EVA 80% is the normal loudness. Above that, loud hits can distort a little.");
        }

        private void DrawCrew(Settings s)
        {
            s.runtimeVoice = true;
            string why = RuntimeVoice.Missing("mc");
            if (If("novoice", why != null)) GUILayout.Label("The voices don't work: " + why, Look.Problem);

            Card("Topics");
            Switch(ref s.planChatter, "Maneuver nodes");
            Switch(ref s.throttleCallouts, "Full throttle and engine cut-off");
            Switch(ref s.launchCalls, "Launch calls", "The checklist on the pad, Mach 1 and max Q in a rocket. The calls of a plane are in the Planes tab.");
            Switch(ref s.groundTalk, "Landing on and leaving a planet or moon");
            Switch(ref s.fuelTalk, "Refueling and moving fuel");
            Switch(ref s.roverTalk, "Driving a rover", "Bumps, jumps, broken wheels and small talk on the way. A probe rover has its own switch in the Probes tab.");
            Switch(ref s.spinTalk, "Centrifuges", "A ring or a whole ship that spins to make gravity. Also for probes.");
            EndCard();

            Card("Callouts");
            Switch(ref s.readNumbers, "Crew callouts", "The crew reads out the numbers. With two kerbals aboard one flies and the other reads. A kerbal alone or a probe hears it from Mission Control.");
            GUI.enabled = s.readNumbers;
            GUILayout.BeginHorizontal();
            GUILayout.Space(24f);
            GUILayout.BeginVertical();
            Switch(ref s.readLanding, "Landing", "Height, speed and fuel.");
            Switch(ref s.readDocking, "Docking", "Distance and speed.");
            Switch(ref s.readBurns, "Burns and orbit");
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            Switch(ref s.readEntry, "Atmospheric entry");
            Switch(ref s.readEva, "EVA", "Distance and jetpack fuel.");
            Switch(ref s.readScience, "Science");
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            Switch(ref s.heightsInFeet, "Heights and distances in feet", "Also for the cockpit computer of a plane.");
            Switch(ref s.runtimeReports, "Mission Control reports", "Now and then: orbit, altitude, speed, fuel or the mission day, with the real values.");
            Switch(ref s.runtimeScience, "Science points and contract funds", "After a science reaction or a finished contract, Mission Control says the numbers.");
            EndCard();

            Card("Mission Control reacts to");
            Switch(ref s.eventSoi, "A new sphere of influence");
            Switch(ref s.eventScience, "Science");
            Switch(ref s.eventPartLoss, "Lost parts");
            Switch(ref s.eventPower, "Low power");
            Switch(ref s.eventSignal, "Lost and regained signal");
            Switch(ref s.eventCrewLoss, "A lost kerbal");
            Switch(ref s.eventVesselLoss, "A crashed probe");
            EndCard();

            Card("Action groups");
            Switch(ref s.actionVoicelines, "A line when an action group fires", "Abort, Gear, Lights, Brakes, RCS, SAS and Custom 1 to 10. Set the lines of a craft up with the Lonapse button in the VAB or SPH.");
            GUI.enabled = s.actionVoicelines;
            Switch(ref s.actionVoiceDefaults, "Built-in lines on a craft without its own", "A craft you never set up calls out Abort, Gear and Lights.");
            s.actionVoiceCooldown = Row("Quiet time per group", s.actionVoiceCooldown, 1f, 30f, s.actionVoiceCooldown, "0.0' s'", "How long the same action group stays quiet after a line.");
            GUI.enabled = true;
            EndCard();
        }

        private void DrawKerbals(Settings s)
        {
            Tuning tu = s.tuning;
            Card("Character");
            Switch(ref s.personalityEffects, "Personality", "Courage, stupidity, badass and veteran change what a kerbal says and when they panic.");
            Switch(ref s.screams, "Screams and gasps");
            RuntimeVoice.Sniffs = s.screams;
            EndCard();

            Card("Faces and bodies");
            bool mouths = s.mouthAnimation;
            Switch(ref s.mouthAnimation, "Mouths move while they talk");
            if (mouths != s.mouthAnimation && Mouth != null) Mouth.Invalidate();
            Switch(ref s.faceExpressions, "Expressions", "Faces show what they feel, from what they say and from what happens in the flight.");
            Switch(ref s.eyelids, "Eyelids", "The eyes go along with what a kerbal feels, and they can close.");
            GUI.enabled = s.eyelids;
            Switch(ref s.blinking, "Blinking", "Off: nobody blinks, also not in the main menu. The eyes still react, like a squint at high G or shut eyes after passing out.");
            Switch(ref s.eyelashes, "Eyelashes", "Needs the eyelids.");
            GUI.enabled = true;
            Switch(ref s.headTurn, "Look at who is talking");
            Switch(ref s.armFlail, "Flail the arms while screaming");
            EndCard();

            if (Folded("Modifiers", "faces"))
            {
                GUILayout.Label("Faces", Look.Header);
                tu.emotionStrength = Mathf.Round(Row("Feelings from a line", tu.emotionStrength, 0f, 1.5f, Mathf.Round(tu.emotionStrength * 100f), "0'%'", "How strongly a face shows the feeling of a line.") * 20f) / 20f;
                tu.moodStrength = Mathf.Round(Row("Moods from the flight", tu.moodStrength, 0f, 1f, Mathf.Round(tu.moodStrength * 100f), "0'%'", "How strongly a face shows the longer feelings, like the worry after a crash.") * 20f) / 20f;
                tu.lidCalm = Mathf.Round(Row("Eyes at rest", tu.lidCalm, 0f, 1f, Mathf.Round(tu.lidCalm * 100f), "0'%'", "How far the lids are down on a calm face. Lower is wider open.") * 20f) / 20f;
                tu.mouthOpenDeg = Mathf.Round(Row("Mouth", tu.mouthOpenDeg, 0f, 45f, tu.mouthOpenDeg, "0' deg'", "How far the mouth opens while they talk.") * 2f) / 2f;
                tu.headTurnMaxDeg = Mathf.Round(Row("Head", tu.headTurnMaxDeg, 0f, 60f, tu.headTurnMaxDeg, "0' deg'", "How far a head turns to who is talking."));
                GUILayout.Label("Voices", Look.Header);
                tu.genderPitchMale = Mathf.Round(Row("Pitch of the men", tu.genderPitchMale, 0.8f, 1.3f, tu.genderPitchMale, "0.00'x'", "Every kerbal keeps a voice of their own, this moves all the men.") * 100f) / 100f;
                tu.genderPitchFemale = Mathf.Round(Row("Pitch of the women", tu.genderPitchFemale, 0.8f, 1.3f, tu.genderPitchFemale, "0.00'x'", "Every kerbal keeps a voice of their own, this moves all the women.") * 100f) / 100f;
                tu.crewPlaybackSpeed = Mathf.Round(Row("Speed", tu.crewPlaybackSpeed, 0.75f, 1.25f, tu.crewPlaybackSpeed, "0.00'x'", "Changes the speed and the pitch together. Use the pitch sliders to balance it.") * 100f) / 100f;
                tu.crewStressSemitones = Mathf.Round(Row("Higher under stress", tu.crewStressSemitones, 0f, 6f, tu.crewStressSemitones, "0.0' st'", "How many semitones a voice goes up under stress.") * 10f) / 10f;
                tu.crewPitchMax = Mathf.Round(Row("Highest pitch", tu.crewPitchMax, DcMath.CrewSpreadMax, 1.6f, tu.crewPitchMax, "0.00'x'", "Stress never makes a voice higher than this. The pitch and speed sliders come on top.") * 100f) / 100f;
                tu.crewGritMix = Mathf.Round(Row("Grit under stress", tu.crewGritMix, 0f, 2f, tu.crewGritMix * 100f, "0'%'", "A rough edge that follows stress and G forces.") * 20f) / 20f;
                tu.crewWobbleMix = Mathf.Round(Row("Wobble under stress", tu.crewWobbleMix, 0f, 2f, tu.crewWobbleMix * 100f, "0'%'", "A shake in the voice that follows stress and G forces.") * 20f) / 20f;
                tu.crewLpCalm = Mathf.Round(Row("Brightness", tu.crewLpCalm, 1800f, 8000f, tu.crewLpCalm, "0' Hz'", "How clear the crew sounds on the radio. Lower is more muffled.") / 100f) * 100f;
                Switch(ref s.voiceCompressor, "Even out loud and quiet speech");
                s.voiceBoostDb = Mathf.Round(Row("Louder voices", s.voiceBoostDb, 0f, 12f, s.voiceBoostDb, "0' dB'"));
            }
            EndCard();
        }

        private void DrawPlanes(Settings s)
        {
            Card("Takeoff");
            Switch(ref s.takeoffCalls, "V1 and rotate callouts", "The crew calls the speeds during the takeoff roll. A probe hears them from Mission Control.");
            EndCard();

            Card("Airfields");
            Switch(ref s.towerRadio, "The tower talks to planes", "Off: Mission Control does it.");
            EndCard();

            Card("Cockpit computer");
            SwitchVolume(ref s.cockpitWarnings, ref s.warningVolume, "Cockpit warnings", "Pull up, stall, terrain, sinking, wheels, bank angle and traffic. The volume is also for the heights.");
            Switch(ref s.heightCallouts, "Read out the height while landing", "Feet or metres is in the Crew tab, under Callouts.");
            Switch(ref s.warningsIvaOnly, "Only heard in IVA");
            if (GUILayout.Button("Open the folder for your own warning sounds")) CockpitWarnings.OpenCustomFolder();
            Tip("Your own sounds replace ours after a restart of KSP.");
            EndCard();
        }

        private void DrawSignal(Settings s)
        {
            Tuning tu = s.tuning;
            Card("Signal with Mission Control");
            int was = Math.Max(0, Array.IndexOf(SignalModes, s.signalMode));
            int mode = Choice("Signal strength", was, SignalNames, "Real: from CommNet or RemoteTech. Always perfect: no loss of signal. Fixed: it stays at the level you set.");
            if (mode != was) { s.signalMode = SignalModes[mode]; host.settingsDirty = true; pendingSave = true; }
            GUI.enabled = s.signalMode == "fixed";
            s.signalFixed = Volume("Fixed level", s.signalFixed, 1f);
            GUI.enabled = true;
            s.weakSignalVolume = Volume("Noise on a weak signal", s.weakSignalVolume, MixMath.MaxVolume, "Extra static, crackle and grit on Mission Control when the signal gets weak. 0% keeps it clean.");
            Switch(ref s.signalDropouts, "Dropouts on a weak signal", "The lines of Mission Control cut out for a moment.");
            EndCard();

            Card("Distance");
            Switch(ref s.lightDelay, "Light delay mode", "Mission Control answers later when you are far from Kerbin. You hear a faint hiss while the call travels, and far out the talk keeps to shorter exchanges.");
            GUI.enabled = s.lightDelay;
            tu.lightDelayMax = Row("Longest wait", tu.lightDelayMax, 1f, DcMath.LightDelayCeiling, tu.lightDelayMax, "0' s'", "The wait near the outer planets. Duna gets about 80% of it and the Mun under 10%.");
            GUI.enabled = true;
            EndCard();

            Card("On EVA");
            Switch(ref s.evaRadio, "Suit radio", "A kerbal on EVA talks over the radio of the suit.");
            Switch(ref s.evaRelay, "Relay through a nearby ship", "The suit radio reaches Mission Control through a ship close by.");
            EndCard();
        }

        private void DrawSubtitles(Settings s)
        {
            Card("Subtitles");
            Switch(ref s.subtitles, "Show subtitles");
            GUI.enabled = s.subtitles;
            Switch(ref s.spanishSubtitles, "In Spanish", "Shows the Spanish that loñapsE is made of, instead of English. Numbers are written as words. Your own words in Director Mode stay as you typed them.");
            Switch(ref s.subtitleSpeaker, "Name of the speaker");
            Switch(ref s.subtitleColors, "A colour per speaker");
            if (GUILayout.Button("Preview") && host.subtitles != null)
            {
                host.subtitles.settings = s;
                host.subtitles.ShowTest(FirstCrewName());
            }
            EndCard();

            Card("Place");
            int pd = Pick("Position", SubtitleLayout.PresetCaption(s.subtitlePos));
            if (pd != 0) { s.subtitlePos = SubtitleLayout.StepPreset(s.subtitlePos, pd); host.settingsDirty = true; pendingSave = true; }
            GUI.enabled = s.subtitles && s.subtitlePos == SubtitleLayout.Custom;
            s.subtitleX = Mathf.Round(Row("Horizontal", s.subtitleX, 0f, 1f, Mathf.Round(s.subtitleX * 100f), "0'%'", "Only for the custom position.") * 100f) / 100f;
            s.subtitleY = Mathf.Round(Row("Vertical", s.subtitleY, 0f, 1f, Mathf.Round(s.subtitleY * 100f), "0'%'", "Only for the custom position.") * 100f) / 100f;
            GUI.enabled = s.subtitles;
            // a custom position is exactly where the player put it. The saved choice stays for the other positions
            bool custom = s.subtitlePos == SubtitleLayout.Custom;
            GUI.enabled = s.subtitles && !custom;
            bool clear = Toggle(s.subtitleAvoidHud && !custom, "Keep clear of the flight UI");
            if (!custom) s.subtitleAvoidHud = clear;
            Tip(custom ? "Off with a custom position, so the subtitles stay exactly where you put them."
                       : "Moves the subtitles out of the way of the navball, the portraits, the staging list and other parts of the flight UI.");
            GUI.enabled = s.subtitles;
            EndCard();

            Card("Look");
            s.subtitleSize = Mathf.Round(Row("Text size", s.subtitleSize, 0.7f, 1.6f, Mathf.Round(s.subtitleSize * 100f), "0'%'") * 20f) / 20f;
            s.subtitleWidth = Mathf.Round(Row("Width", s.subtitleWidth, SubtitleLayout.MinWidthScale, SubtitleLayout.MaxWidthScale, Mathf.Round(s.subtitleWidth * 100f), "0'%'",
                                              "It never covers the navball, the portraits or the staging list, so it can stop growing.") * 20f) / 20f;
            s.subtitleOpacity = Mathf.Round(Row("Background", s.subtitleOpacity, 0f, 1f, Mathf.Round(s.subtitleOpacity * 100f), "0'%'", "How dark the box behind the text is.") * 20f) / 20f;
            int max = (int)Math.Round(Row("Subtitles at once", s.subtitleMaxEntries, 1f, Settings.SubtitleMaxEntriesCap, Mathf.Round(s.subtitleMaxEntries), "0"));
            s.subtitleMaxEntries = Math.Max(1, Math.Min(Settings.SubtitleMaxEntriesCap, max));
            s.subtitleHold = Mathf.Round(Row("Stay on screen", s.subtitleHold, 0f, SubtitleLayout.MaxHold, s.subtitleHold, "0.0' s'", "How long a subtitle stays after its line is spoken.") * 10f) / 10f;
            EndCard();
            GUI.enabled = true;
        }

        private static string FirstCrewName()
        {
            try
            {
                Vessel v = FlightGlobals.ActiveVessel;
                if (v == null) return null;
                List<ProtoCrewMember> crew = v.RealCrew();
                return crew != null && crew.Count > 0 && crew[0] != null ? crew[0].name : null;
            }
            catch (Exception) { return null; }
        }

        // ------------------------------------------------ mods

        private string modTestEvent, modTestStatus;
        private string[] modEventIds;

        private void DrawMods(Settings s)
        {
            ChatterDirector d = Director;
            Card("Mods with lines for Lonapse");
            if (PhraseClips.modTemplateCounts.Count == 0)
                Hint("No other mod ships lines for Lonapse. A mod puts them in GameData/<Mod>/Lonapse/*.tsv (docs/API.md).");
            else
            {
                Hint("Switch a mod off and Lonapse never plays its lines and ignores its events.");
                bool changed = false;
                if (PhraseClips.modTemplateCounts.Count > 5)
                {
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("All on")) { PhraseClips.mutedMods.Clear(); changed = true; }
                    if (GUILayout.Button("All off"))
                    {
                        foreach (var kv in PhraseClips.modTemplateCounts) PhraseClips.mutedMods.Add(kv.Key);
                        changed = true;
                    }
                    GUILayout.EndHorizontal();
                }
                foreach (var kv in PhraseClips.modTemplateCounts)
                {
                    bool on = !PhraseClips.mutedMods.Contains(kv.Key);
                    bool non = Toggle(on, kv.Key + " (" + kv.Value + " lines" + (PhraseClips.compatMods.Contains(kv.Key) ? ", by Lonapse" : "") + ")");
                    if (non == on) continue;
                    if (non) PhraseClips.mutedMods.Remove(kv.Key); else PhraseClips.mutedMods.Add(kv.Key);
                    changed = true;
                }
                if (changed)
                {
                    PhraseClips.ApplyModMutes();
                    s.mutedMods = PhraseClips.MutedModsValue();
                    host.settingsDirty = true; pendingSave = true;
                }
            }
            EndCard();

            Card("For modders");
            Switch(ref s.modTools, "Show the tools for modders", "Reload the lines without a restart and try an event of a mod.");
            EndCard();
            if (!If("modtools", s.modTools)) return;

            Card("Try your lines");
            if (GUILayout.Button("Reload lines (Lonapse and mods)"))
            {
                try { modTestStatus = PhraseClips.ReloadRuntimeTemplates(); }
                catch (Exception e) { modTestStatus = "reload error: " + e.Message; Log.Exception("ReloadRuntimeTemplates", e); }
                // the event list follows at the next Layout pass (changing it now breaks the IMGUI layout)
            }
            Tip("Reads every line file again, so an edited file works without a restart. Bad rows go to KSP.log.");
            if (modEventIds == null || Event.current.type == EventType.Layout)
                modEventIds = ModEvents.Ids(PhraseClips.runtimeTemplates).ToArray();
            if (modEventIds.Length > 0)
            {
                if (modTestEvent == null || Array.IndexOf(modEventIds, modTestEvent) < 0) modTestEvent = modEventIds[0];
                modTestEvent = Cycle("Event", modTestEvent, modEventIds);
            }
            else GUILayout.Label("No mod events loaded.");
            GUI.enabled = d != null;
            if (GUILayout.Button("Test mod event") && d != null && modEventIds.Length > 0)
            {
                try { modTestStatus = d.TestModEvent(modTestEvent); }
                catch (Exception e) { modTestStatus = "error: " + e.Message; Log.Exception("TestModEvent", e); }
            }
            GUI.enabled = true;
            if (d == null) Hint("An event can only be tested during a flight.");
            GUILayout.Label(string.IsNullOrEmpty(modTestStatus) ? " " : modTestStatus);
            EndCard();
            Card("Last mod events");
            GUILayout.Label(d != null && d.modLog.Count > 0 ? string.Join("\n", d.modLog.ToArray()) : "No mod events yet.");
            EndCard();
        }
    }
}
