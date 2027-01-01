// The radio of a plane: the tower of an airfield inside its radius, Mission Control everywhere else, never both. PlaneRadio decides when, the
// events tower_* and plane_* in Phrases/Crew/planes.tsv hold the lines. In a tower_* line the speaker mission_control
// is the tower: its own voice, its own radio sound and no quindar tones.
using System;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float PlaneCallMaxWait = 8f;   // s a call waits for a free radio, later it no longer fits the flight
        const float CheckinMaxWait = 30f;    // the check-in says the altitude of that moment, so it may come later
        const float ClearanceMaxWait = 30f;      // the plane stands still, so the clearance can wait
        const string Checkin = "plane_checkin", TowerCheckin = "tower_checkin";
        readonly PlaneRadio planeRadio = new PlaneRadio();
        Vessel planeVessel;
        Guid landedPlane;   // landed and not cleared again yet, kept while the player is on EVA
        string planeEvent;
        float planeEventAt;
        bool handingOver;   // the tower keeps the air until the pilot has called Mission Control
        bool transferring;  // the first tower keeps the air until the pilot has called the next one
        bool comingIn;      // Mission Control keeps the air until the pilot has called the tower

        static bool IsCheckin(string ev) { return ev == Checkin || ev == TowerCheckin; }

        /// <summary>The tower speaks this line of Mission Control. Outside the radius only its own events, like the handoff.</summary>
        static bool IsTower(PhraseEntry e) { return RuntimeDelivery.TowerFor(e); }

        /// <summary>The tower has work to do, small talk with Mission Control waits until the plane has left its radius. The
        /// crew may still say something without an answer.</summary>
        static bool TowerAllows(PhraseScene sc)
        {
            if (!RuntimeDelivery.TowerOnAir || sc.Event != "chatter") return true;
            if (sc.McLines > 0) return false;
            foreach (PhraseEntry l in sc.Lines) if (l.English != null && l.English.IndexOf("Control", StringComparison.Ordinal) >= 0) return false;
            return true;
        }

        readonly AirFieldFinder airfields = new AirFieldFinder();
        AirField field;        // the airfield the plane deals with now
        AirField talkField;    // the one whose tower is on the air, behind field until the pilot has called the new one
                               // kept on a vessel switch: a crash can do that before the wreck is noticed
        float fieldAt = -100f;

        /// <summary>Twice a second, the list is short but every one takes some trigonometry.</summary>
        void PickField(Vessel v, double height, bool onGround)
        {
            if (clock - fieldAt < 0.5f) return;
            fieldAt = clock;
            AirField was = field;
            try
            {
                field = v.mainBody != null && ReferenceEquals(v.mainBody, FlightGlobals.GetHomeBody())
                    ? AirFields.Pick(airfields.Fields(clock), v.latitude, v.longitude, height, onGround, v.mainBody.Radius, field) : null;
            }
            catch (Exception e) { field = null; Log.Debug("Airfields: " + e.Message); }
            if (!ReferenceEquals(was, field)) rtNumbersAt = -100f;   // home_tower is one of those
        }

        /// <summary>Meters along the ground to an airfield, infinity on another body.</summary>
        static double DistanceTo(AirField f, Vessel v)
        {
            try
            {
                if (f == null || v == null || v.mainBody == null || !ReferenceEquals(v.mainBody, FlightGlobals.GetHomeBody())) return double.PositiveInfinity;
                double d = PlaneRadio.GroundDistance(v.latitude, v.longitude, f.Lat, f.Lon, v.mainBody.Radius);
                return double.IsNaN(d) ? double.PositiveInfinity : d;
            }
            catch (Exception) { return double.PositiveInfinity; }
        }

        double TowerDistance(Vessel v) { return DistanceTo(field, v); }

        /// <summary>The towers are only on the home planet, so its size counts.</summary>
        static double TowerScale
        {
            get
            {
                CelestialBody home = FlightGlobals.GetHomeBody();
                return home != null ? PlaneRadio.Scale(home.Radius) : 1;
            }
        }

        /// <summary>The tower of the space center is just "Tower". Another one is called by its name, and between two
        /// towers the space center needs a name too.</summary>
        System.Collections.Generic.List<PhraseEntry> NameTheTower(string ev, System.Collections.Generic.List<PhraseEntry> lines)
        {
            AirField f = ev == "tower_handoff" ? talkField : field;
            if (f == null) return lines;
            if (f.Home) return ev == "tower_transfer" ? SubtitleSlots.WithTowerName(lines, "Space Center", "del Centro Espacial") : lines;
            return f.Name == null ? lines : SubtitleSlots.WithTowerName(lines, f.Name, f.Spanish);
        }

        bool TowerWithin(Vessel v, double range) { return host.settings.towerRadio && TowerDistance(v) < range; }

        /// <summary>The exchange before a launch: the tower for a plane on the runway of an airfield.</summary>
        string PadEvent(Vessel v)
        {
            return host.sample.plane && OnTowerRunway(v) ? "tower_ready" : "launch_pad";
        }

        const double HeliField = 3000;      // m, a helicopter starts and lands anywhere on the airfield, like the launch pad or the roof of the VAB

        bool OnTowerRunway(Vessel v)
        {
            try
            {
                if (host.sample.heli) return TowerWithin(v, HeliField);
                // what KSP calls the ground of another airfield differs, there being close is enough
                if (field != null && !field.Home) return TowerWithin(v, 3000) && !OutsideField(v);
                return v.landedAt != null && v.landedAt.IndexOf("runway", StringComparison.OrdinalIgnoreCase) >= 0 && TowerWithin(v, PlaneRadio.FieldRange);
            }
            catch (Exception) { return false; }
        }

        /// <summary>Near the airfield, but in the grass next to it or in a field further away.</summary>
        bool OutsideField(Vessel v)
        {
            try
            {
                if (host.sample.heli) return !(TowerDistance(v) < HeliField);
                RaycastHit hit;
                bool terrain = Physics.Raycast(v.CoM, -(Vector3)v.upAxis, out hit, 100f, CockpitWarnings.SceneryMask)
                               && hit.collider != null && hit.collider.GetComponentInParent<PQ>() != null;
                return AirFields.Outside(field, v.landedAt, terrain, TowerDistance(v));
            }
            catch (Exception) { return false; }
        }

        bool offRunway;   // the last landing was near a tower but not on its airfield

        /// <summary>Near an airfield with a tower. For a probe Mission Control then mentions it.</summary>
        bool NearField { get { return host.settings.towerRadio && field != null && planeRadio.Zone; } }

        void NoteLandingPlace(Vessel v) { offRunway = NearField && OutsideField(v); }

        /// <summary>KSP reports a landing at the first touch, and a plane can bounce. PlaneRadio calls its landing once it
        /// stays down, so the normal touchdown exchange is left out.</summary>
        bool PlaneCallsLanding
        {
            get { FlightSample s = host.sample; return host.warnings != null && s.valid && s.plane && s.atmDensity > 0; }
        }

        /// <summary>A plane with a crew that stands still on the ground.</summary>
        bool PlaneParked
        {
            get
            {
                FlightSample s = host.sample;
                return s.valid && s.plane && s.landed && s.srfSpeed < PlaneRadio.StandSpeed && !s.eva && !host.probeMode && !host.stationMode;
            }
        }

        static bool IsLandedEvent(string ev) { return ev == "tower_landed" || ev == "tower_landed_out" || ev == "plane_landed"; }

        PlaneRadioInput ReadPlane(Vessel v, FlightSample s, WarningInput w)
        {
            var i = new PlaneRadioInput
            {
                plane = s.plane, ready = w.ready && w.inAir, onGround = w.onGround, gear = w.gear, height = w.height, vs = w.vs, speed = w.speed, throttle = s.throttle,
            };
            if (s.plane)
            {
                PickField(v, w.height, w.onGround);
                i.towerDist = TowerDistance(v);
                i.field = field == null ? -1 : field.Id.GetHashCode();
                i.scale = TowerScale;
            }
            i.runway = s.plane && w.onGround && w.speed < PlaneRadio.StandSpeed && OnTowerRunway(v);
            return i;
        }

        /// <summary>Every frame. hold: something else has the air, the call waits.</summary>
        void PlaneTick(float dt, bool hold)
        {
            Vessel v = ActiveVessel;
            bool stays = TowerStays(v);
            if (!ReferenceEquals(v, planeVessel)) { planeVessel = v; planeRadio.Reset(); if (v != null && v.id == landedPlane) planeRadio.LandedBefore(); planeEvent = null; handingOver = comingIn = transferring = false; field = null; fieldAt = -100f; ResetTakeoff(); RuntimeDelivery.TowerOnAir = stays; }
            FlightSample s = host.sample;
            if (planeEvent != null && planeEvent.StartsWith("probe_", StringComparison.Ordinal) != host.probeMode) planeEvent = null;   // the crew got in or out
            if (host.probeMode && v != null && host.warnings != null && s.valid && !host.railsWarp)
            {
                RuntimeDelivery.TowerOnAir = stays;
                if (s.plane) TakeoffTick(v, host.warnings.input, hold);
                ProbePlaneTick(v, s, hold);
                ProbeListTick(v, s, hold);
                return;
            }
            if (v == null || host.warnings == null || !s.valid || s.eva || host.probeMode || host.railsWarp)
            {
                if (v == null || s.eva || host.probeMode) RuntimeDelivery.TowerOnAir = stays;
                return;
            }
            WarningInput w = host.warnings.input;
            PlaneRadioInput i = ReadPlane(v, s, w);
            planeRadio.CheckingIn = comingIn || transferring || handingOver || IsCheckin(planeEvent);
            PlaneCall call = planeRadio.Update(i, Time.deltaTime);
            if (call == PlaneCall.Handoff && host.settings.towerRadio) handingOver = true;
            else if (call != PlaneCall.None || planeRadio.Zone || !host.settings.towerRadio || !s.plane) handingOver = false;   // another call goes to who has the air by then
            if (call == PlaneCall.Inbound && host.settings.towerRadio) comingIn = true;
            else if (call != PlaneCall.None || !planeRadio.Zone || !host.settings.towerRadio || !s.plane || w.onGround) comingIn = false;
            if (call == PlaneCall.Transfer && host.settings.towerRadio) transferring = true;
            else if (call != PlaneCall.None || !planeRadio.Zone || !host.settings.towerRadio || !s.plane || w.onGround) transferring = false;
            // turned back before the call
            if (planeEvent == Checkin && planeRadio.Zone) planeEvent = null;
            if ((planeEvent == TowerCheckin || planeEvent == "control_handoff" || planeEvent == "tower_transfer") && !comingIn && !transferring) planeEvent = null;
            bool tower = host.settings.towerRadio && ((planeRadio.Zone && !comingIn) || handingOver);
            if (tower) towerAt = clock;
            if (stays) talkField = wreckField;
            else if (tower && !handingOver && !transferring) talkField = field;
            tower |= stays;
            if (tower != RuntimeDelivery.TowerOnAir)
            {
                RuntimeDelivery.TowerOnAir = tower;
                Log.Info("Plane radio: " + (tower ? "inside the radius of the tower" : "Mission Control has the air"));
            }
            if ((call == PlaneCall.Handoff || call == PlaneCall.Inbound || call == PlaneCall.Transfer) && !host.settings.towerRadio) call = PlaneCall.None;
            if ((call == PlaneCall.Ready || call == PlaneCall.Parked) && InWreck(v)) call = PlaneCall.None;
            if (call == PlaneCall.Parked && (AftermathOn || moments.WasEmergency)) call = PlaneCall.None;   // no small talk after that
            if (call == PlaneCall.Landed) landedPlane = v.id;
            else if (call == PlaneCall.Ready) landedPlane = Guid.Empty;
            if (call == PlaneCall.Landed && v.situation == Vessel.Situations.SPLASHED) call = PlaneCall.None;   // has its own exchange
            if (call == PlaneCall.Landed && EmergencyLanding) call = PlaneCall.None;   // mayday_down says it
            if (MaydayWaits) planeEventAt += Time.deltaTime;                         // the other calls come after it
            if (planeRadio.Settling) holdoff = Math.Max(holdoff, 0.5f);   // no talk about standing on the ground during a bounce
            if (call != PlaneCall.None)
            {
                planeEvent = PlaneRadio.Event(call, tower);
                if (call == PlaneCall.Landed) NoteLandingPlace(v);
                if (planeEvent == "tower_landed" && offRunway) planeEvent = "tower_landed_out";
                planeEventAt = clock;
                if (planeEvent != null) Log.Info("Plane radio: " + planeEvent + " at " + i.height.ToString("0") + " m, tower "
                                                 + (double.IsInfinity(i.towerDist) ? "none" : (i.towerDist / 1000).ToString("0.0") + " km, " + (field == null ? "no airfield" : field.Id)));
            }
            if (RollsUncleared(v, s, w) && tower && !hold && LaunchAirFree)
            {
                planeEvent = null;
                PlayLaunchScene("tower_clear", 0f);
                runwayCleared = true;
                planeRadio.Cleared();
                landedPlane = Guid.Empty;
            }
            if (s.plane) TakeoffTick(v, w, hold);
            if (planeEvent == null) return;
            bool ready = planeEvent == "tower_again" || planeEvent == "tower_parked";   // the plane stands still
            if (ready && (!w.onGround || w.speed > 5)) { planeEvent = null; return; }   // already on its way
            bool down = w.onGround && !ready && !IsLandedEvent(planeEvent);
            if (down || clock - planeEventAt > (IsCheckin(planeEvent) ? CheckinMaxWait : ready ? ClearanceMaxWait : PlaneCallMaxWait))
            {
                Log.Info("Plane radio: " + planeEvent + " dropped, " + (down ? "already on the ground" : "no free radio"));
                // without the goodbye the pilot still makes the first call on the other side
                planeEvent = w.onGround ? null : planeEvent == "tower_handoff" ? Checkin : planeEvent == "control_handoff" || planeEvent == "tower_transfer" ? TowerCheckin : null;
                planeEventAt = clock;
                if (planeEvent == null) handingOver = comingIn = transferring = false;
                return;
            }
            holdoff = Math.Max(holdoff, 0.5f);   // no new chatter before the call
            if (hold || !LaunchAirFree || (IsLandedEvent(planeEvent) && !w.onGround)) return;
            string ev = planeEvent;
            planeEvent = null;
            if (ev == "tower_handoff" || ev == "control_handoff" || ev == "tower_transfer")
            {
                PlayLaunchScene(ev, 0f);
                planeEvent = ev == "tower_handoff" ? Checkin : TowerCheckin;
                planeEventAt = clock;
                return;
            }
            if (!IsCheckin(ev))
            {
                PlayLaunchScene(ev, 0f);
                if (ev == "tower_again") ChecklistSoon();
                else if (ev == "tower_airborne" || ev == "plane_takeoff" || ev == "tower_touch_go") ClimbTalkSoon();
                return;
            }
            // the same pilot switches the frequency, calls the other side and says where the plane is
            handingOver = comingIn = transferring = false;
            if (ev == TowerCheckin) talkField = field;
            RuntimeDelivery.TowerOnAir = ev == TowerCheckin;
            Log.Info("Plane radio: " + (RuntimeDelivery.TowerOnAir ? "the tower" : "Mission Control") + " has the air");
            PlayLaunchScene(ev, U(1.2f, 2f), lastCrewVoice != null && host.roster.voices.Contains(lastCrewVoice) ? lastCrewVoice : null);
        }
    }
}
