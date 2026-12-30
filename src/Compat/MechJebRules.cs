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

        /// <summary>The topic of a burn that this autopilot starts, null when MechJeb has nothing to say about it. An ascent only
        /// counts with the top of its path in space, or the liftoff would raise the orbit.</summary>
        public static string BurnTopic(string key, bool high)
        {
            switch (key)
            {
                case Ascent: return high ? "burn_orbit" : null;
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

    /// <summary>MechJeb beeps when it starts a burn. Every burn counts, but an engine that goes on and off all the time is one
    /// burn, and only the first few of a job get an answer.</summary>
    public sealed class AutopilotBurns
    {
        /// <summary>The throttle was closed this long before, seconds between two beeps, and how late a beep may still come.</summary>
        public const float MinClosed = 2f, MinGap = 20f, Late = 8f;
        /// <summary>So many burns of one job get a check from the probe or the crew, also with a lot of radio talk.</summary>
        public const int MaxChecks = 3;

        private string job;
        private bool open = true, waiting;
        private float closedAt, openedAt, beepAt = -100f;
        private int checks;

        /// <summary>Another ship or a load. A burn that already runs is not a new one.</summary>
        public void Reset() { job = null; open = true; waiting = false; checks = 0; beepAt = -100f; }

        /// <summary>A new reading: which autopilot flies (null for none), the throttle, and if an engine really pushes. Returns the
        /// topic of the beep that is due, and again until Played or until it is too late.</summary>
        public string Step(string key, bool throttle, bool pushes, bool high, float now)
        {
            if (key != job) { job = key; checks = 0; }
            if (!throttle)
            {
                if (open) { open = false; closedAt = now; }
                waiting = false;
                return null;
            }
            if (!open) { open = true; openedAt = now; waiting = now - closedAt >= MinClosed && now - beepAt >= MinGap; }
            if (waiting && now - openedAt > Late) waiting = false;
            return waiting && pushes && key != null ? MechJebRules.BurnTopic(key, high) : null;
        }

        public bool WantsCheck { get { return checks < MaxChecks; } }

        public void Played(bool check, float now) { waiting = false; beepAt = now; if (check) checks++; }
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
