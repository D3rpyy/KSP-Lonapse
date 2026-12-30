// Small judges of the flight: a ship that falls over after the landing, a fall without fuel, an engine that nobody lights
// after a separation, low flight, a plane in steady cruise and how long a time warp runs. Pure C#, no Unity or KSP, so the
// offline tests can fly them. ChatterDirector.FlightTalk reads the ship and plays the lines.
// All limits are reasoned starting values. They are not tuned in the game.
using System;

namespace Lonapse
{
    /// <summary>When a line about the time warp may come. Short warps get none.</summary>
    public sealed class WarpTalk
    {
        public const double FirstAfter = 25, Gap = 90;   // real seconds
        double warpFor, quiet = Gap;

        /// <summary>The warp runs long enough to talk about it.</summary>
        public bool Long { get { return warpFor >= FirstAfter; } }
        public bool Due { get { return Long && quiet >= Gap; } }

        public void Update(bool warp, double realDt)
        {
            if (!(realDt > 0)) return;
            quiet += realDt;
            warpFor = warp ? warpFor + realDt : 0;
        }

        public void Said() { quiet = 0; }
    }

    public struct TipInput
    {
        public bool onGround;
        public bool counts;        // a lander. Not a rover, a plane in air or a capsule that came down on a parachute
        public double height;
        public double x, y, z;     // straight up, seen from the ship
    }

    /// <summary>A ship that landed and then fell over, also some time after the landing.</summary>
    public sealed class TipWatch
    {
        public const double Fell = 40, Level = 20;       // degrees away from how it touched down
        public const double WatchTime = 300;             // s after the landing in which a fall still belongs to it
        public const double Flown = 20;                  // m, lower is a bounce
        public const int Lines = 3;                      // the call and two more
        const double FirstIn = 1, SecondIn = 22, ThirdIn = 45;

        bool air, known;
        double x, y, z, groundFor, overFor, upFor, next;

        public bool Tipped { get; private set; }
        /// <summary>Lines about this fall so far.</summary>
        public int Said { get; private set; }

        public void Reset()
        {
            air = known = Tipped = false;
            Said = 0;
            groundFor = overFor = upFor = next = 0;
        }

        /// <summary>True while a line is due. Call Spoke after it.</summary>
        public bool Update(TipInput i, double dt)
        {
            if (!(dt > 0) || double.IsNaN(i.x + i.y + i.z)) return false;
            if (!i.onGround)
            {
                if (i.height > Flown) { Reset(); air = true; }
                return false;
            }
            if (air)
            {
                air = false;
                known = i.counts;
                x = i.x; y = i.y; z = i.z;
            }
            if (!known) return false;
            groundFor += dt;
            double tilt = Angle(x, y, z, i.x, i.y, i.z);
            if (!Tipped)
            {
                overFor = tilt > Fell ? overFor + dt : 0;
                if (overFor < 0.7 || groundFor > WatchTime) return false;
                Tipped = true;
                Said = 0;
                next = FirstIn;
            }
            upFor = tilt < Level ? upFor + dt : 0;
            if (upFor > 3) { Tipped = false; overFor = upFor = 0; groundFor = Math.Min(groundFor, WatchTime / 2); return false; }
            next -= dt;
            return Said < Lines && next <= 0;
        }

        public void Spoke() { Said++; next = Said == 1 ? SecondIn : ThirdIn; }

        static double Angle(double ax, double ay, double az, double bx, double by, double bz)
        {
            double n = Math.Sqrt((ax * ax + ay * ay + az * az) * (bx * bx + by * by + bz * bz));
            if (!(n > 0)) return 0;
            return Math.Acos(Math.Max(-1, Math.Min(1, (ax * bx + ay * by + az * bz) / n))) * 180 / Math.PI;
        }
    }

    public struct FuelInput
    {
        public bool ready;           // physics runs
        public bool engines;         // an engine is aboard
        public bool usable;          // one of them still has something to burn, in any stage
        public bool safe;            // on the ground, in an orbit that holds, on its way home to a parachute, or a plane
        public double height, vs, gravity;
        public double airHeight;     // m above the atmosphere, 0 inside it or without one
    }

