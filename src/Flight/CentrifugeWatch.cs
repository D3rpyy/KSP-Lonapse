// Tells a spin that makes gravity from a ship that is out of control. Pure C#, no Unity or KSP, so the offline tests can drive it.
using System;

namespace Lonapse
{
    public enum SpinKind { None, Ring, Ship, Part }      // a ring on a ship that stands still, the whole ship, a ready-made centrifuge
    public enum SpinMoment { None, Up, Steady, Down }

    /// <summary>What CentrifugeWatch needs to know.</summary>
    public struct SpinInput
    {
        public bool ready;          // in space, with physics
        public bool hit;            // a part broke off or the ship hit something
        public SpinKind kind;
        public double g;            // what the crew feels because of the spin, in g
        public double x, y, z;      // the spin, rad/s. Of a ring seen from the ship, of a whole ship seen from space
        public double ax, ay, az;   // the same without the roll around the line from the middle to the cabin, whole ship only
    }

    /// <summary>A spin to compare with, and how long the ship has kept to it.</summary>
    sealed class SpinAxis
    {
        double x, y, z;
        public double Held { get; private set; }

        public void Clear() { x = y = z = Held = 0; }

        void Take(double nx, double ny, double nz) { x = nx; y = ny; z = nz; Held = 0; }

        /// <summary>Counts how long the spin stays the same, and starts again when it does not.</summary>
        public void Wait(double nx, double ny, double nz, double wobble, double dt)
        {
            double dx = nx - x, dy = ny - y, dz = nz - z;
            if (dx * dx + dy * dy + dz * dz > wobble * wobble * (x * x + y * y + z * z)) Take(nx, ny, nz);
            else Held += dt;
        }

        /// <summary>For a centrifuge that is on: still the same one. It may slow down at once, and speed up slowly.</summary>
        public bool Follow(double nx, double ny, double nz, double leastTurn, double mostFaster, double slow)
        {
            double was = Math.Sqrt(x * x + y * y + z * z), rate = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (!(was > 0) || !(rate > 0) || (x * nx + y * ny + z * nz) / (was * rate) < leastTurn || rate > was * mostFaster)
            {
                Take(nx, ny, nz);
                return false;
            }
            double follow = rate < was ? 1 : slow;
            x += (nx - x) * follow; y += (ny - y) * follow; z += (nz - z) * follow;
            return true;
        }
    }

    /// <summary>
    /// A centrifuge turns steadily around one axis and the crew sits far enough from it to feel that. A ship that tumbles wobbles, or
    /// has its crew close to the middle. A long ship that tumbles very steadily still looks the same, so a spin that begins with a
    /// hit never counts.
    /// A long ship that spins end over end nearly always rolls a little as well. That moves the axis, but the crew feels the same
    /// gravity. So the spin is also followed without that roll, and it is enough when one of the two is steady. A cabin beside the hub
    /// of a wheel needs the spin as it is.
    /// </summary>
    public sealed class CentrifugeWatch
    {
        // all picked by feel
        public const double LeastG = 0.1, MostG = 2;    // g that is worth calling gravity, and that a crew can live with
        public const double SteadyTime = 20;            // s
        public const double Wobble = 0.1;               // of the spin, while it is not a centrifuge yet
        public const double MostFaster = 1.25, MostTurn = 0.97;   // after that: how much faster, and the cosine of 15 degrees
        public const double StillRate = 0.02, StillG = 0.02, StillTime = 2;   // rad/s, g, s
        public const double FoundTime = 3;              // s, the same for a spin that was there before the player
        public const double MostRoll = 0.5;             // less than this part of the spin left without the roll: it mostly rolls
        public const double FullTurn = 2 * Math.PI;     // rad, a cabin on a hinge never gets this far
        public const double HitTime = 30;               // s in which a spin still is the work of a hit

        readonly SpinAxis whole = new SpinAxis(), noRoll = new SpinAxis();
        double turned, stillFor, hitLeft;
        bool first, turning, upSaid, steadySaid;

        public CentrifugeWatch() { Reset(); }

        /// <summary>It is a centrifuge now.</summary>
        public bool On { get; private set; }
        /// <summary>This spin began with a hit.</summary>
        public bool Hit { get; private set; }
        public SpinKind Kind { get; private set; }
        /// <summary>The gravity of now, in g.</summary>
        public double G { get; private set; }
        /// <summary>s that the spin has been steady, for the log.</summary>
        public double Held { get { return Math.Max(whole.Held, noRoll.Held); } }

        public void Reset()
        {
            On = Hit = turning = upSaid = steadySaid = false;
            first = true;       // it may have been turning for days
            Kind = SpinKind.None;
            G = turned = stillFor = hitLeft = 0;
            whole.Clear(); noRoll.Clear();
        }

