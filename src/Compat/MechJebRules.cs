// MechJeb autopilots without KSP: when a new state counts, how a job ended and which mod event that is. MechJebBridge
// reads MechJeb and asks these. A done ascent, landing or node burn has no event of its own: Lonapse's own
// orbit_reached, land_done, touchdown and burn_done play then, and the scenes written for that autopilot (mechjeb_ascent=1,
// mechjeb_land=1, mechjeb_burn=1) go first, so there is one reaction and nobody praises the pilot for the computer's work.
using System;

namespace Lonapse
{
    public static class MechJebRules
    {
        public const string Ascent = "ascent", Rendezvous = "rdv", Docking = "dock", Landing = "land", Node = "node";

        /// <summary>MechJeb switches its modules for a moment while it works: a new state counts after this many seconds.</summary>
        public const float Settle = 1.5f;

        /// <summary>After an autopilot did its job its scenes still go first this long, so orbit_reached, land_done and
        /// burn_done can come a little after the autopilot let go.</summary>
        public const float MomentAfter = 30f;

        /// <summary>A rendezvous counts as done with the target this close, in meters.</summary>
        public const double RendezvousDone = 1000;

        /// <summary>The mod event for an autopilot switched on, null for the node executor while another autopilot
        /// drives it (a rendezvous or a landing runs its burns through it).</summary>
        public static string OnEvent(string key, bool otherRunning)
        {
            if (key == Node && otherRunning) return null;
            return "mechjeb." + key + "_on";
        }

        /// <summary>How a job ended: "done" (it did it), "off" (switched off before), or null for no line: a docking that
        /// ended docked (Lonapse has its own docking lines), a node burn switched off before the end, or an ascent that
        /// ended high enough. MechJeb lets go there without an orbit when it skips the circularization.</summary>
        public static string Outcome(string key, bool orbiting, bool high, bool landed, double targetDistance,
                                     int nodesNow, int nodesAtStart, int partsNow, int partsAtStart)
        {
            switch (key)
            {
                case Ascent: return orbiting ? "done" : high ? null : "off";
                case Landing: return landed ? "done" : "off";
                case Rendezvous: return targetDistance < RendezvousDone ? "done" : "off";
                case Docking: return partsNow > partsAtStart ? null : "off";
                case Node: return nodesNow < nodesAtStart ? "done" : null;
                default: return null;
            }
        }

        /// <summary>The ship touched the ground around the moment the autopilot let go. MechJeb stops at the first contact,
        /// and a ship that bounces is in the air again when the new state counts.</summary>
        public static bool Touched(float contactAt, float offAt) { return contactAt >= offAt - 1f; }

        /// <summary>The topic of the probe scenes (probe_autopilot) for one of these events, null for another event.</summary>
        public static string ProbeTopic(string ev)
        {
            return ev != null && ev.StartsWith("mechjeb.", StringComparison.Ordinal) ? ev.Substring(8) : null;
        }

        /// <summary>The mod event for the end of a job, or null. Only a rendezvous has a done event: the other jobs end
        /// in a moment Lonapse already talks about.</summary>
        public static string EndEvent(string key, string outcome)
        {
            if (outcome == "off") return "mechjeb." + key + "_off";
            if (outcome == "done" && key == Rendezvous) return "mechjeb.rdv_done";
            return null;
        }

        /// <summary>The topic of a burn that this autopilot starts, null when MechJeb has nothing to say about it. An ascent climbs
        /// until the top of its path is in space, and raises the orbit after that.</summary>
        public static string BurnTopic(string key, bool high)
        {
            switch (key)
            {
                case Ascent: return high ? "burn_orbit" : "burn_climb";
                case Landing: return "burn_land";
                case Rendezvous: case Node: return "burn";
                default: return null;
            }
        }

        /// <summary>Lines with this id are beeps of MechJeb itself and not of the probe.</summary>
        public const string BeepId = "mechjeb_says_";
        public static bool IsBeep(string id) { return id != null && id.StartsWith(BeepId, StringComparison.Ordinal); }

        /// <summary>MechJeb beeps lower and more even than the probes. A LONAPSE_PROBE_VOICE with this name replaces it.</summary>
        public const string VoiceName = "mechjeb", DisplayName = "MechJeb";
        public static ProbeVoiceSpec Voice()
        {
            return new ProbeVoiceSpec(VoiceName, 380, "fm", "even", 0.0) { DisplayName = DisplayName, Speed = 1.25 };
        }