    /// <summary>A ship that can not stop itself, without fuel or without an engine, and is not safe either.</summary>
    public sealed class FuelWatch
    {
        public const double LastPart = 45, LastGap = 4.5;   // s to the ground in which they only scream, and between two lines
        public const double Harmless = 15;   // m/s at the ground. A small drop is no reason to scream
        double dryFor, sinceLine, gap;
        bool said;

        public bool Active { get; private set; }
        /// <summary>0 to 1, how scared the crew is. It grows while the ground or the air comes closer.</summary>
        public double Fear { get; private set; }
        public int Follow { get; private set; }

        public FuelWatch() { Reset(); }

        public void Reset()
        {
            Active = said = false;
            dryFor = sinceLine = Fear = 0;
            gap = 12;
            Follow = 0;
        }

        /// <summary>Somebody already said that the fuel is gone, so only the follow-up talk is left.</summary>
        public void Known() { if (!said) { said = true; sinceLine = 0; } }

        /// <summary>The first call, or the talk after it, is due. roll: 0 to 1 for the next gap.</summary>
        public bool Update(FuelInput i, double dt)
        {
            if (!i.ready || !(dt > 0)) return false;
            if (i.usable || i.safe) { if (Active || dryFor > 0) Reset(); return false; }
            if (!Active)
            {
                // without an engine aboard a climb may be the plan, so they only worry on the way down
                bool bad = Impact(i) > Harmless && (i.engines || i.vs < -3);
                dryFor = bad ? dryFor + dt : 0;
                if (dryFor < (i.engines ? 1 : 2)) return false;
            }
            Active = true;
            sinceLine += dt;
            double left = TimeLeft(i);
            Fear = 0.6 + 0.4 * Math.Max(0, Math.Min(1, (300 - left) / 285));
            if (!said) return true;
            return sinceLine >= (left < LastPart ? LastGap : left < 60 ? Math.Min(gap, 12) : gap);
        }

        public bool First { get { return Active && !said; } }

        public void Spoke(double left, double roll)
        {
            if (said) Follow++;
            said = true;
            sinceLine = 0;
            // a fall that takes hours does not need a line every twenty seconds
            gap = (18 + 10 * roll) * (left < 600 ? 1 : Math.Min(6, 1 + Follow * 0.6));
        }

        /// <summary>m/s at the ground when nothing slows the ship.</summary>
        public static double Impact(FuelInput i) { return Math.Sqrt(i.vs * i.vs + 2 * Math.Max(0, i.gravity) * Math.Max(0, i.height)); }

        /// <summary>Seconds until the ground, or until the air when the ship is still above it. Drag is left out.</summary>
        public static double TimeLeft(FuelInput i)
        {
            double g = Math.Max(0.01, i.gravity), h = Math.Max(0, i.airHeight > 0 ? i.airHeight : i.height);
            return (i.vs + Math.Sqrt(i.vs * i.vs + 2 * g * h)) / g;
        }
    }

    public struct StrandInput
    {
        public bool ready;        // in space on a path that does not come down, or on the ground of another world
        public bool canMove;      // an engine or RCS still has something to burn
        public bool helpNear;     // another ship close by
        public bool counts;       // not a station, a base, or a probe that was never meant to come back
        public double after;      // s before they notice. Longer after a good landing, that comes first
    }

    /// <summary>What is in reach of a crew that lost its ship, from bad to good.</summary>
    public enum Haven { None, Dark, Shelter, Ride }

    /// <summary>Whether another ship or a base is any help.</summary>
    public static class HavenRules
    {
        public const double Range = 10000;     // m
        public const double SpaceSpeed = 30;   // m/s, in space a ship that rushes by is no help

