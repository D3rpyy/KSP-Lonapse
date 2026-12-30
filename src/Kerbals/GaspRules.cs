// When somebody aboard gasps or whimpers. These are the moments that are scary but not worth a scream.
// Pure C#, so the offline tests can drive it. ScreamRules goes first, a scream keeps this one quiet for a while.
using System;

namespace Lonapse
{
    public struct GaspInput
    {
        public ScreamInput ship;     // the same numbers the screams use
        public bool screamed;        // somebody screams now
        public bool engineOut;       // an engine died that should still run
        public bool stall;           // the wings of a plane do not carry it anymore
        public bool hardDock;        // a docking that was much too fast, since the last tick
        public bool wreck;           // this is what is left after a crash, on the ground
        public bool silent;          // nobody talks and nothing waits to be said
        public double stress;        // 0..1
    }

    public sealed class GaspRules
    {
        public const double CloseSink = 25, CloseTime = 1.5, SafeSink = 8;   // m/s, s to the ground, m/s
        public const double HardShip = 8, HardPlane = 5;    // m/s down at the touch, a capsule under parachutes stays below it
        public const double AfterPart = 4, AfterSpin = 2, AfterCrash = 2;    // s before the whimper
        public const double GiveUp = 15;                    // s that a whimper waits for silence
        public const double StressLevel = 0.75, StressTime = 8, StressSilence = 5, StressGap = 60;
        public const double StallOver = 5;                  // s without a stall before the next one counts
        public const float SameKerbal = 60;                 // s, at least, before the same kerbal does it again
        public const double Gap = 6;

        double quiet, flying, engineFor, air, sinkSeen, sinceClose, touched, sincePart, whimperIn, waited, stressFor, silentFor, sinceStress;
        bool stallSaid, engineSaid, spun, wreckWas, pending;

        /// <summary>The whimper is from the survivors of a crash, Mission Control hears that one too.</summary>
        public bool Survivors { get; private set; }

        public GaspRules() { Reset(); }

        public void Reset()
        {
            quiet = flying = engineFor = air = sinkSeen = whimperIn = waited = stressFor = silentFor = 0;
            sinceClose = sincePart = sinceStress = 1e6;
            touched = -1;
            stallSaid = engineSaid = spun = wreckWas = pending = Survivors = false;
        }

        /// <summary>Full thrust or pulling up is only just enough, or the ground is very near.</summary>
        static bool Close(ScreamInput i)
        {
            double sink = -i.vs, h = Math.Max(1, i.height);
            if (i.down || !(sink > CloseSink)) return false;
            if (h / sink < CloseTime) return true;
            double brake = i.stopAccel - i.gravity;   // NaN when nothing can brake, then this is false
            return !i.plane && !i.chuteOpen && !i.chuteFull && h / sink < 4 && brake > 0.2 && sink * sink / (2 * brake) > h * 0.92;
        }

        void Whimper(double after, bool survivors)
        {
            pending = true;
            whimperIn = after;
            waited = 0;
            Survivors = survivors;
        }

        public Scream Update(GaspInput g, double dt)
        {
            if (!(dt > 0)) return Scream.None;
            ScreamInput i = g.ship;
            quiet = Math.Max(0, quiet - dt);
            sinceClose += dt; sincePart += dt; sinceStress += dt;
            silentFor = g.silent ? silentFor + dt : 0;
            if (i.partLost) sincePart = 0;
            if (g.screamed) quiet = Math.Max(quiet, 3);
            if (!i.ready) { air = 0; touched = -1; sinceClose = 1e6; return Scream.None; }

            bool gasp = g.hardDock;
            // a dead engine, once until it runs again
            engineFor = g.engineOut && !i.down ? engineFor + dt : 0;
            if (!g.engineOut) engineSaid = false;
            if (engineFor > 0.2 && !engineSaid) { engineSaid = true; gasp = true; }

            // a stall, also once. The nose goes up and down in one, so it has to be over for a while
            flying = g.stall ? 0 : flying + dt;
            if (flying > StallOver) stallSaid = false;
            if (g.stall && !i.down && !stallSaid) { stallSaid = true; gasp = true; }

            // it nearly went wrong, and then it did not
            if (Close(i)) sinceClose = 0;
            else if (i.down) sinceClose = 1e6;
            else if (sinceClose < 5 && -i.vs < SafeSink) { sinceClose = 1e6; gasp = true; }

            // a hard touch. The speed is gone in the tick that the ground is there, so remember it from just before
            if (!i.down)
            {
                air += dt;
                sinkSeen = Math.Max(-i.vs, sinkSeen - 40 * dt);
                touched = -1;
            }
            else
            {
                if (air > 2 && sinkSeen >= (i.plane ? HardPlane : HardShip)) touched = 0;
                air = sinkSeen = 0;
                if (touched >= 0 && (touched += dt) > 0.3)
                {
                    touched = -1;
                    if (sincePart > 1 && !g.wreck) gasp = true;   // something broke, that is another story
                }
            }

            // the whimpers come when it is quiet again
            if (i.partLost && !g.wreck) Whimper(AfterPart, false);
            if (i.spinTime >= StressModel.LossOfControlTime) spun = true;
            else if (spun && !(i.spinTime > 0)) { spun = false; if (!pending) Whimper(AfterSpin, false); }
            if (g.wreck && !wreckWas) Whimper(AfterCrash, true);
            wreckWas = g.wreck;
            stressFor = g.stress >= StressLevel ? stressFor + dt : 0;
            if (!pending && stressFor > StressTime && silentFor > StressSilence && sinceStress > StressGap) Whimper(0, false);

            if (gasp && quiet <= 0) { quiet = Gap; return Scream.Gasp; }
            if (!pending) return Scream.None;
            whimperIn -= dt;
            if (whimperIn > 0) return Scream.None;
            waited += dt;
            if (waited > GiveUp) { pending = false; return Scream.None; }
            if (quiet > 0 || !g.silent || ScreamRules.Doomed(i)) return Scream.None;
            pending = false;
            quiet = Gap;
            sinceStress = 0;
            return Scream.Whimper;
        }
    }
}