        /// <summary>The MechJeb case itself, not a pod or core that got MechJeb from a config. KSP writes a _ in a part name as a dot.</summary>
        public static bool IsPart(string partName) { return partName != null && partName.StartsWith("mumech", StringComparison.OrdinalIgnoreCase); }

        /// <summary>What everybody calls MechJeb: the name the player gave its part, when a voice can say it.</summary>
        public static string NameOf(string given)
        {
            if (string.IsNullOrEmpty(given) || given.StartsWith("#", StringComparison.Ordinal) || RuntimeLines.VesselSpeakable(given) == null) return DisplayName;
            string clean = RuntimeLines.CleanName(given);
            return string.IsNullOrEmpty(clean) ? DisplayName : clean;
        }

        /// <summary>The topic of what Mission Control answers when MechJeb is the only probe core. It can not check itself.</summary>
        public const string AloneTopic = "computer";

        /// <summary>The same for the first line of a scene. A line from the dialogue tables keeps its conditions with every
        /// wording, and only a scene that asks for the autopilot in all of them is about it.</summary>
        public static bool AboutMechJeb(PhraseEntry line)
        {
            if (line == null) return false;
            if (line.Dialogue == null || line.Dialogue.Alternatives.Count == 0) return AsksMechJeb(line.RuntimeWhen);
            return line.Dialogue.Alternatives.TrueForAll(a => AsksMechJeb(a.When));
        }

        /// <summary>A scene written for an autopilot: its when asks for mechjeb=1 or for the job it did.</summary>
        public static bool AsksMechJeb(string when)
        {
            if (string.IsNullOrEmpty(when)) return false;
            foreach (string t in when.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                if (t == "mechjeb=1" || t == "mechjeb_ascent=1" || t == "mechjeb_burn=1" || t == "mechjeb_land=1") return true;
            return false;
        }
    }

    /// <summary>What is said about one autopilot. A line waits for free air, so a waiting line that is no longer true is
    /// taken back.</summary>
    public sealed class AutopilotTalk
    {
        private readonly string key;
        private readonly Func<string, bool> cancel;   // true when the event was still waiting
        private readonly Action<string> offer;
        private bool silent;     // the node executor under another autopilot: no lines for it
        private bool unheard;    // it let go before anyone heard that it was on

        public AutopilotTalk(string key, Func<string, bool> cancel, Action<string> offer)
        {
            this.key = key; this.cancel = cancel; this.offer = offer;
        }

        private string On { get { return "mechjeb." + key + "_on"; } }
        private string Off { get { return "mechjeb." + key + "_off"; } }
        private string Done { get { return "mechjeb." + key + "_done"; } }

        /// <summary>Another ship: nothing that waits is about this one.</summary>
        public void Reset(bool underAnother)
        {
            cancel(On); cancel(Off); cancel(Done);
            unheard = false;
            silent = MechJebRules.OnEvent(key, underAnother) == null;
        }

        /// <summary>The autopilot was already on when the ship was loaded.</summary>
        public void Settle(bool underAnother) { silent = MechJebRules.OnEvent(key, underAnother) == null; }

        public void Engaged(bool underAnother)
        {
            unheard = false;
            string ev = MechJebRules.OnEvent(key, underAnother);
            silent = ev == null;
            cancel(Done);
            // off and on again before the off line played: for the crew it was on all the time
            if (cancel(Off) || silent) return;
            offer(ev);
        }

        /// <summary>MechJeb let go a moment ago. That does not count yet, but "it has the burn" is no longer true.</summary>
        public void Dropped() { if (cancel(On)) unheard = true; }

        /// <summary>It was only a short gap.</summary>
        public void Back()
        {
            if (!unheard) return;
            unheard = false;
            offer(On);
        }

        public void Released(string outcome)
        {
            if (cancel(On)) unheard = true;
            string ev = silent || unheard && outcome == "off" ? null : MechJebRules.EndEvent(key, outcome);
            silent = unheard = false;
            if (ev != null) offer(ev);
        }
    }

    /// <summary>MechJeb beeps when it starts a burn and when it is done with one. An engine that goes on and off all the time is
    /// one burn.</summary>
    public sealed class AutopilotBurns
    {
        /// <summary>The throttle was closed this long before, and how long an engine may take to push.</summary>
        public const float MinClosed = 1f, Late = 8f;
        /// <summary>Seconds between two beeps. A landing burns in pulses, so there it is longer.</summary>
        public const float MinGap = 5f, LandingGap = 10f;
        /// <summary>A burn this long gets a beep at its end, when the throttle stays closed for a moment.</summary>
        public const float LongEnough = 3f;