        /// <summary>room: free places in a cabin. A command seat is no place to live in, and nobody is left behind.</summary>
        public static Haven Judge(int room, int need, bool flies, bool power)
        {
            if (room < Math.Max(1, need)) return Haven.None;
            return flies ? Haven.Ride : power ? Haven.Shelter : Haven.Dark;
        }

        public static bool Better(Haven a, double distA, Haven b, double distB)
        {
            return a != Haven.None && (a != b ? a > b : distA < distB);
        }

        /// <summary>Whether it can leave the ground. push in kN, mass in t. Whether the fuel lasts until home is not known.</summary>
        public static bool Flies(double push, double mass, double gravity) { return push > 0 && push > mass * gravity; }

        /// <summary>A last drop is no fuel, and no power.</summary>
        public static bool Filled(double amount, double max) { return max > 0 && amount > 0.01 * max; }
    }

    /// <summary>A ship comes in from far away and lands. A short hop next to its own crew is no rescue.</summary>
    public sealed class ArrivalWatch
    {
        public const double Near = 1000;       // m between the ship and the ones who wait
        public const double FromHigh = 1000;   // m, a hop stays below it
        const double Settled = 3;              // s on the ground
        bool came;
        double downFor;

        public void Reset() { came = false; downFor = 0; }

        /// <summary>It came from far away and did not stand still yet.</summary>
        public bool Coming { get { return came; } }

        /// <summary>It is at another world now, so it did not start here.</summary>
        public void OtherBody() { came = true; }

        /// <summary>True once per landing.</summary>
        public bool Update(bool down, double height, double dt)
        {
            if (!(dt > 0)) return false;
            if (!down) { downFor = 0; came |= height > FromHigh; return false; }
            downFor += dt;
            if (!came || downFor < Settled) return false;
            came = false;
            return true;
        }
    }

    public enum StrandCall { None, Open, Talk, Bridge }

    /// <summary>How much speed a ship still needs to get home, so a little RCS fuel does not count as a way back.</summary>
    public static class WayHome
    {
        /// <summary>m/s to leave the body from here, or from the lowest point of the orbit where that is cheaper. a is negative on an
        /// escape, that costs nothing. All distances from the center, in m.</summary>
        public static double Escape(double mu, double r, double pe, double lowest, double a)
        {
            if (!(mu > 0) || !(r > 0) || a < 0) return 0;
            double here = Gap(mu, r, a);
            return pe > lowest ? Math.Min(here, Gap(mu, pe, a)) : here;
        }

        static double Gap(double mu, double r, double a) { return Math.Max(0, Math.Sqrt(2 * mu / r) - Math.Sqrt(Math.Max(0, mu * (2 / r - 1 / a)))); }

        /// <summary>m/s at the highest point to bring the lowest one down to the air. 0 when it is there already.</summary>
        public static double Lower(double mu, double ap, double pe, double air)
        {
            if (pe <= air) return 0;
            if (!(mu > 0) || !(ap >= pe)) return double.PositiveInfinity;   // it flies past
            return Math.Sqrt(2 * mu * (1 / ap - 1 / (ap + pe))) - Math.Sqrt(2 * mu * (1 / ap - 1 / (ap + air)));
        }

        /// <summary>An engine with less than this left is as good as empty.</summary>
        public const double Drops = 30;     // m/s

        /// <summary>Whether the ship can still do something about its path. needs is the speed that brings it home, NaN when that is not
        /// known. engine and rcs are the speed they still give.</summary>
        public static bool CanMove(bool burns, bool usable, double engine, bool rcsFuel, double rcs, bool down, double needs)
        {
            if (burns || usable && (down || !(engine < Drops))) return true;
            return !down && (usable || rcsFuel) && !(rcs + (usable ? engine : 0) < needs);
        }

        /// <summary>m/s that the fuel gives. mass and fuel in t.</summary>
        public static double Speed(double mass, double fuel, double isp)
        {
            return mass > 0 && fuel > 0 && fuel < mass && isp > 0 ? isp * 9.81 * Math.Log(mass / (mass - fuel)) : 0;
        }
    }

