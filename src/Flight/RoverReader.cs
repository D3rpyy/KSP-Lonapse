// Reads the wheels and the ground for RoverWatch, and looks for places the rover reaches. KSP reports a repaired wheel but
// not a broken one, so the wheels are read twice a second. What it finds waits in Moments for the director and in Notes for
// the flight log. Other wheel mods, robotics and a rover carried by another ship are not tested.
using System;
using System.Collections.Generic;
using ModuleWheels;
using UnityEngine;

namespace Lonapse
{
    public sealed class RoverReader : IDisposable
    {
        const float WheelTime = 0.5f, SlopeEvery = 1f, PlaceTime = 2f;
        const double PlaceReach = 400;      // m

        sealed class Wheel { public ModuleWheelBase roll; public ModuleWheelDamage damage; public bool motor; }

        public readonly RoverWatch watch = new RoverWatch();
        public readonly Queue<RoverMoment> Moments = new Queue<RoverMoment>();
        /// <summary>For the flight log: drive, wheel, wheel_fixed, rolled and the moods jump and upright.</summary>
        public readonly List<string> Notes = new List<string>();
        /// <summary>A place that was reached, see RoverPlaces. 0 is none. The director sets it back.</summary>
        public int Arrived;
        public bool ArrivedBack;
        /// <summary>A wheel was repaired by the kerbal who is outside now.</summary>
        public bool FixedOutside;
        public double Slope { get; private set; }

        readonly RoverPlaces places = new RoverPlaces();
        readonly List<Wheel> wheels = new List<Wheel>();
        readonly List<RoverPlace> near = new List<RoverPlace>();
        Vessel ship;
        RoverRecord record;
        int parts = -1, motors, broken;
        float wheelLeft, slopeLeft, placeLeft;
        double reported;
        /// <summary>Wheels with a motor, on a rover or on what the ship carries.</summary>
        public int Motors { get { return motors; } }
        bool wasDriving, driveNoted;

        public RoverReader() { GameEvents.onWheelRepaired.Add(OnRepaired); }
        public void Dispose() { GameEvents.onWheelRepaired.Remove(OnRepaired); }

        static FlightLogBook Book { get { return FlightLogModule.Current != null ? FlightLogModule.Current.book : null; } }

        /// <summary>For the debug overlay, empty when this is no rover.</summary>
        public string Status
        {
            get
            {
                if (record == null || !watch.IsRover) return "";
                return "\nrover: " + (watch.Rolled ? "rolled over" : watch.Driving ? "driving" : "stands") + ", " + (watch.Drive / 1000).ToString("0.00") + " km this drive, "
                     + (record.driven / 1000).ToString("0.0") + " km in all, " + watch.Broken + " of " + watch.Wheels + " wheels broken";
            }
        }

        /// <summary>m driven since the last question, for the flight log.</summary>
        public double TakeDriven()
        {
            double all = record != null ? record.driven : 0, d = all - reported;
            reported = all;
            return d > 0 ? d : 0;
        }

        void Switch(Vessel v)
        {
            ship = v;
            parts = -1;
            motors = broken = 0;
            wheels.Clear();
            Moments.Clear();
            Notes.Clear();
            Arrived = 0;
            wheelLeft = slopeLeft = placeLeft = 0f;
            Slope = double.NaN;
            wasDriving = driveNoted = false;
            places.Reset();
            string id = v != null ? v.id.ToString("N") : "";
            Take((Book != null ? Book.FindRover(id) : null) ?? new RoverRecord { id = id });
        }

        void Take(RoverRecord r) { record = r; reported = r.driven; watch.Reset(r); }

        /// <summary>Every physics tick. True when the ship counts as a rover.</summary>
        public bool Tick(Vessel v, ref FlightSample s, float dt, Tuning tu)
        {
            try { return Look(v, ref s, dt, tu); }
            catch (Exception e) { Log.Exception("RoverReader.Tick", e); return false; }
        }

