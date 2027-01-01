// Decides when the cockpit warnings of a plane play. Pure C#, no Unity or KSP, so the offline tests can fly planes
// through it. CockpitWarnings reads the vessel and plays the sounds.
// The limits are starting values from reasoning and simulated flights. They are not tuned in the game.
using System;

namespace Lonapse
{
    /// <summary>Every warning, the most urgent first. The height callouts come last, highest first.</summary>
    public enum PlaneWarning
    {
        None, PullUp, Stall, Terrain, Sinking, Wheels, BankAngle, Traffic,
        Height500, Height100, Height50, Height40, Height30, Height20, Height10
    }

    public enum GearState { None, Up, Down }

    /// <summary>One moment of the flight. Meters, m/s, degrees and seconds.</summary>
    public struct WarningInput
    {
        public bool plane;          // PlaneWatch
        public bool ready;          // physics runs: loaded, off rails, not an EVA kerbal
        public bool onGround;       // prelaunch, landed or splashed
        public bool inAir;          // inside an atmosphere
        public bool overWater;      // the surface below is the sea
        public bool noseUp;         // the nose points more than 45 degrees up
        public bool chute;          // a parachute is open
        public bool reentry;        // the flight phase is reentry
        public bool farWings;       // Ferram Aerospace Research wings stall earlier than stock ones
        public bool trafficNear;    // another vessel comes dangerously close
        public GearState gear;
        public double height;       // wheels above the ground, a building or the sea
        public double vs, speed, mach;
        public double alpha;        // nose against the direction of flight, positive is nose high
        public double bank;         // 0 level, 180 upside down
        public double load;         // felt G in units of the local gravity, 1 in level flight
        public double gravity;      // local gravity, m/s2
        public double thrustLift;   // upward engine thrust divided by the weight, 1 hovers
        public bool rotorLift;      // a helicopter: the rotor carries it, not wings
        public double wallTime;     // s until the flight path meets steep ground or a building, infinity for none
        public int controlPoint;    // id of the part and transform the vessel is controlled from

        /// <summary>No reading. A new struct has 0 s to the wall, and that reads as a crash right now.</summary>
        public static WarningInput None { get { return new WarningInput { wallTime = double.PositiveInfinity }; } }

        /// <summary>s until it flies into something, 0 for nothing. On short final the steep thing ahead is a hangar or the
        /// end of the runway.</summary>
        public double WallAhead
        {
            get { return plane && ready && !onGround && wallTime > 0 && wallTime < 10 && !(gear == GearState.Down && height < 30) ? Math.Max(0.01, wallTime) : 0; }
        }
    }

    public sealed class PlaneWarnings
    {
        public const double StartQuiet = 3.0;      // s of silence after a load or a vessel switch
        public const double TakeoffQuiet = 2.0;    // s in the air before anything may sound, also after a bounce
        public const double ClimbedHeight = 60.0;  // a flight has to get this high before it can be a landing
        public const double MinSpeed = 25.0;       // slower than this the wings do not carry the plane
        public const double HoverSpeed = 60.0;     // below this, upward thrust means a vertical landing
        public const double LandingSink = 10.0;    // wheels down: an approach sinks, and the wheels can take a hard landing
        public const double BellySink = 6.0;
        public const double WallPull = 4, WallSoon = 8;   // s to a slope or wall: pull up now, or only look out
        public const double HeightWait = 1.0;      // s a height may wait for a warning to end
        public static readonly double[] Heights = { 500, 100, 50, 40, 30, 20, 10 };   // meters, or feet with Feet on
        public const double FootLength = 0.3048;

        /// <summary>The stick shaker should run.</summary>
        public bool Rattle { get; private set; }
        /// <summary>The most urgent warning that is true now, None for a height callout.</summary>
        public PlaneWarning Active { get; private set; }

        /// <summary>Read the same numbers in feet. A switch in flight starts over, so no height that is long past is said.</summary>
        public bool Feet
        {
            get { return feet; }
            set { if (feet == value) return; feet = value; waiting = PlaneWarning.None; Array.Clear(armed, 0, armed.Length); }
        }
        private bool feet;

        private double sinceReset, airTime, trusted;
        /// <summary>The wings do not carry the plane anymore, also while a more urgent warning sounds.</summary>
        public bool Stalled { get { return stallFor >= 0.7; } }
        private double pullFor, pullOff, stallFor, rattleFor, sinkFor, terrainFor, wheelsFor, bankFor;
        private bool pull, climbed, trafficSaid;
        private int wheelsSaid, bankSaid, control;
        private bool haveControl;
        private PlaneWarning waiting;   // a height that was passed while a warning sounded
        private double waited;
        private readonly bool[] armed = new bool[Heights.Length];
        private readonly double[] quiet = new double[(int)PlaneWarning.Height500];   // real s until the warning may repeat

