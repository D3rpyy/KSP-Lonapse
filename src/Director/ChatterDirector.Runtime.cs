// Experimental (runtime voice): lines spoken at runtime by Piper. With the setting "Runtime voice" on:
//   names    some Mission Control lines end with the name of a kerbal aboard or the vessel, some intercom lines with
//            the partner's name
//   bodies   a {body} line on a modded planet says that planet's name instead of "the planet"
//   new rows rows without a clip (GameData/Lonapse/Phrases/Extra/*.tsv) are spoken at runtime
//   reports  now and then Mission Control reads out real values (Phrases/Runtime): orbit, speed, fuel, power, the next
//            burn, funds and more. Also once per descent (height, speed) and after a docking approach (distance)
//   science  a science talk after an experiment (ChatterDirector.Science.cs), and the experiment, the body and the
//            science points after it
//   contract a completed contract with its funds, a failed one
// A line that has a clip falls back to it when Piper is not done in time. A line without a clip waits longer and is
// skipped when it still has no sound. Reports, science and contract lines are queued only once their clip is ready.
// Also the Debug tab test: a Mission Control report right now.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        int runtimeAsked, runtimeUsed, runtimeLate, runtimeFailed, runtimeOnly;
        KerbalVoice lastCrewVoice;
        float lastCrewVoiceClock = -999f;
        float nextReport = -1f;
        bool reportPending;
        readonly HashSet<string> warmed = new HashSet<string>();

        /// <summary>Share of Mission Control lines that get a name, and of intercom lines that get the partner's.</summary>
        const double RuntimeNameChance = 0.35, RuntimeIntercomNameChance = 0.3;
        /// <summary>With crew aboard, the share of MC names that is the vessel instead of a kerbal.</summary>
        const double RuntimeVesselShare = 0.25;
        /// <summary>After a name was said (an added name, or a line with {other}, {vessel} ...), the time in s in
        /// which lines prefer to say none. People do not name each other in every sentence.</summary>
        const float NameGap = 30f;
        float lastNameClock = -999f;
        bool NamesRecent { get { return clock - lastNameClock < NameGap; } }
        void NameSaid() { lastNameClock = clock; }

        /// <summary>One of the fillable versions of a runtime line. With <paramref name="fewNames"/> one without a
        /// name wins when there is one. A picked version with a name starts the name gap.</summary>
        int PickRuntimeVersion(RuntimeTemplate t, List<int> vs, bool fewNames)
        {
            if (vs == null || vs.Count == 0) return -1;
            if (fewNames)
            {
                List<int> bare = vs.FindAll(i => !SubtitleSlots.NamesSomeone(t.Versions[i][1]));
                if (bare.Count > 0) vs = bare;
            }
            // the line memory goes through every version before one comes back, so a reply with two versions does
            // not land on the same one again and again
            List<string> keys = vs.ConvertAll(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            string p = Mem.TakeValue(SceneMemory.VersionPool + t.Id, keys, rng);
            int v = p != null ? int.Parse(p, System.Globalization.CultureInfo.InvariantCulture) : vs[rng.Next(vs.Count)];
            if (SubtitleSlots.NamesSomeone(t.Versions[v][1])) NameSaid();
            return v;
        }
        /// <summary>How long a line may hold its turn for Piper, in s: one with a clip to fall back on, and one without.</summary>
        const float RuntimeMaxWait = 1.0f, RuntimeMaxWaitRequired = 4.0f;
        /// <summary>The kerbal who spoke in the last minute is the one Mission Control answers.</summary>
        const float RuntimeAnswerWindow = 60f;
        /// <summary>Reports: the first after 2 to 5 minutes of flight, then every 4 to 9 minutes, only when calm.</summary>
        const float ReportFirstMin = 120f, ReportFirstMax = 300f, ReportMin = 240f, ReportMax = 540f, ReportMaxStress = 0.35f;
        /// <summary>The share of science reactions that get the numbers line after them.</summary>
        const double RuntimeScienceChance = 0.6;

        /// <summary>A line on its way: Piper renders it while it waits in the queue.</summary>
        public sealed class RuntimeLine
        {
            public PhraseEntry entry;  // the copy that is spoken: its own clip key, its English and Spanish
            public string kind;        // mc, m or f
            public bool required;      // the row has no clip: nothing to fall back on
            public UnityEngine.AudioClip clip;
            public bool failed;
            public float waitFrom = -1f;
        }

        /// <summary>The setting is on and Mission Control's voice is installed.</summary>
        bool RuntimeOn { get { return RuntimeVoice.Missing("mc") == null; } }

        /// <summary>Counters for the Debug tab.</summary>
        public string RuntimeStats
        {
            get
            {
                return runtimeAsked + " asked, " + runtimeUsed + " played, " + runtimeLate + " too late, " + runtimeFailed
                       + " failed, " + runtimeOnly + " runtime-only lines";
            }
        }

        RuntimeVoice Voice { get { if (host.runtimeVoice == null) host.runtimeVoice = RuntimeVoice.Shared; return host.runtimeVoice; } }

        /// <summary>The Piper voice of a kerbal: m or f, like the recorded clips. The kerbal's own pitch, timbre and
        /// tremolo come from the playback, the same for recorded and runtime lines.</summary>
        /// <summary>The voice for a line of this kerbal that is made ahead of time.</summary>
        static string KindFor(KerbalVoice sp, PhraseEntry e)
        {
            return RuntimeDelivery.KindFor(KindFor(sp), sp != null ? PacingRules.VoiceBand(e.Band, false, sp.BadassEffective) : e.Band, e.Severity, e.Event);
        }

        static string KindFor(KerbalVoice sp) { return sp != null && sp.isFemale ? "f" : "m"; }

        /// <summary>For PhraseClips.Playable: a line without a clip can still play when Piper can speak it.</summary>
        bool RuntimeCanSpeak(PhraseEntry e)
        {
            if (e == null || e.SubtitleOnly || string.IsNullOrEmpty(e.Spanish) || !RuntimeOn) return false;
            return e.Role == "mc" || RuntimeVoice.Missing("m") == null || RuntimeVoice.Missing("f") == null;
        }

        // ---------------- the current body and vessel ----------------

        Vessel ActiveVessel { get { try { return FlightGlobals.ActiveVessel; } catch (Exception) { return null; } } }

        string BodyName
        {
            get
            {
                Vessel v = ActiveVessel;
                return v != null ? Names.OfBody(v.mainBody) : null;
            }
        }

        static string[] BodyNames(string bodyName)
        {
            if (string.IsNullOrEmpty(bodyName)) return null;
            return new[] { RuntimeLines.BodySpoken(bodyName), RuntimeLines.BodyEnglish(bodyName) };
        }

        /// <summary>Spoken and English vessel name, null when empty or in an unsupported alphabet.</summary>
        string[] VesselNames() { return NamesOfVessel(ActiveVessel); }

        /// <summary>{vessel} on EVA: the ship nearby, not the kerbal ("Stay close to" the kerbal's own name).</summary>
        string[] ShipNames()
        {
            double d;
            return NamesOfVessel(ShipNear(ActiveVessel, out d));
        }

        static string[] NamesOfVessel(Vessel v)
        {
            string full = v != null ? Names.Of(v) : null;   // stock craft are named #autoLOC_...
            string say = full != null && !full.StartsWith("#", StringComparison.Ordinal) ? RuntimeLines.VesselSpeakable(full) : null;
            if (say == null) return null;
            string spoken = RuntimeSpeech.Respell(say), clean = RuntimeLines.CleanName(full);
            RuntimeSpeech.Written(spoken, clean);
            return new[] { spoken, clean };
        }

        // ---------------- lines from the table ----------------

        /// <summary>
        /// Plans the runtime version of a table line, or null when the line plays as it is. speaker: the kerbal for a
        /// crew line (null for MC). name: { spoken, english } to add at the end, or null.
        /// </summary>
        RuntimeLine PlanLine(PhraseEntry e, KerbalVoice speaker, string[] name, KerbalVoice partner = null)
        {
            if (e == null || e.SubtitleOnly || string.IsNullOrEmpty(e.Spanish) || !RuntimeOn) return null;
            if (IsYelp(e)) return null;
            if (e.PreparedSpeech && PhraseClips.Clip(e, speaker != null && speaker.isFemale) != null) return null; // already runtime
            bool mc = e.Role == "mc";
            if (!mc && speaker == null) return null;
            // the delivery of the line's band, as in the build (tense and panic faster and higher, MC calm in a panic)
            string band = mc ? e.Band : PacingRules.VoiceBand(e.Band, speaker.band == Band.Panic, speaker.BadassEffective);
            string kind = RuntimeDelivery.KindFor(mc ? "mc" : KindFor(speaker), band, e.Severity, e.Event);
            if (kind == null || RuntimeVoice.Missing(kind) != null) return null;
            bool required = true;
            // a subtitle template with its runtime Spanish (spanish_rt): the voice says what the subtitle shows
            string spanish = e.RuntimeSpanish ?? e.SpanishRtVersion(0) ?? e.Spanish, english = e.English ?? "";

            if (spanish.IndexOf("{body}", StringComparison.Ordinal) >= 0 || english.IndexOf("{body}", StringComparison.Ordinal) >= 0)
            {
                // a new row with {body}: the body name goes in at runtime
                string[] b = BodyNames(BodyName) ?? new[] { "el planeta", "the planet" };
                spanish = spanish.Replace("{body}", RuntimeSpeech.MarkRaw(b[0]));
                english = english.Replace("{body}", b[1]);

            }
            else if (e.Body == FlightPhase.GenericBody && Body == FlightPhase.GenericBody)
            {
                // a modded planet: its own name instead of "the planet"
                string[] b = BodyNames(BodyName);
                string s2, e2;
                if (b != null && RuntimeSpeech.SwapBody(spanish, english, RuntimeSpeech.MarkRaw(b[0]), b[1], out s2, out e2))
                {
                    spanish = s2; english = e2;
                }
            }
            // a subtitle slot ({vessel}, {other}) already shows a name the recorded Spanish does not say: say it too.
            // Not with the runtime Spanish of the row (spanish_rt): that already says what the subtitle shows.
            string[] shown = e.RuntimeSpanish == null ? SubtitleName(english, spanish, partner) : null;
            if (e.RuntimeSpanish != null) name = null;   // its slots already hold the names it needs
            if (shown != null)
            {
                string s4 = RuntimeSpeech.AddName(spanish, RuntimeSpeech.MarkRaw(shown[0]));
                if (s4 != null) { spanish = s4;  name = null; }
            }
            if (name != null)
            {
                string s3 = RuntimeSpeech.AddName(spanish, RuntimeSpeech.MarkRaw(name[0]));
                string e3 = RuntimeSpeech.AddName(english, name[1]);
                if (s3 != null && e3 != null) { spanish = s3; english = e3;  }
            }
            // Every spoken scene line is synthesized, including fixed wording.
            var n = CopyEntry(e, e.ClipKey + "_speech" + (++runtimeAsked));
            n.Spanish = RuntimeSpeech.Readable(spanish);
            n.LonapseText = RuntimeSpeech.Spoken(spanish);
            n.English = english;
            var rt = new RuntimeLine { entry = n, kind = kind, required = required };
            Voice.Request(kind, spanish, english, r =>
            {
                if (r.clip == null) { rt.failed = true; runtimeFailed++; return; }
                PhraseClips.SetRuntimeClip(n, r.clip);
                rt.clip = r.clip;
                Log.Info("Runtime voice: " + n.ClipKey + " \"" + r.spoken + "\" ready in " + r.queueToReadyMs.ToString("0")
                         + " ms (Piper " + r.piperMs.ToString("0") + " ms)");
            });
            return rt;
        }

        static PhraseEntry CopyEntry(PhraseEntry e, string key)
        {
            return new PhraseEntry
            {
                ClipKey = key, DialogueRole = e.DialogueRole, IsReply = e.IsReply, Event = e.Event, Severity = e.Severity, Band = e.Band, Role = e.Role, Scene = e.Scene,
                Seq = e.Seq, Gender = e.Gender, Phase = e.Phase, Cause = e.Cause, Trait = e.Trait, Persona = e.Persona,
                Topic = e.Topic, Core = e.Core, Beep = e.Beep, Body = e.Body, Spanish = e.Spanish,
                LonapseText = e.LonapseText, English = e.English, Folder = e.Folder, Emotion = e.Emotion, Cue = e.Cue,
            };
        }

        /// <summary>The vessel name or the partner's first name when the subtitle shows it as a whole word and the
        /// Spanish does not: { spoken, english }. Null otherwise.</summary>
        string[] SubtitleName(string english, string spanish, KerbalVoice partner)
        {
            if (string.IsNullOrEmpty(english)) return null;
            var cands = new List<string[]>();
            string[] vn = VesselNames();
            if (vn != null)
            {
                Vessel v = ActiveVessel;
                string raw = v != null ? Names.Of(v) : null;
                cands.Add(vn);
                if (!string.IsNullOrEmpty(raw) && raw != vn[1]) cands.Add(new[] { vn[0], raw });
            }
            string[] pn = FirstNames(partner);
            if (pn != null) cands.Add(pn);
            foreach (string[] c in cands)
                if (RuntimeLines.HasWord(english, c[1]) && !RuntimeLines.HasWord(spanish ?? "", c[1])) return c;
            return null;
        }

        /// <summary>An MC line: sometimes with a name at the end. The kerbal MC answers (the scene's speaker, or who
        /// spoke in the last minute), else the vessel or "team". One kerbal picked at random only when alone aboard:
        /// with more crew that sounds like MC talks to one and ignores the rest. Without crew (a probe), the vessel.
        /// No name when one was said a moment ago.</summary>
        RuntimeLine PlanMc(PhraseEntry e, KerbalVoice to = null)
        {
            if (e == null || !RuntimeOn) return null;
            string[] name = null;
            if (IsTower(e)) { if (!NamesRecent && rng.NextDouble() < 0.5) name = VesselNames(); }   // a tower talks to the plane
            else if (!NamesRecent && rng.NextDouble() < RuntimeNameChance)
            {
                int crew = host.roster.voices.Count;
                // MC named one kerbal and another answered. The scene's own crew speaker wins
                // (the lines are queued before anyone speaks, so lastCrewVoice is the one before)
                KerbalVoice k = to != null && host.roster.voices.Contains(to) ? to
                                : lastCrewVoice != null && clock - lastCrewVoiceClock < RuntimeAnswerWindow
                                && host.roster.voices.Contains(lastCrewVoice) ? lastCrewVoice
                                : crew == 1 ? host.roster.voices[0] : null;
                // on EVA the vessel name is the name of the kerbal in control: never that
                bool evaGroup = ActiveVessel != null && ActiveVessel.isEVA;
                if (crew == 0 || (!evaGroup && rng.NextDouble() < RuntimeVesselShare)) name = VesselNames();
                if (name == null && k != null)
                {
                    string first = RuntimeLines.CleanName(SubtitleSlots.FirstName(k.displayName));
                    if (!string.IsNullOrEmpty(first)) name = new[] { RuntimeSpeech.Respell(first), first };
                }
                if (name == null && crew > 1) name = !evaGroup && rng.NextDouble() < 0.5 ? VesselNames() : TeamNames();
            }
            RuntimeLine r = PlanLine(e, null, name);
            if (name != null && r != null) NameSaid();
            return r;
        }

        /// <summary>The whole crew as a name for the end of an MC line: "Good work, team."</summary>
        static string[] TeamNames()
        {
            return new[] { LonapseText.ReverseText("equipo"), "team" };
        }

        /// <summary>An intercom line: sometimes with the partner's first name at the end, not when a name was said a
        /// moment ago.</summary>
        RuntimeLine PlanIntercom(PhraseEntry e, KerbalVoice speaker, KerbalVoice partner)
        {
            if (e == null || !RuntimeOn) return null;
            string[] name = null;
            if (partner != null && !NamesRecent && rng.NextDouble() < RuntimeIntercomNameChance)
            {
                string first = RuntimeLines.CleanName(SubtitleSlots.FirstName(partner.displayName));
                if (!string.IsNullOrEmpty(first)) name = new[] { RuntimeSpeech.Respell(first), first };
            }
            RuntimeLine r = PlanLine(e, speaker, name, partner);
            if (name != null && r != null) NameSaid();
            return r;
        }

        static bool IsYelp(PhraseEntry entry)
        {
            return entry != null && entry.English == "Aaaah!" && entry.Role != "mc";
        }

        const int TurnWait = 0, TurnGo = 1, TurnSkip = 2;

        /// <summary>
        /// At the turn of a line with a runtime plan. TurnWait: Piper is not done and the wait is still short.
        /// TurnGo with the runtime clip and entry, or with nulls to play the table line. TurnSkip: a line without a
        /// clip that got no sound in time. speaker: the kerbal who speaks now (null for MC).
        /// </summary>
        int RuntimeTurn(Utterance u, KerbalVoice speaker, out UnityEngine.AudioClip clip, out PhraseEntry shown)
        {
            clip = null; shown = null;
            if (speaker != null && IsYelp(u.entry))
            {
                if (!host.settings.screams) return TurnSkip;
                clip = ClipLibrary.Next(ScreamRules.Folder(Scream.Yelp, speaker.isFemale), rng);
                return clip == null ? TurnSkip : TurnGo;
            }
            if (speaker != null && speaker.band != Band.Panic && u.entry != null && u.entry.Band == "panic" && u.entry.Event == "chatter")
            {
                Log.Info("Runtime voice: " + u.entry.ClipKey + " skipped, the danger is over");
                return TurnSkip;
            }
            CalmDown(u, speaker);
            RuntimeLine rt = u.rt;
            if (rt == null)
            {
                if (u.entry == null || u.entry.SubtitleOnly || PhraseClips.Clip(u.entry, speaker != null && speaker.isFemale) != null) return TurnGo;
                u.rt = rt = PlanLine(u.entry, speaker, null);
                if (rt == null) return TurnSkip;
            }
            // a different kerbal took the line (the planned one fainted): the other voice only when there is no clip
            if (speaker != null && RuntimeDelivery.BaseKind(rt.kind) != KindFor(speaker))
            { u.rt = PlanLine(u.entry, speaker, null); return u.rt != null ? TurnWait : TurnSkip; }
            if (rt.clip != null) { clip = rt.clip; shown = rt.entry; runtimeUsed++; return TurnGo; }
            if (!rt.failed)
            {
                if (rt.waitFrom < 0f) rt.waitFrom = clock;
                if (clock - rt.waitFrom < (rt.required ? RuntimeMaxWaitRequired : RuntimeMaxWait)) return TurnWait;
                runtimeLate++;
                Log.Info("Runtime voice: " + rt.entry.ClipKey + " too late" + (rt.required ? ", skipped (no clip)" : ", the table line plays"));
            }
            u.rt = null;
            return rt.required ? TurnSkip : TurnGo;
        }

        /// <summary>A line got its voice when it was queued. When the kerbal is no longer scared at its turn, a tense line is made
        /// again in a tense voice.</summary>
        void CalmDown(Utterance u, KerbalVoice speaker)
        {
            if (u.rt != null && speaker != null && speaker.BadassEffective && u.entry != null && (u.rt.kind.EndsWith(".tense", StringComparison.Ordinal) || u.rt.kind.EndsWith(".panic", StringComparison.Ordinal)))
            {
                // the line was made for somebody else
                RuntimeLine calm = PlanLine(u.entry, speaker, null);
                if (calm != null) u.rt = calm;
                return;
            }
            if (u.rt == null || speaker == null || speaker.band == Band.Panic || u.entry == null || u.entry.Band != "tense"
                || !u.rt.kind.EndsWith(".panic", StringComparison.Ordinal)) return;
            RuntimeLine again = PlanLine(u.entry, speaker, null);
            if (again != null) u.rt = again;
        }

        /// <summary>The head item keys up a transmission: the radio opens, Mission Control's bed, burst or quindar in,
        /// or the click that opens an intercom chat. The click between two turns is not held: it is the roger of the
        /// line before.</summary>
        bool OpensTransmission(Utterance u)
        {
            switch (u.who)
            {
                case UttKind.RadioOpen: case UttKind.BedStart: case UttKind.StaticBurst: return true;
                case UttKind.ControlFx: return u.folder == "beeps/quindar_in";
                case UttKind.IntercomClick: return !chatStarted;
                default: return false;
            }
        }

        /// <summary>The first voice line after the head, before the transmission ends, still waits for Piper. Its
        /// wait starts here and counts toward the same limit as RuntimeTurn, so a slow line is still dropped in time.</summary>
        bool NextLineRendering()
        {
            for (int i = 1; i < count; i++)
            {
                Utterance n = queue[(head + i) % Capacity];
                if (n.who == UttKind.RadioClose || n.who == UttKind.BedStop || n.who == UttKind.RogerBeep) return false;
                if (n.who != UttKind.CrewLine && n.who != UttKind.ControlLine && n.who != UttKind.IntercomLine) continue;
                CalmDown(n, n.speaker);
                RuntimeLine rt = n.rt;
                if (rt == null || rt.clip != null || rt.failed) return false;
                if (rt.waitFrom < 0f) rt.waitFrom = clock;
                return clock - rt.waitFrom < (rt.required ? RuntimeMaxWaitRequired : RuntimeMaxWait);
            }
            return false;
        }

        /// <summary>Called when a crew line starts: the kerbal Mission Control answers next.</summary>
        void NoteCrewSpeaker(KerbalVoice sp)
        {
            lastCrewVoice = sp;
            lastCrewVoiceClock = clock;
        }

        // ---------------- runtime-only lines ----------------

        /// <summary>Per frame: starts Piper for the voices aboard (once each) and times the reports.</summary>
        void RuntimeTick()
        {
            PhraseClips.runtimeCanSpeak = RuntimeCanSpeak;
            if (!RuntimeOn) return;
            WarmOnce("mc");
            // RuntimeVoiceHost loads these when the save opens, so here Warm finds them running and does nothing. Only
            // after a quickload straight into a flight, or with runtime voice switched on in flight, they load here:
            // Mission Control calm, tense and panic, and the calm and tense voice of each gender aboard
            if (host.roster.voices.Count > 0)
            {
                WarmOnce("mc.tense");
                WarmOnce("mc.mc_panic");
            }
            for (int i = 0; i < host.roster.voices.Count; i++)
                if (host.roster.voices[i] != null)
                {
                    WarmOnce(KindFor(host.roster.voices[i]));
                    WarmOnce(KindFor(host.roster.voices[i]) + ".tense");
                }
            if (!host.settings.runtimeReports || RuntimeDelivery.TowerOnAir || AftermathOn) return;   // the tower gives no reports
            RuntimeLandCheck();
            if (CriticalNow || FlightOnly || danger.On) return;
            SunriseTick();
            ArrivalTick();
            if (host.probeMode) return; // probe reports share the pet/hail scheduler and answer with beeps
            if (nextReport < 0f) nextReport = clock + U(ReportFirstMin, ReportFirstMax);
            if (clock < nextReport || reportPending) return;
            if (count > 0 || host.stress.stress > ReportMaxStress || !host.signal.connected || radioSilent || mcBlackout
                || !host.settings.radioEnabled)
            {
                nextReport = clock + 20f;
                return;
            }
            nextReport = clock + U(ReportMin, ReportMax);
            QueueReport();
        }

        void WarmOnce(string kind)
        {
            if (warmed.Contains(kind) || RuntimeVoice.Missing(kind) != null) return;
            warmed.Add(kind);
            Voice.Warm(kind);
        }

        /// <summary>Situation key of a vessel for the templates, null on the pad.</summary>
        static string SituationOf(Vessel v)
        {
            switch (v.situation)
            {
                case Vessel.Situations.ORBITING: return "orbit";
                case Vessel.Situations.FLYING: return "flight";
                case Vessel.Situations.SUB_ORBITAL: return "suborbital";
                case Vessel.Situations.LANDED:
                case Vessel.Situations.SPLASHED: return OnShip(v) ? "other" : "landed";   // on top of a ship is not on the ground
                case Vessel.Situations.ESCAPING: return "escape";
                case Vessel.Situations.PRELAUNCH: return null;
                default: return "other";
            }
        }

        /// <summary>Every value a template can use, as far as KSP gives it here. A value KSP does not have (no
        /// node, sandbox funds, no fuel tanks) is left out, so the templates that need it do not fit.</summary>
        void CollectValues(Vessel v, string sit, Dictionary<string, double> nums, Dictionary<string, string[]> names, bool log = true)
        {
            foreach (string tag in SubtitleSlots.Conditions) nums["tag_" + tag] = 0;
            foreach (string tag in SlotConditions()) nums["tag_" + tag] = 1;
            nums["tag_" + sit] = 1;
            nums["splashed"] = v.situation == Vessel.Situations.SPLASHED ? 1 : 0;
            nums["is_base"] = v.vesselType == VesselType.Base ? 1 : 0;
            nums["is_station"] = v.vesselType == VesselType.Station ? 1 : 0;
            nums["wreck"] = InWreck(v) ? 1 : 0;
            MomentValues(nums);
            FactValues(v, nums);
            nums["home_tower"] = field == null || field.Home ? 1 : 0;
            nums["eva_thrusting"] = 0;
            nums["eva_grounded"] = 0;
            if (v.isEVA && v.rootPart != null)
            {
                KerbalEVA evaState = v.rootPart.GetComponent<KerbalEVA>();
                if (evaState != null)
                {
                    nums["eva_thrusting"] = evaState.JetpackIsThrusting ? 1 : 0;
                    nums["eva_grounded"] = v.Landed && !OnShip(v) && nums["splashed"] == 0 && !evaState.OnALadder && !evaState.JetpackIsThrusting ? 1 : 0;
                }
            }
            nums["alt_km"] = v.altitude / 1000.0;
            nums["climb_ms"] = v.verticalSpeed;
            if (!v.isEVA && FlightSampler.Height(v) < 100000)
            {
                nums["height_m"] = Math.Round(Math.Max(0, FlightSampler.Height(v)));
                if (v.verticalSpeed < -0.5) nums["vspeed_ms"] = Math.Round(-v.verticalSpeed);   // only while it comes down
            }
            nums["speed"] = sit == "orbit" || sit == "escape" ? v.obt_speed : v.srfSpeed;
            Orbit o = v.orbit;
            if (o != null && (sit == "orbit" || sit == "suborbital" || sit == "escape"))
            {
                nums["pe_km"] = o.PeA / 1000.0;
                if (o.ApA > 0) nums["ap_km"] = o.ApA / 1000.0;
                nums["inc_deg"] = o.inclination;
                if (sit == "orbit") { nums["period_min"] = o.period / 60.0; nums["t_pe_min"] = o.timeToPe / 60.0; }
                if (o.ApA > 0 && o.timeToAp > 0) nums["t_ap_min"] = o.timeToAp / 60.0;
            }
            // not on the pad: "fuel left" means something was used (a fuel line before any engine fired)
            bool pad = false;
            try { pad = v.situation == Vessel.Situations.PRELAUNCH; } catch (Exception) { }
            bool eva = v.isEVA;
            if (!eva)
            {
                if (!pad) Put(nums, "fuel", fuelOut.Active && ReferenceEquals(v, ActiveVessel) ? 0 : StageFuelPercent(v, log));
                Put(nums, "ec", ResourcePercent(v, "ElectricCharge"));
                Put(nums, "mono", ResourcePercent(v, "MonoPropellant"));
                try { nums["parts"] = v.parts.Count; nums["crew"] = v.RealCrewCount(); } catch (Exception) { }
                // parts a line can name: has_solar, has_rcs and has_legs are 1 or 0 (only for the active vessel,
                // the part list is cached there)
                bool active = false;
                try { active = v == FlightGlobals.ActiveVessel; } catch (Exception) { }
                if (active)
                {
                    var parts = VesselConditions();
                    nums["has_solar"] = parts.Contains("solar") ? 1 : 0;
                    nums["has_rcs"] = parts.Contains("rcs") ? 1 : 0;
                    nums["has_legs"] = parts.Contains("legs") ? 1 : 0;
                    SurfaceScannerValues(v, nums, names);
                }
            }
            else
            {
                // a kerbal on EVA: the jetpack, the ship nearby and the time outside. Not the vessel values: the
                // kerbal is a vessel of one part ("one kerbal aboard" answered by a kerbal outside)
                double jet = ResourcePercent(v, "EVA Propellant");
                if (double.IsNaN(jet)) jet = ResourcePercent(v, "MonoPropellant");
                Put(nums, "jet", jet);
                EvaShipValues(v, nums);
                double es = EvaSeconds();
                if (!double.IsInfinity(es)) nums["eva_mins"] = Math.Floor(es / 60.0);
                nums["on_eva"] = 1;
                nums["suit_talk"] = suitTalk.Ready ? 1 : 0;
                Spacewalk walk = OpeningWalk(v, es);
                nums["eva_wonder"] = v.mainBody != null && (!v.mainBody.isHomeWorld || walk != Spacewalk.Routine) ? 1 : 0;
                nums["eva_first"] = walk == Spacewalk.Routine ? 0 : 1;
                nums["eva_program_first"] = walk == Spacewalk.ProgramFirst ? 1 : 0;
            }
            try
            {
                if (v.patchedConicSolver != null && v.patchedConicSolver.maneuverNodes.Count > 0)
                {
                    // a node that was left behind is not the next one
                    double ut = Planetarium.GetUniversalTime();
                    ManeuverNode n = v.patchedConicSolver.maneuverNodes.Find(x => x != null && x.UT > ut);
                    double dt = n != null ? n.UT - ut : 0;
                    if (dt > 0) { nums["has_node"] = 1; nums["node_min"] = dt / 60.0; nums["node_h"] = dt / 3600.0; nums["node_dv"] = n.DeltaV.magnitude; }
                }
            }
            catch (Exception) { }
            try { if (Funding.Instance != null) nums["funds_total"] = Funding.Instance.Funds; } catch (Exception) { }
            try { if (ResearchAndDevelopment.Instance != null) nums["sci_total"] = ResearchAndDevelopment.Instance.Science; } catch (Exception) { }
            try { if (Reputation.Instance != null) nums["rep"] = Reputation.CurrentRep; } catch (Exception) { }
            try
            {
                if (Contracts.ContractSystem.Instance != null)
                {
                    int active = 0;
                    foreach (Contracts.Contract c in Contracts.ContractSystem.Instance.Contracts)
                        if (c != null && c.ContractState == Contracts.Contract.State.Active) active++;
                    nums["contracts"] = active;
                }
            }
            catch (Exception) { }
            string day;
            double dd;
            if (BaseFlightValues().TryGetValue("day", out day) && double.TryParse(day, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out dd)) nums["day"] = dd;
            string[] b = BodyNames(Names.OfBody(v.mainBody));
            if (b != null) { names["body"] = b; names["here"] = b; }
            string[] homeNames = BodyNames(Names.OfHome());
            if (homeNames != null) names["home"] = homeNames;
            string[] vn = v.isEVA ? ShipNames() : VesselNames();
            if (vn != null) names["vessel"] = vn;
            try
            {
                if (host.probeMode && !string.IsNullOrEmpty(host.ProbeDisplayName)) names["probe"] = ProbeNames();
            }
            catch (Exception) { }
            try { if (v.mainBody != null) nums["at_home"] = v.mainBody == FlightGlobals.GetHomeBody() ? 1 : 0; } catch (Exception) { }
            string cn = host.ComputerName;
            names["computer"] = new[] { RuntimeSpeech.Respell(cn), cn };
            // a probe that is MechJeb itself gets the credit like any probe
            MechJebBridge mj = host.probeMode && host.ProbeIsComputer ? null : host.mechJeb;
            nums["mechjeb"] = mj != null && mj.Moment ? 1 : 0;
            nums["mechjeb_ascent"] = mj != null && mj.Did(MechJebRules.Ascent) ? 1 : 0;
            nums["mechjeb_burn"] = mj != null && mj.Burned ? 1 : 0;
            nums["mechjeb_land"] = mj != null && mj.Did(MechJebRules.Landing) ? 1 : 0;
            // the biome under the vessel, said as a name (Kerbin's "Water" reads badly in a sentence, left out)
            try
            {
                CelestialBody mb = v.mainBody;
                if (mb != null && mb.BiomeMap != null && sit != "escape")
                {
                    string bn = ScienceUtil.GetExperimentBiomeLocalized(mb, v.latitude, v.longitude);
                    string say = bn != "Water" ? RuntimeLines.BiomeSpeakable(bn) : null;
                    if (say != null) names["biome"] = new[] { RuntimeSpeech.Respell(say), RuntimeLines.CleanName(bn) };
                }
            }
            catch (Exception) { }
            if (sunrises > 0 && v.id == sunVessel) nums["sunrises"] = sunrises;
            // time warp chatter (only for checks, the rate is never said), and the time to the next body when the
            // orbit leaves this one
            if (warpTalk.Due) nums["in_warp"] = 1;
            // 1 when Mission Control can hear the crew, 0 without a link or in a blackout (the kerbals talk among themselves)
            nums["link"] = McUnreachable ? 0 : 1;
            try
            {
                if (o != null && (o.patchEndTransition == Orbit.PatchTransitionType.ENCOUNTER
                                  || o.patchEndTransition == Orbit.PatchTransitionType.ESCAPE))
                {
                    double left = o.EndUT - Planetarium.GetUniversalTime();
                    CelestialBody nb = o.nextPatch != null ? o.nextPatch.referenceBody : null;
                    if (left > 0) nums["soi_h"] = left / 3600.0;
                    string[] nn = nb != null ? BodyNames(Names.OfBody(nb)) : null;
                    if (left > 0 && nn != null) names["next"] = nn;
                }
            }
            catch (Exception) { }
        }

        // Resource scanners do not emit OnExperimentDeployed. Expose a usable live reading to normal reports/chats.
        static void SurfaceScannerValues(Vessel v, Dictionary<string, double> nums, Dictionary<string, string[]> names)
        {
            if (v == null || !v.LandedOrSplashed) return;
            double power;
            if (!nums.TryGetValue("ec", out power) || power <= 0) return;
            try
            {
                foreach (Part part in v.parts) foreach (PartModule module in part.Modules)
                {
                    var scanner = module as ModuleResourceScanner;
                    if (scanner == null || !scanner.isEnabled || scanner.ScannerType != 0 || !scanner.IsSituationValid()
                        || v.heightFromTerrain > scanner.MaxAbundanceAltitude) continue;
                    double abundance = scanner.abundance;
                    if (double.IsNaN(abundance) || abundance < 0 || abundance > 1) continue;
                    string resource = RuntimeLines.CleanName(scanner.ResourceDisplayName);
                    if (string.IsNullOrEmpty(resource)) resource = scanner.ResourceName;
                    if (string.IsNullOrEmpty(resource)) continue;
                    nums["resource_pct"] = abundance * 100;
                    names["resource"] = new[] { RuntimeSpeech.Respell(resource), resource };
                    return;
                }
            }
            catch (Exception) { }
        }

        static void Put(Dictionary<string, double> d, string k, double v) { if (!double.IsNaN(v)) d[k] = v; }

        Dictionary<string, double> rtNumbers;
        Dictionary<string, string[]> rtNames;
        float rtNumbersAt = -100f;
        Guid rtNumbersId;
        /// <summary>How often the numbers for recorded lines are worked out, in s. CanFill asks every frame and
        /// CollectValues walks every part.</summary>
        const float RuntimeNumbersEvery = 2f;

        /// <summary>The numbers of CollectValues for recorded lines with a number version ({fuel}, {ec} ...), null
        /// with the runtime voice off or without a vessel. Without crew history: that belongs to one kerbal.</summary>
        Dictionary<string, double> RuntimeNumbers()
        {
            if (!RuntimeOn) return null;
            Vessel v = ActiveVessel;
            if (v == null) return null;
            if (rtNumbers != null && v.id == rtNumbersId && clock - rtNumbersAt < RuntimeNumbersEvery)
            {
                // A kerbal can leave arm's reach well before the next telemetry refresh.
                if (v.isEVA) EvaShipValues(v, rtNumbers);
                return rtNumbers;
            }
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            try { CollectValues(v, SituationOf(v) ?? "other", nums, names, false); }
            catch (Exception e) { Log.Debug("Runtime voice numbers: " + e.Message); }
            if (readExp != null) names["exp"] = readExp;
            rtNumbers = nums; rtNames = names;
            rtNumbersAt = clock;
            rtNumbersId = v.id;
            return nums;
        }

        /// <summary>The crew history of a kerbal aboard (RuntimeLines.CrewHistory) into nums. Nothing for an unknown
        /// kerbal: templates that need these values then do not fit.</summary>
        void CrewValues(KerbalVoice k, Vessel v, Dictionary<string, double> nums)
        {
            if (k == null || v == null) return;
            nums["is_tourist"] = k.persona.IsTourist ? 1 : 0;
            RuntimeLines.ActorConditions(nums, k.persona.ChatKeys, null);
            try
            {
                ProtoCrewMember pcm = HighLogic.CurrentGame != null && HighLogic.CurrentGame.CrewRoster != null
                                      ? HighLogic.CurrentGame.CrewRoster[k.name] : null;
                if (pcm == null) return;
                var entries = new List<string[]>();
                if (pcm.careerLog != null)
                    foreach (FlightLog.Entry e in pcm.careerLog.Entries)
                        entries.Add(new[] { e.flight.ToString(System.Globalization.CultureInfo.InvariantCulture), e.type, e.target });
                RuntimeLines.CrewHistory(entries, v.mainBody != null ? v.mainBody.bodyName : null, pcm.experienceLevel, nums);
            }
            catch (Exception e) { Log.Debug("Runtime voice crew history: " + e.Message); }
        }

        /// <summary>
        /// Liquid fuel left in percent for the stage that burns: the tanks that feed a running engine (its crossfeed
        /// set), like the stage view of the KSP resource panel (73 % was said with 530 of 1125 in the
        /// stage, the full upper stage tanks were counted too). No running engine: the tanks of the next stage with a
        /// liquid engine, the one that fires next. No liquid engine at all: NaN, so no fuel line plays (
        /// "92 % fuel left" before any engine had fired, the old fallback counted every tank of the vessel).
        /// </summary>
        static double StageFuelPercent(Vessel v, bool log) { return StageFuelPercent(v, log, false); }

        /// <summary>StageFuelPercent. With <paramref name="burningOnly"/> only the stage that burns now: NaN without a
        /// running liquid engine (the low fuel call).</summary>
        static double StageFuelPercent(Vessel v, bool log, bool burningOnly)
        {
            var burning = new List<Part>();
            var waiting = new List<Part>();
            bool dry = false;
            try
            {
                foreach (Part p in v.parts)
                    foreach (PartModule m in p.Modules)
                    {
                        var e = m as ModuleEngines;
                        if (e == null) continue;
                        bool liquid = false;
                        foreach (Propellant pr in e.propellants) if (pr.name == "LiquidFuel") liquid = true;
                        if (!liquid) continue;
                        if (e.flameout) { dry |= e.EngineIgnited && FlightSampler.RanDry(p, e); continue; }
                        if (e.EngineIgnited) burning.Add(p);
                        else if (p.inverseStage < v.currentStage) waiting.Add(p);
                    }
            }
            catch (Exception) { burning.Clear(); waiting.Clear(); }
            if (burningOnly && burning.Count == 0) return double.NaN;
            // the stage that should burn is empty. The next one does not count before it is lit
            if (burning.Count == 0 && dry) return 0;
            string what = "the burning stage";
            List<Part> engines = burning;
            if (engines.Count == 0 && waiting.Count > 0)
            {
                // the next stage to fire: the highest inverseStage below the current stage
                int next = int.MinValue;
                foreach (Part p in waiting) if (p.inverseStage > next) next = p.inverseStage;
                engines = waiting.FindAll(p => p.inverseStage == next);
                what = "the next stage (stage " + next + ", no engine running)";
            }
            var feed = new HashSet<Part>();
            try
            {
                foreach (Part p in engines)
                {
                    if (p.crossfeedPartSet != null) foreach (Part q in p.crossfeedPartSet.GetParts()) feed.Add(q);
                    else feed.Add(p);
                }
            }
            catch (Exception) { feed.Clear(); }
            double have = 0, max = 0;
            foreach (Part p in feed)
                foreach (PartResource r in p.Resources)
                    if (r.resourceName == "LiquidFuel") { have += r.amount; max += r.maxAmount; }
            if (max > 0.01)
            {
                if (log) Log.Info("Runtime voice: fuel " + have.ToString("0") + " / " + max.ToString("0") + " in " + what + " (" + feed.Count + " parts)");
                return 100.0 * have / max;
            }
            if (log) Log.Info("Runtime voice: no fuel value (no liquid engine with tanks)");
            return double.NaN;
        }

        /// <summary>A resource left in percent, NaN when the vessel has none of it.</summary>
        static double ResourcePercent(Vessel v, string resource)
        {
            double have = 0, max = 0;
            try
            {
                foreach (Part p in v.parts)
                    foreach (PartResource r in p.Resources)
                        if (r.resourceName == resource) { have += r.amount; max += r.maxAmount; }
            }
            catch (Exception) { return double.NaN; }
            return max > 0.01 ? 100.0 * have / max : double.NaN;
        }

        /// <summary>Picks a template of a kind that fits now, using the saved dialogue history, and queues it. False when none fits.</summary>
        bool QueueKind(string kind, string sit, Dictionary<string, double> nums, Dictionary<string, string[]> names, float delay, bool report,
                       double replyChance = ReplyChance)
        {
            List<RuntimeTemplate> fit = RuntimeLines.Fitting(PhraseClips.runtimeTemplates, kind, sit, nums, names);
            Predicate<RuntimeTemplate> preferred = null;
            if (kind == "science" || kind == "science_pts")
            {
                // a science line with on= only for its experiment or part (on=science any experiment, on=deploy any
                // deployed part), the rest for any experiment (not a deployed part)
                string topic = runtimeTopic;
                string gen = RuntimeLines.GeneralOf(PhraseClips.runtimeTemplates, topic);
                fit.RemoveAll(t => t.On.Count > 0 ? !RuntimeLines.OnFits(t, topic, gen) : gen == "deploy");
                preferred = t => t.On.Contains(topic ?? "");
            }
            // a contract line with on= only for its contract type (a mod's contract row), the rest for any contract
            if (kind == "contract_funds" || kind == "contract_done" || kind == "contract_failed")
            {
                string topic = runtimeTopic;
                fit.RemoveAll(t => t.On.Count > 0 && (topic == null || !t.On.Contains(topic)));
                var own = fit.FindAll(t => topic != null && t.On.Contains(topic));
                // the lines a contract pack or the player gave a contract always play, a mod's .tsv row mostly
                if (own.Count > 0 && ContractLines.IsOwnTopic(topic)) fit = own;
                else if (own.Count > 0) preferred = t => t.On.Contains(topic);
            }
            // a mod event line: only the lines of that event
            if (kind == "event") { string topic = runtimeTopic; fit.RemoveAll(t => !RuntimeLines.OnFits(t, topic)); }
            if (fit.Count == 0) return false;
            // A preference should not keep bringing back a single recent line over unused alternatives.
            fit = Mem.Freshest(fit, t => t.Id);
            if (preferred != null && rng.NextDouble() < 0.7)
            {
                var own = fit.FindAll(preferred);
                if (own.Count > 0) fit = own;
            }
            if (kind == "eva")
            {
                double water, thrust;
                string key = nums.TryGetValue("splashed", out water) && water == 1 ? "splashed"
                    : sit == "orbit" && nums.TryGetValue("eva_thrusting", out thrust) && thrust == 1 ? "eva_thrusting" : null;
                var special = fit.FindAll(t => t.Checks.Exists(c => c.Key == key));
                if (special.Count > 0 && rng.NextDouble() < 0.75) fit = special;
            }
            QueueRuntimeOnly(fit[rng.Next(fit.Count)], nums, names, delay, report, replyChance);
            return true;
        }

        /// <summary>A report that fits the vessel now. False when none fits.</summary>
        bool QueueReport()
        {
            Vessel v = ActiveVessel;
            return QueueReport(v != null && v.isEVA ? "eva" : "report");
        }

        /// <summary>A report of a kind: report, or eva on EVA (the ship reports do not fit a kerbal outside).</summary>
        bool QueueReport(string kind, double replyChance = ReplyChance)
        {
            Vessel v = ActiveVessel;
            if (v == null) return false;
            string sit = SituationOf(v);
            if (sit == null) return false;   // on the pad there is nothing to report yet
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            CollectValues(v, sit, nums, names);
            // the kerbal Mission Control talks to in a report with {kerbal}: the one who spoke last, else one aboard
            if (host.roster.voices.Count > 0)
            {
                KerbalVoice k = lastCrewVoice != null && clock - lastCrewVoiceClock < RuntimeAnswerWindow
                                && host.roster.voices.Contains(lastCrewVoice) ? lastCrewVoice
                                : host.roster.voices[rng.Next(host.roster.voices.Count)];
                string[] kn = FirstNames(k);
                if (kn != null) { names["kerbal"] = kn; CrewValues(k, v, nums); reportKerbal = k; }
            }
            try { return QueueKind(kind, sit, nums, names, 0.3f, true, replyChance); }
            finally { reportKerbal = null; }
        }

        // ---------------- EVA ----------------

        readonly Dictionary<string, double> evaStartUT = new Dictionary<string, double>();
        const double EvaStartWindow = 90.0, NearShipRange = 100.0, ShipRange = 500.0;
        /// <summary>Scenes about going out (only in the first EvaStartWindow s) and about the hatch or the ship (only
        /// within NearShipRange of it), so no "Leaving the hatch" far from the ship.</summary>
        static readonly string[] EvaStartScenes = { "eva_check_03", "ev_eva_08" };
        static readonly string[] NearShipScenes = { "ev_eva_03", "ev_eva_04" };

        readonly Dictionary<string, Spacewalk> openingWalks = new Dictionary<string, Spacewalk>();
        readonly HashSet<string> sessionWalks = new HashSet<string>();

        Spacewalk OpeningWalk(Vessel v, double seconds)
        {
            if (v == null || !v.isEVA || seconds > EvaStartWindow || v.situation != Vessel.Situations.ORBITING)
                return Spacewalk.Routine;
            Spacewalk walk;
            foreach (ProtoCrewMember pcm in v.RealCrew())
                if (pcm != null && openingWalks.TryGetValue(pcm.name, out walk)) return walk;
            return Spacewalk.Routine;
        }

        // Record the outing once at the hatch, never when picking lines or switching vessels.
        public void NoteEvaStart(string name, Vessel source)
        {
            if (string.IsNullOrEmpty(name)) return;
            openingWalks.Remove(name);
            if (source != null && source.situation == Vessel.Situations.ORBITING)
            {
                var history = ProbeHistory.Current;
                openingWalks[name] = ProbeHistory.BeginSpacewalk(name,
                    key => history != null ? history.Remember(key) : sessionWalks.Add(key));
            }
            try { evaStartUT[name] = Planetarium.GetUniversalTime(); } catch (Exception) { }
        }

        /// <summary>Seconds the active EVA kerbal has been outside. Infinity when not on EVA or not seen going out
        /// (a loaded save): then it counts as a long time.</summary>
        double EvaSeconds() { return EvaSeconds(ActiveVessel); }

        double EvaSeconds(Vessel v)
        {
            if (v == null || !v.isEVA) return double.PositiveInfinity;
            try
            {
                foreach (ProtoCrewMember pcm in v.RealCrew())
                {
                    double t;
                    if (pcm != null && evaStartUT.TryGetValue(pcm.name, out t)) return Math.Max(0, Planetarium.GetUniversalTime() - t);
                }
            }
            catch (Exception) { }
            return double.PositiveInfinity;
        }

        readonly UnityEngine.Collider[] hullHits = new UnityEngine.Collider[64];
        const float InspectionRange = 2f;

        // Keep spoken distances relative to the vessel centre. Inspect only solid parts within reach.
        void EvaShipValues(Vessel eva, Dictionary<string, double> nums)
        {
            nums["near_hull"] = nums["inspect"] = 0;
            double distance;
            Vessel ship = ShipNear(eva, out distance);
            if (ship == null) { nums.Remove("ship_m"); return; }
            nums["ship_m"] = Math.Round(distance);
            if (!NearHull(eva, ship)) return;
            nums["near_hull"] = 1;
            if (hullWatch.Ready(ReferenceEquals(eva, hullVessel), EvaSeconds(eva), clock)) nums["inspect"] = 1;
        }

        bool NearHull(Vessel eva, Vessel ship)
        {
            bool near = false;
            int count = UnityEngine.Physics.OverlapSphereNonAlloc(eva.transform.position, InspectionRange,
                hullHits, ~0, UnityEngine.QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Part part = hullHits[i].GetComponentInParent<Part>();
                if (part != null && part.vessel == ship) { near = true; break; }
            }
            Array.Clear(hullHits, 0, count);
            return near;
        }

        readonly HullWatch hullWatch = new HullWatch();
        Vessel hullVessel;
        float hullCheck;

        /// <summary>Twice a second: how long the kerbal outside has been next to the ship.</summary>
        void HullTick(float dt)
        {
            Vessel v = ActiveVessel;
            if (!ReferenceEquals(v, hullVessel)) { hullVessel = v; hullCheck = 0f; hullWatch.Reset(); }
            if (v == null || !v.isEVA || (hullCheck += dt) < 0.5f) return;
            double distance;
            Vessel ship = ShipNear(v, out distance);
            hullWatch.Update(ship != null && NearHull(v, ship), hullCheck);
            hullCheck = 0f;
        }

        /// <summary>The ship of an EVA kerbal: the nearest loaded vessel within ShipRange that is not a kerbal, a flag,
        /// debris or an asteroid. Null when there is none.</summary>
        static Vessel ShipNear(Vessel v, out double dist)
        {
            dist = double.PositiveInfinity;
            Vessel best = null;
            if (v == null) return null;
            try
            {
                List<Vessel> loaded = FlightGlobals.VesselsLoaded;
                for (int i = 0; i < loaded.Count; i++)
                {
                    Vessel o = loaded[i];
                    if (o == null || ReferenceEquals(o, v) || o.isEVA) continue;
                    if (o.vesselType == VesselType.Flag || o.vesselType == VesselType.Debris || o.vesselType == VesselType.SpaceObject
                        || o.vesselType == VesselType.DeployedScienceController || o.vesselType == VesselType.DeployedSciencePart) continue;
                    double d = Vector3d.Distance(o.GetWorldPos3D(), v.GetWorldPos3D());
                    if (d < dist && d <= ShipRange) { dist = d; best = o; }
                }
            }
            catch (Exception) { best = null; dist = double.PositiveInfinity; }
            return best;
        }

        /// <summary>The scene fits the EVA now: the going-out lines only at the start, the hatch lines near the ship.</summary>
        bool EvaSceneOk(PhraseScene sc)
        {
            if (sc == null) return false;
            if (Array.IndexOf(EvaStartScenes, sc.Id) >= 0 && EvaSeconds() > EvaStartWindow) return false;
            if (Array.IndexOf(NearShipScenes, sc.Id) >= 0)
            {
                double d;
                if (ShipNear(ActiveVessel, out d) == null || d > NearShipRange) return false;
            }
            return true;
        }

        /// <summary>Small talk that is written for somebody outside. The other chatter is about a cabin.</summary>
        bool EvaChatterOk(PhraseScene sc)
        {
            return sc != null && sc.Lines.Count > 0 && sc.Lines[0].Asks("on_eva=1");
        }

        /// <summary>A runtime EVA line (kind eva) instead of a table scene, for variety. False when none fits.</summary>
        bool QueueEvaLine()
        {
            if (!RuntimeOn || !host.settings.runtimeReports || reportPending || radioSilent || mcBlackout
                || !host.signal.connected || !host.settings.radioEnabled) return false;
            return QueueReport("eva");
        }

        /// <summary>A flag stands (afterFlagPlanted): Mission Control says something about it, and the kerbal who
        /// planted it nearly always answers. {flag} is the flag's name when the voice can say it.</summary>
        public void RuntimeFlag(string placedBy, string flagName)
        {
            if (!RuntimeOn || !host.settings.runtimeReports || radioSilent || !host.settings.radioEnabled) return;
            Vessel v = ActiveVessel;
            if (v == null) return;
            string sit = SituationOf(v) ?? "landed";
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            CollectValues(v, sit, nums, names);
            var extra = new Dictionary<string, string[]>();
            string say = !string.IsNullOrEmpty(flagName) && !flagName.StartsWith("#", StringComparison.Ordinal)
                         ? RuntimeLines.VesselSpeakable(flagName) : null;
            if (say != null) names["flag"] = extra["flag"] = new[] { RuntimeSpeech.Respell(say), RuntimeLines.CleanName(flagName) };
            KerbalVoice k = placedBy != null ? host.roster.Find(placedBy) : null;
            if (k == null) k = host.roster.Own;
            // no link to Mission Control: the kerbals nearby talk about it among themselves (or the kerbal alone).
            // With a link and someone nearby, now and then too.
            bool reach = !McUnreachable && host.signal.connected;
            KerbalVoice partner = k != null ? PartnerOf(k) : null;
            if (k != null && (!reach || (partner != null && rng.NextDouble() < FlagChatChance)))
            {
                if (EventChat("flag", k, partner, extra, null)) { Log.Info("Runtime voice: flag chat queued" + (partner == null ? " (alone)" : "")); return; }
                if (!reach) { Log.Info("Runtime voice: no flag chat fits, and Mission Control is out of reach"); return; }
            }
            if (!reach) return;
            string[] kn = k != null ? FirstNames(k) : null;
            if (kn != null) { names["kerbal"] = kn; reportKerbal = k; }
            try
            {
                bool ok = QueueKind("flag", sit, nums, names, 0.6f, false, FlagReplyChance);
                Log.Info("Runtime voice: flag line " + (ok ? "queued" : "none fits"));
            }
            finally { reportKerbal = null; }
        }

        const double FlagChatChance = 0.4;

        // ---------------- science on EVA, deployed parts, no link ----------------

        /// <summary>The experiment of the science line being picked (QueueKind filters the science lines with on=).</summary>
        string runtimeTopic;
        /// <summary>Experiments done by a kerbal outside: sometimes an event chat about them (EvaChatShare) instead of a
        /// science talk, a remark of the kerbal alone or with a kerbal nearby, and then the science line.</summary>
        static readonly string[] EvaScience = { "evareport", "surfacesample", "roc", "evascience" };
        const double EvaChatShare = 0.3, EventSoloChance = 0.5;
        float lastDeployClock = -999f;

        /// <summary>The kerbal who did an experiment: the kerbal outside on EVA. Aboard a scientist who can talk when
        /// there is one, else another crew member, a rested one first. Never a tourist: no science talk fits one.
        /// Null when nobody fits.</summary>
        KerbalVoice ScienceKerbal()
        {
            Vessel v = ActiveVessel;
            if (v != null && v.isEVA) return host.roster.Own;
            var sci = host.roster.voices.FindAll(k => CanChat(k) && k.persona != null && k.persona.trait == "scientist");
            if (sci.Count > 0) return sci[rng.Next(sci.Count)];
            var crew = host.roster.voices.FindAll(k => CanChat(k) && (k.persona == null || !k.persona.IsTourist));
            if (crew.Count == 0) return null;
            var rested = crew.FindAll(k => cool.Ready(k.CooldownKey, clock, Tu.speakerCooldown));
            if (rested.Count > 0) crew = rested;
            return crew[rng.Next(crew.Count)];
        }

        /// <summary>{exp} for a science line: the Spanish words go in reversed, like the rest of the text.</summary>
        static string[] ExpNames(string subjectId)
        {
            string[] w = ExperimentLabels(subjectId);
            return new[] { LonapseText.ReverseText(w[0]), w[1] };
        }

        static string[] ExperimentLabels(string subjectId)
        {
            string id = RuntimeLines.ExperimentId(subjectId), title = null;
            try
            {
                ScienceExperiment experiment = ResearchAndDevelopment.GetExperiment(id);
                if (experiment != null) title = KSP.Localization.Localizer.Format(experiment.experimentTitle);
            }
            catch (Exception) { }
            return RuntimeLines.ExperimentWords(PhraseClips.runtimeTemplates, id, title);
        }

        /// <summary>From GameEventHub, before the science event: true when the runtime voice takes it over. With a
        /// link a science talk: the kerbal who did it reports and Mission Control answers (science_talk.tsv). An EVA
        /// report, a surface sample or a surface feature is sometimes (EvaChatShare) an event chat instead: the kerbal
        /// says something about it (alone, or with a kerbal nearby), then Mission Control gives the science. Without a
        /// link the kerbals talk about it among themselves. False: nothing fits, the event goes on as it is (the crew
        /// science scenes have no recording, so a crew gets no science talk then).</summary>
        public bool RuntimeScienceTakeover(string subjectId, float dataAmount, string bodyName)
        {
            if (!RuntimeOn || !host.settings.runtimeScience || radioSilent || !host.settings.radioEnabled) return false;
            if (host.probeMode) return ProbeScience(subjectId, dataAmount, bodyName, null);
            string topic = RuntimeLines.ScienceTopic(PhraseClips.runtimeTemplates, subjectId);
            bool reach = !McUnreachable && host.signal.connected;
            bool eva = Array.IndexOf(EvaScience, topic) >= 0;
            KerbalVoice k = ScienceKerbal();
            if (k == null) return false;
            bool outside = RanFromOutside(ActiveVessel, subjectId, topic) && rng.NextDouble() < OutsideShare;
            if (outside && reach && ScienceTalk("evarun", subjectId, dataAmount, bodyName, k))
            {
                Log.Info("Runtime voice: science " + topic + " run from outside, talk queued");
                return true;
            }
            if (reach && !(eva && rng.NextDouble() < EvaChatShare))
            {
                bool talked = ScienceTalk(topic, subjectId, dataAmount, bodyName, k);
                Log.Info("Runtime voice: science " + topic + (talked ? " talk queued" : ": no science talk fits"));
                if (talked || !eva) return talked;
            }
            // one science talk at a time: a talk being made or waiting for room keeps its clips (the event waits)
            if (sciPhase == SciPhase.Rendering || sciPhase == SciPhase.Waiting) return false;
            KerbalVoice partner = PartnerOf(k);
            if (reach && rng.NextDouble() < EventSoloChance) partner = null;   // often the kerbal alone reports to Control
            var extra = new Dictionary<string, string[]> { { "exp", ExpNames(subjectId) } };
            // without a link nothing can be sent: the data stays aboard
            var extraNums = new Dictionary<string, double>();
            if (!reach) extraNums["data_sent"] = 0;
            else if (!double.IsNaN(sciSentNow)) extraNums["data_sent"] = sciSentNow;
            int kit = topic == "evascience" ? EvaKit(ActiveVessel) : 0;
            if (kit > 0) extraNums["eva_kit"] = kit;
            // kept aboard: Mission Control has not received the data, so no points line
            bool points = reach && !SciKept;
            // the science hold covers the chat too: Rendering until it is queued, then Playing
            Action after = () =>
            {
                ScienceChatQueued();
                if (points) RuntimeScience(subjectId, dataAmount, bodyName, true);
            };
            ScienceChatStarting();
            bool ok = (outside && !reach && (EventChat("evarun", k, partner, extra, after, extraNums)
                                            || (partner != null && EventChat("evarun", k, null, extra, after, extraNums))))
                      || EventChat(topic, k, partner, extra, after, extraNums)
                      || (partner != null && EventChat(topic, k, null, extra, after, extraNums));
            if (!ok) ScienceChatFailed();
            Log.Info("Runtime voice: science " + topic + (ok ? " chat queued" + (reach ? ", Mission Control after it" : ", no link") : ": no chat fits"));
            return ok;
        }

        /// <summary>From GameEventHub: a kerbal on EVA deployed a Breaking Ground part. device is { spanish,
        /// english } with the article ("el sismógrafo", "the seismometer"). The kerbal says something about it (alone
        /// or with a kerbal nearby), and with a link Mission Control answers (science lines with on=deploy).</summary>
        public void RuntimeDeploy(string[] device, string topic = "deploy")
        {
            if (topic == null) topic = "deploy";
            if (!RuntimeOn || !host.settings.runtimeScience || radioSilent || !host.settings.radioEnabled || device == null) return;
            Vessel v = ActiveVessel;
            if (v == null || !v.isEVA || clock - lastDeployClock < 20f) return;
            lastDeployClock = clock;
            KerbalVoice k = host.roster.Own;
            if (k == null) return;
            bool reach = !McUnreachable && host.signal.connected;
            KerbalVoice partner = PartnerOf(k);
            if (reach && rng.NextDouble() < EventSoloChance) partner = null;
            var extra = new Dictionary<string, string[]> { { "device", new[] { LonapseText.ReverseText(device[0]), device[1] } } };
            Action mc = () =>
            {
                if (McUnreachable || !host.signal.connected) return;
                Vessel av = ActiveVessel;
                if (av == null) return;
                string sit = SituationOf(av) ?? "landed";
                var nums = new Dictionary<string, double>();
                var names = new Dictionary<string, string[]>(extra);
                CollectValues(av, sit, nums, names, false);
                runtimeTopic = topic;
                try { QueueKind("science", sit, nums, names, ResponseDelay(host.stress.stress) + 0.4f, false); }
                finally { runtimeTopic = null; }
            };
            bool ok = EventChat(topic, k, partner, extra, reach ? mc : null)
                      || (partner != null && EventChat(topic, k, null, extra, reach ? mc : null));
            Log.Info("Runtime voice: deployed " + device[1] + (topic != "deploy" ? " (" + topic + ")" : "") + (ok ? ", chat queued" : ", no chat fits"));
            if (!ok && reach) mc();
        }



        const double FlagReplyChance = 0.9;

        /// <summary>Share of radio turns in time warp that are a warp line (kind warp), when one fits.</summary>
        const double WarpLineChance = 0.75;
        /// <summary>Share of intercom chats in time warp that are a runtime chat, so a warp chat can come up.</summary>
        const double WarpChatChance = 0.85;

        /// <summary>Clip keys of lines about the warp (warp lines, warp chats and their replies) queued in a real
        /// warp. When the warp has ended by their turn they are dropped, so nobody talks about the warp after it.</summary>
        readonly HashSet<string> warpOnlyKeys = new HashSet<string>();

        void MarkWarpOnly(string clipKey)
        {
            if (clipKey == null) return;
            if (warpOnlyKeys.Count > 200) warpOnlyKeys.Clear();
            warpOnlyKeys.Add(clipKey);
        }

        /// <summary>The line is about a warp that has ended: skip it.</summary>
        bool WarpOver(PhraseEntry e)
        {
            return e != null && !host.warpChatter && e.ClipKey != null && warpOnlyKeys.Contains(e.ClipKey);
        }

        /// <summary>Time warp chatter: a warp line from Mission Control (time to the node or the next body).
        /// False when the runtime voice is off, the radio is cut or none fits: the usual exchange plays then.</summary>
        bool QueueWarpLine()
        {
            if (!RuntimeOn || !host.settings.runtimeReports || reportPending || radioSilent || mcBlackout
                || !host.signal.connected || !host.settings.radioEnabled) return false;
            if (host.probeMode)
            {
                if (!TryRuntimeProbeTopic("warp")) return false;
                warpTalk.Said();
                return true;
            }
            Vessel v = ActiveVessel;
            if (v == null) return false;
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            string sit = SituationOf(v) ?? "other";
            CollectValues(v, sit, nums, names);
            if (!QueueKind("warp", sit, nums, names, U(0f, 0.3f), true)) return false;
            warpTalk.Said();
            return true;
        }

        /// <summary>After the docking approach call: distance and closing speed to the target.</summary>
        public void RuntimeDock()
        {
            if (!RuntimeOn || !host.settings.runtimeReports) return;
            Vessel v = ActiveVessel;
            if (v == null) return;
            try
            {
                var nums = new Dictionary<string, double>();
                var names = new Dictionary<string, string[]>();
                if (!DockValues(v, nums, names)) return;
                QueueKind("dock", SituationOf(v), nums, names, ResponseDelay(host.stress.stress) + 0.5f, false);
            }
            catch (Exception e) { Log.Debug("Runtime voice dock: " + e.Message); }
        }

        /// <summary>Distance and closing speed to the target and the names of the target and the own ship. False
        /// without a target.</summary>
        bool DockValues(Vessel v, Dictionary<string, double> nums, Dictionary<string, string[]> names)
        {
            ITargetable t = host.dockTarget ?? v.targetObject;
            if (t == null || t.GetTransform() == null) return false;
            Vector3d to = (Vector3d)t.GetTransform().position - (Vector3d)v.transform.position;
            double dist = to.magnitude;
            Vector3d rel = v.obt_velocity - t.GetObtVelocity();
            nums["dist_m"] = dist;
            nums["close_ms"] = dist > 0.1 ? Vector3d.Dot(rel, to / dist) : 0;
            Vessel tv = t.GetVessel();
            string tn = tv != null ? Names.Of(tv) : null;
            string say = tn != null && !tn.StartsWith("#", StringComparison.Ordinal) ? RuntimeLines.VesselSpeakable(tn) : null;
            if (say != null) names["target"] = new[] { RuntimeSpeech.Respell(say), RuntimeLines.CleanName(tn) };
            string[] own = VesselNames();
            if (own != null) names["vessel"] = own;
            return true;
        }

        // ---------------- undocking and the close approach ----------------

        /// <summary>Real seconds after the undock until the crew speaks: the airlock sound runs about six seconds.</summary>
        const float UndockLineDelay = 5.5f;
        float undockDue = -1f;

        /// <summary>The ship undocked (onPartUndock): the crew speaks once the airlock sound is done.</summary>
        public void NoteUndock()
        {
            if (!host.probeMode && (!RuntimeOn || !host.settings.runtimeReports)) return;
            undockDue = clock + UndockLineDelay;
        }

        void TickUndock()
        {
            if (undockDue < 0f || clock < undockDue) return;
            undockDue = -1f;
            if (!host.CanStartAudio || radioSilent || !host.settings.radioEnabled) return;
            if (host.probeMode)
            {
                // no crew: the probe beeps and Mission Control answers
                string why = PlayProbeCallout("undocked", null, "undock");
                Log.Info("Probe undock " + (why == null ? "beeps queued" : "not played: " + why));
                if (why == null) QueueMc("undock", false, -1f);
                return;
            }
            bool ok = CrewThenMc("undock", "undock", false);
            Log.Info("Runtime voice: undock " + (ok ? "lines queued" : "no line fits"));
        }

        /// <summary>The close approach of a calm docking: a kerbal calls the distance, with a link Mission Control
        /// answers. False when the runtime voice has nothing to say.</summary>
        public bool RuntimeDockClose()
        {
            if (!RuntimeOn || !host.settings.runtimeReports || radioSilent || !host.settings.radioEnabled) return false;
            return CrewThenMc("dockclose", "dock_close", true);
        }

        /// <summary>The distance callout at 30, 15 and 5 m: a kerbal says the distance (event chat on=dockcallout, with
        /// dist_m the threshold). False when the runtime voice has no line for it, then the caller tries the rest.</summary>
        public bool RuntimeDockCallout(float threshold)
        {
            if (DockRead) return true;
            if (host.probeMode)
            {
                // no crew to call the distance: the probe beeps, curious at 30 and 15 m, proud at 5 m, and Mission Control answers
                string why = PlayProbeCallout(threshold >= 10f ? "dock_callout_far" : "dock_callout_near", null, "docking " + threshold.ToString("0") + " m",
                                              host.settings.heightsInFeet ? (int)Math.Round(threshold * LandingReader.Foot / 5) * 5 : (int)threshold);
                if (why != null) Log.Info("Probe docking callout at " + threshold.ToString("0") + " m not played: " + why);
                else QueueMc("dock_callout", true, threshold);
                return true;
            }
            if (!RuntimeOn || !host.settings.runtimeReports || radioSilent || !host.settings.radioEnabled || !host.CanStartAudio) return false;
            bool ok = CrewThenMc("dockcallout", "dock_callout", true, threshold);
            Log.Info("Runtime voice: docking callout at " + threshold.ToString("0") + " m " + (ok ? "queued" : "no line fits"));
            return ok;
        }

        /// <summary>A kerbal says a line alone over the radio (an event chat on=ev), then with a link Mission Control
        /// answers with a line of mcKind. Without a chat that fits, Mission Control still speaks. withDock: the values
        /// of the docking target (dist_m, close_ms, {target}) are in both, read again when Mission Control speaks.</summary>
        bool CrewThenMc(string ev, string mcKind, bool withDock, float distOverride = -1f)
        {
            Vessel v = ActiveVessel;
            if (v == null) return false;
            KerbalVoice k = PickRested() ?? host.roster.Own;
            if (k == null) return false;
            bool reach = !McUnreachable && host.signal.connected;
            var evNums = new Dictionary<string, double>();
            var evNames = new Dictionary<string, string[]>();
            try
            {
                if (withDock && !DockValues(v, evNums, evNames)) return false;
                if (distOverride > 0f) evNums["dist_m"] = distOverride;
            }
            catch (Exception e) { Log.Debug("Runtime voice " + ev + ": " + e.Message); return false; }
            Action mc = () => QueueMc(mcKind, withDock, distOverride);
            bool ok = EventChat(ev, k, null, evNames, reach ? mc : null, evNums);
            if (!ok && reach) { mc(); return true; }
            return ok;
        }

        /// <summary>A Mission Control line of a kind, with the docking values when withDock. distOverride (when above 0)
        /// is the distance of a callout, so Mission Control repeats the callout and not the exact range. Nothing without a
        /// link to Mission Control or without the runtime voice.</summary>
        void QueueMc(string mcKind, bool withDock, float distOverride)
        {
            if (!RuntimeOn || !host.settings.runtimeReports || McUnreachable || !host.signal.connected) return;
            Vessel av = ActiveVessel;
            if (av == null) return;
            string sit = SituationOf(av) ?? "other";
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            CollectValues(av, sit, nums, names, false);
            try
            {
                if (withDock && !DockValues(av, nums, names)) return;
                if (distOverride > 0f) nums["dist_m"] = distOverride;
            }
            catch (Exception) { return; }
            QueueKind(mcKind, sit, nums, names, ResponseDelay(host.stress.stress) + 0.4f, false);
        }

        /// <summary>After a probe's own docking beeps: Mission Control answers with a line of mcKind.</summary>
        public void ProbeDockMc(string mcKind, bool withDock)
        {
            QueueMc(mcKind, withDock, -1f);
        }

        /// <summary>Share of intercom chats that are a runtime chat (real values), when one fits.</summary>
        const double RuntimeChatChance = 0.25;
        bool runtimeChatPending;

        static string[] FirstNames(KerbalVoice k)
        {
            string first = k != null ? RuntimeLines.CleanName(SubtitleSlots.FirstName(k.displayName)) : null;
            return string.IsNullOrEmpty(first) ? null : new[] { RuntimeSpeech.Respell(first), first };
        }

        /// <summary>How two kerbals hear each other: the intercom of one cabin, the suit radio between two EVA
        /// kerbals, or the radio between two vessels (a ship and a kerbal outside, a ship and a lander).</summary>
        enum ChatWay { Intercom, Eva, Apart }

        static ChatWay WayOf(KerbalVoice a, KerbalVoice b)
        {
            if (a.onEva && b.onEva) return ChatWay.Eva;
            if (a.vesselId == b.vesselId && !a.onEva) return ChatWay.Intercom;
            return ChatWay.Apart;
        }

        /// <summary>
        /// Sometimes an intercom chat from Phrases/Runtime instead of the table: every line rendered in the voice of its
        /// kerbal, queued as one chat once all lines are ready. True when one was started (the caller queues nothing).
        /// Kerbals of one cabin use the intercom chats. Two EVA kerbals use the suit radio chats (on_eva) and the
        /// radio chats (apart), kerbals of two vessels only the radio chats.
        /// </summary>
        bool TryRuntimeChat(KerbalVoice a, KerbalVoice b, bool radio = false)
        {
            double chance = radio ? 1.0 : warpTalk.Due ? WarpChatChance : RuntimeChatChance;
            if (!RuntimeOn || runtimeChatPending || a == null || b == null || (!debugForce && rng.NextDouble() >= chance)) return false;
            return StartRuntimeChat(a, b, null, null, null);
        }

        /// <summary>An event chat (a chat with on=) about ev: a is the kerbal who did it, b a partner nearby or null
        /// (then a one-line chat, the kerbal alone). extra: more names (flag, device). after runs once the chat is
        /// queued or dropped, also when its clips fail. False when none fits: after does not run then.</summary>
        bool EventChat(string ev, KerbalVoice a, KerbalVoice b, Dictionary<string, string[]> extra, Action after,
                       Dictionary<string, double> extraNums = null, bool textOnly = false)
        {
            if ((!textOnly && !RuntimeOn) || runtimeChatPending || a == null || !CanChat(a)) return false;
            if (b != null && (ReferenceEquals(a, b) || !CanChat(b))) b = null;
            return StartRuntimeChat(a, b, ev, extra, after, extraNums, textOnly);
        }

        /// <summary>A partner for kerbal a: another kerbal of the group who can talk (the radio partners too). Null
        /// when there is none.</summary>
        KerbalVoice PartnerOf(KerbalVoice a)
        {
            var all = new List<KerbalVoice>(host.roster.voices);
            all.AddRange(host.roster.radio);
            all.RemoveAll(k => ReferenceEquals(k, a) || !CanChat(k));
            return all.Count > 0 ? all[rng.Next(all.Count)] : null;
        }

        bool StartRuntimeChat(KerbalVoice a, KerbalVoice b, string ev, Dictionary<string, string[]> extra, Action after,
                              Dictionary<string, double> extraNums = null, bool textOnly = false)
        {
            // two kerbals on the radio may say "we", also when each of them is alone in a ship
            bool lone = DialogueTable.Lone;
            DialogueTable.Lone = b == null && lone;
            // nobody asks a rover next door about its ship
            bool rover = DialogueTable.InRover;
            DialogueTable.InRover = rover || SitsInRover(a) || SitsInRover(b);
            try { return PickRuntimeChat(a, b, ev, extra, after, extraNums, textOnly); }
            finally { DialogueTable.Lone = lone; DialogueTable.InRover = rover; }
        }

        bool PickRuntimeChat(KerbalVoice a, KerbalVoice b, string ev, Dictionary<string, string[]> extra, Action after,
                             Dictionary<string, double> extraNums, bool textOnly)
        {
            bool solo = b == null;
            if (solo) b = a;
            if (!textOnly && (RuntimeVoice.Missing(KindFor(a)) != null || RuntimeVoice.Missing(KindFor(b)) != null)) return false;
            Vessel v = ActiveVessel;
            if (v == null) return false;
            ChatWay way = solo ? (a.onEva ? ChatWay.Eva : ChatWay.Apart) : WayOf(a, b);
            bool radio = solo || way != ChatWay.Intercom;
            string sit = SituationOf(v) ?? "other";
            var nums = new Dictionary<string, double>();
            var common = new Dictionary<string, string[]>();
            CollectValues(v, sit, nums, common);
            if (extra != null) foreach (var kv in extra) common[kv.Key] = kv.Value;
            if (extraNums != null) foreach (var kv in extraNums) nums[kv.Key] = kv.Value;
            string[] na = FirstNames(a), nb = FirstNames(b);
            if (na == null || nb == null) return false;
            var namesA = new Dictionary<string, string[]>(common) { { "self", na }, { "other", nb } };
            var namesB = new Dictionary<string, string[]>(common) { { "self", nb }, { "other", na } };
            // a chat with jobs (a=pilot b=scientist) also fits with A and B swapped: then B starts it
            string jobA = a.persona.ChatKeys, jobB = b.persona.ChatKeys;
            // the crew history values (flight_no, visits ...) are those of the kerbal who starts the chat
            var numsA = new Dictionary<string, double>(nums);
            var numsB = new Dictionary<string, double>(nums);
            CrewValues(a, v, numsA);
            CrewValues(b, v, numsB);
            // each kerbal's own jetpack, ship distance and ship name, and the meters between the two
            PairValues(a, b, numsA, namesA);
            PairValues(b, a, numsB, namesB);
            if (!solo && way != ChatWay.Intercom) { numsA["apart"] = 1; numsB["apart"] = 1; }
            var fit = new List<KeyValuePair<List<RuntimeTemplate>, bool>>();
            string evGen = RuntimeLines.GeneralOf(PhraseClips.runtimeTemplates, ev);
            foreach (List<RuntimeTemplate> c in RuntimeLines.Chats(PhraseClips.runtimeTemplates))
            {
                // an event chat: only the chats about ev. A kerbal alone says a one-line one, two kerbals a real chat.
                if (ev != null ? !RuntimeLines.OnFits(c[0], ev, evGen) || solo != (c.Count == 1) : c[0].IsEvent) continue;
                // a chat for a science batch (exp_count) only for a batch, never for one experiment
                if (ev != null && RuntimeLines.ForBatch(c) != numsA.ContainsKey("exp_count")) continue;
                if (RuntimeLines.ChatFits(c, sit, numsA, namesA, namesB, jobA, jobB)) fit.Add(new KeyValuePair<List<RuntimeTemplate>, bool>(c, false));
                // an event chat starts with the kerbal who did it: never swapped
                else if (ev == null && RuntimeLines.ChatFits(c, sit, numsB, namesB, namesA, jobB, jobA)) fit.Add(new KeyValuePair<List<RuntimeTemplate>, bool>(c, true));
            }
            if (ev == null)
            {
                // the intercom chats in one cabin, the suit radio chats between two EVA kerbals, the radio chats
                // between two vessels (and between two EVA kerbals too)
                fit.RemoveAll(c => c.Key[0].Dialogue != null && c.Key[0].Dialogue.Get("channel") != "auto"
                    ? (c.Key[0].Dialogue.Get("channel") == "intercom") != (way == ChatWay.Intercom)
                    : way == ChatWay.Intercom ? c.Key[0].AboutEva || c.Key[0].AboutApart
                    : way == ChatWay.Eva ? !c.Key[0].AboutEva && !c.Key[0].AboutApart : !c.Key[0].AboutApart);
                // in time warp a chat about the warp when one fits
                if (warpTalk.Due && way == ChatWay.Intercom)
                {
                    var warpFit = fit.FindAll(c => c.Key[0].AboutWarp);
                    if (warpFit.Count > 0) fit = warpFit;
                }
            }
            fit = Mem.Freshest(fit, x => x.Key[0].Id);
            if (ev != null)
            {
                // Prefer this experiment among the chats due for a turn.
                var own = fit.FindAll(c => c.Key[0].On.Contains(ev));
                if (own.Count > 0 && rng.NextDouble() < 0.7) fit = own;
            }
            if (fit.Count == 0) return false;
            var pick = fit[rng.Next(fit.Count)];
            List<RuntimeTemplate> chat = pick.Key;
            if (pick.Value)
            {
                KerbalVoice k = a; a = b; b = k;
                var n = namesA; namesA = namesB; namesB = n;
            }
            nums = pick.Value ? numsB : numsA;
            RuntimeLines.ActorConditions(nums, a.persona.ChatKeys, b.persona.ChatKeys);
            if (chat[0].Dialogue != null && chat[0].Dialogue.Get("channel") != "auto") radio = chat[0].Dialogue.Get("channel") == "radio";
            if (chat[0].AboutWarp) warpTalk.Said();

            var entries = new List<PhraseEntry>();
            var spanish = new List<string>();
            for (int i = 0; i < chat.Count; i++)
            {
                string sp, en;
                Dictionary<string, string[]> who = (chat[i].Role == "partner" || string.IsNullOrEmpty(chat[i].Role) && i % 2 != 0) ? namesB : namesA;
                List<int> vs = RuntimeLines.FillableVersions(chat[i], nums, who);
                // one name per chat when the lines allow it: a line with a name starts the gap, the rest prefer none
                int vi = PickRuntimeVersion(chat[i], vs, NamesRecent);
                if (vi < 0 || !RuntimeLines.Fill(chat[i], vi, nums, who, out sp, out en)) return false;
                var e = new PhraseEntry
                {
                    ClipKey = chat[i].Id + "_" + (++runtimeAsked), DialogueRole = chat[i].Role, Event = "chatter", Severity = chat[i].Dialogue != null ? chat[i].Dialogue.Get("severity") : "chatter", Band = chat[i].Dialogue != null ? chat[i].Dialogue.Get("band") : "calm", Role = "crew",
                    Scene = chat[0].Id, Seq = i + 1, Gender = "both", Phase = "any", Cause = "any",
                    Spanish = RuntimeSpeech.Readable(sp), LonapseText = RuntimeSpeech.Spoken(sp), English = en, Emotion = chat[i].Emotion(vi), Cue = chat[i].Kind,
                };
                e.Folder = PhraseTable.FolderFor(e.Role, e.Severity, e.Band, e.Event);
                if (chat[0].AboutWarp && host.warpChatter) MarkWarpOnly(e.ClipKey);
                entries.Add(e);
                spanish.Add(sp);
            }
            if (textOnly)
            {
                // no runtime voice: the subtitles with the radio keying, nothing is spoken
                bool queued = QueueSubtitleChat(a, b, entries, radio);
                if (queued) NoteChat(chat[0]);
                Log.Info("Runtime voice off: chat " + chat[0].Id + (queued ? " shown as subtitles" : " dropped, the queue is full"));
                if (after != null) after();
                return queued;
            }
            runtimeChatPending = true;
            int left = entries.Count;
            bool failed = false;
            var clips = new UnityEngine.AudioClip[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                int idx = i;
                Voice.Request(KindFor((chat[i].Role == "partner" || string.IsNullOrEmpty(chat[i].Role) && i % 2 != 0) ? b : a, entries[i]), spanish[i], entries[i].English, r =>
                {
                    if (r.clip == null) failed = true;
                    clips[idx] = r.clip;
                    if (--left > 0) return;
                    runtimeChatPending = false;
                    bool ok = !failed && CanChat(a) && CanChat(b) && !Somber && (!CriticalNow || ScienceInBurn || ev == "mechjeb." + AutopilotComments.StageCheck) && (ev != null || (!FlightOnly && !TalkTooLate))
                              && (radio ? host.settings.radioEnabled && !radioSilent : host.IntercomOn);
                    if (ok)
                    {
                        for (int k = 0; k < entries.Count; k++) PhraseClips.SetRuntimeClip(entries[k], clips[k]);
                        ok = radio ? QueueRadioChat(a, b, entries) : QueueChatTurns(a, b, entries, entries.Count, null, AboutMechJeb(ev));   // a launch is tense, and that would end a normal chat
                        if (ok) NoteChat(chat[0]);
                    }
                    if (!ok)
                    {
                        if (failed) runtimeFailed++;
                        foreach (var c in clips) if (c != null) UnityEngine.Object.Destroy(c);
                        Log.Info("Runtime voice: chat " + chat[0].Id + " dropped (" + (failed ? "Piper failed" : "the chat cannot start now") + ")");
                        if (AboutMechJeb(ev)) CommentLost();
                    }
                    else
                    {
                        runtimeOnly++;
                        Log.Info("Runtime voice: chat " + chat[0].Id + " (" + a.displayName + (solo ? "" : ", " + b.displayName) + ", "
                                 + (radio ? "radio" : "intercom") + ") ready in " + r.queueToReadyMs.ToString("0") + " ms");
                    }
                    if (after != null)
                    {
                        try { after(); }
                        catch (Exception e) { Log.Exception("Runtime voice event chat", e); }
                    }
                });
            }
            return true;
        }

        /// <summary>A radio chat (suit radio, ship to ship): each line keyed like a crew radio line (click, line,
        /// beep, squelch), the two kerbals in turn. False when the queue has no room.</summary>
        bool QueueRadioChat(KerbalVoice a, KerbalVoice b, List<PhraseEntry> entries)
        {
            if (count + 4 * entries.Count > Capacity) return false;
            for (int i = 0; i < entries.Count; i++)
                EnqueueCrew(entries[i].Folder, i == 0 ? U(0.2f, 0.6f) : LocalResponseDelay(host.stress.stress), 0f, (entries[i].DialogueRole == "partner" || string.IsNullOrEmpty(entries[i].DialogueRole) && i % 2 != 0) ? b : a, entries[i]);
            return true;
        }

        /// <summary>The loaded vessel of a kerbal (the active one or one nearby), null when it is not loaded.</summary>
        static Vessel VesselOf(KerbalVoice k)
        {
            if (k == null) return null;
            try
            {
                List<Vessel> loaded = FlightGlobals.VesselsLoaded;
                for (int i = 0; i < loaded.Count; i++)
                {
                    Vessel o = loaded[i];
                    if (o == null || o.id != k.vesselId) continue;
                    return o;
                }
            }
            catch (Exception) { }
            return null;
        }

        void NoteChat(RuntimeTemplate first)
        {
            Mem.Stamp(first.Id);
            if (first.Checks.Exists(c => c.Key == "on_eva")) NoteEvaTalk(first);
        }

        readonly SuitTalk suitTalk = new SuitTalk();

        /// <summary>Work on the ship and the suit both wait a while before they come back.</summary>
        void NoteEvaTalk(RuntimeTemplate t)
        {
            if (t.Checks.Exists(c => c.Key == "inspect")) hullWatch.Said(clock);
            suitTalk.Note(t.Checks.Exists(c => c.Key == "suit_talk"));
        }

        /// <summary>The values of kerbal k for a chat with other: on EVA its own jetpack and ship distance, a_eva and
        /// b_eva (1 on EVA, else 0), pair_m between the two vessels, and my_ship and their_ship (the ship each one is
        /// in, not set for a kerbal on EVA).</summary>
        void PairValues(KerbalVoice k, KerbalVoice other, Dictionary<string, double> nums, Dictionary<string, string[]> names)
        {
            nums["a_eva"] = k.onEva ? 1 : 0;
            nums["b_eva"] = other.onEva ? 1 : 0;
            Vessel kv = VesselOf(k), ov = VesselOf(other);
            nums.Remove("jet");
            nums.Remove("ship_m");
            nums.Remove("near_hull");
            nums.Remove("inspect");
            names.Remove("my_ship");
            names.Remove("their_ship");
            if (kv != null && k.onEva)
            {
                double jet = ResourcePercent(kv, "EVA Propellant");
                if (double.IsNaN(jet)) jet = ResourcePercent(kv, "MonoPropellant");
                Put(nums, "jet", jet);
                EvaShipValues(kv, nums);
            }
            string[] mine = kv != null && !k.onEva ? NamesOfVessel(kv) : null;
            string[] theirs = ov != null && !other.onEva ? NamesOfVessel(ov) : null;
            if (mine != null) names["my_ship"] = mine;
            if (theirs != null) names["their_ship"] = theirs;
            try
            {
                if (kv != null && ov != null && !ReferenceEquals(kv, ov))
                {
                    nums["pair_m"] = Math.Round(Vector3d.Distance(kv.GetWorldPos3D(), ov.GetWorldPos3D()));
                    nums["pair_parked"] = kv.LandedOrSplashed && ov.LandedOrSplashed &&
                        kv.srfSpeed < 0.5 && ov.srfSpeed < 0.5 ? 1 : 0;
                    nums["pair_station"] = ov.vesselType == VesselType.Station ? 1 : 0;
                    nums["pair_base"] = ov.vesselType == VesselType.Base ? 1 : 0;
                    ITargetable target = kv.targetObject;
                    nums["pair_target"] = target != null && target.GetVessel() == ov ? 1 : 0;
                }
            }
            catch (Exception) { }
        }

        /// <summary>Two kerbals on the radio: on EVA two of the EVA group (suit radio) or one and a radio partner
        /// (a ship nearby). On a ship one of the crew and a radio partner (an EVA kerbal, another ship). False when
        /// there are not two who can talk, or no chat fits.</summary>
        bool TryEvaChat()
        {
            KerbalVoice a = PickRested();
            if (!CanChat(a)) return false;
            var others = new List<KerbalVoice>(host.roster.radio);
            if (host.evaMode) others.AddRange(host.roster.voices);
            others.RemoveAll(k => ReferenceEquals(k, a) || !CanChat(k) || WayOf(a, k) == ChatWay.Intercom);
            if (others.Count == 0) return false;
            return TryRuntimeChat(a, others[rng.Next(others.Count)], true);
        }

        /// <summary>Radio partners nearby: kerbals of other vessels the crew can call.</summary>
        bool HasRadioPartners
        {
            get
            {
                foreach (KerbalVoice k in host.roster.radio) if (CanChat(k)) return true;
                return host.evaMode && host.roster.SpeakableCount() >= 2;
            }
        }

        bool landSaid;

        /// <summary>Once per descent: low over the ground and coming down, Mission Control reads height and speed.
        /// Re-armed above 5 km or after landing.</summary>
        void RuntimeLandCheck()
        {
            Vessel v = ActiveVessel;
            if (v == null) return;
            double h = FlightSampler.Height(v);
            if (v.LandedOrSplashed || h > 5000) { landSaid = false; return; }
            if (landSaid || h <= 50 || h > 1500 || v.verticalSpeed > -2) return;
            if (v.situation != Vessel.Situations.FLYING && v.situation != Vessel.Situations.SUB_ORBITAL) return;
            landSaid = true;
            if (landingReady && host.settings.readLanding && WayNow() != ReadWay.None) return;   // read step by step
            if (host.sample.chuteOpen && ChuteReadout(h, -v.verticalSpeed)) return;
            if (rng.NextDouble() >= 0.6 || count + 7 > Capacity || radioSilent || mcBlackout || !host.signal.connected) return;
            var nums = new Dictionary<string, double> { { "height_m", h }, { "vspeed_ms", -v.verticalSpeed } };
            var names = new Dictionary<string, string[]>();
            string[] b = BodyNames(Names.OfBody(v.mainBody));
            if (b != null) names["body"] = b;
            string[] own = VesselNames();
            if (own != null) names["vessel"] = own;
            // the cockpit of a plane reads the heights out itself
            if (host.sample.plane && host.settings.cockpitWarnings && host.settings.heightCallouts) return;
            QueueKind("land", SituationOf(v), nums, names, 0.2f, false);
        }

        /// <summary>From GameEventHub after a science reaction was sent: sometimes Mission Control follows up with the
        /// experiment, the body and the science points.</summary>
        public void RuntimeScience(string subjectId, float dataAmount, string bodyName, bool always = false)
        {
            if (!RuntimeOn || !host.settings.runtimeScience || McUnreachable || (!always && rng.NextDouble() >= RuntimeScienceChance)) return;
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            FlightValues(nums, names);
            ScienceValues(subjectId, dataAmount, bodyName, nums, names);
            // after the reaction scene: it is queued first, this waits behind it
            float delay = ResponseDelay(host.stress.stress) + 0.8f;
            runtimeTopic = RuntimeLines.ScienceTopic(PhraseClips.runtimeTemplates, subjectId);
            try
            {
                if (!(nums.ContainsKey("sci") && QueueKind("science_pts", null, nums, names, delay, false)))
                    QueueKind("science", null, nums, names, delay, false);
            }
            finally { runtimeTopic = null; }
        }

        /// <summary>From GameEventHub: a contract was completed or failed. funds, sci and rep are the rewards of a
        /// completed contract, or the funds and reputation a failed one costs (positive numbers).</summary>
        public void RuntimeContract(bool completed, double funds, double sci, double rep, IList<string> contractKeys = null)
        {
            if (!RuntimeOn || !host.settings.runtimeScience) return;
            // the contract with a line for this end: the player's line, a contract pack's LONAPSE_CONTRACT_LINE, a mod's
            // .tsv row, the player's line for every contract
            string contractType = RuntimeLines.ContractFor(PhraseClips.runtimeTemplates, contractKeys, completed, funds >= 1);
            string ownTopic = RuntimeLines.ContractTopic(PhraseClips.runtimeTemplates, contractType);
            bool own = ContractLines.IsOwnTopic(ownTopic);
            if (host.probeMode && !own && TryRuntimeProbeTopic("contract")) return;
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            FlightValues(nums, names);
            if (funds >= 1) nums["funds"] = funds;
            if (completed && sci >= 0.05) nums["con_sci"] = sci;
            if (rep >= 0.5) nums["con_rep"] = rep;
            // the player's line for every contract plays for each contract: a value this one does not pay says 0
            if (contractType == ContractLines.EveryContract)
            {
                if (!nums.ContainsKey("funds")) nums["funds"] = 0;
                if (completed && !nums.ContainsKey("con_sci")) nums["con_sci"] = 0;
                if (!nums.ContainsKey("con_rep")) nums["con_rep"] = 0;
            }
            // a contract type of a mod (its contract row): its own lines and the words for {contract}
            string[] cw = RuntimeLines.ContractWords(PhraseClips.runtimeTemplates, contractType);
            if (cw != null) names["contract"] = new[] { LonapseText.ReverseText(cw[0]), cw[1] };
            string kind = !completed ? "contract_failed" : nums.ContainsKey("funds") ? "contract_funds" : "contract_done";
            // a contract with its own done line and no funds line: its own done line, not a general funds line. With only
            // a failed line of its own the general funds line stays
            if (own && kind == "contract_funds" && !PhraseClips.runtimeTemplates.Exists(t => t.Kind == kind && t.On.Contains(ownTopic))
                && PhraseClips.runtimeTemplates.Exists(t => t.Kind == "contract_done" && t.On.Contains(ownTopic)))
                kind = "contract_done";
            runtimeTopic = ownTopic;
            try
            {
                if (!QueueKind(kind, null, nums, names, ResponseDelay(host.stress.stress), false) && kind == "contract_funds")
                    QueueKind("contract_done", null, nums, names, ResponseDelay(host.stress.stress), false);
            }
            finally { runtimeTopic = null; }
        }

        /// <summary>The values of the active vessel for a science or contract line: the totals, the day, the
        /// vessel and the body. Nothing without a vessel. Quiet: no fuel log line.</summary>
        void FlightValues(Dictionary<string, double> nums, Dictionary<string, string[]> names)
        {
            Vessel v = ActiveVessel;
            if (v == null) return;
            try { CollectValues(v, SituationOf(v) ?? "other", nums, names, false); }
            catch (Exception e) { Log.Debug("Runtime voice values: " + e.Message); }
        }

        /// <summary>
        /// Renders a runtime-only MC line and queues it once its clip is ready. Nothing plays when Piper fails, or
        /// when the radio is busy or cut by then. report: the report timer waits for it.
        /// </summary>
        void QueueRuntimeOnly(RuntimeTemplate t, Dictionary<string, double> nums, Dictionary<string, string[]> names,
                              float delay, bool report, double replyChance = ReplyChance)
        {
            string spanish, english;
            List<int> vs = RuntimeLines.FillableVersions(t, nums, names);
            int vi = PickRuntimeVersion(t, vs, NamesRecent);
            if (vi < 0 || !RuntimeLines.Fill(t, vi, nums, names, out spanish, out english)) return;
            if (t.Kind == "eva") NoteEvaTalk(t);
            Vessel reportVessel = t.Kind == "eva" || t.Kind == "report" || t.Kind == "land" ? ActiveVessel : null;
            Func<bool> contextValid = reportVessel == null ? (Func<bool>)null : () =>
            {
                Vessel live = ActiveVessel;
                if (live == null || live != reportVessel || t.Kind == "eva" && !live.isEVA) return false;
                string sit = SituationOf(live) ?? "other";
                var liveNums = new Dictionary<string, double>();
                var liveNames = new Dictionary<string, string[]>();
                CollectValues(live, sit, liveNums, liveNames, false);
                // this line started the wait for the next one itself
                double work;
                if (nums.TryGetValue("inspect", out work) && work == 1 && liveNums.TryGetValue("near_hull", out work) && work == 1) liveNums["inspect"] = 1;
                if (nums.TryGetValue("suit_talk", out work) && work == 1) liveNums["suit_talk"] = 1;
                if (t.Kind == "land")
                {
                    liveNums["height_m"] = Math.Max(0, FlightSampler.Height(live));
                    liveNums["vspeed_ms"] = -live.verticalSpeed;
                }
                if (!RuntimeLines.Holds(t, sit, liveNums) || !RuntimeLines.FillableVersions(t, liveNums, liveNames).Contains(vi)) return false;
                string source = t.Versions[vi][0] + t.Versions[vi][1];
                foreach (var limit in new[] { new { key = "alt_km", drift = 1.0 }, new { key = "speed", drift = 25.0 },
                                               new { key = "fuel", drift = 2.0 }, new { key = "height_m", drift = 20.0 },
                                               new { key = "vspeed_ms", drift = 2.0 } })
                {
                    double before, now;
                    if (source.Contains("{" + limit.key + "}") && nums.TryGetValue(limit.key, out before)
                        && liveNums.TryGetValue(limit.key, out now) && Math.Abs(now - before) > limit.drift) return false;
                }
                return true;
            };
            var e = new PhraseEntry
            {
                ClipKey = t.Id + "_" + (++runtimeAsked), Event = "chatter", Severity = t.Dialogue != null ? t.Dialogue.Get("severity") : "chatter", Band = t.Dialogue != null ? t.Dialogue.Get("band") : "calm", Role = "mc",
                Scene = t.Id, Seq = 1, Gender = "m", Phase = "any", Cause = "any",
                Spanish = RuntimeSpeech.Readable(spanish), LonapseText = RuntimeSpeech.Spoken(spanish), English = english, Emotion = t.Emotion(vi), Cue = t.Kind,
            };
            if (t.Kind == "arrival" || t.Kind == "arrival_probe")
            {
                Vessel visitor = ActiveVessel;
                CelestialBody body = arrivalBody;
                contextValid = () => host.settings.eventSoi && visitor != null && ActiveVessel == visitor && visitor.mainBody == body;
            }
            e.Folder = PhraseTable.FolderFor(e.Role, e.Severity, e.Band, e.Event);
            if (report) reportPending = true;
            bool warpOnly = t.AboutWarp && host.warpChatter;
            if (warpOnly) MarkWarpOnly(e.ClipKey);
            // a crew reply, rendered at the same time: it plays right after the MC line, or not at all
            Reply rp = PlanReply(t, nums, names, replyChance);
            if (runtimeTextOnly)
            {
                // no runtime voice (a mod event): the subtitles only, with the radio keying
                if (report) reportPending = false;
                if (count + 8 > Capacity) return;
                QueueSubtitle(null, e, delay);
                Mem.Stamp(t.Id);
                if (rp != null && CanChat(rp.speaker))
                {
                    QueueSubtitle(rp.speaker, rp.entry, LocalResponseDelay(host.stress.stress));
                    Mem.Stamp(rp.id);
                }
                Log.Info("Runtime voice off: " + t.Id + " shown as a subtitle" + (rp != null ? ", with a reply" : ""));
                return;
            }
            if (rp != null && warpOnly) MarkWarpOnly(rp.entry.ClipKey);
            bool mcDone = false, mcQueued = false;
            Action reply = () =>
            {
                if (rp == null || !mcDone || !rp.done) return;
                Reply x = rp;
                rp = null;
                if (x.clip == null) return;
                if (!mcQueued || contextValid != null && !contextValid() || !CanChat(x.speaker) || count + 4 > Capacity || radioSilent || !host.signal.connected || !host.settings.radioEnabled)
                {
                    UnityEngine.Object.Destroy(x.clip);
                    return;
                }
                PhraseClips.SetRuntimeClip(x.entry, x.clip);
                runtimeOnly++;
                int replyStart = count;
                EnqueueCrew(x.entry.Folder, LocalResponseDelay(host.stress.stress), 0f, x.speaker, x.entry);
                if (count > replyStart) Mem.Stamp(x.id);
                GuardQueued(replyStart, contextValid);
                Log.Info("Runtime voice: reply " + x.entry.ClipKey + " (" + x.speaker.displayName + ") to " + t.Id);
            };
            if (rp != null)
                Voice.Request(KindFor(rp.speaker, rp.entry), rp.spanish, rp.entry.English, r =>
                {
                    if (rp == null) { if (r.clip != null) UnityEngine.Object.Destroy(r.clip); return; }
                    rp.clip = r.clip;
                    rp.done = true;
                    if (r.clip == null) runtimeFailed++;
                    reply();
                });
            Voice.Request(RuntimeDelivery.PrepareControlVoice(e), spanish, e.English, r =>
            {
                if (report) reportPending = false;
                mcDone = true;
                if (r.clip == null) { runtimeFailed++; reply(); return; }
                if (count + 7 > Capacity || (report && TalkTooLate) || contextValid != null && !contextValid() || radioSilent || mcBlackout || !host.signal.connected || !host.settings.radioEnabled)
                {
                    UnityEngine.Object.Destroy(r.clip);
                    Log.Info("Runtime voice: " + e.ClipKey + " dropped, the radio is busy or cut");
                    reply();
                    return;
                }
                PhraseClips.SetRuntimeClip(e, r.clip);
                runtimeOnly++;
                int reportStart = count;
                EnqueueMc(e.Folder, delay, e);
                GuardQueued(reportStart, contextValid);
                mcQueued = count > reportStart;
                if (mcQueued) Mem.Stamp(t.Id);
                Log.Info("Runtime voice: " + e.ClipKey + " \"" + r.spoken + "\" ready in " + r.queueToReadyMs.ToString("0")
                         + " ms (Piper " + r.piperMs.ToString("0") + " ms), " + r.clip.length.ToString("0.00") + " s");
                reply();
            });
        }

        /// <summary>The ship crashed or somebody died while the line was made, so small talk and reports stay unsaid.</summary>
        bool TalkTooLate { get { return Somber || AftermathOn || AlarmOnAir; } }

        private void GuardQueued(int start, Func<bool> contextValid)
        {
            if (contextValid == null) return;
            for (int q = start; q < count; q++) queue[(head + q) % Capacity].contextValid = contextValid;
        }

        /// <summary>Share of Mission Control runtime lines the crew answers, when a reply fits.</summary>
        const double ReplyChance = 0.45;
        /// <summary>Share when the report talks to one kerbal by name: silence after that sounds rude.</summary>
        const double AddressedReplyChance = 0.85;
        /// <summary>The kerbal a report talks to ({kerbal}), set while QueueReport queues it: that kerbal answers.</summary>
        KerbalVoice reportKerbal;

        sealed class Reply
        {
            public string id;
            public KerbalVoice speaker;
            public PhraseEntry entry;
            public string spanish;
            public UnityEngine.AudioClip clip;
            public bool done;
        }

        /// <summary>
        /// Sometimes a crew reply to a Mission Control runtime line (kind reply): a kerbal aboard, the one the report
        /// talked to when there is one. Null when there is no crew, the stress is up, the dice say no or none fits.
        /// </summary>
        Reply PlanReply(RuntimeTemplate line, Dictionary<string, double> nums, Dictionary<string, string[]> names, double chance = ReplyChance)
        {
            KerbalVoice k = reportKerbal != null && CanChat(reportKerbal) ? reportKerbal : null;
            // a tourist does not answer a job report (fuel, orbit, power, science): somebody who works here does
            if (k != null && k.persona.IsTourist && Persona.JobForLine(line.Id) != null) k = null;
            if (k != null && line.NamesKerbal && chance == ReplyChance) chance = AddressedReplyChance;
            if (!RuntimeOn || host.probeMode || host.roster.voices.Count == 0 || host.stress.stress > ReportMaxStress
                || Somber || (!debugForce && rng.NextDouble() >= chance)) return null;
            if (k == null)
            {
                // the pilot answers a fuel or node line, the engineer the power, the scientist the science
                string job = Persona.JobForLine(line.Id);
                if (job != null && rng.NextDouble() < Persona.JobShare && host.roster.AnyWithTrait(job, CanChat))
                    k = host.roster.PickWithTrait(job, rng, CanChat);
            }
            if (k == null) k = PickRested();
            if (!CanChat(k) || RuntimeVoice.Missing(KindFor(k)) != null) return null;
            string[] kn = FirstNames(k);
            if (kn == null) return null;
            Vessel v = ActiveVessel;
            string sit = v != null ? SituationOf(v) ?? "other" : "other";
            var rn = new Dictionary<string, string[]>(names ?? new Dictionary<string, string[]>());
            rn["self"] = kn;
            rn["kerbal"] = kn;
            var nn = new Dictionary<string, double>(nums ?? new Dictionary<string, double>());
            CrewValues(k, v, nn);
            List<RuntimeTemplate> fit = RuntimeLines.Replies(PhraseClips.runtimeTemplates, line, sit, nn, rn);
            // a tourist only gives the answers written for tourists (is_tourist=1), the rest is crew talk
            if (k.persona.IsTourist) fit.RemoveAll(x => !RuntimeLines.ForTourist(x));
            if (fit.Count == 0) return null;
            RuntimeTemplate t = Mem.Choose(fit, x => x.Id, rng);
            string sp, en;
            List<int> vs = RuntimeLines.FillableVersions(t, nn, rn);
            // an answer rarely says a name: always the versions without one when there are
            int vi = PickRuntimeVersion(t, vs, true);
            if (vi < 0 || !RuntimeLines.Fill(t, vi, nn, rn, out sp, out en)) return null;
            var e = new PhraseEntry
            {
                ClipKey = t.Id + "_" + (++runtimeAsked), Event = "chatter", Severity = t.Dialogue != null ? t.Dialogue.Get("severity") : "chatter", Band = t.Dialogue != null ? t.Dialogue.Get("band") : "calm", Role = "crew",
                Scene = line.Id, Seq = 2, Gender = "both", Phase = "any", Cause = "any",
                Spanish = RuntimeSpeech.Readable(sp), LonapseText = RuntimeSpeech.Spoken(sp), English = en, Emotion = t.Emotion(vi), Cue = t.Kind,
            };
            e.Folder = PhraseTable.FolderFor(e.Role, e.Severity, e.Band, e.Event);
            e.IsReply = true;
            return new Reply { id = t.Id, speaker = k, entry = e, spanish = sp };
        }

        // ---------------- sunrise ----------------

        Guid sunVessel;
        int sunrises;
        bool sunKnown, wasLit;
        float sunCheckAt, lastSunriseLine = -1000f;
        /// <summary>Real seconds between two sunrise lines, and the share of sunrises that get one.</summary>
        const float SunriseGap = 600f;
        const double SunriseChance = 0.5;

        /// <summary>Once a second: the vessel came out of the shadow of its body. In orbit that is a sunrise: it is
        /// counted ({sunrises} for this flight), and sometimes Mission Control says so (kind sunrise). Not in warp.</summary>
        void SunriseTick()
        {
            if (clock < sunCheckAt) return;
            sunCheckAt = clock + 1f;
            Vessel v = ActiveVessel;
            if (v == null) return;
            if (v.id != sunVessel) { sunVessel = v.id; sunrises = 0; sunKnown = false; }
            bool lit;
            try
            {
                CelestialBody b = v.mainBody, sun = StarOf(b);
                if (sun == null || b == null || ReferenceEquals(sun, b)) { sunKnown = false; return; }
                Vector3d p = v.GetWorldPos3D() - b.position, s = sun.position - b.position;
                lit = !DcMath.InShadow(p.x, p.y, p.z, s.x, s.y, s.z, b.Radius);
            }
            catch (Exception) { return; }
            bool rose = sunKnown && !wasLit && lit;
            sunKnown = true;
            wasLit = lit;
            if (!rose || v.situation != Vessel.Situations.ORBITING) return;
            sunrises++;
            if (host.face != null && !host.warpChatter) host.face.React(EyeReaction.Glare);
            if (!debugForce && (host.warpChatter || clock - lastSunriseLine < SunriseGap || rng.NextDouble() >= SunriseChance)) return;
            QueueSunrise(v);
        }

        /// <summary>The star the body goes around: the first star up the orbit chain. Kopernicus packs with more than
        /// one star light a planet from its own star, not from the main sun. Without a star flag the main sun.</summary>
        static CelestialBody StarOf(CelestialBody b)
        {
            for (int i = 0; b != null && i < 16; i++)
            {
                if (b.isStar) return b;
                CelestialBody up = b.referenceBody;
                if (up == null || ReferenceEquals(up, b)) break;
                b = up;
            }
            return Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
        }

        bool QueueSunrise(Vessel v)
        {
            if (count > 0 || reportPending || host.stress.stress > ReportMaxStress || !host.signal.connected || radioSilent
                || mcBlackout || !host.settings.radioEnabled) return false;
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            CollectValues(v, "orbit", nums, names);
            if (!QueueKind("sunrise", "orbit", nums, names, 0.3f, true)) return false;
            lastSunriseLine = clock;
            return true;
        }

        // ---------------- arrival at a world with a crewed base or station ----------------

        /// <summary>Seconds after the SOI change before Mission Control passes on the greeting, so the soi_enter
        /// welcome comes first.</summary>
        const float ArrivalDelay = 25f;
        /// <summary>A greeting that could not play this long after it was due is dropped, like a late welcome.</summary>
        const float ArrivalMaxWait = 120f;
        const double ArrivalReplyChance = 0.8;
        Guid arrivalVessel;
        float arrivalDue = -1f;
        CelestialBody arrivalBody;

        public void NoteArrival(Vessel v, CelestialBody to)
        {
            arrivalDue = -1f;
            if (v == null || to == null || v.isEVA
                || ReferenceEquals(to, FlightGlobals.GetHomeBody())) return;
            arrivalVessel = v.id;
            arrivalBody = to;
            arrivalDue = clock + ArrivalDelay;
        }

        // Resolve residents after warp and radio holds. A crewed base takes precedence
        // over a crewed station, then a local probe, relay or rover.
        bool ArrivalNames(Vessel visitor, Dictionary<string, string[]> names, Dictionary<string, double> nums,
                          out bool residentProbe)
        {
            residentProbe = false;
            int best = 0;
            List<ProtoCrewMember> residents = null;
            foreach (Vessel o in FlightGlobals.Vessels)
            {
                if (o == null || o == visitor || o.mainBody != arrivalBody || o.state == Vessel.State.DEAD) continue;
                bool surface = o.LandedOrSplashed;
                bool orbit = o.situation == Vessel.Situations.ORBITING;
                int rank = surface && o.vesselType == VesselType.Base ? 3
                    : orbit && o.vesselType == VesselType.Station ? 2
                    : host.settings.probeMode && (surface || orbit) && (o.vesselType == VesselType.Probe
                        || o.vesselType == VesselType.Relay || o.vesselType == VesselType.Rover) ? 1 : 0;
                if (rank <= best) continue;
                List<ProtoCrewMember> crew;
                try { crew = o.loaded ? o.RealCrew() : o.protoVessel.GetVesselCrew(); }
                catch (Exception) { continue; }
                if (crew == null || (rank == 1 ? crew.Count != 0 : crew.Count == 0)) continue;
                string[] candidate = NamesOfVessel(o);
                if (candidate == null) continue;
                names["base"] = candidate;
                best = rank;
                residents = crew;
                if (best == 3) break;
            }
            if (best == 0) return false;
            residentProbe = best == 1;
            if (!residentProbe)
            {
                nums["arrival_base"] = best == 3 ? 1 : 0;
                ProtoCrewMember k = residents[rng.Next(residents.Count)];
                string first = RuntimeLines.CleanName(SubtitleSlots.FirstName(string.IsNullOrEmpty(k.displayName) ? k.name : k.displayName));
                if (!string.IsNullOrEmpty(first)) names["resident"] = new[] { RuntimeSpeech.Respell(first), first };
            }
            return true;
        }

        void ArrivalTick()
        {
            if (arrivalDue < 0f) return;
            Vessel v = ActiveVessel;
            if (!host.settings.eventSoi || v == null || v.id != arrivalVessel || v.mainBody != arrivalBody
                || clock > arrivalDue + ArrivalMaxWait)
            {
                arrivalDue = -1f;
                return;
            }
            if (clock < arrivalDue || host.warpChatter || reportPending || airEventPrio > 0
                || host.stress.stress > ReportMaxStress || pendingEvents.Exists(p => p.r.ev == EventWatchers.SoiEnter)
                || !host.signal.connected || radioSilent || mcBlackout || !host.settings.radioEnabled
                || !AirFree || probeContextPending || (host.probeMode && (ProbeAsleep || !ProbeLink
                    || FlightPhase.IsSerious(CurrentPhase)))) return;
            arrivalDue = -1f;
            // these lines see a new light in the sky, so not for somebody who already stands next to them
            if (v.LandedOrSplashed) return;
            if (!host.probeMode && v.RealCrewCount() == 0) return;
            string sit = SituationOf(v) ?? "other";
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            CollectValues(v, sit, nums, names);
            bool residentProbe;
            if (!ArrivalNames(v, names, nums, out residentProbe)) return;
            if (host.probeMode)
            {
                string topic = residentProbe ? "arrival_peer" : "arrival";
                CelestialBody body = arrivalBody;
                ContextExchange(topic, "{base} te da la bienvenida.", "{base} sends a welcome.",
                    "happy", nums, names, false, valid: () => host.settings.eventSoi && ActiveVessel == v && v.mainBody == body);
            }
            else QueueKind(residentProbe ? "arrival_probe" : "arrival", sit, nums, names, 0.3f, true, ArrivalReplyChance);
        }

        // ---------------- replies to recorded MC lines ----------------

        /// <summary>Share of calm chatter scenes that end with Mission Control and get a runtime crew reply.</summary>
        const double RecordedReplyChance = 0.2;
        /// <summary>A reply that is not ready this many real seconds after its scene was queued is dropped.</summary>
        const float RecordedReplyMaxWait = 8f;

        /// <summary>
        /// After a calm chatter scene that ends with a Mission Control statement (not a question): sometimes a kerbal
        /// answers with a general reply (a reply row without to targets). The scene's crew speaker answers when there is one.
        /// </summary>
        void RecordedReply(PhraseScene sc, PhraseEntry last, KerbalVoice sp)
        {
            if (!RuntimeOn || sc == null || last == null || last.Role != "mc" || sc.IsProbe || sc.Event != "chatter" || sc.Band != "calm") return;
            string es = (last.Spanish ?? "").Trim();
            if (es.Length == 0 || es.EndsWith("?", StringComparison.Ordinal)) return;
            if (!debugForce && rng.NextDouble() >= RecordedReplyChance) return;   // before the values: they walk the parts
            Vessel v = ActiveVessel;
            if (v == null) return;
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            try { CollectValues(v, SituationOf(v) ?? "other", nums, names, false); }
            catch (Exception) { return; }
            reportKerbal = sp;
            Reply rp;
            try { rp = PlanReply(new RuntimeTemplate(sc.Id, RuntimeLines.RecordedKind, "", ""), nums, names, 1.0); }
            finally { reportKerbal = null; }
            if (rp == null) return;
            float asked = clock;
            Voice.Request(KindFor(rp.speaker, rp.entry), rp.spanish, rp.entry.English, r =>
            {
                if (r.clip == null) { runtimeFailed++; return; }
                if (clock - asked > RecordedReplyMaxWait || TalkTooLate || !CanChat(rp.speaker) || count + 4 > Capacity || radioSilent
                    || !host.signal.connected || !host.settings.radioEnabled)
                {
                    UnityEngine.Object.Destroy(r.clip);
                    return;
                }
                PhraseClips.SetRuntimeClip(rp.entry, r.clip);
                runtimeOnly++;
                int replyStart = count;
                EnqueueCrew(rp.entry.Folder, LocalResponseDelay(host.stress.stress), 0f, rp.speaker, rp.entry);
                if (count > replyStart) Mem.Stamp(rp.id);
                Log.Info("Runtime voice: reply " + rp.entry.ClipKey + " (" + rp.speaker.displayName + ") to the recorded scene " + sc.Id);
            });
        }

        // ---------------- Debug tab ----------------

        /// <summary>Debug tab: the next chance checks pass (chat, reply, sunrise), so a test plays at once.</summary>
        bool debugForce;

        string DebugCheck()
        {
            string why = RuntimeVoice.Missing("mc");
            if (why != null) return "runtime voice: " + why;
            if (ActiveVessel == null) return "no vessel";
            return null;
        }

        /// <summary>Debug tab: a runtime crew chat now, between two kerbals aboard.</summary>
        public string DebugRuntimeChat()
        {
            string why = DebugCheck();
            if (why != null) return why;
            if (host.roster.voices.Count < 2) return "a chat needs two kerbals aboard";
            debugForce = true;
            try
            {
                KerbalVoice a = host.roster.voices[rng.Next(host.roster.voices.Count)], b;
                do b = host.roster.voices[rng.Next(host.roster.voices.Count)]; while (ReferenceEquals(a, b));
                return TryRuntimeChat(a, b) ? "chat requested (" + a.displayName + ", " + b.displayName + ")" : "no chat fits here";
            }
            finally { debugForce = false; }
        }

        /// <summary>Debug tab: a report with a crew reply.</summary>
        public string DebugRuntimeReply()
        {
            string why = DebugCheck();
            if (why != null) return why;
            if (host.roster.voices.Count == 0 || host.probeMode) return "a reply needs crew aboard";
            debugForce = true;
            try { return QueueReport() ? "report and reply requested" : "no report fits here (on the pad, or no vessel)"; }
            finally { debugForce = false; }
        }

        /// <summary>Debug tab: a warp line, as if the warp was on.</summary>
        public string DebugWarpLine()
        {
            string why = DebugCheck();
            if (why != null) return why;
            Vessel v = ActiveVessel;
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            string sit = SituationOf(v) ?? "other";
            CollectValues(v, sit, nums, names);
            nums["in_warp"] = 1;
            return QueueKind("warp", sit, nums, names, 0.3f, true) ? "warp line requested" : "no warp line fits here";
        }

        /// <summary>Debug tab: a sunrise line now (in orbit).</summary>
        public string DebugSunrise()
        {
            string why = DebugCheck();
            if (why != null) return why;
            Vessel v = ActiveVessel;
            if (v.situation != Vessel.Situations.ORBITING) return "only in orbit";
            if (v.id != sunVessel) { sunVessel = v.id; sunrises = 0; sunKnown = false; }
            sunrises++;
            return QueueSunrise(v) ? "sunrise line requested (sunrise " + sunrises + ")" : "the radio is busy, try again";
        }

        /// <summary>Debug tab: a report right now (any template that fits), to hear the numbers.</summary>
        public string DebugRuntimeReport()
        {
            string why = RuntimeVoice.Missing("mc");
            if (why != null) return "runtime voice: " + why;
            Log.Info("Runtime voice: report from the Debug tab");
            if (!QueueReport()) return "no report fits here (on the pad, or no vessel)";
            return "report requested";
        }
    }
}
