// When a ship has really landed and when it has really left again, and how many celebrations follow a landing. Pure C#, no
// Unity or KSP, so the offline tests can fly it. The limits are reasoned starting values.
using System;

namespace Lonapse
{
    public enum GroundMoment { None, Landed, Left }

    /// <summary>A bounce is no takeoff and a small hop is no landing to celebrate.</summary>
    public sealed class GroundWatch
    {
        /// <summary>It leaves when its path goes up this far, m. A hop to another spot stays lower.</summary>
        public const double GoneHeight = 2000;
        public const double FlownHeight = 200, LeftHeight = 80, StayTime = 5;
        /// <summary>So long on the ground and the crew really was here, s.</summary>
        public const double RealStay = 10;

        double groundFor, stillFor, fallFor, last = double.NaN;
        bool flown, stood;

        /// <summary>It stood on the ground here and has not left yet.</summary>
        public bool Stood { get { return stood; } }
        /// <summary>The highest point since it was on the ground, m. A takeoff that bounces stays low.</summary>
        public double Top { get; private set; }
        bool down;

        /// <summary>Another ship. near: it is at the ground too, like the part of a lander that goes up.</summary>
        public void Switch(bool near)
        {
            stood &= near;
            flown = false;
            groundFor = stillFor = fallFor = 0;
            last = double.NaN;
            Top = 0;
        }

        /// <summary>gravity in m/s2, 0 when unknown.</summary>
        public GroundMoment Update(bool onGround, double height, double vs, double speed, double gravity, double dt)
        {
            if (!(dt > 0) || double.IsNaN(height) || double.IsNaN(vs)) return GroundMoment.None;
            // moved by a cheat or a mod, so it never climbed away from where it stood
            if (!onGround && Math.Abs(height - last) > 200 + 2 * Math.Abs(vs) * dt) stood = false;
            last = height;
            if (onGround)
            {
                down = true;
                fallFor = 0;
                groundFor += dt;
                stillFor = speed < 0.5 ? stillFor + dt : 0;
                if (groundFor >= RealStay) stood = true;
                if (!flown || stillFor < StayTime) return GroundMoment.None;
                flown = false;
                return GroundMoment.Landed;
            }
            if (down) { down = false; Top = 0; }
            Top = Math.Max(Top, height);
            groundFor = stillFor = 0;
            if (height > FlownHeight) flown = true;
            // it comes down again, so this was a hop. Going up once more before the landing is no departure
            fallFor = height > LeftHeight && vs < -2 ? fallFor + dt : 0;
            if (fallFor > 2) stood = false;
            if (!stood || height < LeftHeight || vs < 4) return GroundMoment.None;
            if (gravity > 0 && height + vs * vs / (2 * gravity) < GoneHeight) return GroundMoment.None;
            stood = false;
            return GroundMoment.Left;
        }
    }

    /// <summary>A ship in the water bobs. KSP calls it flying every time it comes up a little, and splashed again right after
    /// that. Here it stays in the water until it really is out of it.</summary>
    public sealed class WaterWatch
    {
        public const double ClearHeight = 25, ClearTime = 10;   // m, s
        double air;
        bool said;

        public bool Afloat { get; private set; }

        /// <summary>Another ship. When it is in the water already, that is no splashdown.</summary>
        public void Switch(bool splashed, double height)
        {
            Afloat = said = splashed || (Afloat && height < ClearHeight);
            air = 0;
        }

        public void Update(bool splashed, bool landed, double height, double dt)
        {
            if (splashed) { Afloat = true; air = 0; return; }
            if (!Afloat) return;
            if (dt > 0) air += dt;
            if (landed || height > ClearHeight || air > ClearTime) Afloat = said = false;
        }

        /// <summary>The ship touches the water. True once, until it was out of the water again.</summary>
        public bool First()
        {
            if (said) return false;
            Afloat = said = true;
            air = 0;
            return true;
        }
    }

    /// <summary>After the first landing of a ship on a body Mission Control names that body, whatever else is said.</summary>
    public sealed class BodyTalk
    {
        /// <summary>A talk that could not start tries again after this long, s.</summary>
        public const double Retry = 5;
        public const int Tries = 6;
        /// <summary>Without a signal it waits, but after this long on the ground it is no news, s.</summary>
        public const double MaxWait = 600;
        double next, until, touch, named = double.NegativeInfinity;
        int tries;

        /// <summary>Nobody named the body yet.</summary>
        public bool Waiting { get; private set; }

        /// <summary>The ship touches the ground.</summary>
        public void Touched(double now) { touch = now; }
        /// <summary>Mission Control named the body in any other talk.</summary>
        public void Named(double now) { named = now; }

        public void Start(double now, double firstIn)
        {
            Waiting = true;
            tries = 0;
            next = now + firstIn;
            until = now + MaxWait;
        }

        public bool Due(double now)
        {
            if (Waiting && (now > until || named >= touch)) Waiting = false;
            return Waiting && now >= next;
        }

        public void Spoke(double now, bool ok)
        {
            next = now + Retry;
            if (ok || ++tries >= Tries) Waiting = false;
        }

        public void Stop() { Waiting = false; }

        /// <summary>The line has the name of the body in it, as a word of its own.</summary>
        public static bool Names(string line, string body)
        {
            return !string.IsNullOrEmpty(line) && !string.IsNullOrEmpty(body)
                && System.Text.RegularExpressions.Regex.IsMatch(line, @"(?<!\w)" + System.Text.RegularExpressions.Regex.Escape(body) + @"(?!\w)");
        }
    }

    /// <summary>The celebration after a landing: a few exchanges with some air between them, and then it is over. A higher
    /// radio amount does not make it longer.</summary>
    public sealed class LandingParty
    {
        public const int FirstTime = 3, LaterTime = 1;
        /// <summary>At home there is a welcome home too, so the party itself is shorter.</summary>
        public const int HomeTime = 2;
        /// <summary>s from the first one to the start of the last, so it ends within a minute.</summary>
        public const double MaxTime = 48, Gap = 16, MinGap = 12;
        public const double FirstWait = 30;   // s the first one waits for free air
        double next, until;

        public int Left { get; private set; }
        public int Said { get; private set; }

        /// <summary>first: the first landing of this ship on this body. rate is the radio amount, a low one gives fewer.</summary>
        public void Start(double now, double firstIn, double rate, bool first, bool home = false)
        {
            int most = home ? HomeTime : FirstTime;
            Left = first ? (rate < 0.75 ? most - 1 : most) : LaterTime;
            Said = 0;
            next = now + firstIn;
            until = next + FirstWait;
        }

        public bool Due(double now)
        {
            if (Left > 0 && now > until) Left = 0;
            return Left > 0 && now >= next;
        }

        /// <summary>roll 0..1</summary>
        public void Spoke(double now, double roll)
        {
            if (Said == 0) until = now + MaxTime;
            Left--;
            Said++;
            next = now + Math.Max(MinGap, Gap * (0.8 + 0.5 * roll));
        }

        public void Stop() { Left = 0; }
    }
}