        public void Reset()
        {
            sinceReset = 0;
            haveControl = false;
            trusted = 0;
            trafficSaid = false;
            Array.Clear(quiet, 0, quiet.Length);
            EndFlight();
        }

        private void EndFlight()
        {
            airTime = pullFor = pullOff = stallFor = rattleFor = sinkFor = terrainFor = wheelsFor = bankFor = 0;
            pull = climbed = Rattle = false;
            wheelsSaid = bankSaid = 0;
            Active = waiting = PlaneWarning.None;
            Array.Clear(armed, 0, armed.Length);
        }

        /// <summary>Height below which a sinking plane has to pull up now: 1.5 s to react, then a pull of 1 G more than
        /// level flight. A wing that carries the plane in thin air on Duna can pull that too, so the local gravity
        /// makes the limit fit every planet. With the wheels down the pilot is landing and already knows the ground is
        /// near, so it waits longer.</summary>
        public static double PullUpHeight(double sink, double gravity, bool landing = false)
        {
            double g = Math.Max(0.5, gravity);
            return Math.Min(4000, landing ? sink * 0.8 + sink * sink / (3 * g) : sink * 1.5 + sink * sink / (2 * g));
        }

        /// <summary>Height below which the sink rate gets a calm warning.</summary>
        public static double SinkingHeight(double sink, double gravity, bool landing = false)
        {
            double g = Math.Max(0.5, gravity);
            return Math.Min(6000, landing ? sink * 2 + sink * sink / (2 * g) : sink * 4 + sink * sink / g);
        }

        /// <summary>Most a plane standing on its wheels can measure above the ground, past its lowest part, m.</summary>
        public const double RestSlack = 10;

        /// <summary>A height read while KSP says the plane stands still on the ground can serve as its height at rest.
        /// Mods that move a ship through the air (an air launch in RP-1 for one) leave it flagged as landed for a moment,
        /// kilometers up. That reading must not count, or every height after it comes out that much too low.</summary>
        public static bool RestHeightValid(double height, double drop)
        {
            return !double.IsNaN(height) && height <= Math.Max(0, drop) + RestSlack;
        }

        /// <summary>The bank that gets a warning: 35 degrees near the ground, 60 from 150 m up, none above 300 m.</summary>
        public static double BankLimit(double height)
        {
            if (height > 300) return double.PositiveInfinity;
            double t = Math.Max(0, Math.Min(1, (height - 10) / 140));
            return 35 + 25 * t;
        }

        private static double Held(double time, bool on, double dt) { return on ? time + dt : 0; }