        private bool open = true, waiting, ending;
        private float closedAt = -100f, openedAt, beepAt = -100f;
        private string burning;

        /// <summary>Another ship or a load. A burn that already runs is not a new one.</summary>
        public void Reset() { open = true; waiting = ending = false; burning = null; closedAt = beepAt = -100f; }

        /// <summary>A new reading: which autopilot flies (null for none), the throttle, and if an engine really pushes. Returns the
        /// topic of the beep that is due now, or null.</summary>
        public string Step(string key, bool throttle, bool pushes, bool high, float now)
        {
            if (!throttle)
            {
                if (open)
                {
                    open = false; closedAt = now;
                    // the ground ends a landing burn, and the touchdown has its own talk
                    ending = burning != null && burning != "burn_land" && now - openedAt >= LongEnough;
                    burning = null;
                }
                waiting = false;
                if (!ending || now - closedAt < MinClosed) return null;
                ending = false;
                return "burn_end";
            }
            ending = false;
            if (!open)
            {
                open = true; openedAt = now;
                waiting = now - closedAt >= MinClosed && now - beepAt >= (key == MechJebRules.Landing ? LandingGap : MinGap);
            }
            if (waiting && now - openedAt > Late) waiting = false;
            if (!waiting || !pushes || key == null) return null;
            waiting = false;
            burning = MechJebRules.BurnTopic(key, high);
            if (burning != null) beepAt = now;
            return burning;
        }
    }

    /// <summary>Time warp by MechJeb. It changes the rate all the time, so only the start and the end count.</summary>
    public sealed class AutopilotWarp
    {
        /// <summary>MechJeb often stops for a moment between two warps.</summary>
        public const float MinStopped = 1f;

        private bool warping, stopping;
        private float stoppedAt;

        public void Reset() { warping = stopping = false; }

        /// <summary>A new reading. up and down: MechJeb asked for a warp or for its end since the last one. Returns warp_on, warp_off
        /// or null.</summary>
        public string Step(bool up, bool down, bool fast, bool wasFast, float now)
        {
            if (fast)
            {
                stopping = false;
                if (warping || !up || wasFast) return null;
                warping = true;
                return "warp_on";
            }
            // MechJeb also stops a warp of the player, before a burn for example
            if (!stopping && (warping || down && wasFast)) { stopping = true; stoppedAt = now; }
            if (!stopping || now - stoppedAt < MinStopped) return null;
            warping = stopping = false;
            return "warp_off";
        }
    }

    /// <summary>The same beep not twice in a row for one thing: MechJeb stages twice in one moment and places a node again.</summary>
    public sealed class AutopilotGaps
    {
        private readonly System.Collections.Generic.Dictionary<string, float> last = new System.Collections.Generic.Dictionary<string, float>();

        public static float GapOf(string topic)
        {
            switch (topic)
            {
                case "stage": return 1.5f;
                case "burn_end": return 5f;
                case "plan": case "warp_on": case "warp_off": case "point": return 1f;
                case "burn_climb": return 10f;   // the liftoff is a stage and a burn
                case "burn": case "burn_orbit": case "burn_land": return AutopilotBurns.MinGap;
                default: return 5f;
            }
        }

        public void Reset() { last.Clear(); }

        public bool Take(string topic, float now)
        {
            float t;
            if (last.TryGetValue(topic, out t) && now - t < GapOf(topic)) return false;
            last[topic] = now;
            return true;
        }
    }

    /// <summary>What people say about the work of MechJeb. The beeps have no maximum, this talk has a fixed one that a lot of radio
    /// talk does not raise.</summary>
    public sealed class AutopilotComments
    {
        /// <summary>So many comments for one job, seconds between two, and seconds before the same thing gets another one.</summary>
        public const int MaxPerJob = 5;
        public const float MinGap = 20f, SameGap = 90f;
        /// <summary>A job without an autopilot, such as a planned node, starts over after this long without a comment.</summary>
        public const float NewJob = 600f;
        /// <summary>A comment that found no free air in this time is too late. The check of a stage has to come soon, the rest may
        /// wait until the rocket is off the pad and the liftoff call is done.</summary>
        public const float Late = 12f, LateTalk = 20f;
        public static float LateFor(string topic) { return topic == "stage" ? Late : LateTalk; }

        /// <summary>Topics people talk about. The others are only a beep.</summary>
        public static readonly string[] Topics = { "burn", "burn_climb", "burn_orbit", "burn_land", "stage", "warp_on", "plan", "point", "gear", "chute", Praise };
        /// <summary>Talk about how good the autopilot is, in place of a comment on what it just did.</summary>
        public const string Praise = "praise";