        bool Look(Vessel v, ref FlightSample s, float dt, Tuning tu)
        {
            if (v == null || !s.valid || s.eva) { if (ship != null) Switch(null); return false; }
            if (!ReferenceEquals(v, ship)) Switch(v);
            bool marked = v.vesselType == VesselType.Rover;
            if (!v.packed && v.parts.Count != parts) FindWheels(v);
            // on the pad or the runway nothing happened yet, and a packed ship stands still
            if (v.packed || v.situation == Vessel.Situations.PRELAUNCH) return marked;

            if ((wheelLeft -= dt) <= 0f)
            {
                wheelLeft = WheelTime;
                RoverRecord saved = Book != null ? Book.FindRover(record.id) : null;
                if (saved != null && !ReferenceEquals(saved, record)) Take(saved);
                broken = 0;
                foreach (Wheel w in wheels) if (w.damage != null && w.damage.isDamaged) broken++;
            }
            if (!marked && motors == 0) return false;
            bool down = v.situation == Vessel.Situations.LANDED;
            if (watch.Driving && (slopeLeft -= dt) <= 0f)
            {
                slopeLeft = SlopeEvery;
                Slope = down && v.mainBody.pqsController != null ? ChatterDirector.SlopeAt(v, v.CoMD) : double.NaN;
            }
            int touching = 0;
            foreach (Wheel w in wheels) if (w.roll != null && w.roll.isGrounded) touching++;
            Transform t = v.transform;
            Vector3 up = t.InverseTransformDirection((Vector3)v.upAxis);
            Vector3 way = t.InverseTransformDirection((Vector3)Vector3d.Exclude(v.upAxis, v.srf_velocity));
            watch.FastSpeed = tu.roverFastSpeed;
            watch.FastTime = tu.roverFastSec;
            watch.JumpTime = tu.roverAirSec;
            watch.SlopeAngle = tu.roverTiltDeg * 2 / 3;
            watch.IdleTime = tu.roverIdleSec;
            bool fresh = record.lastDrove < 0 || Planetarium.GetUniversalTime() - record.lastDrove > RoverWatch.LongStop;
            bool was = watch.IsRover;
            RoverMoment m = watch.Update(new RoverInput
            {
                marked = marked, plane = s.plane || s.planeCraft,
                mayBe = v.vesselType == VesselType.Ship || v.vesselType == VesselType.Lander || v.vesselType == VesselType.Probe,
                wheels = wheels.Count, motors = motors, touching = touching, broken = broken, down = down, thrust = s.thrust || (s.rotorLift && !s.landed),
                speed = s.srfSpeed, vs = s.vs, gravity = s.gravity, height = s.h, rough = s.roverRough, slope = Slope,
                ux = up.x, uy = up.y, uz = up.z, vx = way.x, vy = way.y, vz = way.z, ut = Planetarium.GetUniversalTime(),
            }, dt);
            if (watch.IsRover != was) Log.Info("Rover: " + Names.Of(v) + (watch.IsRover ? " counts as a rover, " + motors + " of " + wheels.Count + " wheels have a motor" : " is no rover any more"));
            if (watch.IsRover && Book != null) Book.Keep(record);
            if (m != RoverMoment.None) Happened(m, ref s);

            if (watch.Driving && !wasDriving) { driveNoted = false; FindPlaces(v); places.Start(record, near, fresh); placeLeft = PlaceTime; }
            if (!watch.Driving && wasDriving && watch.IsRover && watch.Drive >= RoverWatch.StartDrive)
                Log.Info("Rover: end of a drive of " + (watch.Drive / 1000).ToString("0.00") + " km, top speed " + watch.TopSpeed.ToString("0.0") + " m/s, longest jump "
                         + watch.LongestJump.ToString("0.0") + " s, steepest ground " + watch.Steepest.ToString("0") + " degrees, roughest " + watch.Roughest.ToString("0.0") + ", " + (record.driven / 1000).ToString("0.0") + " km in all");
            wasDriving = watch.Driving;
            if (watch.IsRover && watch.Driving)
            {
                if (!driveNoted && watch.Drive >= 300) { driveNoted = true; Notes.Add("drive"); }
                if ((placeLeft -= dt) <= 0f)
                {
                    placeLeft = PlaceTime;
                    double home = FindPlaces(v);
                    bool back;
                    int kind = places.Update(record, near, home, watch.Drive, s.srfSpeed, out back);
                    if (kind != 0) { Arrived = kind; ArrivedBack = back; Log.Info("Rover: " + (back ? "back where it set off" : "arrived") + ", kind " + kind); }
                }
            }
            return watch.IsRover;
        }