    /// <summary>No way to come back. First the crash gets its talk, when there was one. Then they talk about the rescue, and
    /// after a few minutes one exchange leads back to the normal chatter.</summary>
    public sealed class StrandWatch
    {
        // Leave the final descent to the fuel warnings and screams.
        public static bool LongFall(bool home, bool inSpace, double seconds)
        {
            return !home && inSpace && seconds > 2 * FuelWatch.LastPart;
        }

        public const int Talks = 6;               // exchanges about the rescue before the bridge
        public const double LongEnough = 420;     // s, also when nobody could talk
        double time, next, talked;
        bool done;

        public bool Stranded { get; private set; }
        public int Said { get; private set; }
        /// <summary>They talk about it now, so there is no small talk.</summary>
        public bool Busy { get { return Stranded && !done; } }
        public bool Done { get { return done; } }

        public void Reset() { Stranded = done = false; Said = 0; time = next = talked = 0; }

        /// <summary>It had an engine at some point.</summary>
        public bool HadEngines;

        /// <summary>Another ship: nothing of the old one counts.</summary>
        public void NewShip() { Reset(); HadEngines = false; }

        /// <summary>Whether a ship can be stranded at all. stays: a station, a base or a relay, they belong where they are. A
        /// probe counts when it had an engine and is in space, a satellite without one is just fine.</summary>
        public bool Counts(bool stays, bool rover, bool wreck, bool probe, bool down)
        {
            return !stays && (!rover || wreck) && (!probe || wreck || (HadEngines && !down));
        }

        /// <summary>This ship had its talk already, also before a switch to another one.</summary>
        public void Known() { done = true; }

        // A missing scene should not cost a turn or trigger a search on every frame.
        public void Retry() { next = 3; }

        public bool LandingReply(bool landed, bool eva)
        {
            return landed && !eva && Said == 1;
        }

        /// <summary>What is due. hold: a crash or something else has the air, the time before they notice runs on.</summary>
        public StrandCall Update(StrandInput i, bool hold, double dt)
        {
            if (!(dt > 0)) return StrandCall.None;
            if (!i.ready || !i.counts || i.canMove || i.helpNear) { Reset(); return StrandCall.None; }
            time += dt;
            if (time < i.after) return StrandCall.None;
            Stranded = true;
            if (done || hold) return StrandCall.None;
            talked += dt;
            if (talked > LongEnough) { done = true; return StrandCall.None; }
            next -= dt;
            return next > 0 ? StrandCall.None : Said == 0 ? StrandCall.Open : Said <= Talks ? StrandCall.Talk : StrandCall.Bridge;
        }

        /// <summary>roll: 0 to 1.</summary>
        public void Spoke(StrandCall c, double roll)
        {
            Said++;
            next = 16 + 10 * roll;
            if (c == StrandCall.Bridge) done = true;
        }
    }

    public struct EngineInput
    {
        public bool ready;           // in flight, physics runs, not in an orbit that holds
        public int stage, parts;
        public bool running;         // an engine gives thrust
        public bool canLight;        // an engine is there, off, with fuel
        public bool wanted;          // the ship falls or the throttle is open. A coast to the top of the path is planned
    }

    /// <summary>The old stage is gone and nobody lights the next engine.</summary>
    public sealed class EngineWatch
    {
        public const double After = 4.5, StillNews = 60;
        public const int Lines = 3;
        int stage = int.MinValue, parts = -1, said;
        double stageAt, time, droppedAt = -1, offFor, next;

        /// <summary>It waits for an engine now.</summary>
        public bool Waiting { get; private set; }

        public void Reset() { stage = int.MinValue; parts = -1; said = 0; droppedAt = -1; offFor = 0; Waiting = false; }

