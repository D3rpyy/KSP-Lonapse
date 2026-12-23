// When the crew calls the speeds of a takeoff: speed alive, V1, rotate and positive climb. Pure C#, no Unity or KSP, so
// the offline tests can drive it. KSP does not know the takeoff speeds of a plane. So rotate follows the nose, and the
// next takeoff of the same craft uses the speed at which the player raised it. The limits are not tuned in the game.
using System;

namespace Lonapse
{
    public enum TakeoffReader { None, Solo, Copilot, Control }

    public enum TakeoffCall { None, Speed, V1, Rotate, Climb }

    /// <summary>One moment of the takeoff. Meters, m/s and degrees.</summary>
    public struct TakeoffInput
    {
        public bool ready, onGround;
        public double speed, vs, height;
        public double pitch;        // the nose above the horizon
    }

    public sealed class TakeoffCalls
    {
        public const double FirstV1 = 50;        // m/s, for a craft that has not taken off yet
        public const double V1Share = 0.85;      // of the known rotation speed
        public const double SpeedAlive = 25;
        public const double NoseRise = 2.5;      // degrees above the attitude on the wheels, less is the suspension
        public const double StartSpeed = 10;     // slower is taxiing or standing

        /// <summary>The speed at which the nose came up, 0 when not known. The caller keeps it per craft.</summary>
        public double RotateSpeed;

        /// <summary>The plane accelerates for a takeoff, or has just left the ground.</summary>
        public bool Rolling { get; private set; }

        private bool armed, alive, v1, rotate, measured;
        private double rest, airFor;

        public static TakeoffReader Reader(bool probe, bool signal, bool pilot, bool other)
        {
            if (probe) return signal ? TakeoffReader.Control : TakeoffReader.None;
            if (!pilot) return TakeoffReader.None;
            return other ? TakeoffReader.Copilot : TakeoffReader.Solo;
        }

        // Reuse the speed words without changing the intercom row or its stored clip.
        public static PhraseEntry ForProbe(PhraseEntry line)
        {
            return new PhraseEntry
            {
                ClipKey = "probe_" + line.ClipKey, Event = "probe_takeoff", Role = "mc", PreparedTower = false,
                Severity = "callout", Band = "calm", English = line.English, Spanish = line.Spanish,
                RuntimeSpanish = line.RuntimeSpanish ?? line.SpanishRtVersion(0) ?? line.Spanish
            };
        }

        public TakeoffCalls() { Reset(); }

        public void Reset()
        {
            Rolling = armed = alive = v1 = rotate = measured = false;
            rest = airFor = 0;
        }

        public TakeoffCall Update(TakeoffInput i, double dt)
        {
            if (!i.ready || !(dt > 0) || double.IsNaN(i.speed) || double.IsNaN(i.pitch)) return TakeoffCall.None;
            if (i.onGround)
            {
                airFor = 0;
                if (i.speed < StartSpeed)
                {
                    // standing, taxiing or a takeoff that was broken off
                    Reset();
                    armed = true;
                    rest = i.pitch;
                    return TakeoffCall.None;
                }
                if (!armed) return TakeoffCall.None;   // a landing
                Rolling = true;
                bool nose = i.speed > SpeedAlive && i.pitch - rest >= NoseRise;
                double known = RotateSpeed;
                if (nose && !measured) { measured = true; RotateSpeed = i.speed; }
                if (!rotate && (nose || (known > 0 && i.speed >= known * 0.97)))
                {
                    alive = v1 = rotate = true;   // too late for the calls before it
                    return TakeoffCall.Rotate;
                }
                if (!v1 && i.speed >= (known > 0 ? known * V1Share : FirstV1)) { alive = v1 = true; return TakeoffCall.V1; }
                if (!alive && i.speed >= SpeedAlive) { alive = true; return TakeoffCall.Speed; }
                return TakeoffCall.None;
            }
            if (!armed) return TakeoffCall.None;
            airFor += dt;
            if (airFor > 15) { Reset(); return TakeoffCall.None; }
            if (Rolling && airFor >= 1.2 && i.height > 6 && i.vs > 1.5) { Reset(); return TakeoffCall.Climb; }
            return TakeoffCall.None;
        }

        /// <summary>The phrase event of a call.</summary>
        public static string Event(TakeoffCall c)
        {
            switch (c)
            {
                case TakeoffCall.Speed: return "crew_speed";
                case TakeoffCall.V1: return "crew_v1";
                case TakeoffCall.Rotate: return "crew_rotate";
                case TakeoffCall.Climb: return "crew_climb_out";
                default: return null;
            }
        }
    }
}