        void Happened(RoverMoment m, ref FlightSample s)
        {
            while (Moments.Count > 5) Moments.Dequeue();
            Moments.Enqueue(m);
            switch (m)
            {
                case RoverMoment.Wheel: Notes.Add("wheel"); break;
                case RoverMoment.Fixed: Notes.Add("wheel_fixed"); break;
                case RoverMoment.Rolled: Notes.Add("rolled"); break;
                case RoverMoment.Upright: Notes.Add("upright"); break;
                case RoverMoment.Jump: Notes.Add("jump"); break;
            }
            Log.Info("Rover: " + m.ToString().ToLowerInvariant() + " at " + s.srfSpeed.ToString("0.0") + " m/s, rough " + s.roverRough.ToString("0.0") + ", slope " + Slope.ToString("0")
                     + (m == RoverMoment.Jump ? ", " + watch.LastJump.ToString("0.0") + " s in the air" : m == RoverMoment.Mark ? ", " + watch.LastMark.ToString("0") + " km"
                        : m == RoverMoment.Wheel || m == RoverMoment.Fixed ? ", " + watch.Broken + " of " + watch.Wheels + " wheels broken" : ""));
        }

        /// <summary>The landing legs are wheels too in KSP, so those stay out.</summary>
        void FindWheels(Vessel v)
        {
            parts = v.parts.Count;
            wheels.Clear();
            motors = 0;
            foreach (Part p in v.parts)
            {
                ModuleWheelBase roll = p != null ? p.FindModuleImplementing<ModuleWheelBase>() : null;
                if (roll == null || roll.wheelType == WheelType.LEG) continue;
                var w = new Wheel { roll = roll, damage = p.FindModuleImplementing<ModuleWheelDamage>(), motor = p.FindModuleImplementing<ModuleWheelMotor>() != null };
                wheels.Add(w);
                if (w.motor) motors++;
            }
        }

        /// <summary>Flags, ships and bases on the ground nearby. Returns the distance to the one where it set off.</summary>
        double FindPlaces(Vessel v)
        {
            near.Clear();
            double home = double.PositiveInfinity;
            Vector3d me = v.GetWorldPos3D();
            List<Vessel> all = FlightGlobals.Vessels;
            for (int i = 0; i < all.Count; i++)
            {
                Vessel o = all[i];
                if (o == null || ReferenceEquals(o, v) || !ReferenceEquals(o.mainBody, v.mainBody)) continue;
                int kind = Kind(o.vesselType);
                if (kind == 0 || (kind != RoverPlaces.Flag && !o.LandedOrSplashed)) continue;
                double d = (o.GetWorldPos3D() - me).magnitude;
                if (d > PlaceReach && record.from.Length == 0) continue;
                string id = o.id.ToString("N");
                if (id == record.from) home = d;
                if (d <= PlaceReach) near.Add(new RoverPlace { id = id, kind = kind, dist = d });
            }
            return home;
        }

        static int Kind(VesselType t)
        {
            switch (t)
            {
                case VesselType.Flag: return RoverPlaces.Flag;
                case VesselType.Base: case VesselType.Station: return RoverPlaces.Base;
                case VesselType.Ship: case VesselType.Lander: case VesselType.Probe: case VesselType.Relay: case VesselType.Rover: case VesselType.Plane: return RoverPlaces.Ship;
            }
            return 0;
        }

        /// <summary>The kerbal who repairs is outside, so the rover is not the active vessel then.</summary>
        void OnRepaired(Part p)
        {
            try
            {
                ModuleWheelBase roll = p != null && p.vessel != null ? p.FindModuleImplementing<ModuleWheelBase>() : null;
                Vessel active = FlightGlobals.ActiveVessel;
                if (roll == null || roll.wheelType == WheelType.LEG || active == null || !active.isEVA) return;
                RoverRecord r = Book != null ? Book.FindRover(p.vessel.id.ToString("N")) : null;
                if (r == null) return;
                r.broken = Math.Max(0, r.broken - 1);    // so the crew does not find out again when they get back in
                FixedOutside = true;
                Notes.Add("wheel_fixed");
                Log.Info("Rover: a wheel was repaired outside, " + r.broken + " still broken");
            }
            catch (Exception e) { Log.Exception("RoverReader.OnRepaired", e); }
        }
    }
}