        /// <summary>What to go by: the cabin with the crew, or an empty one while the crew sits in the hub and feels next to nothing.
        /// felt: somebody has at least half the gravity of the ring. It stays as it was while nothing turns.</summary>
        public static SpinInput Pick(SpinInput crew, SpinInput empty, ref bool felt)
        {
            double most = Math.Max(crew.g, empty.g);
            if (most >= StillG) felt = crew.g >= LeastG || crew.g >= most * 0.5;
            return crew.g >= LeastG || crew.g >= empty.g ? crew : empty;
        }

        public SpinMoment Update(SpinInput i, double dt)
        {
            if (!(dt > 0)) return SpinMoment.None;
            if (!i.ready) { Reset(); return SpinMoment.None; }
            if (i.hit) hitLeft = HitTime;
            hitLeft = Math.Max(0, hitLeft - dt);
            double rate = Math.Sqrt(i.x * i.x + i.y * i.y + i.z * i.z);
            G = i.g;
            if (i.kind == SpinKind.None || !(rate >= StillRate) || !(i.g >= StillG))
            {
                stillFor += dt;
                if (stillFor < StillTime) return SpinMoment.None;
                bool stops = On && !Hit;
                On = Hit = turning = upSaid = steadySaid = first = false;
                turned = 0;
                whole.Clear(); noRoll.Clear();
                return stops ? SpinMoment.Down : SpinMoment.None;
            }
            stillFor = 0;
            if (hitLeft > 0 && !On) Hit = true;      // a centrifuge that goes on the same after a bump still is one
            SpinMoment moment = SpinMoment.None;
            if (!turning || i.kind != Kind)
            {
                turning = true;
                turned = 0;
                Kind = i.kind;
                On = false;
                whole.Clear(); noRoll.Clear();
                Wait(i, rate, dt);
                return moment;
            }
            turned += rate * dt;
            // the crew can not know yet what a whole ship that starts to turn is going to do
            if (!upSaid && !steadySaid && !first && !Hit && !On && Kind != SpinKind.Ship && turned >= FullTurn) { upSaid = true; moment = SpinMoment.Up; }
            if (On)
            {
                double slow = Math.Min(1, dt / SteadyTime);
                bool same = whole.Follow(i.x, i.y, i.z, MostTurn, MostFaster, slow);
                if (EndOverEnd(i, rate)) same |= noRoll.Follow(i.ax, i.ay, i.az, MostTurn, MostFaster, slow);
                else noRoll.Clear();
                if (!same || i.g > MostG) { On = false; whole.Clear(); noRoll.Clear(); }
                return moment;
            }
            if (i.g < LeastG || i.g > MostG) { whole.Clear(); noRoll.Clear(); return moment; }
            Wait(i, rate, dt);
            if (Held < (first ? FoundTime : SteadyTime) || turned < FullTurn && !first || Hit) return moment;
            On = true;
            if (steadySaid || first) return moment;
            steadySaid = true;
            return SpinMoment.Steady;
        }

        static bool EndOverEnd(SpinInput i, double rate)
        {
            return Math.Sqrt(i.ax * i.ax + i.ay * i.ay + i.az * i.az) >= MostRoll * rate;
        }

        void Wait(SpinInput i, double rate, double dt)
        {
            whole.Wait(i.x, i.y, i.z, Wobble, dt);
            if (EndOverEnd(i, rate)) noRoll.Wait(i.ax, i.ay, i.az, Wobble, dt);
            else noRoll.Clear();
        }
    }

    /// <summary>Keeps the talk about a centrifuge from getting too much. The radio amount does not change it.</summary>
    public sealed class SpinPace
    {
        public const int MostTalks = 4;             // per spin
        public const float MomentGap = 60f;         // s before the same news again
        public const float TalkFirst = 30f, TalkNext = 180f, NextSpread = 60f;
        public const float SameSpin = 300f;         // s that a spin may be out of sight, like in time warp, and still be the same one
        public const float BackWait = 10f;          // s of rest after that

        readonly float[] said = { -1e6f, -1e6f, -1e6f, -1e6f };
        float talkAt, endAt = -1e6f;
        int talks;

        public void Reset() { for (int i = 0; i < said.Length; i++) said[i] = -1e6f; talks = 0; talkAt = 0; endAt = -1e6f; }

        public bool Free(SpinMoment m, float clock) { return m != SpinMoment.None && clock - said[(int)m] >= MomentGap; }
        public void Spoke(SpinMoment m, float clock) { said[(int)m] = clock; }

        /// <summary>A spin counts from now. Time warp hides a spin for a while, and that does not start the wait or the maximum again.</summary>
        public void Begin(float clock)
        {
            if (clock - endAt < SameSpin) { talkAt = Math.Max(talkAt, clock + BackWait); return; }
            talks = 0;
            talkAt = clock + TalkFirst;
        }
        /// <summary>The spin is over or out of sight.</summary>
        public void End(float clock) { endAt = clock; }
        public bool TalkDue(float clock) { return talks < MostTalks && clock >= talkAt; }
        public void Talked(float clock, double random) { talks++; talkAt = clock + TalkNext + NextSpread * (float)random; }
    }
}