        /// <summary>The check after a stage by MechJeb. It takes the place of the callout, so every stage gets one and it does not
        /// count for the maximum.</summary>
        public const string StageCheck = "stage_check";

        private readonly System.Collections.Generic.Dictionary<string, float> said = new System.Collections.Generic.Dictionary<string, float>();
        private string job;
        private int count;
        private float lastAt = -1000f, beforeAt = -1000f;
        private string lastTopic;

        public void Reset() { said.Clear(); job = lastTopic = null; count = 0; lastAt = beforeAt = -1000f; }

        /// <summary>The autopilot that flies now. A new one starts a new count, no autopilot keeps the old one.</summary>
        public void Job(string key) { if (key != null && key != job) { job = key; count = 0; } }

        public bool Wants(string topic, float now)
        {
            if (Array.IndexOf(Topics, topic) < 0) return false;
            if (now - lastAt >= NewJob) count = 0;
            float t;
            return count < MaxPerJob && now - lastAt >= MinGap && !(said.TryGetValue(topic, out t) && now - t < SameGap);
        }

        public void Said(string topic, float now) { said[topic] = now; beforeAt = lastAt; lastAt = now; lastTopic = topic; count++; }

        /// <summary>The last comment never came on the air, so it does not count.</summary>
        public void Unsaid()
        {
            if (lastTopic == null) return;
            said.Remove(lastTopic);
            lastTopic = null; lastAt = beforeAt;
            if (count > 0) count--;
        }
    }

    /// <summary>A probe checks what MechJeb just did with one beep, and sometimes MechJeb beeps back. The radio amount has no say in this.</summary>
    public sealed class ProbeChecks
    {
        /// <summary>Topic of the scenes in which MechJeb beeps back at the probe.</summary>
        public const string AnswerTopic = "answer";
        /// <summary>Seconds between two checks, before the same topic is checked again, and between two answers of MechJeb.</summary>
        public const float MinGap = 4f, SameGap = 12f, AnswerGap = 25f;
        /// <summary>So many answers for one job. It starts over like the comments do.</summary>
        public const int MaxAnswers = 8;
        /// <summary>A check that found no free air in this time does not come any more.</summary>
        public const float Late = 6f;

        private readonly System.Collections.Generic.Dictionary<string, float> done = new System.Collections.Generic.Dictionary<string, float>();
        private string job;
        private int answers;
        private float lastCheck = -1000f, lastAnswer = -1000f;

        public void Reset() { done.Clear(); job = null; answers = 0; lastCheck = lastAnswer = -1000f; }

        public void Job(string key) { if (key != null && key != job) { job = key; answers = 0; } }

        /// <summary>An autopilot that goes on or off has a talk of its own, and that has the check in it.</summary>
        public static bool HasOwnTalk(string topic)
        {
            foreach (string beepOnly in new[] { "warp_", "plane_", "drive_" }) if (topic.StartsWith(beepOnly, StringComparison.Ordinal)) return false;
            return true
                   && (topic.EndsWith("_on", StringComparison.Ordinal) || topic.EndsWith("_off", StringComparison.Ordinal) || topic.EndsWith("_done", StringComparison.Ordinal));
        }

        public bool Wants(string topic, float now)
        {
            float t;
            return !HasOwnTalk(topic) && now - lastCheck >= MinGap && !(done.TryGetValue(topic, out t) && now - t < SameGap);
        }

        public bool WantsAnswer(float now)
        {
            if (now - lastAnswer >= AutopilotComments.NewJob) answers = 0;
            return answers < MaxAnswers && now - lastAnswer >= AnswerGap;
        }

        public void Checked(string topic, float now) { done[topic] = now; lastCheck = now; }
        public void Answered(float now) { lastAnswer = now; answers++; }
    }

    /// <summary>One autopilot: its raw state from MechJeb and the state that counts after MechJebRules.Settle.</summary>
    public sealed class AutopilotState
    {
        public bool Raw { get; private set; }
        public bool On { get; private set; }
        private float rawSince;

        /// <summary>When MechJeb last switched it on or off.</summary>
        public float Since { get { return rawSince; } }

        /// <summary>A new reading. True when the state that counts changed now. Settling (a vessel switch or a load)
        /// takes the reading as it is, without a change.</summary>
        public bool Step(bool raw, float now, bool settling)
        {
            if (raw != Raw) { Raw = raw; rawSince = now; }
            if (settling) { On = Raw; return false; }
            if (Raw == On || now - rawSince < MechJebRules.Settle) return false;
            On = Raw;
            return true;
        }
    }
}