        /// <summary>One frame. dt is game time, realDt real time, playing the warning that sounds now. Returns the
        /// warning to start, None for nothing. A more urgent warning may cut off the one that plays.</summary>
        public PlaneWarning Update(WarningInput i, double dt, double realDt, PlaneWarning playing)
        {
            if (!(dt > 0)) dt = 0;
            if (!(realDt > 0)) realDt = 0;
            for (int k = 0; k < quiet.Length; k++) if (quiet[k] > 0) quiet[k] -= realDt;
            sinceReset += realDt;

            if (!i.plane || !i.ready || i.onGround || double.IsNaN(i.height) || double.IsNaN(i.vs) || double.IsNaN(i.speed))
            {
                EndFlight();
                return PlaneWarning.None;
            }
            airTime += dt;
            if (i.height > ClimbedHeight) climbed = true;

            // Controlled from a docking port on the roof, the "nose" points at the sky. The nose only counts after the
            // plane has really flown along it for a moment.
            if (!haveControl || control != i.controlPoint) { haveControl = true; control = i.controlPoint; trusted = 0; }
            if (i.speed > 30 && Math.Abs(i.alpha) < 12) trusted = Math.Min(2, trusted + dt);
            bool noseKnown = trusted >= 2;

            double sink = -i.vs;
            bool quietStart = sinceReset < StartQuiet || airTime < TakeoffQuiet;
            // a vertical landing on engines, belly or tail first, is meant to sink slowly without wings
            bool vertical = (i.thrustLift > 0.6 && i.speed < HoverSpeed) || (i.noseUp && i.thrustLift > 0.3);
            bool wings = i.inAir && i.speed > MinSpeed && !vertical && !i.chute;

            // Without air only the engines can stop the fall. A burn that already slows it down is a landing, and so is
            // coming down on the tail with the legs out.
            bool vacuum = !i.inAir && i.thrustLift <= 1 && !(i.noseUp && i.gear == GearState.Down);
            bool warnGround = wings || vacuum;

            bool landing = i.gear != GearState.Up;   // wheels down, or wheels that are always down
            double floor = landing ? LandingSink : BellySink;
            bool dive = warnGround && sink > floor && i.height < PullUpHeight(sink, i.gravity, landing);
            // a wall ahead on short final is the end of the runway or a hangar next to it
            bool shortFinal = i.gear == GearState.Down && i.height < 30;
            bool wall = warnGround && i.speed > 40 && i.wallTime < WallPull && !shortFinal;
            // Without air the height to stop in is large. With more than some seconds left it is a look out, not a pull up.
            bool early = dive && vacuum && i.height > sink * WallSoon;
            dive &= !early;
            pullFor = Held(pullFor, dive || wall, dt);
            pullOff = Held(pullOff, !(dive || wall), dt);
            if (pullFor >= 0.3) pull = true;
            else if (pullOff >= 0.5 || !warnGround || (sink < 0 && !wall)) pull = false;   // climbing away is what it asked for

            // on an approach the hills before the runway are no surprise, there only pull up is left
            terrainFor = Held(terrainFor, early || (warnGround && i.speed > 40 && i.wallTime >= WallPull && i.wallTime < WallSoon
                                          && !(i.gear == GearState.Down && i.height < 150)), dt);
            sinkFor = Held(sinkFor, warnGround && sink > floor && i.height < SinkingHeight(sink, i.gravity, landing), dt);

            // Stall: nose high and the wings no longer carry. A hard turn also has the nose high, but is felt as G.
            // Supersonic and in a reentry a high nose is how you fly. A helicopter moves in any direction with its nose level,
            // so the angle says nothing there. When it falls, the sinking and pull up warnings still come.
            double shake = i.farWings ? 14 : 20, stallAt = i.farWings ? 18 : 27, a = Math.Abs(i.alpha);
            bool canStall = i.inAir && !i.rotorLift && i.speed > 15 && !vertical && !i.chute && !i.reentry && i.mach < 0.95 && i.thrustLift < 0.8
                            && noseKnown && i.load < 1.5;
            rattleFor = Held(rattleFor, canStall && (a > shake || (Rattle && a > shake - 5)), dt);
            Rattle = rattleFor >= 0.25 && !quietStart;
            bool flare = i.gear == GearState.Down && i.height < 10;
            stallFor = Held(stallFor, canStall && a > stallAt && sink > 2 && !flare, dt);

            // Wheels up and about to touch the ground. Not over the sea, a seaplane lands without wheels.
            if (i.gear != GearState.Up || i.height > 250) wheelsSaid = 0;
            wheelsFor = Held(wheelsFor, i.gear == GearState.Up && !i.overWater && climbed && airTime > 15 && !i.noseUp && !i.chute
                                        && i.mach < 0.7 && i.height < 150 && sink > 1 && i.height < sink * 30, dt);

            bool banked = wings && noseKnown && Math.Abs(i.bank) > BankLimit(i.height);
            bankFor = Held(bankFor, banked, dt);
            if (Math.Abs(i.bank) < 20) bankSaid = 0;

            if (!i.trafficNear) trafficSaid = false;

            PlaneWarning height = HeightCall(i, sink);
            if (height != PlaneWarning.None) { waiting = height; waited = 0; }
            else if (waiting != PlaneWarning.None && ((waited += dt) > HeightWait || sink < 0)) waiting = PlaneWarning.None;

            Active = pull ? PlaneWarning.PullUp : Stalled ? PlaneWarning.Stall : terrainFor >= 0.5 ? PlaneWarning.Terrain : sinkFor >= 0.5 ? PlaneWarning.Sinking
                   : wheelsFor >= 1.5 ? PlaneWarning.Wheels : bankFor >= 1 ? PlaneWarning.BankAngle
                   : i.trafficNear && wings && i.height > 100 ? PlaneWarning.Traffic : PlaneWarning.None;
            if (quietStart) { Active = PlaneWarning.None; return PlaneWarning.None; }

            if (Active != PlaneWarning.None && MaySay(Active, playing)) return Say(Active);
            // A landing call never talks over a warning or over another height. In feet they can follow faster than they are
            // spoken, then the newest one waits for the end of the word and the ones in between are left out.
            if (playing != PlaneWarning.None || (Active != PlaneWarning.None && Active <= PlaneWarning.Stall)) return PlaneWarning.None;
            height = waiting;
            waiting = PlaneWarning.None;
            return height;
        }

