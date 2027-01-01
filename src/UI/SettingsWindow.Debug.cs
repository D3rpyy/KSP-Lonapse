// The Debug tab: the log, and buttons to hear a line or see a face without waiting for it in a flight.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class SettingsWindow
    {
        private static readonly string[] TestEvents =
        {
            "", "chatter", "relief", "staging", "countdown", "touchdown", "splashdown", "throttle_full", "throttle_cut",
            "plan_node", "burn_soon", "eva_check", "eva_fall", "station_check", "dock_approach", "dock_close", "dock_hard", "docked",
            "chute_semi", "chute_drogue", "chute_full", "blackout_enter", "launch_pad", "liftoff", "orbit_reached", "fuel_low",
            "reentry_heat", "welcome_home",
            "tower_ready", "tower_clear", "tower_airborne", "tower_handoff", "tower_approach", "tower_runway", "tower_final", "tower_go_around", "tower_passing", "tower_touch_go", "tower_landed", "tower_parked", "tower_again", "tower_landed_out",
            "control_handoff", "tower_checkin", "tower_departure", "tower_transfer",
            "plane_checkin", "plane_takeoff", "plane_approach", "plane_go_around", "plane_touch_go", "plane_landed",
            "crew_ready", "crew_ready_alone", "crew_speed", "crew_v1", "crew_rotate", "crew_climb_out", "crew_plane", "landing_rating", "mayday", "mayday_down",
            "haven_ride", "haven_base", "haven_dark", "haven_in_ride", "haven_in", "haven_in_dark", "rescue", "rescue_empty", "rescue_crash", "rover_go", "rover_bump", "rover_jump", "rover_slope", "rover_fast", "rover_slide", "rover_wheel", "rover_fixed", "rover_rolled", "rover_upright", "rover_mark", "rover_arrive", "rover_back", "rover_fall", "rover_seat", "rover_talk", "spin_up", "spin_steady", "spin_talk", "spin_down", "spin_hub_up", "spin_hub_steady", "spin_hub_talk", "spin_hub_down", "blade_lost",
            "rocket_ready", "rocket_ready_alone", "rocket_poll", "rocket_clear", "rocket_mach", "rocket_maxq", "rocket_space",
            "tour_liftoff", "tour_space", "tour_orbit", "tour_arrive", "tour_docked", "tour_part_lost", "tour_landed", "tour_splashed",
            // the crew reads the numbers
            "land_open", "land_open_alone", "land_done", "land_abort", "land_abort_alone", "land_again", "land_again_alone", "land_party", "land_party_alone", "land_home", "land_home_alone", "land_leave", "land_leave_alone", "land_body",
            "land_tipped", "land_tipped_alone", "land_late_open", "land_late_open_alone", "land_late_now", "land_late_now_alone", "land_late_done", "land_late_done_alone", "fuel_short", "fuel_short_alone", "fuel_out", "fuel_out_alone", "fuel_out_fall", "fuel_out_last", "fuel_out_last_alone", "stranded_open", "stranded_open_alone", "stranded", "stranded_alone", "stranded_bridge", "stranded_bridge_alone", "fuel_out_fall_alone", "engine_wait", "engine_wait_alone", "low_climb", "low_climb_alone", "low_fall", "low_fall_alone",
            "land_fast",
            "land_fast_alone", "land_legs", "land_legs_alone", "land_slope", "land_slope_alone", "land_slope_done", "land_slope_done_alone", "land_fuel_ten", "land_fuel_out", "land_contact", "land_engine_off", "land_1202",
            "dock_open", "dock_abort", "dock_fast", "dock_away", "dock_crooked", "dock_left", "dock_right", "dock_up",
            "dock_down", "dock_forward", "dock_back", "dock_capture", "dock_good", "dock_good_alone", "burn_open", "burn_point", "burn_ignition", "burn_late", "burn_over", "burn_done", "burn_done_alone", "burn_short",
            "orbit_apoapsis", "orbit_done", "orbit_low", "entry_open", "entry_heavy", "entry_ease", "entry_shield", "entry_steep",
            "entry_skip", "entry_chute_safe", "entry_chute_now", "entry_alone", "eva_out", "eva_far", "eva_in", "eva_in_alone",
            "eva_pack", "eva_low", "eva_empty", "eva_slow", "eva_feet", "eva_ladder", "sci_done", "sci_alone",
            "sci_again", "sci_value", "sci_send", "sci_send_alone", "sci_sample", "refuel_open", "refuel_open_alone", "refuel_done", "refuel_done_alone", "tanks_move", "tanks_move_alone",
            "probe_land_open", "probe_land_far", "probe_land_done", "probe_land_abort", "probe_land_again", "probe_land_party", "probe_land_home", "probe_land_leave", "probe_land_body",
            "probe_land_tipped", "probe_land_late_open", "probe_land_late_now", "probe_land_late_done", "probe_fuel_short", "probe_fuel_out", "probe_fuel_out_fall", "probe_fuel_out_last", "probe_stranded_open", "probe_stranded", "probe_stranded_bridge", "probe_engine_wait", "probe_low_climb", "probe_low_fall",
            "probe_land_fast", "probe_land_legs", "probe_land_slope", "probe_land_slope_done", "probe_land_fuel_ten",
            "probe_land_fuel_out", "probe_land_contact", "probe_land_engine_off", "probe_land_1202", "probe_dock_open", "probe_dock_fast", "probe_dock_away", "probe_dock_crooked",
            "probe_dock_left", "probe_dock_right", "probe_dock_up", "probe_dock_down", "probe_dock_forward", "probe_dock_back", "probe_dock_capture", "probe_dock_good", "probe_burn_far", "probe_burn_point", "probe_burn_ignition",
            "probe_burn_late", "probe_burn_short", "probe_burn_done", "probe_burn_over", "probe_orbit_apoapsis", "probe_orbit_done", "probe_orbit_low", "probe_entry_ease", "probe_entry_shield", "probe_entry_steep",
            "probe_entry_skip", "probe_entry_chute_safe", "probe_entry_chute_now", "probe_entry_back", "probe_sci_done", "probe_refuel_open", "probe_refuel_done", "probe_tanks_move",
            // game events
            "soi_enter", "science", "part_lost", "power_low", "power_ok", "signal_lost", "signal_back", "crew_lost", "vessel_lost",
            "crash", "after_wreck", "after_damage", "after_split", "after_loss", "scare_over", "scream_mc",
            // Probe and crew in the cabin (a crewed vessel with a probe core)
            "probe_crew",
            // probe events
            "probe_chat", "probe_sleepy",
            "probe_hail", "probe_stress", "probe_say_again", "probe_milestone", "probe_rover", "probe_rover_go", "probe_rover_wheel", "probe_rover_fixed", "probe_rover_rolled", "probe_rover_upright", "probe_rover_mark", "probe_rover_arrive", "probe_rover_back", "probe_rover_fall", "probe_rescue", "probe_rover_talk", "probe_spin_up", "probe_spin_steady", "probe_spin_talk", "probe_spin_down", "probe_blade_lost", "probe_data", "probe_blackout",
            "probe_crash", "probe_wreck", "probe_damage", "probe_scare_over", "probe_scream_mc", "probe_goodbye", "probe_landing", "probe_mayday", "probe_mayday_down", "probe_ready", "probe_parked", "probe_again", "probe_clear", "probe_checklist", "probe_takeoff", "probe_approach", "probe_go_around", "probe_touch_go", "probe_passing", "probe_autopilot",
        };
        // "" (any), the science topics and home (soi_enter)
        private static readonly string[] TestTopics = PhraseTable.TopicCycle();
        private static readonly string[] TestPhases =
        {
            "", "prelaunch", "launch", "ascent", "orbit", "coast", "reentry", "descent", "cruise", "landed", "blackout", "serious", "calm",
        };
        private static readonly string[] TestCauses =
        {
            "", "spin", "gforce", "q", "ground", "heat", "plasma", "fuel", "impulse", "engine_out",
        };
        private static readonly string[] TestBodies =
        {
            "", "sun", "moho", "eve", "gilly", "kerbin", "mun", "minmus", "duna", "ike", "dres", "jool", "laythe", "vall",
            "tylo", "bop", "pol", "eeloo", "generic",
        };
        private static readonly string[] TestKinds =
        {
            "Any line (picked below)", "Radio talk", "Mission Control report", "Crew chat", "Crew report with a reply", "Time warp line", "Sunrise", "Science talk", "Three experiments at once",
        };
        private static readonly string[] TestScreams = Enum.GetNames(typeof(Scream));
        private string testKind = TestKinds[0], testEvent = "", testPhase = "", testCause = "", testBody = "", testTopic = "", testScream = Scream.Yelp.ToString();
        private string testStatus = "", screamStatus = "";

        private void DrawDebug(Settings s)
        {
            ChatterDirector d = Director;
            FaceDriver face = Face;

            // a face that is held looks like a bug when you forgot about it
            if (If("held", face != null && (face.emotionHold != Emotion.None || face.lidForce >= 0f)))
            {
                Card("A face is held");
                GUILayout.Label("Everybody keeps the same face until you let go.", Look.Problem);
                if (GUILayout.Button("Let go") && face != null) { face.emotionHold = Emotion.None; face.lidForce = -1f; }
                EndCard();
            }

            Card("KSP.log and readouts");
            Switch(ref s.quietLog, "No Lonapse lines in KSP.log", "For developers who want a clean log. Warnings and errors still show, and so does one line at the start that says the rest is off. Turn it off again before you send us a log with a bug.");
            GUI.enabled = !s.quietLog;
            bool detail = s.verboseLog || s.mouthDebug, more = Toggle(detail, "Extra detail in KSP.log");
            Tip("Many more lines, also about the mouths and faces. Only useful when we ask for it.");
            if (more != detail) s.verboseLog = s.mouthDebug = more;
            GUI.enabled = true;
            Switch(ref s.showDebug, "Readout at the top left", "Stress, signal, phase, crew, channels and timers of now.");
            Switch(ref s.flightLogWindow, "Flight log window", "What Lonapse remembers of your flights. It also shows at the Space Center and in the Tracking Station.");
            GUI.enabled = flight != null;
            if (GUILayout.Button("Write the kerbal models to a file"))
            {
                string r = KerbalDump.Run();
                try { ScreenMessages.PostScreenMessage("Lonapse: " + r, 6f); } catch (Exception) { }
            }
            GUI.enabled = true;
            Tip("The bones and faces of the kerbals here. Useful when faces don't work with another mod.");
            EndCard();

            if (flight == null)
            {
                Card("Tests");
                Hint("The tests for lines and faces need a crew or a probe, so they are here during a flight.");
                EndCard();
                DrawStatus(null);
                return;
            }

            Card("Hear a line");
            testKind = Cycle("What", testKind, TestKinds);
            GUI.enabled = testKind == TestKinds[0];
            testEvent = Cycle("Event", testEvent, TestEvents);
            testPhase = Cycle("Phase", testPhase, TestPhases);
            testCause = Cycle("Cause", testCause, TestCauses);
            testBody = Cycle("Body", testBody, TestBodies);
            GUI.enabled = testKind == TestKinds[0] || testKind == TestKinds[7];
            testTopic = Cycle("Topic", testTopic, TestTopics, "The experiment of a science line.");
            GUI.enabled = true;
            if (GUILayout.Button("Play")) PlayTest(d);
            GUILayout.Label(string.IsNullOrEmpty(testStatus) ? " " : testStatus, Look.Hint);   // always drawn: keeps the control count stable
            GUILayout.BeginHorizontal();
            GUILayout.Label(HeardText());
            if (GUILayout.Button("Forget", GUILayout.Width(80f))) { LonapseAddon.LineMemory.Clear(); LonapseAddon.SaveLineMemory(); }
            GUILayout.EndHorizontal();
            Tip("Lonapse remembers what you heard, so lines don't repeat soon. Forget starts that over.");
            EndCard();

            Card("See a face");
            if (face != null)
            {
                face.moodTest = Cycle("Something happens", face.moodTest, MoodTable.Events, "An event from the mood table. The faces react as if it happened, without a line.");
                if (GUILayout.Button("Let it happen")) face.Happened(face.moodTest);
                face.emotionHold = (Emotion)Array.IndexOf(Emotions.Names, Cycle("Hold an emotion", Emotions.Name(face.emotionHold), Emotions.Names, "Everybody keeps this face until you pick none."));
                face.emotionTestHears = Look.Toggle(face.emotionTestHears, "Show it like somebody who listens");
                GUILayout.BeginHorizontal();
                bool hold = Look.Toggle(face.lidForce >= 0f, "Hold the eyelids", GUILayout.Width(NameWidth));
                float at = Mathf.Max(0f, face.lidForce);
                at = GUILayout.HorizontalSlider(at, 0f, 1f);
                GUILayout.Label(Label("held lids", Mathf.Round(at * 100f), "0'%'"), Look.Value, GUILayout.Width(ValueWidth));
                GUILayout.EndHorizontal();
                Tip("0% is open, 100% is shut.");
                face.lidForce = hold ? at : -1f;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Every emotion (40 s)")) face.TestEmotions();
                if (GUILayout.Button("Every eye pose (40 s)")) face.TestLids();
                if (GUILayout.Button("Mouth (3 s)") && Mouth != null) Mouth.TestMouth(3f);
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            int dir = Pick("Scream", testScream);
            // the first name is None, which is nothing to hear
            if (dir != 0) do testScream = Step(TestScreams, testScream, dir); while (testScream == TestScreams[0]);
            if (GUILayout.Button("Scream", GUILayout.Width(80f)) && d != null)
                screamStatus = d.TestScream((Scream)Enum.Parse(typeof(Scream), testScream));
            GUILayout.EndHorizontal();
            Tip("Everybody aboard, with the face and the arms.");
            GUILayout.Label(string.IsNullOrEmpty(screamStatus) ? " " : screamStatus, Look.Hint);
            EndCard();

            DrawStatus(d);
        }

        private void DrawStatus(ChatterDirector d)
        {
            if (Folded("What Lonapse is doing now", "status"))
            {
                if (statusLines == null || Event.current.type == EventType.Layout && Time.unscaledTime >= statusAt)
                {
                    statusAt = Time.unscaledTime + 0.25f;
                    statusLines = StatusText(d);
                }
                GUILayout.Label(statusLines, Look.Hint);
            }
            EndCard();
        }

        private string statusLines, heardText;
        private float statusAt;
        private int heardCount = -1;

        private string HeardText()
        {
            int n = LonapseAddon.LineMemory.Count;
            if (n != heardCount) { heardCount = n; heardText = n + " scenes heard and remembered"; }
            return heardText;
        }

        private string StatusText(ChatterDirector d)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("Lonapse ").Append(LonapseAddon.Version).Append(": ").Append(PhraseClips.status);
            sb.Append("\n\nSounds: ").Append(MissingSounds());
            if (d != null)
            {
                float next = d.IntercomTimeToNext;
                sb.Append("\nPhase: ").Append(d.CurrentPhase ?? "-");
                sb.Append("\nRadio gap now: ").Append(d.currentInterval.ToString("0")).Append(" s, next intercom chat ").Append(next < 0f ? "not now" : "in " + next.ToString("0") + " s");
                sb.Append("\nRuntime lines: ").Append(d.RuntimeStats);
            }
            if (Face != null) sb.Append("\n\n").Append(Face.LidStatus).Append('\n').Append(Face.EmotionStatus);
            if (Mouth != null) sb.Append("\n\n").Append(Mouth.Status).Append('\n').Append(Mouth.PortraitStatus);
            if (flight != null && flight.portraits != null) sb.Append('\n').Append(flight.portraits.Status);
            sb.Append("\n\n").Append(flight != null && flight.flightLog != null ? flight.flightLog.Status : "Flight log: not in a flight");
            return sb.ToString();
        }

        /// <summary>The sound folders with fewer clips than they ship with, so a broken install shows.</summary>
        private static string MissingSounds()
        {
            var low = new List<string>();
            for (int i = 0; i < ClipLibrary.Folders.Length; i++)
            {
                int c = ClipLibrary.CountOf(ClipLibrary.Folders[i]);
                if (c < ClipLibrary.MinimumOf(i)) low.Add(ClipLibrary.Folders[i] + " " + c + " of " + ClipLibrary.MinimumOf(i));
            }
            return low.Count == 0 ? "all there" : "missing in " + string.Join(", ", low.ToArray());
        }

        private void PlayTest(ChatterDirector d)
        {
            if (d == null) { testStatus = "no director"; return; }
            try
            {
                switch (Array.IndexOf(TestKinds, testKind))
                {
                    case 1: flight.TestExchange(); testStatus = ""; break;
                    case 2: testStatus = d.DebugRuntimeReport(); break;
                    case 3: testStatus = d.DebugRuntimeChat(); break;
                    case 4: testStatus = d.DebugRuntimeReply(); break;
                    case 5: testStatus = d.DebugWarpLine(); break;
                    case 6: testStatus = d.DebugSunrise(); break;
                    case 7: testStatus = d.DebugScienceTalk(testTopic); break;
                    case 8: testStatus = d.DebugScienceBatch(); break;
                    default: testStatus = d.DebugPlayRandom(testEvent, testPhase, testCause, testBody, testTopic) ?? ""; break;
                }
            }
            catch (Exception e) { testStatus = "error: " + e.Message; Log.Exception("PlayTest", e); }
        }
    }
}
