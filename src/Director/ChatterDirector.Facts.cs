// The values behind lines that claim something about the flight: a planned burn, the attitude, a roll, a flag that stands.
// A row asks for them in when, so nobody says that the ship points prograde while it does not.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const double ProgradeAngle = 5;       // degrees between the nose and prograde
        const double SpinRate = 1;            // rad/s, the same as where the stress of a spin starts
        const double LowGravity = 0.6;        // g, less than this and a kerbal jumps high
        const double FlagRange = 3000;        // m

        readonly FlightFacts facts = new FlightFacts();
        readonly LandingFacts landFacts = new LandingFacts();
        Vessel factVessel;

        /// <summary>Every frame.</summary>
        void FactTick(float dt)
        {
            Vessel v = ActiveVessel;
            if (!ReferenceEquals(v, factVessel)) { factVessel = v; facts.Reset(); landFacts.Reset(); }
            FlightSample s = host.sample;
            if (v == null || !s.valid) return;
            if (!v.isEVA) landFacts.Update(s.landed, s.vs, FlightSampler.Height(v), dt);
            BlackoutState state = host.blackout != null ? host.blackout.state : BlackoutState.Clear;
            facts.Update(new FactInput
            {
                rollRate = s.rollRate, plasma = host.stress.plasma, plasmaEnter = Tu.blackoutEnter, radio = host.settings.radioEnabled,
                blackout = state == BlackoutState.Blackout, recovering = state == BlackoutState.Recovering,
            }, dt);
        }

        /// <summary>The numbers the rows can use in when.</summary>
        void FactValues(Vessel v, Dictionary<string, double> nums)
        {
            FlightSample s = host.sample;
            nums["rolling"] = facts.Rolling;
            nums["spinning"] = s.valid && !s.spinCalm && s.omega >= SpinRate ? 1 : 0;
            nums["supersonic"] = s.valid && s.mach >= 1 ? 1 : 0;
            nums["max_q"] = launchCalls.MaxQ;
            nums["blackout_soon"] = facts.BlackoutSoon ? 1 : 0;
            nums["blackout_over"] = facts.BlackoutOver ? 1 : 0;
            nums["part_lost"] = facts.PartLost ? 1 : 0;
            nums["flight_min"] = host.missionTime / 60.0;
            nums["has_node"] = 0;   // CollectValues sets 1 when it finds a burn that is still to come
            nums["prograde"] = nums["low_g"] = nums["flag_near"] = 0;
            try
            {
                if (v.mainBody != null && v.mainBody.GeeASL < LowGravity) nums["low_g"] = 1;
                if (v.ReferenceTransform != null && v.obt_velocity.sqrMagnitude > 1
                    && Vector3d.Angle((Vector3d)v.ReferenceTransform.up, v.obt_velocity) <= ProgradeAngle) nums["prograde"] = 1;
                // how far the path leans away from straight up
                if (!v.LandedOrSplashed && v.srf_velocity.sqrMagnitude > 100) nums["turn_deg"] = Vector3d.Angle(v.srf_velocity, v.upAxis);
                Vector3d here = v.GetWorldPos3D();
                foreach (Vessel o in FlightGlobals.Vessels)
                    if (o != null && o.vesselType == VesselType.Flag && ReferenceEquals(o.mainBody, v.mainBody)
                        && (o.GetWorldPos3D() - here).sqrMagnitude <= FlagRange * FlagRange) { nums["flag_near"] = 1; break; }
                if (!v.isEVA) nums["rookies"] = AllRookies(v) ? 1 : 0;
                if (!v.isEVA && ReferenceEquals(v, factVessel))
                {
                    // the event of the touchdown comes before the next frame
                    landFacts.Update(v.LandedOrSplashed, v.verticalSpeed, FlightSampler.Height(v), 0);
                    if (landFacts.Landed)
                    {
                        nums["land_ms"] = landFacts.Sink;
                        nums["land_bounces"] = landFacts.Bounces;
                        nums["land_tries"] = landFacts.Tries;
                    }
                }
            }
            catch (Exception e) { Log.Debug("Flight facts: " + e.Message); }
        }

        /// <summary>Nobody aboard has come back from a flight before.</summary>
        static bool AllRookies(Vessel v)
        {
            List<ProtoCrewMember> crew = v.GetVesselCrew();
            foreach (ProtoCrewMember k in crew)
                if (k.careerLog != null)
                    foreach (FlightLog.Entry e in k.careerLog.Entries)
                        if (e.type == "Recover") return false;
            return crew.Count > 0;
        }
    }
}