        /// <summary>True while a line is due. Call Spoke after it.</summary>
        public bool Update(EngineInput i, double dt)
        {
            if (!(dt > 0)) return false;
            time += dt;
            if (stage != int.MinValue && i.stage < stage) stageAt = time;
            if (stage != int.MinValue && parts > i.parts && i.stage <= stage && time - stageAt < 2) { droppedAt = time; said = 0; offFor = 0; }
            stage = i.stage;
            parts = i.parts;
            if (!i.ready || i.running || !i.canLight) { if (i.running || !i.ready) droppedAt = -1; offFor = 0; Waiting = false; return false; }
            Waiting = false;
            if (droppedAt < 0 || (said == 0 && time - droppedAt > StillNews)) return false;
            offFor = i.wanted ? offFor + dt : 0;
            // asked often enough, so on a long fall the small talk may come back
            if (!i.wanted || said >= Lines) return false;
            Waiting = true;
            if (said == 0) return offFor >= After;
            next -= dt;
            return said < Lines && next <= 0;
        }

        public void Spoke() { said++; next = said == 1 ? 25 : 50; }
    }

    public struct SteadyInput
    {
        public bool plane, onGround, warning, approach, engineOut, thrust;
        public double height, vs, speed, bank, load;   // bank in degrees, load 1 in level flight
        public double fuel;                            // 0 to 1
    }

    /// <summary>A plane that flies level and has nothing to worry about. Only then its crew may joke under 10 km. A small bump
    /// does not end it, a dive, a warning, an engine or the approach does at once.</summary>
    public sealed class SteadyPlane
    {
        public const double After = 10, BumpTime = 4, MinHeight = 150, MinFuel = 0.1;
        double fine, rough;

        public bool Steady { get; private set; }

        public void Reset() { Steady = false; fine = rough = 0; }

        public bool Update(SteadyInput i, double dt)
        {
            bool over = !i.plane || i.onGround || i.warning || i.approach || i.engineOut || i.height < MinHeight || i.fuel < MinFuel
                        || i.vs < -Math.Max(12, i.speed * 0.2) || i.bank > 60;
            if (over) { Reset(); return false; }
            if (!(dt > 0)) return Steady;
            bool level = i.thrust && Math.Abs(i.vs) <= Math.Max(5, i.speed * 0.06) && i.bank <= 30 && i.load > 0.6 && i.load < 1.5;
            if (level) { fine += dt; rough = Math.Max(0, rough - dt); }
            else { rough += dt; if (!Steady) fine = 0; }
            if (rough > BumpTime) Reset();
            else if (fine >= After) Steady = true;
            return Steady;
        }
    }

    public enum LowCall { None, Climb, Fall }

    /// <summary>Low over the ground and not in an orbit: no small talk, but words about the climb or the fall.</summary>
    public sealed class LowWatch
    {
        public const double Ceiling = 10000, Margin = 500, Moving = 8, FirstIn = 8;
        double wait = FirstIn;
        int said;
        LowCall way;

        /// <summary>No small talk now.</summary>
        public bool Low { get; private set; }

        public void Reset() { Low = false; wait = FirstIn; said = 0; way = LowCall.None; }

        /// <summary>counts: in flight and not in an orbit that holds, on EVA, a rover or a plane in steady cruise.</summary>
        public LowCall Update(bool counts, double height, double vs, double dt)
        {
            if (!counts || double.IsNaN(height) || height > Ceiling + (Low ? Margin : 0)) { Reset(); return LowCall.None; }
            Low = true;
            LowCall now = vs > Moving ? LowCall.Climb : vs < -Moving ? LowCall.Fall : LowCall.None;
            if (now != LowCall.None && now != way)
            {
                if (way != LowCall.None) said = 0;
                way = now;
                wait = Math.Max(wait, FirstIn);
            }
            if (dt > 0) wait -= dt;
            return wait <= 0 ? now : LowCall.None;
        }

        /// <summary>rate is the radio amount, roll 0 to 1. It gets quieter when the low flight takes long.</summary>
        public void Spoke(double rate, double roll)
        {
            said++;
            double n = (26 + 16 * roll) / Math.Sqrt(Math.Max(0.25, Math.Min(4, rate)));
            wait = Math.Max(14, n) * (said > 4 ? 2 : 1);
        }
    }
}