        private bool MaySay(PlaneWarning w, PlaneWarning playing)
        {
            if (playing != PlaneWarning.None && playing <= w) return false;   // the same or a more urgent one still sounds
            if (quiet[(int)w] > 0) return false;
            if (w == PlaneWarning.Wheels) return wheelsSaid < 3;
            if (w == PlaneWarning.BankAngle) return bankSaid < 3;
            if (w == PlaneWarning.Traffic) return !trafficSaid;
            return true;
        }

        private PlaneWarning Say(PlaneWarning w)
        {
            // counted from the start of the sound, pull up goes on as soon as the last one ended
            quiet[(int)w] = w == PlaneWarning.PullUp ? 0.5 : w == PlaneWarning.Stall ? 2.5 : w == PlaneWarning.Traffic ? 30 : 4;
            if (w == PlaneWarning.Wheels) wheelsSaid++;
            else if (w == PlaneWarning.BankAngle) bankSaid++;
            else if (w == PlaneWarning.Traffic) trafficSaid = true;
            return w;
        }

        /// <summary>The height that was just passed on the way down. A roof or a raised runway sliding under the plane can
        /// pass several at once, then only the lowest is said. With the wheels up it is no landing.</summary>
        private PlaneWarning HeightCall(WarningInput i, double sink)
        {
            int said = -1;
            bool landing = i.gear != GearState.Up && sink > 0.5 && sink < 40 && !i.noseUp && i.speed > 5;
            double height = feet ? i.height / FootLength : i.height;
            for (int k = 0; k < Heights.Length; k++)
            {
                if (height > Heights[k] * 1.5) armed[k] = true;
                else if (armed[k] && height <= Heights[k]) { armed[k] = false; if (landing) said = k; }
            }
            return said < 0 ? PlaneWarning.None : PlaneWarning.Height500 + said;
        }

        /// <summary>File name of a warning, in Sounds/warnings and in the folder for own sounds.</summary>
        public static string FileName(PlaneWarning w)
        {
            switch (w)
            {
                case PlaneWarning.PullUp: return "pull_up";
                case PlaneWarning.Stall: return "stall";
                case PlaneWarning.Terrain: return "terrain";
                case PlaneWarning.Sinking: return "sinking";
                case PlaneWarning.Wheels: return "wheels";
                case PlaneWarning.BankAngle: return "bank_angle";
                case PlaneWarning.Traffic: return "traffic";
                case PlaneWarning.None: return null;
                default: return "height_" + (int)Heights[w - PlaneWarning.Height500];
            }
        }
        public const string RattleFile = "stall_rattle";

        /// <summary>The subtitle, English like all subtitles.</summary>
        public static string Subtitle(PlaneWarning w, bool feet = false)
        {
            switch (w)
            {
                case PlaneWarning.PullUp: return "Pull up! Pull up!";
                case PlaneWarning.Stall: return "Stall! Nose down!";
                case PlaneWarning.Terrain: return "Terrain! Terrain!";
                case PlaneWarning.Sinking: return "Sinking. Sinking.";
                case PlaneWarning.Wheels: return "Too low. Wheels?";
                case PlaneWarning.BankAngle: return "Bank angle. Bank angle.";
                case PlaneWarning.Traffic: return "Traffic! Traffic!";
                case PlaneWarning.None: return null;
                default: return (int)Heights[w - PlaneWarning.Height500] + (feet ? " feet." : " meters.");
            }
        }
        public const string RattleSubtitle = "(The stick rattles: close to a stall)";

        /// <summary>Extra gain for the warnings. KSP's default sliders leave a quarter of the level while the engines
        /// roar, so the warnings make up for that. With the sliders high it is small, louder would only distort.</summary>
        public static float Boost(float gameGain)
        {
            return Math.Max(1f, Math.Min(4f, 1.5f / Math.Max(0.05f, gameGain)));
        }

        /// <summary>Another vessel counts as traffic when both keep flying like this and pass within 150 m in 20 s.
        /// Positions and speeds are the other one minus ours.</summary>
        public static bool Closing(double x, double y, double z, double vx, double vy, double vz)
        {
            double v2 = vx * vx + vy * vy + vz * vz;
            if (v2 < 100) return false;   // formation flight
            double t = -(x * vx + y * vy + z * vz) / v2;
            if (t <= 0 || t > 20) return false;
            x += vx * t; y += vy * t; z += vz * t;
            return x * x + y * y + z * z < 150 * 150;
        }
    }
}
