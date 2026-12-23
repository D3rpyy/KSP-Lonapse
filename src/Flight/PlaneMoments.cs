// Two moments of a plane that need a longer look: how hard it landed, and an emergency in the air. The same for a crew
// and for a probe. Pure C#, no Unity or KSP, so the offline tests can fly it. ChatterDirector.Moments picks the lines.
// The limits are reasoned starting values, not tuned in the game.
using System;

namespace Lonapse
{
    public enum PlaneMoment { None, Mayday, Landed }

    /// <summary>One moment of the flight. Meters, m/s and seconds.</summary>
    public struct MomentInput
    {
        public bool plane, ready, onGround;   // ready: physics runs, inside an atmosphere
        public double height, vs;             // wheels above the ground
        public bool thrust;                   // an engine pushes
        public bool engineOut;                // an engine ran dry or failed, and that is no normal staging
        public int parts;                     // of the vessel
        public bool broke, brokeBig;          // a part broke off or was destroyed now. big: a wing, an engine or a lot at once
    }

    public sealed class PlaneMoments
    {
        public const double StopTime = 3;            // s on the ground without a break, the same as PlaneRadio
        public const double FlightHeight = 10;       // m, lower is a hop
        public const double EngineTime = 2;          // s an engine is out before it is an emergency
        public const double ThrustMemory = 15;       // s, a plane that glided already has no engine to lose
        public const double EngineCeiling = 15000;   // m, higher up engines run dry on the way to space
        public const double LowLimit = 50;           // m, too late to call anyone
        public const double SameTime = 1;            // s between a break and the parts being gone
        public const int ManyParts = 3;

        /// <summary>The hardest touch of the last landing in m/s down, and how often the plane bounced.</summary>
        public double TouchSink { get; private set; }
        public int Bounces { get; private set; }
        /// <summary>Declared, and not on the ground yet.</summary>
        public bool Emergency { get; private set; }
        /// <summary>The emergency is about an engine, otherwise about lost parts.</summary>
        public bool EngineCause { get; private set; }
        /// <summary>The last landing ended an emergency.</summary>
        public bool WasEmergency { get; private set; }

        private bool known, flying, ground;
        private double time, groundFor, airFor, sink, thrustAt, outFor, engineFine, brokeAt, dropAt;
        private int parts, dropped;
        private bool big, damaged, touched;

        public PlaneMoments() { Reset(); }

        public void Reset()
        {
            known = flying = ground = big = damaged = touched = Emergency = EngineCause = WasEmergency = false;
            time = groundFor = airFor = sink = outFor = engineFine = TouchSink = 0;
            thrustAt = brokeAt = dropAt = -100;
            parts = dropped = Bounces = 0;
        }

        public PlaneMoment Update(MomentInput i, double dt)
        {
            if (!i.plane) { Reset(); return PlaneMoment.None; }
            if (!(dt > 0) || double.IsNaN(i.height) || double.IsNaN(i.vs)) return PlaneMoment.None;
            time += dt;
            if (!known)
            {
                known = true;
                parts = i.parts;
                ground = i.onGround;
                // a plane that appears on the runway hangs a little above it at first, and that drop is no landing
                flying = !i.onGround && i.height > FlightHeight;
            }
            Damage(i);
            if (!i.ready) return PlaneMoment.None;
            if (i.thrust) thrustAt = time;

            if (i.onGround)
            {
                if (!ground && flying)
                {
                    // the wheels spring back and forth, only a real jump counts as a bounce
                    if (touched && airFor > 0.4) Bounces++;
                    TouchSink = Math.Max(TouchSink, sink);
                    touched = true;
                }
                ground = true;
                groundFor += dt;
                airFor = sink = 0;
                if (!flying || groundFor < StopTime) return PlaneMoment.None;
                flying = touched = damaged = false;
                WasEmergency = Emergency;
                Emergency = false;
                return PlaneMoment.Landed;
            }
            ground = false;
            groundFor = 0;
            airFor += dt;
            // KSP can report the ground a moment after the wheels took the hit, so the sink of just before counts
            sink = Math.Max(-i.vs, sink - 10 * dt);
            if (i.height > FlightHeight && airFor > 4)
            {
                // a new flight, or a climb away after a touch
                flying = true;
                touched = false;
                TouchSink = 0;
                Bounces = 0;
            }

            outFor = i.engineOut ? outFor + dt : 0;
            engineFine = i.engineOut ? 0 : engineFine + dt;
            if (Emergency)
            {
                // it runs again: no need to tell anyone, but the landing is a normal one
                if (EngineCause && engineFine > 20 && i.thrust) Emergency = false;
                return PlaneMoment.None;
            }
            if (!flying || airFor < 8 || i.height < LowLimit) return PlaneMoment.None;
            bool engine = outFor >= EngineTime && outFor - dt < EngineTime + 10 && time - thrustAt < ThrustMemory && i.height < EngineCeiling;
            if (!engine && !damaged) return PlaneMoment.None;
            EngineCause = !damaged;
            damaged = false;
            Emergency = true;
            return PlaneMoment.Mayday;
        }

        /// <summary>A decoupler also makes the vessel smaller, and a strut can break without losing anything. Only both
        /// together are damage.</summary>
        private void Damage(MomentInput i)
        {
            if (i.broke) { brokeAt = time; big |= i.brokeBig; }
            if (i.parts < parts)
            {
                if (time - dropAt > SameTime) dropped = 0;
                dropped += parts - i.parts;
                dropAt = time;
            }
            parts = i.parts;
            if (time - brokeAt > SameTime) big = false;
            if (dropped == 0 || Math.Abs(brokeAt - dropAt) > SameTime) return;
            if (!big && dropped < ManyParts) return;   // more can still follow
            if (!i.onGround) damaged = true;
            dropped = 0;
        }
    }
}
