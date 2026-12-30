// A probe that flies as a plane. Nobody aboard can call a tower, so Mission Control stays the one it talks to and asks
// the tower for it. PlaneRadio decides when, the events probe_ready, probe_parked, probe_again, probe_takeoff, probe_approach, probe_go_around,
// probe_touch_go and probe_passing in Phrases/Probe/events.tsv hold the lines. The landing is in ChatterDirector.Moments.
using System;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float ProbeRunwayWait = 5f;   // s on the runway before the first clearance, the scene has to settle
        float probeStandFor;

        /// <summary>Every frame in probe mode, from PlaneTick.</summary>
        void ProbePlaneTick(Vessel v, FlightSample s, bool hold)
        {
            WarningInput w = host.warnings.input;
            PlaneRadioInput i = ReadPlane(v, s, w);
            PlaneCall call = planeRadio.Update(i, Time.deltaTime);
            if (call == PlaneCall.Landed) { landedPlane = v.id; NoteLandingPlace(v); }
            // a new plane gets its clearance once, after a landing PlaneRadio asks for the next one
            probeStandFor = i.runway && v.situation == Vessel.Situations.PRELAUNCH ? probeStandFor + Time.deltaTime : 0f;
            bool fresh = probeStandFor > ProbeRunwayWait && padSaid.Add(v.id);
            if (call == PlaneCall.Ready) landedPlane = Guid.Empty;
            if (call == PlaneCall.Parked && moments.WasEmergency) call = PlaneCall.None;
            string ev = InWreck(v) || AftermathOn ? null : fresh ? "probe_ready" : PlaneRadio.ProbeEvent(call, NearField || (call == PlaneCall.Ready && i.runway));
            if (ev != null)
            {
                planeEvent = ev;
                planeEventAt = clock;
                rtNumbersAt = -100f;   // near_field is one of those
                Log.Info("Probe plane: " + ev + " at " + w.height.ToString("0") + " m" + (NearField ? ", near " + field.Id : ""));
            }
            if (RollsUncleared(v, s, w) && !hold && ProbeSay("probe_clear")) { runwayCleared = true; planeEvent = null; planeRadio.Cleared(); landedPlane = Guid.Empty; }
            if (planeEvent == null) return;
            bool goes = planeEvent == "probe_ready" || planeEvent == "probe_again", ready = goes || planeEvent == "probe_parked";
            string why = ready ? (!w.onGround || w.speed > 5 ? "already on its way" : null) : w.onGround ? "already on the ground" : null;
            if (why == null && clock - planeEventAt > (ready ? ClearanceMaxWait : PlaneCallMaxWait)) why = "no free radio";
            if (InWreck(v) || AftermathOn) why = "it is a wreck now";
            if (why != null) { Log.Info("Probe plane: " + planeEvent + " dropped, " + why); planeEvent = null; return; }
            holdoff = Math.Max(holdoff, 0.5f);
            if (hold || !ProbeSay(planeEvent)) return;
            planeEvent = null;
            if (goes) runwayCleared = true;
            if (goes) probeListAt = clock + U(0.5f, 1.5f);
        }

        const float ProbePadWait = 8f;      // s on the launch pad before the checklist, the scene has to settle
        float probePadFor, probeListAt = -1f;

        /// <summary>Mission Control reads the checklist and the probe beeps the answers: a rocket on the pad, or a plane with
        /// its clearance. Every frame in probe mode.</summary>
        void ProbeListTick(Vessel v, FlightSample s, bool hold)
        {
            bool pad = v.situation == Vessel.Situations.PRELAUNCH;
            if (!(pad || (s.plane && v.LandedOrSplashed)) || s.srfSpeed > 3 || AftermathOn || InWreck(v))
            {
                probeListAt = -1f;
                probePadFor = 0f;
                StopPadTalk();
                return;
            }
            if (padTalk && TakeoffAirFree) padTalk = false;
            if (host.countdown != null && host.countdown.Running)
            {
                if (probeListAt >= 0f) probeListAt = clock + 2f;
                if (listAgainAt >= 0f) listAgainAt = Math.Max(listAgainAt, clock + 5f);
                return;
            }
            probePadFor = pad && !s.plane ? probePadFor + Time.deltaTime : 0f;
            if (probePadFor > ProbePadWait && host.settings.launchCalls && padSaid.Add(v.id) && IsRocket(v)) probeListAt = clock;
            if (planeEvent != null) return;
            bool first = probeListAt >= 0f && clock >= probeListAt, again = !first && listAgainAt >= 0f && clock >= listAgainAt;
            if (probeListAt >= 0f) holdoff = Math.Max(holdoff, 0.5f);
            if (first && clock - probeListAt > ListMaxWait) { probeListAt = -1f; Log.Info("Probe checklist dropped, no free radio"); return; }
            if (hold || (!first && !again)) return;
            listAgain = again;
            rtNumbersAt = -100f;
            bool said = ProbeSay("probe_checklist");
            listAgain = false;
            rtNumbersAt = -100f;
            if (!said) return;
            padTalk = true;
            probeListAt = -1f;
            ListAgainSoon(first);
        }

        /// <summary>Plays a probe scene of the event when the radio is free. False when it has to wait.</summary>
        bool ProbeSay(string ev)
        {
            if (!AirFree || !host.CanStartAudio || !host.settings.radioEnabled || !ProbeLink || ProbeAsleep) return false;
            PhraseScene sc = PickProbe(ev, x => ProbeRules.SceneFits(ProbeRules.ShapeOf(x), false, true));
            if (sc != null && EnqueueProbeScene(sc, 0.2f)) { Log.Info("Probe plane: " + sc.Id + " queued"); return true; }
            // without a fitting line the probe still reacts
            EnqueueProbeReaction(ev == "probe_landing" ? ProbeRules.Touchdown : ev, 0.2f, false);
            return true;
        }
    }
}
