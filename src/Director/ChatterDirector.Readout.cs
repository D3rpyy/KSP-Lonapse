// The crew reads the numbers: landing, docking, burns, atmospheric entry, EVA and science. ReadoutRules decides what is
// due, this file reads the ship, decides who says it and plays it.
// Two kerbals: one flies and the other reads over the radio, or on the intercom without a signal. One kerbal: Mission Control
// reads, or the kerbal alone when the signal is gone or takes too long. A probe: Mission Control reads and the probe
// beeps. The lines are the events land_, dock_, burn_, orbit_, entry_, eva_ and sci_ in Phrases/Crew, for a probe the same
// names with probe_ in front in Phrases/Probe.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        enum ReadWay { None, Pair, Control, Alone, Probe }

        const float ReadMaxDelay = 1.5f;      // s of light delay, above it Mission Control can not read along
        const float ReadNumberAge = 1.3f, ReadUrgentAge = 2.5f, ReadTalkAge = 7f;
        const float ReadMcPause = 7f;         // s without a number before Mission Control lets go of the key
        const double AlarmChance = 0.1;       // the 1202 joke, per landing
        const float SciReadGap = 15f, SciReadMaxWait = 60f;

        readonly LandingReader landing = new LandingReader();
        readonly DockReader dockRead = new DockReader();
        readonly BurnReader burnRead = new BurnReader();
        readonly EntryReader entryRead = new EntryReader();
        readonly EvaReader evaRead = new EvaReader();
        readonly LateBurn lateBurn = new LateBurn();
        bool lateCalled;                      // "light it now" was said in this descent
        readonly List<ReadCall> readCalls = new List<ReadCall>();

        Vessel readVessel;
        KerbalVoice readPilot, readReader;
        bool readLive;                        // somebody can read right now
        bool landingReady, programAlarm, readMcOpen, readWasBlackout;
        float readMcAt, readScanAt = -1f, readNumberAt = -100f;
        int readGeneration;                   // a clip of an older call is thrown away
        int readRendering;

        ReadCall readTalk; float readTalkAt;  // an exchange that waits for free air
        ReadCall readUrgent; float readUrgentAt;
        readonly List<ReadCall> readAfter = new List<ReadCall>();   // the legs and the slope, they wait for the number
        readonly List<float> readAfterAt = new List<float>();
        const float ReadAfterPush = 4f, ReadAfterAge = 15f;   // s until it takes the place of the next number, and until it is dropped

        const double LateTalkRoom = 13.5;   // s before a late burn. Later than this the talk about it would run into the count

        /// <summary>The landing is being read: no descent blips and no throttle callouts through it.</summary>
        public bool LandingRead { get { return readLive && landing.Busy; } }
        public bool FlightRead { get { return readLive && (landing.Busy || burnRead.Busy); } }
        public bool DockRead { get { return readLive && dockRead.Active; } }

        /// <summary>No small talk and no reports while the numbers matter.</summary>
        bool ReadoutHold
        {
            get
            {
                return readLive && ((landing.Busy && !landing.Doomed) || lateBurn.Waiting || dockRead.Hold || dockStep > 0 || burnRead.Hold || entryRead.Hold || (host.evaMode && evaRead.Hold)
                                    || readUrgent != null || clock - readNumberAt < 2f);
            }
        }

        bool ReadSignal
        {
            get { return host.signal.connected && !McUnreachable && !radioSilent && host.settings.radioEnabled && host.LightDelay <= ReadMaxDelay; }
        }

        ReadWay WayNow()
        {
            return host.settings.readNumbers ? TalkWay() : ReadWay.None;
        }

        /// <summary>The same for the talk after a landing and a takeoff, also with the numbers off.</summary>
        ReadWay TalkWay(bool wreckToo = false)
        {
            if (!RuntimeOn || !host.CanStartAudio || Somber || AftermathOn || (!wreckToo && InWreck(ActiveVessel))) return ReadWay.None;
            if (host.probeMode) return ProbeLink && !ProbeAsleep && host.settings.radioEnabled ? ReadWay.Probe : ReadWay.None;
            if (host.evaMode)
            {
                readPilot = host.roster.Own;
                if (!CanChat(readPilot)) return ReadWay.None;
                // The distance is to the nearest ship, so only its own crew can read it. Somebody in another ship called out the way
                // to an empty one
                double far;
                Vessel ship = ShipNear(ActiveVessel, out far);
                Predicate<KerbalVoice> reads = k => k != null && !k.onEva && CanChat(k) && (ship == null || k.vesselId == ship.id);
                KerbalVoice engineer = host.roster.radio.Find(k => reads(k) && k.persona.trait == "engineer");
                if (engineer != null) readReader = engineer;
                else if (!reads(readReader) || !host.roster.radio.Contains(readReader))
                    readReader = host.roster.radio.Find(k => reads(k) && !k.persona.IsTourist);
                if (!host.settings.radioEnabled) return ReadWay.None;
                return readReader != null ? ReadWay.Pair : ReadSignal ? ReadWay.Control : ReadWay.Alone;
            }
            bool cabin = host.IntercomOn;
            if (cabin)
            {
                List<KerbalVoice> aboard = host.roster.voices;
                if (readPilot == null || readReader == null || !aboard.Contains(readPilot) || !aboard.Contains(readReader)
                    || !CanChat(readPilot) || !CanChat(readReader))
                {
                    KerbalVoice p, o;
                    if (CockpitPair(out p, out o, true)) { readPilot = p; readReader = o; return ReadWay.Pair; }
                    readPilot = p; readReader = null;
                }
                else return ReadWay.Pair;
            }
            else if (readPilot == null || !host.roster.voices.Contains(readPilot)) readPilot = host.roster.PickSpeaker(rng);
            if (ReadSignal) return ReadWay.Control;
            return (cabin || SoloOnAir) && readPilot != null ? ReadWay.Alone : ReadWay.None;
        }

        void ResetReadout(bool evaHop)
        {
            landing.Forget(); lateBurn.Reset(); lateCalled = false; readAfter.Clear(); readAfterAt.Clear(); dockRead.Reset(); burnRead.Reset(); entryRead.Reset(); evaRead.Reset();
            if (!evaHop) { readTalk = null; sciRead = null; }
            readUrgent = null;
            readPilot = readReader = null;
            landingReady = programAlarm = readMcOpen = sending = false;
            readScanAt = -1f;
            readGeneration++;
            readRendering = 0;   // a clip that still comes in is of the old ship
            dockAnswer = -1f;
            // KSP switches to the joined ship right after a docking, the words about it still come
            if (clock - dockedAt > 2f || clock < dockedAt) dockStep = 0;
        }

        // ---------------- every frame ----------------

        /// <summary>From Update, before the rest of the talk. hold: a mod, docking or science exchange has the air.</summary>
        void ReadoutTick(float dt, bool hold)
        {
            Vessel v = ActiveVessel;
            if (!ReferenceEquals(v, readVessel))
            {
                bool hop = v != null && readVessel != null && (v.isEVA || readWasEva);
                readVessel = v;
                readWasEva = v != null && v.isEVA;
                ResetReadout(hop);
            }
            FlightSample s = host.sample;
            Settings cfg = host.settings;
            // also when nobody reads: the crew is only scared of the ground when the engines can not stop the ship anymore
            bool scan = v != null && s.valid && !s.eva && !host.railsWarp && !s.packed;
            if (scan && clock - readScanAt > 0.5f)
            {
                readScanAt = clock;
                try { ScanForReading(v); } catch (Exception e) { readAccel = stopAccel = 0; Log.Exception("ScanForReading", e); }
            }
            if (!scan || !s.valid) lateBurn.Reset();
            host.stress.stopAccel = scan ? stopAccel : double.NaN;
            host.stress.stopSpeed = scan ? stopHover * s.gravity : double.NaN;
            if (scan && s.rotorLift)
            {
                // the lift of the rotor does not run out like a tank does
                host.stress.stopAccel = Math.Max(stopAccel, RotorWatch.Lift * s.gravity);
                host.stress.stopSpeed = double.NaN;
            }
            ReadWay way = v == null || !s.valid || host.railsWarp || s.packed || TimeWarp.CurrentRate > 1.01f ? ReadWay.None : WayNow();
            readLive = way != ReadWay.None;
            // A crash can silence readouts before DockedTick gets another turn.
            if (AftermathOn || Somber || MaydayWaits) dockStep = 0;
            NearBurnTick(v, s);
            if (way != readWayLast) { readWayLast = way; Log.Info("Readout: reader " + way); }
            if (!readLive)
            {
                burnRead.CancelCutoff();
                StopCancelledCutoff();
                if (v == null || host.railsWarp || !cfg.readNumbers) { landing.Reset(); dockRead.Reset(); entryRead.Reset(); }
                // the countdown to a burn goes on after a time warp, but what was about to be said is wrong by then
                if (readTalk != null && readTalk.Clock) readTalk = null;
                readGeneration++;
                readRendering = 0;
                if (TimeWarp.CurrentRate > 1.01f && readCounting) { Log.Info("Readout: time warp, the count stops"); StopCount(); }
                readCounting = false;
                if (v == null || !cfg.readNumbers) burnRead.Reset();
                else if (s.landed || AftermathOn) landing.Reset();
                readUrgent = null;
                readAfter.Clear(); readAfterAt.Clear();
                lateBurn.Reset();
                // blackout silences a probe, it speaks again after it
                if (host.probeMode && InBlackoutPhase) readWasBlackout = true;
                if (host.CanStartAudio) CloseReadMc(); else readMcOpen = false;
                return;
            }
            float game = Time.deltaTime;
            readCalls.Clear();
            try
            {
                if (s.eva) { if (cfg.readEva) ReadEva(v, s, game); }
                else
                {
                    if (cfg.readLanding) ReadLanding(v, s, game); else { landing.Reset(); lateBurn.Reset(); }
                    if (cfg.readDocking) dockRead.Update(host.dockInput, dt, readCalls); else dockRead.Reset();
                    if (cfg.readEntry) ReadEntry(v, s, game); else entryRead.Reset();
                    if (cfg.readBurns) ReadBurn(v, s, game); else burnRead.Reset();
                }
                if (cfg.readScience) SendingTick(v);
            }
            catch (Exception e) { Log.Exception("ReadoutTick", e); }

            StopCancelledCutoff();
            if (host.probeMode && readWasBlackout && !InBlackoutPhase)
            {
                readWasBlackout = false;
                if (cfg.readEntry && s.atmDepth > 0 && !s.landed) readCalls.Add(ReadWords.Ev("entry_back"));
            }
            if (!host.probeMode)
            {
                bool dark = InBlackoutPhase;
                if (dark && !readWasBlackout && cfg.readEntry && way == ReadWay.Alone) readCalls.Add(ReadWords.Ev("entry_alone"));
                readWasBlackout = dark;
            }

            // who screams reads nothing, and an urgent call would cut the scream off
            if (screams.Holding)
            {
                readCalls.Clear();
                readAfter.Clear(); readAfterAt.Clear();
                readUrgent = readTalk = null;
            }
            // FlightTalkTick already talks about the empty tanks
            if (fuelOut.Active || fuelShort.Active) readCalls.RemoveAll(c => c.Event == "land_fuel_out" || c.Event == "land_fuel_ten" || c.Event == "burn_short");
            // nobody reads numbers or asks for the engine when nothing can stop the ship
            if ((fuelOut.Active || fuelShort.Active) && !s.landed)
            {
                readCalls.RemoveAll(c => c.Event == null || c.Event.StartsWith("land_", StringComparison.Ordinal));
                readAfter.Clear(); readAfterAt.Clear();
                readUrgent = null;
            }
            if (lateBurn.CutCount)
            {
                Log.Info("Readout: the engine came early, the count stops");
                if (!AlarmOnAir) PreemptChatter(false);
                readGeneration++;
                readRendering = 0;
            }
            if (landing.Doomed && !wasDoomed)
            {
                Log.Info("Readout: nothing can stop the ship, no more numbers");
                readGeneration++;
                readRendering = 0;
                readAfter.Clear(); readAfterAt.Clear();
                if (readTalk != null && (readTalk.Event == null || readTalk.Event.StartsWith("land_", StringComparison.Ordinal))) readTalk = null;
            }
            wasDoomed = landing.Doomed;
            readCounting = burnRead.Counting;
            for (int i = 0; i < readCalls.Count; i++) Take(readCalls[i], way);
            if (ReadoutHold) holdoff = Math.Max(holdoff, 0.5f);

            // the joke, only in a quiet part of the descent
            if (programAlarm && landing.Active && landing.Height < 1000 && readUrgent == null && readTalk == null && readRendering == 0 && TakeoffAirFree)
            {
                programAlarm = false;
                if (landing.Height > 300 && way != ReadWay.Alone && SayEvent("land_1202", way)) host.PlayReadSfx("sfx/program_alarm");
            }

            if (readUrgent != null)
            {
                ReadCall c = readUrgent;
                readUrgent = null;
                if (clock - readUrgentAt < ReadUrgentAge) Urgent(c, way);
            }
            AfterNumbers(way);
            DockedTick(way);
            if (readTalk != null)
            {
                float wait = readTalk.Event != null && (readTalk.Event.EndsWith("_open", StringComparison.Ordinal) || readTalk.Event == "land_again" || readTalk.Event.StartsWith("eva_", StringComparison.Ordinal)
                                                        || readTalk.Event.StartsWith("orbit_", StringComparison.Ordinal) || readTalk.Event == "burn_done") ? 12f : readTalk.Clock ? 2.5f : ReadTalkAge;
                bool late = readTalk.Cancelled || ((readTalk.Event == "land_open" || readTalk.Event == "land_again") && !landing.Active)
                            || (readTalk.Event == "land_late_open" && (!lateBurn.Waiting || lateBurn.Called || lateBurn.Left < LateTalkRoom));
                if (late || clock - readTalkAt > wait) { Log.Info("Readout: " + (readTalk.Event ?? readTalk.English) + " dropped, no free air"); readTalk = null; }
                else if (!hold && !lateBurn.Still && clock >= readTalkAt && TakeoffAirFree && !RadioAudible && readRendering == 0)
                {
                    ReadCall c = readTalk;
                    readTalk = null;
                    if (c.Event == null) SayFixed(c, way); else if (c.Event == "land_done" || c.Event == "land_slope_done" || c.Event == "land_late_done") SayLandingDone(way, c.Event); else SayEvent(c.Event, way);
                }
            }
            // Mission Control answers the first number and the one at ten
            if (dockAnswer > 0 && clock - readNumberAt > 0.4f)
            {
                if (DockRead && TakeoffAirFree) QueueMc("dock_callout", true, dockAnswer);
                if (TakeoffAirFree || clock - readNumberAt > 3f) dockAnswer = -1f;
            }
            if (readMcOpen && clock - readMcAt > ReadMcPause && TakeoffAirFree) CloseReadMc();
        }
        bool readWasEva, readSilentSaid, readCounting, wasDoomed;
        ReadWay readWayLast;

        void Take(ReadCall c, ReadWay way)
        {
            if (c.Event == "land_open" || c.Event == "land_again")
            {
                programAlarm = rng.NextDouble() < AlarmChance;
                rtNumbersAt = -100f;   // the ground ahead as it is now
            }
            Log.Info("Readout: " + (c.Event ?? c.English) + " (" + way + ")");
            if (c.Event == "land_fuel_out") fuelOut.Known();
            if (c.Rank == ReadRank.After) { readAfter.Add(c); readAfterAt.Add(clock); return; }
            if (c.Rank == ReadRank.Urgent) { readUrgent = c; readUrgentAt = clock; return; }
            if (c.Rank == ReadRank.Number) { SayFixed(c, way); if (dockRead.AnswerAt > 0 && way == ReadWay.Pair && ReadSignal) dockAnswer = (float)dockRead.AnswerAt; return; }
            // a docking hint is only worth something now, the rest waits
            if (readTalk != null && c.Event != null && c.Event.StartsWith("dock_", StringComparison.Ordinal) && !c.Event.EndsWith("_open", StringComparison.Ordinal)) return;
            readTalk = c;
            readTalkAt = clock;
        }
        float dockAnswer = -1f;

        /// <summary>The legs and the slope never cut into a number. They come when it is over, and after a few seconds also in
        /// place of the next number, so they are not lost.</summary>
        void AfterNumbers(ReadWay way)
        {
            for (int i = readAfter.Count - 1; i >= 0; i--)
            {
                ReadCall c = readAfter[i];
                string why = !landing.Active || host.sample.landed ? "the landing is over" : c.Event == "land_legs" && !readLegsIn ? "the legs are out"
                             : clock - readAfterAt[i] > ReadAfterAge ? "no free air" : null;
                if (why == null) continue;
                Log.Info("Readout: " + c.Event + " dropped, " + why);
                readAfter.RemoveAt(i);
                readAfterAt.RemoveAt(i);
            }
            if (readAfter.Count == 0 || readUrgent != null || lateBurn.Still || !TakeoffAirFree || clock - readNumberAt < 0.3f) return;
            if (readRendering > 0 && clock - readAfterAt[0] < ReadAfterPush) return;
            ReadCall say = readAfter[0];
            readAfter.RemoveAt(0);
            readAfterAt.RemoveAt(0);
            SayEvent(say.Event, way);
        }

        // ---------------- who says it ----------------

        static bool HasPartner(PhraseScene x)
        {
            for (int i = 0; i < x.Lines.Count; i++) if (x.Lines[i].DialogueRole == "partner") return true;
            return false;
        }

        /// <summary>Plays a scene of the event in the voice of whoever reads now. False when there is none.</summary>
        bool SayEvent(string ev, ReadWay way, Predicate<PhraseScene> only = null)
        {
            opens = way == ReadWay.Probe ? null : readPilot;
            try { return PlayEvent(ev, way, only); }
            finally { opens = null; }
        }

        bool PlayEvent(string ev, ReadWay way, Predicate<PhraseScene> only)
        {
            bool ok = false;
            PhraseScene sc = null;
            CloseReadMc();
            if (way == ReadWay.Probe) return SayProbe(ev);
            // Mission Control is about to say so in its own exchange, or somebody just did
            if (ev == "orbit_done" && ((way == ReadWay.Control && orbitAt > 0f) || OrbitSaidNow)) return false;
            if (ev == "eva_in" || ev == "rover_seat" || ev.StartsWith("haven_in", StringComparison.Ordinal)) BoardedSpeaks();
            if (host.evaMode)
            {
                if (ev == "eva_out" && only == null)
                {
                    Spacewalk walk = OpeningWalk(ActiveVessel, EvaSeconds());
                    if (walk != Spacewalk.Routine)
                    {
                        string prefix = walk == Spacewalk.ProgramFirst ? "rd_eva_out_program_" : "rd_eva_out_personal_";
                        only = x => x.Id.StartsWith(prefix, StringComparison.Ordinal);
                    }
                }
                if (way == ReadWay.Pair) sc = PickScene(ev, null, x => x.McLines == 0 && HasPartner(x) && (only == null || only(x)));
                else if (way == ReadWay.Control) sc = PickScene(ev, null, x => x.McLines > 0 && (only == null || only(x)));
                string solo = ev + "_alone";
                if (sc == null && way == ReadWay.Alone && ev.StartsWith("stranded", StringComparison.Ordinal)) sc = PickScene(solo, null, x => x.Lines.Count == 1);
                if (sc == null) sc = PickScene(ev, null, x => x.McLines == 0 && x.Lines.Count == 1 && !HasPartner(x) && (only == null || only(x)));
                if (sc == null) { Log.Info("Readout: no line for " + ev + " (" + way + ")"); return false; }
                if (ev == "eva_far" && way != ReadWay.Pair) { double near; CoreBeep(ShipNear(ActiveVessel, out near), "scared"); }
                if (HasPartner(sc))
                {
                    List<PhraseEntry> l = PlayLines(sc);
                    ok = l.Count > 0 && QueueRadioChat(readPilot, readReader, l);
                }
                else ok = EnqueueRadioScene(sc, readPilot, 0f);
            }
            else
            {
                bool cabin = way == ReadWay.Pair || way == ReadWay.Alone;
                // the program alarm also goes over the radio sometimes
                bool radioToo = ev == "land_1202" && ReadSignal;
                if (way == ReadWay.Pair) sc = PickScene(ev, null, x => (x.IsIntercom || radioToo) && (only == null || only(x)));
                if (way == ReadWay.Alone)
                {
                    string own = ev + "_alone";
                    if (Array.IndexOf(PhraseTable.Events, own) >= 0) sc = PickScene(own, null, x => x.IsIntercom);
                    if (sc == null) sc = PickScene(ev, null, x => x.IsIntercom && x.Lines.Count == 1 && (only == null || only(x)));
                }
                if (sc == null && (way == ReadWay.Control || (cabin && ReadSignal)))
                    sc = PickScene(ev, null, x => !x.IsIntercom && (only == null || only(x)));
                if (sc == null) { Log.Info("Readout: no line for " + ev + " (" + way + ")"); return false; }
                if (sc.IsIntercom)
                {
                    List<PhraseEntry> l = PlayLines(sc);
                    KerbalVoice lead = readPilot, partner = readReader;
                    // Keep the flight crew for the next call. For this exchange only, let a
                    // specialist open the conversation and keep the two voices distinct.
                    string job = Persona.JobFor(ev);
                    bool own = sc.Persona == "badass";   // written for the badass who flies
                    if (way == ReadWay.Pair && l.Count > 0 && !own && (job == "engineer" || job == "scientist")
                        && rng.NextDouble() < Persona.JobShare)
                    {
                        KerbalVoice specialist = KerbalVoice.PickWithTrait(host.roster.voices, job, null, rng, CanChat);
                        if (specialist != null)
                        {
                            KerbalVoice other = specialist == readPilot ? readReader : readPilot;
                            bool starts = l[0].DialogueRole != "partner";
                            lead = starts ? specialist : other;
                            partner = starts ? other : specialist;
                        }
                    }
                    if (way == ReadWay.Pair && l.Count > 1 && !own && lead != null && partner != null && lead.BadassEffective != partner.BadassEffective)
                    {
                        bool leadAfraid = l.Exists(x => x.DialogueRole != "partner" && Afraid(x)), partnerAfraid = l.Exists(x => x.DialogueRole == "partner" && Afraid(x));
                        if (leadAfraid != partnerAfraid && (leadAfraid ? lead : partner).BadassEffective) { KerbalVoice first = partner; partner = lead; lead = first; }
                    }
                    if (l.Count == 1)
                    {
                        // the one who flies says what the hands did, the other one reads
                        bool pilot = way == ReadWay.Alone || l[0].DialogueRole != "partner";
                        KerbalVoice k = pilot ? lead : partner;
                        // the other one is scared instead
                        KerbalVoice other = pilot ? partner : lead;
                        if (way == ReadWay.Pair && k != null && k.BadassEffective && !own && Afraid(l[0]) && other != null && !other.BadassEffective) k = other;
                        if (k != null && way == ReadWay.Pair && CrewOnAir) ok = QueueOpenMic(k, null, l);
                        else if (k != null) { QueueIntercomLine(k, l[0], 0f); ok = true; }
                    }
                    else if (way == ReadWay.Pair && l.Count > 1) ok = CrewOnAir ? QueueOpenMic(lead, partner, l) : QueueChatTurns(lead, partner, l, l.Count, null, true);
                }
                else ok = EnqueueRadioScene(sc, sc.CrewLines > 0 ? readPilot : null, 0f);
            }
            if (ok && ev == "orbit_done") { orbitAt = -1f; orbitTalk = clock; }
            if (ok && ev == "eva_in" && way != ReadWay.Pair) CoreBeep(ActiveVessel, "happy");
            Log.Info("Readout: " + ev + " " + (ok ? sc.Id + " queued" : "not queued") + " (" + way + ")");
            return ok;
        }

        /// <summary>A kerbal who came back in says so, not the one who flies.</summary>
        void BoardedSpeaks()
        {
            KerbalVoice k = host.roster.voices.Find(x => x != null && x.name == boarded);
            if (k == null || !CanChat(k) || ReferenceEquals(k, readPilot)) return;
            if (ReferenceEquals(k, readReader) || readReader == null) readReader = readPilot;
            readPilot = k;
        }
        string boarded;

        /// <summary>A ship that has nobody but its probe core aboard can not read. It beeps along.</summary>
        void CoreBeep(Vessel ship, string mood)
        {
            if (ship == null || !ReadSignal || host.beep[1].Busy || !host.settings.beepsEnabled || ship.RealCrewCount() > (host.evaMode ? 0 : 1)) return;
            foreach (ModuleCommand m in ship.FindPartModulesImplementing<ModuleCommand>())
            {
                if (m == null || m.minimumCrew > 0) continue;
                string key = ProbeCores.KeyFor(m.part.partInfo.name);
                AudioClip clip = ClipLibrary.Next(ProbeCores.Folder(key, mood), rng);
                if (clip != null) host.beep[1].Play(clip, 1f, 1f, false, 0f);
                return;
            }
        }

        bool ProbeFar { get { return host.LightDelay > ReadMaxDelay; } }

        bool SayProbe(string ev)
        {
            string name = "probe_" + ev;
            if (ProbeFar)
            {
                // the words would come too late, so there is one before it starts and after that only beeps
                if (ev == "land_open" || ev == "land_again" || ev == "burn_open") name = "probe_" + ev.Substring(0, 4) + "_far";
                else if (!ev.StartsWith("rover_", StringComparison.Ordinal) && !ev.StartsWith("spin_", StringComparison.Ordinal) && ev != "blade_lost" && ev != "land_done" && ev != "land_slope_done" && ev != "land_late_done" && ev != "land_tipped" && ev != "fuel_out" && ev != "fuel_out_last" && !ev.StartsWith("stranded", StringComparison.Ordinal) && ev != "land_party" && ev != "land_home" && ev != "land_leave" && ev != "land_body" && ev != "tanks_move" && !ev.StartsWith("refuel", StringComparison.Ordinal) && ev != "entry_back" && ev != "burn_done") { ProbeMood(ProbeRules.FallbackMood("probe_" + ev)); return true; }
            }
            if (Array.IndexOf(PhraseTable.Events, name) < 0) { ProbeMood(ProbeRules.FallbackMood(name)); return true; }
            PhraseScene sc = PickProbe(name, x => ProbeRules.SceneFits(ProbeRules.ShapeOf(x), false, true));
            bool ok = sc != null && EnqueueProbeScene(sc, 0f);
            Log.Info("Readout: " + name + " " + (ok ? sc.Id + " queued" : "not queued"));
            return ok;
        }

        void ProbeMood(string mood, int number = 0)
        {
            if (mood == null || count >= Capacity || host.beep[1].Busy) return;
            Utterance u = Enqueue(UttKind.ProbeBeep, mood, 0f, 0f, null);
            if (u != null && number > 0) u.text = ProbeRules.NumberSubtitle(number);
        }

        const double ProbeBeepRoom = 4.5;   // s until the next step. With less the probe beeps only where it has a mood for it

        /// <summary>The mood of the beep with a number, null for none.</summary>
        static string NumberMood(ReadCall c, bool always)
        {
            return c.Mood ?? (c.Number > 0 && (always || c.Room > ProbeBeepRoom) ? "curious" : null);
        }

        /// <summary>Right now, also through other talk. A second later it means nothing.</summary>
        void Urgent(ReadCall c, ReadWay way)
        {
            if (AlarmOnAir) { Log.Info("Readout: " + (c.Event ?? c.English) + " dropped, a mayday is on the air"); return; }
            PreemptChatter(false);   // an intercom line that plays still ends first
            readGeneration++;   // a number on its way is old news
            readRendering = 0;
            if (c.Fuel && way != ReadWay.Probe) host.PlayReadSfx("sfx/fuel_light");
            if (c.Event == "land_contact") host.PlayReadSfx("sfx/contact_light");
            if (c.Event != null) SayEvent(c.Event, way); else SayFixed(c, way);
        }

        // ---------------- numbers ----------------

        /// <summary>A fixed text: made now, played when it is ready and still true. A late number is never said.</summary>
        void SayFixed(ReadCall c, ReadWay way)
        {
            if (way == ReadWay.Probe)
            {
                if (ProbeFar) { ProbeMood(NumberMood(c, true), c.Number); return; }
            }
            if (!c.Count) { RequestFixed(c, way, null); return; }
            RequestFixed(c, way, lateBurn.CountFailed);
        }

        /// <summary>unsaid: called when it will not be said.</summary>
        void RequestFixed(ReadCall c, ReadWay way, Action unsaid)
        {
            if (c.Cancelled) return;
            if (c.EarlyCut > 0)
            {
                string choice = Mem.TakeValue("early_cut", new[] { "0", "1", "2" }, rng);
                ReadCall words = ReadWords.EarlyCut(c.EarlyCut, int.Parse(choice));
                c.English = words.English;
                c.Spanish = words.Spanish;
            }
            bool mc = way == ReadWay.Control || way == ReadWay.Probe;
            KerbalVoice k = mc ? null : way == ReadWay.Pair ? readReader : readPilot;
            if (way != ReadWay.Probe && !host.evaMode && (host.IntercomOn || SoloOnAir || CrewOnAir))
            {
                KerbalVoice engineer = NumberEngineer();
                if (engineer != null) { mc = false; k = engineer; }
            }
            if (!mc && k == null) { if (unsaid != null) unsaid(); return; }
            string kind = RuntimeDelivery.KindFor(mc ? "mc" : KindFor(k), "calm", "callout", "readout");
            if (kind == null || RuntimeVoice.Missing(kind) != null) { if (unsaid != null) unsaid(); if (way == ReadWay.Probe) ProbeMood(NumberMood(c, true), c.Number); return; }
            string[] es = c.Spaced ? Sentences(c.Spanish) : new[] { c.Spanish }, en = c.Spaced ? Sentences(c.English) : new[] { c.English };
            if (es.Length != en.Length) return;
            float asked = clock, age = c.Rank == ReadRank.Urgent ? ReadUrgentAge : c.Rank == ReadRank.Talk ? 3f : ReadNumberAge;
            int generation = readGeneration, left = es.Length;
            var clips = new AudioClip[es.Length];
            readRendering++;
            for (int i = 0; i < es.Length; i++)
            {
                int at = i;
                Voice.Request(kind, es[i], en[i], r =>
                {
                    clips[at] = r.clip;
                    if (--left > 0) return;
                    bool old = generation != readGeneration;
                    if (!old) readRendering = Math.Max(0, readRendering - 1);
                    bool all = Array.TrueForAll(clips, x => x != null);
                    if (c.LandingHeight && !old && all && (!TakeoffAirFree || clock - asked > age)) landing.MissedHeight();
                    if (c.Cancelled || old || !all || clock - asked > age || !host.CanStartAudio || !TakeoffAirFree || (k != null && !CanChat(k)))
                    {
                        foreach (AudioClip x in clips) if (x != null) UnityEngine.Object.Destroy(x);
                        if (unsaid != null) unsaid();
                        if (!old) Log.Info("Readout: \"" + c.English + "\" not said, " + (!all ? "no clip" : clock - asked > age ? "too late" : "the air is busy"));
                        return;
                    }
                    AudioClip clip = clips.Length == 1 ? clips[0] : Spaced(clips, k != null ? k.Pitch : 1f, c.Lead);
                    if (clip == null) return;
                    int start = count;
                    PlayFixed(c, clip, k, (way == ReadWay.Pair || way == ReadWay.Control) && CrewOnAir, RuntimeDelivery.BaseKind(kind) == "tower");
                    if (c.Cutoff || c.EarlyCut > 0)
                    {
                        for (int q = start; q < count; q++)
                        {
                            Utterance u = queue[(head + q) % Capacity];
                            if (u.entry != null && u.entry.Event == "readout") u.contextValid = () => !c.Cancelled;
                        }
                    }
                    if (c.Cutoff) { activeCutoff = c; cutoffClip = clip; }
                    if (clips.Length < 2) return;
                    countSteps = new CountSteps(host.settings.spanishSubtitles ? es : en, k != null ? k.Pitch : 1f, c.Lead);
                    countClip = clip;
                    countChannel = null;
                });
            }
        }

        ReadCall activeCutoff;
        AudioClip cutoffClip;

        // Only fade the matching count, even when subtitles are disabled or another call took over.
        void StopCancelledCutoff()
        {
            if (activeCutoff == null || !activeCutoff.Cancelled) return;
            if (cutoffClip != null)
            {
                FadeCutoff(host.control);
                foreach (VoiceChannel ch in host.crew) FadeCutoff(ch);
                if (countClip == cutoffClip) { countSteps = null; countChannel = null; countClip = null; }
            }
            activeCutoff = null;
            cutoffClip = null;
        }

        void FadeCutoff(VoiceChannel ch)
        {
            if (ch != null && ch.src != null && ch.src.clip == cutoffClip && ch.Busy) ch.FadeOutOnce(0.05f);
        }

        CountSteps countSteps;          // the count that waits or plays, for its subtitles
        AudioClip countClip;
        string countWho;
        VoiceChannel countChannel;      // null: it doesn't play yet

        /// <summary>The line that starts is the count: its subtitles come one by one.</summary>
        bool CountStarts(string who, VoiceChannel c)
        {
            if (countSteps == null || c == null || c.src == null || c.src.clip != countClip) return false;
            countChannel = c;
            countWho = who;
            CountSubtitleTick();
            return true;
        }

        /// <summary>Follows the sound, so a pause holds the numbers and a count that is cut off shows no more of them.</summary>
        void CountSubtitleTick()
        {
            if (countSteps == null || countChannel == null) return;
            if (!countChannel.Busy || countChannel.src.clip != countClip || countChannel.FadingOut || host.subtitles == null || !host.settings.subtitles)
            {
                countSteps = null;
                countChannel = null;
                return;
            }
            int k = countSteps.Next(countChannel.ClipTime);
            if (k < 0) return;
            bool last = countSteps.Last(k);
            float rest = last ? 0.5f : (float)(countSteps.Starts[k + 1] - countSteps.Starts[k]);
            host.subtitles.ShowCount(countWho, countSteps.Lines[k], rest, last);
        }

        static string[] Sentences(string text)
        {
            string[] a = text.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < a.Length; i++) a[i] = a[i].Trim() + ".";
            return a;
        }

        /// <summary>The clips in one, each a second after the one before, the second one after lead seconds. A higher voice plays faster, so it gets more room.</summary>
        static AudioClip Spaced(AudioClip[] clips, float pitch, double lead)
        {
            try
            {
                int rate = clips[0].frequency;
                var all = new float[(int)(rate * CountSteps.Start(clips.Length - 1, pitch, lead)) + clips[clips.Length - 1].samples];
                for (int i = 0; i < clips.Length; i++)
                {
                    var one = new float[clips[i].samples * clips[i].channels];
                    clips[i].GetData(one, 0);
                    int at = (int)(rate * CountSteps.Start(i, pitch, lead));
                    for (int n = 0; n < one.Length && at + n < all.Length; n++) all[at + n] += one[n];
                }
                AudioClip c = AudioClip.Create("readout_count", all.Length, 1, rate, false);
                c.SetData(all, 0);
                return c;
            }
            catch (Exception e) { Log.Exception("Readout.Spaced", e); return null; }
            finally { foreach (AudioClip x in clips) if (x != null) UnityEngine.Object.Destroy(x); }
        }

        void PlayFixed(ReadCall c, AudioClip clip, KerbalVoice k, bool onAir, bool tower)
        {
            // each sentence has its own clip, but it reads as one
            string es = c.Count ? c.Spanish.Replace(" en. ", " en ") : c.Spanish, en = c.Count ? c.English.Replace(" in. ", " in ") : c.English;
            var e = new PhraseEntry
            {
                ClipKey = "readout_" + (++runtimeAsked), Event = "readout", Severity = "callout", Band = "calm", Role = k == null ? "mc" : "crew",
                Gender = "both", Phase = "any", Cause = "any", Trait = "any", Persona = "any", Topic = "any", Core = "any",
                Spanish = es, English = ReadWords.Digits(en), LonapseText = RuntimeSpeech.Spoken(es), Emotion = "none",
            };
            PhraseClips.SetRuntimeClip(e, clip);
            readNumberAt = clock;
            if (k != null && !host.evaMode && onAir) { QueueOpenMic(k, null, new List<PhraseEntry> { e }); return; }
            if (k != null && !host.evaMode) { QueueIntercomLine(k, e, 0f); return; }
            if (k != null) { EnqueueCrew(null, 0f, 0f, k, e); return; }
            if (tower)
            {
                CloseReadMc();
                e.PreparedTower = true;
                EnqueueMc(null, 0.02f, e);
                return;
            }
            // one open key for all numbers, a tone around every one of them would be most of what you hear
            if (!readMcOpen)
            {
                Enqueue(UttKind.BedStart, null, 0f, 0f, null);
                Enqueue(UttKind.ControlFx, "beeps/quindar_in", 0f, 0f, null);
                readMcOpen = true;
            }
            Utterance u = Enqueue(UttKind.ControlLine, null, 0.02f, 0f, null);
            if (u != null) u.entry = e;
            readMcAt = clock;
            string mood = host.probeMode ? NumberMood(c, false) : null;
            if (mood == null) return;
            Utterance beep = Enqueue(UttKind.ProbeBeep, mood, 0.1f, 0f, null);
            if (beep != null && c.Number > 0) beep.text = ProbeRules.NumberSubtitle(c.Number);
        }

        void CloseReadMc()
        {
            if (!readMcOpen) return;
            readMcOpen = false;
            if (count + 3 > Capacity) { if (host.controlBed != null) host.controlBed.FadeOutOnce(0.25f); return; }
            Enqueue(UttKind.ControlFx, "beeps/quindar_out", 0.03f, 0f, null);
            Enqueue(UttKind.BedStop, null, 0f, 0f, null);
            Enqueue(UttKind.ControlFx, "sfx/squelch", 0.02f, 0f, null);
        }

        // ---------------- the landing ----------------

        double readDrop, readLift, readAccel, readHover, readExhaust;
        double stopAccel, stopHover;          // the best of the engines that are lit and those of the next stage
        bool stopLater;                       // a stage after the next one has an engine too
        bool readLegsIn, readEngineLit;
        bool readEngineCan;                   // an engine has fuel, on or off. The numbers are what it can do
        Vector3 readPush;                     // where the engines push, seen from the ship
        Transform readShield;
        readonly List<ModuleEngines> readEngines = new List<ModuleEngines>();      // ignited
        readonly List<ModuleEngines> readOff = new List<ModuleEngines>();          // off, of the stage that comes next

        /// <summary>Twice a second: how far the lowest part hangs below the point KSP measures from, what the engines can do
        /// and how long the fuel lasts.</summary>
        void ScanForReading(Vessel v)
        {
            Vector3 up = (Vector3)v.upAxis, root = v.vesselTransform.position;
            bool near = host.sample.h < 2500;
            readDrop = 0;
            int legs = 0, legsIn = 0;
            readEngines.Clear();
            readOff.Clear();
            bool oxygen = v.mainBody.atmosphereContainsOxygen;
            readShield = null;
            foreach (Part p in v.parts)
            {
                if (p == null) continue;
                if (near)
                    foreach (Collider c in p.GetComponentsInChildren<Collider>())
                    {
                        if (c == null || !c.enabled || c.isTrigger) continue;
                        Bounds b = c.bounds;
                        // the box lies along the world axes, so at an angle it is a little larger than the part
                        float half = Mathf.Abs(b.extents.x * up.x) + Mathf.Abs(b.extents.y * up.y) + Mathf.Abs(b.extents.z * up.z);
                        half = Mathf.Min(half, Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z)));
                        readDrop = Math.Max(readDrop, Vector3.Dot(up, root - b.center) + half);
                    }
                ModuleWheelBase wheel = p.FindModuleImplementing<ModuleWheelBase>();
                foreach (PartModule m in p.Modules)
                {
                    var e = m as ModuleEngines;
                    if (e != null && e.EngineIgnited) readEngines.Add(e);
                    else if (e != null && !FlightSampler.Solid(e) && (oxygen || !FlightSampler.BreathesAir(e)) && !FlightSampler.RanDry(p, e)) readOff.Add(e);
                    var d = m as ModuleWheels.ModuleWheelDeployment;
                    if (d != null && wheel != null && wheel.wheelType == WheelType.LEG && d.fsm != null && d.fsm.Started)
                    {
                        legs++;
                        if (d.fsm.CurrentState == d.st_retracted) legsIn++;
                    }
                    if (m is ModuleAblator) readShield = p.transform;
                }
            }
            readLegsIn = legs > 0 && legsIn == legs;
            readEngineLit = readEngineCan = Engines(v, readEngines);
            stopAccel = readAccel;
            stopHover = readHover;
            stopLater = false;
            if (readOff.Count == 0) return;
            int next = int.MinValue;
            foreach (ModuleEngines e in readOff) next = Math.Max(next, e.part.inverseStage);
            stopLater = readOff.RemoveAll(e => e.part.inverseStage != next) > 0;
            double lift = readLift, accel = readAccel, hover = readHover, exhaust = readExhaust;
            Vector3 push = readPush;
            bool can = Engines(v, readOff);
            if (can)
            {
                // not the sum, they can share their tanks
                stopHover = readEngineLit ? Math.Max(stopHover, readHover) : readHover;
                stopAccel = Math.Max(stopAccel, readAccel);
            }
            // nothing is lit. What counts then is the engine the next staging or the next click lights
            if (!readEngineLit) { readEngineCan = can; return; }
            readLift = lift; readAccel = accel; readHover = hover; readExhaust = exhaust; readPush = push;
        }

        /// <summary>What these engines can do together. False when none of them can push.</summary>
        bool Engines(Vessel v, List<ModuleEngines> engines)
        {
            bool can = false;
            Vector3 dir = Vector3.zero;
            double thrust = 0, upward = 0, flow = 0, fuel = 0, mass = v.totalMass;
            float atm = (float)(v.staticPressurekPa * 0.00986923);
            foreach (ModuleEngines e in engines)
            {
                if (e == null || e.part == null || e.flameout && e.finalThrust <= 0f || e.atmosphereCurve == null) continue;
                double isp = e.atmosphereCurve.Evaluate(atm), vac = e.atmosphereCurve.Evaluate(0f);
                if (!(isp > 1) || !(vac > 1)) continue;
                double t = e.maxThrust * e.thrustPercentage / 100.0 * isp / vac;
                if (!(t > 0)) continue;
                can = true;
                thrust += t;
                if (e.thrustTransforms != null && e.thrustTransforms.Count > 0)
                {
                    double push = 0;
                    foreach (Transform n in e.thrustTransforms) if (n != null) { push -= Vector3.Dot(n.forward, (Vector3)v.upAxis); dir -= n.forward * (float)(t / e.thrustTransforms.Count); }
                    upward += t * push / e.thrustTransforms.Count;
                }
                flow += t / isp;
                // what one engine can reach. Engines mostly drink from the same tanks, so the best one counts and not the sum
                double per = double.PositiveInfinity, density = 0;
                foreach (Propellant pr in e.propellants)
                {
                    if (pr == null || pr.ignoreForIsp || !(pr.ratio > 0) || pr.name == "IntakeAir") continue;
                    double amount, max;
                    e.part.GetConnectedResourceTotals(pr.id, pr.GetFlowMode(), out amount, out max, true);
                    per = Math.Min(per, amount / pr.ratio);
                    density += pr.ratio * pr.resourceDef.density;
                }
                if (!double.IsInfinity(per)) fuel = Math.Max(fuel, per * density);
            }
            readAccel = mass > 0 ? thrust / mass : 0;
            readLift = mass > 0 ? upward / mass : 0;
            readExhaust = flow > 0 ? thrust / flow * 9.80665 : 0;
            double g = v.mainBody.gravParameter / ((v.mainBody.Radius + v.altitude) * (v.mainBody.Radius + v.altitude));
            readHover = readExhaust > 0 && mass > fuel ? readExhaust / g * Math.Log(mass / Math.Max(0.001, mass - fuel)) : double.NaN;
            readPush = v.vesselTransform.InverseTransformDirection(dir);
            return can;
        }

        double ThrustNow(Vessel v)
        {
            double f = 0;
            foreach (ModuleEngines e in readEngines) if (e != null) f += e.finalThrust;
            return v.totalMass > 0 ? f / v.totalMass : 0;
        }

        void ReadLanding(Vessel v, FlightSample s, float dt)
        {
            Vector3 up = (Vector3)v.upAxis, vel = (Vector3)v.srf_velocity;
            Transform t = v.ReferenceTransform;
            // an engine that is off counts too, but not for a capsule that still has its parachute
            bool fueled = readEngineCan && !(readHover < 0.2 && !landing.Active) && (readEngineLit || !(s.chuteStowed && s.atmDepth > 0));
            landingReady = LandingReader.Reads(s.plane, !(s.atmDepth > 0)) && !s.rover && !s.mainOpen && (fueled || landing.Active) && v.vesselType != VesselType.Debris;
            var i = new LandingInput
            {
                ready = landingReady, onGround = s.landed, height = Math.Max(0, FlightSampler.Height(v) - readDrop), vs = s.vs,
                legsIn = readLegsIn,
                engineOn = s.thrust, throttleZero = v.ctrlState.mainThrottle <= 0.01f, maxAccel = readAccel,
                gravity = v.mainBody.gravParameter / ((v.mainBody.Radius + v.altitude) * (v.mainBody.Radius + v.altitude)),
                hover = readHover, feet = host.settings.heightsInFeet, again = readBefore.Contains(ShipAndBody(v)),
                slope = SlopeAhead(v, s.vs), chute = s.chuteStowed && s.atmDepth > 0, air = s.atmDepth > 0, lean = t != null ? Vector3.Angle(t.up, up) : 0,
            };
            // once per descent, so the log tells why a landing was not read
            if (s.landed || i.height > LandingReader.StartHeight || landingReady) readSilentSaid = false;
            else if (!readSilentSaid && s.vs < -2)
            {
                readSilentSaid = true;
                Log.Info("Readout: this landing is not read, " + (s.plane && s.atmDepth > 0 ? "flies as a plane" : s.rover ? "a rover" : s.mainOpen ? "under a parachute"
                         : !readEngineCan ? "no engine with fuel" : !readEngineLit ? "it has a parachute" : "no fuel"));
            }
            if (t != null && Math.Abs(Vector3.Dot(t.up, up)) > 0.5f)
            {
                // forward is where the ship leans with W, right with D
                i.forward = Vector3.Dot(vel, Vector3.ProjectOnPlane(t.forward, up).normalized);
                i.right = Vector3.Dot(vel, Vector3.ProjectOnPlane(t.right, up).normalized);
            }
            else if (t != null)
            {
                // it lies flat, so forward is where the nose points
                i.forward = Vector3.Dot(vel, Vector3.ProjectOnPlane(t.up, up).normalized);
                i.right = Vector3.Dot(vel, Vector3.ProjectOnPlane(t.right, up).normalized);
                LandingReader.Flat(readLift, i.gravity, ref i.maxAccel, ref i.hover);
            }
            landing.Update(i, dt, readCalls);
            var late = new LateInput
            {
                ready = readEngineCan && !(s.plane && s.atmDepth > 0) && !s.rover && !s.mainOpen && !(s.chuteStowed && s.atmDepth > 0)
                        && v.vesselType != VesselType.Debris && !(v.mainBody.ocean && v.terrainAltitude < 0) && !OrbitHolds(v),
                onGround = s.landed, engineOn = ThrustNow(v) > 0.05, throttleZero = !readEngineLit || i.throttleZero,
                height = i.height, vs = s.vs, speed = v.srfSpeed, maxAccel = readAccel, gravity = i.gravity,
                radius = v.mainBody.Radius + v.altitude, exhaust = readExhaust,
                off = vel.sqrMagnitude > 1f ? Vector3.Angle(v.vesselTransform.TransformDirection(readPush), -vel) : 180,
                alt = v.altitude - readDrop,
            };
            late.path = PathAhead(v, late, dt);
            bool held = lateBurn.HoldNumbers;
            lateBurn.Update(late, dt, readCalls);
            if (held && !lateBurn.HoldNumbers && late.engineOn) landing.MissedHeight();
            bool free = !lateBurn.HoldNumbers && !screams.Long && !fuelOut.Active && !fuelShort.Active
                && TakeoffAirFree && !RadioAudible && readRendering == 0 && readUrgent == null;
            if (readCalls.Exists(c => c.LandingHeight) && (!free || readCalls.Exists(c => c.Rank == ReadRank.Urgent)))
            {
                readCalls.RemoveAll(c => c.LandingHeight);
                landing.MissedHeight();
            }
            landing.ResumeHeight(i, free, readCalls);
            if (lateBurn.Called) lateCalled = true;
            else if (!s.landed && !lateBurn.Open) lateCalled = false;
            if (readCalls.Exists(c => c.Event == "land_contact")) readBefore.Add(ShipAndBody(v));
        }
        readonly HashSet<string> readBefore = new HashSet<string>();   // ship and body

        /// <summary>From EnqueueTouchdown: the landing was read, its exchange comes after "engine stop".</summary>
        bool LandingReadTakes { get { return readLive && landing.Busy && WayNow() != ReadWay.None; } }

        static bool SaysContact(PhraseScene x)
        {
            string e = x.Lines.Count > 0 ? x.Lines[0].English : null;
            return e != null && (e.StartsWith("Contact", StringComparison.Ordinal) || e.StartsWith("Touchdown confirmed", StringComparison.Ordinal));
        }

        void SayLandingDone(ReadWay way, string ev)
        {
            rtNumbersAt = -100f;
            if (way == ReadWay.Probe)
            {
                if (host.ProbeFirstLanding() && EnqueueProbeMilestone(ProbeMilestones.Landing, 0f)) return;
                if (!SayProbe(ev)) EnqueueProbeReaction(ProbeRules.Touchdown, 0f, false);
                return;
            }
            if (ev != "land_done") { SayEvent(ev, way); return; }
            if (way == ReadWay.Alone)
            {
                // the microphone is open, also when nobody answers
                PhraseScene own = PickScene("land_done", null, x => !x.IsIntercom && x.Lines.Count == 1 && x.McLines == 0)
                                  ?? PickScene("touchdown", null, x => !SaysContact(x) && x.Lines.Count == 1 && x.McLines == 0);
                List<PhraseEntry> l = own != null ? PlayLines(own) : null;
                if (l == null || l.Count == 0 || readPilot == null) { Log.Info("Readout: landed, no line for a kerbal alone"); return; }
                QueueIntercomLine(readPilot, l[0], 0.2f);
                Log.Info("Readout: landed, " + own.Id);
                return;
            }
            if (!LaunchAirFree) { Log.Info("Readout: landed, nobody to tell"); return; }
            CloseReadMc();
            PhraseScene sc = rng.NextDouble() < 0.65 ? PickScene("land_done", null, null) : PickScene("touchdown", null, x => !SaysContact(x));
            if (sc == null) sc = PickScene("land_done", null, null);
            EnqueueRadioScene(sc, readPilot, 0.2f);
            Log.Info("Readout: landed, " + (sc != null ? sc.Id : "no line"));
        }

        /// <summary>A ship under a parachute gets one line. With two aboard the crew reads it, not Mission Control.</summary>
        bool ChuteReadout(double height, double sink)
        {
            if (!host.settings.readLanding || host.evaMode || WayNow() != ReadWay.Pair) return false;
            double unit = host.settings.heightsInFeet ? LandingReader.Foot : 1;
            int h = (int)(Math.Round(height * unit / 50) * 50);
            SayFixed(ReadWords.HeightCall(h, host.settings.heightsInFeet, sink * unit), ReadWay.Pair);
            return true;
        }

        // ---------------- docking ----------------

        /// <summary>From EnqueueDocked. True when the readout says it all, so the old exchange is not needed.</summary>
        bool DockCaptured(bool hard, float speed)
        {
            dockRead.Reset();
            dockAnswer = -1f;
            if (readTalk != null && readTalk.Event != null && readTalk.Event.StartsWith("dock_", StringComparison.Ordinal)) readTalk = null;
            dockStep = 0;
            if (AftermathOn || Somber || hard || !host.settings.readDocking || WayNow() == ReadWay.None) return false;
            dockedAt = clock;
            dockStep = 1;
            dockSayAt = clock + 0.4f;   // after the switch to the joined ship, that would drop it
            dockSoft = speed < Tu.dockHardSpeed * 0.7f;
            return true;
        }
        int dockStep;        // 1 the capture, 2 the talk after it
        float dockSayAt, dockedAt = -100f;
        bool dockSoft;       // flown well, so they say so
        const float DockTalkMaxWait = 15f;
        const double DockGoodChance = 0.7;   // else the exchange of the other tables, those know the ship

        /// <summary>The clamps have it: that word first, and then what they think of the docking.</summary>
        void DockedTick(ReadWay way)
        {
            if (dockStep == 0 || clock < dockSayAt) return;
            if (AlarmOnAir) { dockStep = 0; return; }   // something broke off, nobody cheers
            if (dockStep == 1)
            {
                PreemptChatter(false);
                SayEvent("dock_capture", way);
                dockStep = 2;
                dockSayAt = clock + 1.5f;
                return;
            }
            if (clock - dockSayAt > DockTalkMaxWait) { dockStep = 0; Log.Info("Readout: docked, no free air for the talk after it"); return; }
            if (!TakeoffAirFree || RadioAudible || readRendering > 0) return;
            dockStep = 0;
            if (!dockSoft || rng.NextDouble() >= DockGoodChance || !SayEvent("dock_good", way)) DockedTalk(false);
        }

        // ---------------- burns ----------------

        void ReadBurn(Vessel v, FlightSample s, float dt)
        {
            BurnInput i;
            if (!BurnNow(v, s, out i)) { burnRead.Reset(); return; }
            burnRead.Update(i, dt, readCalls);
            // with one kerbal or a probe the burn warning of Mission Control opens it already
            ReadWay way = WayNow();
            if (way != ReadWay.Pair && !(way == ReadWay.Probe && ProbeFar)) readCalls.RemoveAll(c => c.Event == "burn_open");
        }

        bool burnNear;         // a maneuver burn is close or on
        /// <summary>The player ran an experiment: its talk also plays close to a burn and in it.</summary>
        bool ScienceInBurn { get { return sciPhase != SciPhase.None && (burnNear || burnRead.Hold) && !landing.Busy && !dockRead.Hold && !entryRead.Hold; } }
        float burnNearAt = -1f;

        /// <summary>Also when nobody reads the numbers and in a time warp: the crew makes no jokes then.</summary>
        void NearBurnTick(Vessel v, FlightSample s)
        {
            if (clock - burnNearAt < 0.25f && clock >= burnNearAt) return;
            burnNearAt = clock;
            BurnInput i = new BurnInput();
            bool near = false;
            try { near = v != null && s.valid && !s.eva && BurnNow(v, s, out i) && BurnReader.Near(i, TimeWarp.CurrentRate); }
            catch (Exception e) { Log.Exception("NearBurnTick", e); }
            if (near != burnNear) Log.Info(near ? "A maneuver burn in " + i.ignitionIn.ToString("0") + " s, no small talk" : "No maneuver burn anymore, small talk may go on");
            burnNear = near;
            // a short tap to turn or to dock is no maneuver
            bool burns = i.ready && !i.lowBusy && i.thrusting && s.valid && s.alt > s.atmDepth;
            if (v != null && v.id != burnShip) { burnShip = v.id; burnSeen = 0f; burnAt = -1f; }
            burnSeen = burns ? burnSeen + 0.25f : 0f;
            if (burnSeen >= 3f) burnAt = clock;
        }
        float burnSeen, burnAt = -1f;
        Guid burnShip;
        const float BurnIsNews = 300f;   // s

        /// <summary>This ship finished a burn a moment ago. Only then they talk about a maneuver they just made.</summary>
        bool AfterBurn { get { return burnAt >= 0f && !burnNear && burnSeen <= 0f && clock - burnAt < BurnIsNews && ActiveVessel != null && ActiveVessel.id == burnShip; } }

        bool BurnNow(Vessel v, FlightSample s, out BurnInput i)
        {
            i = new BurnInput();
            Orbit o = v.orbit;
            if (o == null || v.mainBody == null) return false;
            CelestialBody b = v.mainBody;
            double accel = ThrustNow(v);
            i = new BurnInput
            {
                ready = !s.landed && !v.LandedOrSplashed, lowBusy = landing.Busy || entryRead.Active || (s.plane && s.atmDepth > 0 && s.alt < s.atmDepth * 0.5),
                thrusting = accel > 0.005, flameout = s.planeEngineOut || s.engineOut || (!readEngineLit && accel <= 0.005 && readEngines.Count > 0), accel = accel,
                ignitionIn = double.PositiveInfinity, nodeIn = double.PositiveInfinity, burnTime = double.NaN, rising = s.vs > 1,
                apKm = o.ApA > 0 ? o.ApA / 1000 : 1e9, peKm = o.PeA / 1000, toAp = o.timeToAp,
                safeKm = (b.atmosphere ? b.atmosphereDepth : Math.Max(1000, b.minOrbitalDistance - b.Radius)) / 1000,
            };
            var nodes = v.patchedConicSolver != null ? v.patchedConicSolver.maneuverNodes : null;
            if (nodes == null || nodes.Count == 0) return true;
            int at = 0;
            // the burn that is on keeps its node
            if (burnRead.Running) at = Math.Max(0, nodes.FindIndex(n => n != null && Math.Abs(n.UT - readNodeUt) < 1));
            for (; at < nodes.Count; at++)
            {
                ManeuverNode node = nodes[at];
                if (node == null) continue;
                ReadNode(ref i, v, o, node, at > 0);
                if (at + 1 >= nodes.Count || nodes[at + 1] == null) break;
                bool running = burnRead.Running && Math.Abs(node.UT - readNodeUt) < 1;
                if (!BurnReader.Passed(i, nodes[at + 1].UT - Planetarium.GetUniversalTime(), running)) break;
            }
            if (at > 0 && at < nodes.Count && nodes[at] != null && Math.Abs(nodes[at].UT - readNodeUt) >= 1)
                Log.Info("Readout: the node before it was left behind, node " + (at + 1) + " is next");
            if (at < nodes.Count && nodes[at] != null) readNodeUt = nodes[at].UT;
            return true;
        }

        void ReadNode(ref BurnInput i, Vessel v, Orbit o, ManeuverNode node, bool later)
        {
            Vector3d left = later ? LaterBurn(o, node, i.thrusting) : node.GetBurnVector(o);
            i.hasNode = true;
            i.left = left.magnitude;
            double full = readAccel > 0 && readExhaust > 0 ? readExhaust / readAccel : double.NaN;
            double whole = node.DeltaV.magnitude;
            i.burnTime = double.IsNaN(full) ? double.NaN : full * (1 - Math.Exp(-whole / readExhaust));
            i.nodeIn = node.UT - Planetarium.GetUniversalTime();
            double lead = double.IsNaN(i.burnTime) ? 0 : i.burnTime / 2;
            // the navball only looks at the first node
            if (!later)
            {
                if (burnBall == null && clock >= burnBallAt) { burnBallAt = clock + 5f; burnBall = UnityEngine.Object.FindObjectOfType<KSP.UI.Screens.Flight.NavBallBurnVector>(); }
                lead = burnLead.Update(node, Planetarium.GetUniversalTime(), i.nodeIn, whole, node.startBurnIn, burnBall != null && burnBall.estimatedBurnTime > 0,
                                       lead, TimeWarp.CurrentRate <= 1.01f, i.thrusting || burnRead.Running);
            }
            i.ignitionIn = i.nodeIn - lead;
            Transform t = v.ReferenceTransform;
            if (t != null && i.left > 0.1) i.pointing = Vector3.Angle(t.up, (Vector3)left);
        }
        double readNodeUt = double.NaN;
        readonly BurnLead burnLead = new BurnLead();
        KSP.UI.Screens.Flight.NavBallBurnVector burnBall;
        float burnBallAt;

        // the burn of a node behind one that was never flown
        ManeuverNode laterNode;
        Vector3d laterBurn, laterSpeed;

        /// <summary>What is left of a burn when an older node still stands before it. The game measures it from the path with that
        /// older burn in it, and the ship never flew that. So this counts what the engine did since the burn began.</summary>
        Vector3d LaterBurn(Orbit o, ManeuverNode node, bool thrusting)
        {
            Vector3d speed = o.getOrbitalVelocityAtUT(node.UT).xzy;
            if (!ReferenceEquals(node, laterNode) || (!thrusting && !burnRead.Running))
            {
                laterNode = node;
                laterBurn = node.GetBurnVector(node.patch);
                laterSpeed = speed;
            }
            return laterBurn - (speed - laterSpeed);
        }

        /// <summary>The crew announces the burn itself, so Mission Control does not.</summary>
        bool BurnReadTakes { get { return host.settings.readBurns && (WayNow() == ReadWay.Pair || (host.probeMode && ProbeFar && WayNow() == ReadWay.Probe)); } }

        // ---------------- entry ----------------

        void ReadEntry(Vessel v, FlightSample s, float dt)
        {
            CelestialBody b = v.mainBody;
            if (b == null || !b.atmosphere) { entryRead.Reset(); return; }
            double r = b.Radius + v.altitude, round = Math.Sqrt(b.gravParameter / r), speed = v.srfSpeed;
            var i = new EntryInput
            {
                ready = !s.landed, fast = speed > 0.6 * round, altKm = v.altitude / 1000, topKm = b.atmosphereDepth / 1000, vs = s.vs, g = s.g,
                height = FlightSampler.Height(v), steep = speed > 1 ? Math.Asin(Math.Max(-1, Math.Min(1, -s.vs / speed))) * 180 / Math.PI : 0,
                shield = readShield != null, hot = host.stress.plasma >= ShieldPlasma, chuteStowed = s.mainStowed && !s.mainArmed, chuteSafe = s.mainSafe,
                chuteOpen = s.mainOpen, landing = landing.Busy, plane = s.plane, engineOn = s.thrust,
            };
            if (readShield != null)
            {
                Vector3 to = readShield.position - (Vector3)v.CoM;
                if (to.sqrMagnitude > 0.04f) i.shieldOff = Vector3.Angle(to, (Vector3)v.srf_velocity);
            }
            entryRead.Update(i, dt, readCalls);
            if (WayNow() != ReadWay.Pair) readCalls.RemoveAll(c => c.Event == "entry_open" || c.Event == "entry_heavy");
        }

        // ---------------- EVA ----------------

        void ReadEva(Vessel v, FlightSample s, float dt)
        {
            KerbalEVA eva = v.rootPart != null ? v.rootPart.FindModuleImplementing<KerbalEVA>() : null;
            var i = new EvaInput { ready = eva != null && !s.evaRagdoll, ship = double.NaN, feet = host.settings.heightsInFeet };
            if (eva != null)
            {
                i.pack = eva.JetpackDeployed;
                i.ladder = eva.OnALadder;
                // the top of a rocket is no ground
                i.onShip = !i.ladder && OnShip(v);
                i.onGround = s.landed && !i.onShip;
                i.flying = !s.landed && !i.ladder && !i.onShip;
                i.fuel = s.evaPropFrac;
                i.height = FlightSampler.Height(v);
                i.vs = s.vs;
                i.gravity = s.gravity;
                double d;
                Vessel ship = ShipNear(v, out d);
                if (ship != null)
                {
                    Vector3 me = v.transform.position, nearest = ship.transform.position;
                    float best = float.MaxValue;
                    foreach (Part p in ship.parts)
                    {
                        if (p == null) continue;
                        float q = (p.transform.position - me).sqrMagnitude;
                        if (q < best) { best = q; nearest = p.transform.position; }
                    }
                    Vector3 to = nearest - me;
                    i.ship = to.magnitude;
                    if (i.ship > 0.1) i.closing = Vector3.Dot((Vector3)(v.GetObtVelocity() - ship.GetObtVelocity()), to.normalized);
                }
            }
            evaRead.Update(i, dt, readCalls);
        }

        /// <summary>From the hatch events. outside: a kerbal left the ship, else one came back in. The active vessel
        /// changes a moment later, so the line waits.</summary>
        public void NoteHatch(bool outside, string who)
        {
            boarded = who;
            if (!outside) boardedAt = clock;
            if (!host.settings.readNumbers || !host.settings.readEva) return;
            readTalk = ReadWords.Ev(outside ? "eva_out" : "eva_in");
            readTalkAt = clock + (outside ? 2f : 1.5f);   // after the sound of the hatch
        }

        // ---------------- science ----------------

        sealed class SciRead { public string subject; public float at; public bool repeat, sample; public double points; }
        SciRead sciRead;
        float sciReadLast = -100f, sendingCheck;
        string[] readExp;
        bool sending;

        /// <summary>From NoteExperiment. Several at once give one exchange, about the one that is worth the most.</summary>
        void NoteScienceRead(string subject, bool known, double points, bool fresh)
        {
            if (!host.settings.readNumbers || !host.settings.readScience || !RuntimeOn || subject == null) return;
            if (clock - sciReadLast < SciReadGap) return;
            if (sciRead != null && !(points > sciRead.points)) { sciRead.at = clock; return; }
            sciRead = new SciRead
            {
                subject = subject, at = clock, repeat = known && !fresh, points = known ? points : 0,
                sample = host.evaMode && subject.StartsWith("surfaceSample", StringComparison.OrdinalIgnoreCase),
            };
        }

        /// <summary>True while the crew still has to log the experiment, the talk with Mission Control comes after it.</summary>
        bool ScienceReadFirst()
        {
            if (sciRead == null) return false;
            // the talk about this very experiment is on its way. The short line knows nothing about it, so it only plays without one
            if (sciBatch != null)
            {
                if (host.probeMode) host.PlayReadSfx("sfx/data_saved");
                sciRead = null;
                return false;
            }
            if (clock - sciRead.at > SciReadMaxWait) { sciRead = null; return false; }
            if (ResultsDialogOpen || clock - sciRead.at < 0.8f) return true;
            ReadWay way = WayNow();
            SciRead r = sciRead;
            if (way == ReadWay.None || ReadoutHold || (host.events != null && !host.events.DataKept(ActiveVessel, r.subject))) { sciRead = null; return false; }
            if (!TakeoffAirFree) return true;
            sciRead = null;
            if (way == ReadWay.Probe)
            {
                host.PlayReadSfx("sfx/data_saved");
                sciReadLast = clock;
                if (SayProbe("sci_done")) ScienceSaid();
                return false;
            }
            readExp = ExpNames(r.subject);
            rtNumbersAt = -100f;
            slotCacheClock = -1f;
            bool pair = way == ReadWay.Pair;
            if (readPilot == null) readPilot = host.roster.Own ?? host.roster.PickSpeaker(rng);
            bool ok = pair ? SayEvent(r.sample ? "sci_sample" : r.points >= 8 ? "sci_value" : r.repeat ? "sci_again" : "sci_done", way) : SaySolo("sci_alone");
            readExp = null;
            rtNumbersAt = -100f;
            slotCacheClock = -1f;
            if (ok) { sciReadLast = clock; host.PlayReadSfx("sfx/data_saved"); ScienceSaid(); }
            return ok;
        }

        /// <summary>Cuts the count on the radio and on the intercom. A normal preempt leaves an intercom line alone.</summary>
        void StopCount()
        {
            if (AlarmOnAir) return;   // the count is off the air already
            PreemptChatter(false);
            for (int i = 0; i < host.crew.Length; i++) if (!HoldsScream(host.crew[i])) host.crew[i].FadeOutOnce(0.15f);
        }

        /// <summary>The experiments had their talk, so the science talk and the event do not say it again.</summary>
        void ScienceSaid()
        {
            sciBatch = null;
            if (host.events != null) host.events.ScienceWasSaid();
        }

        /// <summary>A line one kerbal says to nobody: in the cabin, or in the suit on EVA.</summary>
        bool SaySolo(string ev)
        {
            if (readPilot == null || (!host.evaMode && !host.IntercomOn && !SoloOnAir)) return false;
            PhraseScene sc = PickScene(ev, null, x => x.McLines == 0 && x.Lines.Count == 1);
            if (sc == null) return false;
            List<PhraseEntry> l = PlayLines(sc);
            if (l.Count == 0) return false;
            if (host.evaMode) EnqueueCrew(l[0].Folder, 0f, 0f, readPilot, l[0]);
            else QueueIntercomLine(readPilot, l[0], 0f);
            Log.Info("Readout: " + sc.Id + " queued");
            return true;
        }

        /// <summary>The antenna sends science: the crew says when it starts and when it is done.</summary>
        void SendingTick(Vessel v)
        {
            if (host.probeMode || host.evaMode || clock < sendingCheck) return;
            sendingCheck = clock + 0.5f;
            bool now = false;
            foreach (IScienceDataTransmitter t in v.FindPartModulesImplementing<IScienceDataTransmitter>())
                if (t != null && t.IsBusy()) { now = true; break; }
            if (now == sending) return;
            sending = now;
            if (ReadoutHold || !TakeoffAirFree) return;
            ReadWay way = WayNow();
            if (now) { if (way == ReadWay.Pair) SayEvent("sci_send", way); else SaySolo("sci_send_alone"); }
            else if (readPilot != null) SayFixed(ReadWords.Say("Enviado.", "Sent."), way == ReadWay.Pair ? ReadWay.Pair : ReadWay.Alone);
        }
    }
}
