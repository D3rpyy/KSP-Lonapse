// The celebration after a landing and the talk when a ship leaves a planet or moon again. GroundWatch decides when. The
// lines are the events land_party, land_home and land_leave in Phrases/Crew/readout.tsv and Phrases/Probe/readout.tsv.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float LeaveMaxWait = 15f;   // s the talk waits for free air
        const float HomeWait = 60f;       // s the party at home waits for the welcome home

        readonly GroundWatch groundWatch = new GroundWatch();
        readonly WaterWatch water = new WaterWatch();
        readonly LandingParty party = new LandingParty();
        readonly BodyTalk bodyTalk = new BodyTalk();
        readonly HashSet<string> partied = new HashSet<string>();   // ship and body
        const double Drifts = 2;          // m/s, a ship in the water never lies still
        Vessel groundVessel;
        CelestialBody groundBody;
        float leaveAt = -1f, homeParty = -1f;
        bool wasDown, partyHome, firstHere;
        bool fromPad;                     // this flight began on the pad or the runway

        static string ShipAndBody(Vessel v) { return v.id + ":" + (v.mainBody != null ? v.mainBody.bodyName : ""); }

        /// <summary>The ship touches the water, and it is no bob of a ship that floats there already.</summary>
        public bool FirstSplash() { return water.First(); }

        void StopParty() { party.Stop(); homeParty = -1f; }

        /// <summary>Every frame, after ReadoutTick.</summary>
        void GroundTick(float dt, bool hold)
        {
            Vessel v = ActiveVessel;
            FlightSample s = host.sample;
            // a kerbal outside changes nothing for the ship that stands there
            if (v == null || !s.valid || v.isEVA || host.evaMode) return;
            if (!ReferenceEquals(v, groundVessel))
            {
                groundVessel = v;
                groundWatch.Switch(v.LandedOrSplashed || FlightSampler.Height(v) < 60);
                StopParty();
                bodyTalk.Stop();
                leaveAt = -1f;
                fromPad = false;
                water.Switch(v.situation == Vessel.Situations.SPLASHED, FlightSampler.Height(v));
                wasDown = s.landed || water.Afloat;
                groundBody = v.mainBody;
            }
            water.Update(v.situation == Vessel.Situations.SPLASHED, v.situation == Vessel.Situations.LANDED, s.h, Time.deltaTime);
            bool down = s.landed || water.Afloat;
            // it stood on another body, so it did not leave this one
            if (!ReferenceEquals(v.mainBody, groundBody)) { groundBody = v.mainBody; groundWatch.Switch(false); leaveAt = -1f; }
            if (v.situation == Vessel.Situations.PRELAUNCH) fromPad = true;
            else if (down && groundWatch.Stood) fromPad = false;
            if (host.railsWarp || s.packed) { if (!down) StopParty(); return; }

            if (down && !wasDown) bodyTalk.Touched(clock);
            wasDown = down;
            bool home = false;
            try { home = v.mainBody == FlightGlobals.GetHomeBody(); } catch (Exception) { }
            // a plane in the air has its own landing rating and its own takeoff calls
            bool ours = !s.rover && !(s.plane && s.atmDepth > 0) && v.vesselType != VesselType.Debris;
            GroundMoment m = groundWatch.Update(down, s.h, s.vs, water.Afloat && s.srfSpeed < Drifts ? 0 : s.srfSpeed, s.gravity, dt);
            // The landing can settle after the rescue conversation has already started.
            if (ReferenceEquals(v, strandVessel) && strand.Stranded)
            {
                StopParty();
                bodyTalk.Stop();
                leaveAt = -1f;
                return;
            }
            bool fromSpace = home && spaceSeen.Contains(v.id);
            // a plane that comes back from space celebrates that too
            bool celebrates = ours || (fromSpace && s.plane && !s.rover && v.vesselType != VesselType.Debris);
            if (m == GroundMoment.Landed) Log.Info("Landed: " + v.situation + (home ? ", home" : "") + (fromSpace ? ", from space" : "") + (homeParty >= 0f ? ", again before the party" : ""));
            // on the pad nobody landed, a height that jumps while the scene loads can look like it
            bool whole = m == GroundMoment.Landed && v.situation != Vessel.Situations.PRELAUNCH && !AftermathOn && !InWreck(v) && !tip.Tipped && v.vesselType != VesselType.Debris;
            bool first = whole && (celebrates || !home) && partied.Add(ShipAndBody(v));
            // also for planes and rovers
            if (first && !home) bodyTalk.Start(clock, U(1.5f, 3f));
            if (whole && celebrates)
            {
                partyHome = home;
                firstHere = first || homeParty >= 0f;   // the same landing, its party still waits
                homeParty = -1f;
                if (fromSpace && !homeSaid.Contains(v.id)) homeParty = clock;   // Mission Control welcomes them first
                else StartParty();
            }
            if (homeParty >= 0f)
            {
                if (homeSaid.Contains(v.id)) { homeParty = -1f; StartParty(); }
                else if (clock - homeParty > HomeWait) homeParty = -1f;
            }
            if (m == GroundMoment.Left)
            {
                StopParty();
                bodyTalk.Stop();
                if (ours && !home) { leaveAt = clock; Log.Info("Left the ground of " + v.mainBody.bodyName); }
            }
            if (!host.settings.groundTalk || AftermathOn || InWreck(v)) { StopParty(); bodyTalk.Stop(); leaveAt = -1f; return; }

            bool free = !hold && TakeoffAirFree && !RadioAudible && airEventPrio == 0;
            if (leaveAt >= 0f)
            {
                if (clock - leaveAt > LeaveMaxWait) { leaveAt = -1f; Log.Info("The talk about leaving dropped, no free air"); return; }
                holdoff = Math.Max(holdoff, 0.5f);
                if (!free) return;
                leaveAt = -1f;
                SayGround("land_leave", false);
                return;
            }
            if (landing.Tipped || tip.Tipped) { StopParty(); bodyTalk.Stop(); }   // nobody celebrates on their side
            // Mission Control names the body before the celebrations. Without a signal it does so when there is one
            bool due = bodyTalk.Due(clock);
            if (down && bodyTalk.Waiting && CrewOnAir)
            {
                holdoff = Math.Max(holdoff, 0.5f);
                if (!due || !free || (readLive && landing.Busy)) return;
                ReadWay way = TalkWay();
                bool said = way != ReadWay.None && SayEvent("land_body", way == ReadWay.Probe ? way : ReadWay.Control);
                bodyTalk.Spoke(clock, said);
                if (said && party.Left > 0) party.Spoke(clock, rng.NextDouble());   // it is the first celebration
                return;
            }
            if (!down || !party.Due(clock)) return;
            holdoff = Math.Max(holdoff, 0.5f);
            if (!free || (readLive && landing.Busy)) return;
            // with two aboard every second one is for Mission Control
            SayGround(partyHome ? "land_home" : "land_party", party.Said % 2 == 1);
            party.Spoke(clock, rng.NextDouble());
        }

        void StartParty()
        {
            party.Start(clock, U(2f, 4f), RadioRate, firstHere, partyHome);
            Log.Info("Landed" + (partyHome ? " at home" : "") + ": " + party.Left + " celebrations");
        }

        void SayGround(string ev, bool toControl)
        {
            ReadWay way = TalkWay();
            if (way == ReadWay.None) return;
            if (way == ReadWay.Pair && toControl && ReadSignal) way = ReadWay.Control;
            SayEvent(ev, way);
        }

        // ---------------- two kerbals on the radio ----------------

        /// <summary>The crew that reads keeps the microphone open, so Mission Control hears it. Without a signal the talk of
        /// two stays in the cabin. A kerbal alone always has an open microphone (SoloOnAir).</summary>
        bool CrewOnAir { get { return host.settings.radioEnabled && host.signal.connected && !McUnreachable && !radioSilent; } }

        /// <summary>One open key around all the lines, not one around each.</summary>
        bool QueueOpenMic(KerbalVoice a, KerbalVoice b, List<PhraseEntry> lines)
        {
            if (a == null || count + lines.Count + 2 > Capacity) return false;
            float nudge = b == null ? 1f : DcMath.CrewPairNudge(a.Pitch, a.isFemale, b.Pitch, b.isFemale, Tu.intercomMinPitchGap, Math.Max(DcMath.CrewPitchMin, Tu.crewPitchMax));
            Enqueue(UttKind.RadioOpen, null, 0f, 0f, null);
            for (int i = 0; i < lines.Count; i++)
            {
                bool second = b != null && (string.IsNullOrEmpty(lines[i].DialogueRole) ? i % 2 == 1 : lines[i].DialogueRole == "partner");
                KerbalVoice k = second ? b : a;
                Utterance u = Enqueue(UttKind.CrewLine, lines[i].Folder, i == 0 ? 0.02f : U(Tu.intercomGapMin, Tu.intercomGapMax), 0f, k);
                if (u == null) continue;
                if (second) u.pitchMul = nudge;
                u.entry = lines[i];
                u.openMic = b == null && !CrewOnAir;
                u.rt = PlanLine(lines[i], k, null);
            }
            Enqueue(UttKind.RadioClose, null, 0.02f, 0f, null);
            return true;
        }
    }
}
