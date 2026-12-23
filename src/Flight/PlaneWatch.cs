// Decides whether the active vessel flies as a plane. Pure C#, no Unity or KSP, so the offline tests can drive it.
using System;

namespace Lonapse
{
    /// <summary>What PlaneWatch needs to know in one physics tick. Speeds in m/s.</summary>
    public struct PlaneInput
    {
        public bool marked;         // the vessel type is Plane
        public bool capsule;        // the root part is a capsule or a lander cabin
        public bool mayBePlane;     // a type that says nothing about planes (Ship, Probe). Rover, Station ... never are
        public bool wings;          // a part with lift
        public bool jets;           // an engine that breathes air, running or not
        public bool thrust;         // an engine gives thrust now, solid boosters too
        public bool jetThrust;      // a jet gives thrust now
        public bool onGround;       // prelaunch, landed or splashed
        public bool inAir;          // inside an atmosphere
        public bool airless;        // the body has no atmosphere at all
        public bool noseUp;         // the nose points at the sky, like a rocket on the pad
        public double vs, srfSpeed;
    }

    /// <summary>
    /// A vessel of type Plane is a plane, the same way a Station is a station. A Ship or Probe becomes one by what it
    /// does: wings and jets lying on the ground, a takeoff along the ground, or level flight with wings and jets.
    /// Anything unsure stays a rocket.
    /// The stock cockpits make a vessel a Plane without the player choosing it. So a vessel that launches nose up
    /// counts as a rocket whatever its type says, until it flies level in the air after the launch. A gravity turn is
    /// level too, so the launch lasts until the engines stop or the vessel has left the atmosphere. Only a running jet
    /// ends it earlier: that is a plane that took off vertically.
    /// One cockpit anywhere is enough for that type. A craft that is built from a capsule did not get it from the player, so there
    /// it says nothing.
    /// Over a body without air a vessel that stands on its engines is a lander, also with a plane cockpit.
    /// </summary>
    public sealed class PlaneWatch
    {
        public const double TakeoffSpeed = 20.0;   // m/s along the ground
        public const double LevelShare = 0.5;      // climb or sink below half the speed: less than 30 degrees
        public const double SteepShare = 0.7;      // about 45 degrees
        public const double LevelTime = 5.0;       // s of level flight that end a vertical launch
        public const double LearnTime = 10.0;      // s of level flight that make an unmarked vessel a plane

        /// <summary>The vessel flies (or stands) as a plane now.</summary>
        public bool Plane { get; private set; }
        /// <summary>It is built as a plane, also while it comes down on its engines and does not count as one.</summary>
        public bool Craft { get; private set; }

        private bool learned, upright, wasOnGround, haveGround, leftAir;
        public const double LanderTime = 1.0;      // s on the engines with the nose up, over a body without air

        private double levelFor, launchOverFor, landerFor;

        public void Reset()
        {
            Plane = Craft = learned = upright = wasOnGround = haveGround = leftAir = false;
            levelFor = launchOverFor = landerFor = 0;
        }

        /// <summary>Leaving the ground along it and not straight up.</summary>
        public static bool RunwayTakeoff(double srfSpeed, double vs)
        {
            double flat = srfSpeed * srfSpeed - vs * vs;
            return flat >= TakeoffSpeed * TakeoffSpeed && Math.Abs(vs) < LevelShare * srfSpeed;
        }

        public bool Update(PlaneInput i, double dt)
        {
            if (!(dt > 0)) dt = 0;
            if (i.marked && i.capsule) { i.marked = false; i.mayBePlane = true; }
            bool left = haveGround && wasOnGround && !i.onGround;
            bool first = !haveGround;
            haveGround = true;
            wasOnGround = i.onGround;

            if (i.onGround)
            {
                levelFor = launchOverFor = landerFor = 0;
                leftAir = false;
                upright = i.noseUp;
                if (i.wings && i.jets && !i.noseUp) learned = true;
            }
            else
            {
                if (left)
                {
                    bool runway = RunwayTakeoff(i.srfSpeed, i.vs);
                    // A slow liftoff or a move off the runway can have no forward speed at all.
                    bool aircraft = Plane && i.inAir && !i.noseUp && (i.wings || i.jets || i.jetThrust);
                    upright = !runway && !aircraft;
                    // without air it is no takeoff: a cheat that puts a rocket from the pad into orbit looks the same
                    if (runway && i.inAir && (i.wings || i.jets)) learned = true;
                }
                else if (first)
                {
                    bool jet = i.inAir && i.wings && i.jets && (!i.noseUp || i.jetThrust);
                    if (jet && i.mayBePlane) learned = true;
                    upright = !jet && i.vs > SteepShare * i.srfSpeed;
                }
                bool level = i.inAir && i.srfSpeed > TakeoffSpeed && Math.Abs(i.vs) < LevelShare * i.srfSpeed;
                levelFor = level ? levelFor + dt : 0;
                if (!i.inAir) leftAir = true;
                launchOverFor = level && (!i.thrust || i.jetThrust || leftAir) ? launchOverFor + dt : 0;
                if (launchOverFor >= LevelTime) upright = false;
                landerFor = i.airless && i.noseUp && i.thrust ? landerFor + dt : 0;
                if (landerFor >= LanderTime) upright = true;
                if (levelFor >= LearnTime && i.wings && i.jets) learned = true;
            }
            if (!i.mayBePlane || (!i.wings && !i.jets)) learned = false;
            Craft = i.marked || learned;
            Plane = Craft && !upright;
            return Plane;
        }
    }
}
