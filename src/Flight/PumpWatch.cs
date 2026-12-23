// Notices that the player pumps fuel from one tank to another. KSP has no event for it, so this compares the tanks: one goes up
// while another goes down. That also finds the mods that move fuel. Pure C#, no Unity or KSP, so the offline tests can run it.
// The limits are reasoned starting values.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    /// <summary>Refuel: between two docked ships. Move: between tanks of one ship. Done: the refueling stopped.</summary>
    public enum PumpMoment { None, Refuel, Move, Done }

    public struct FuelTank
    {
        public int resource;
        public int ship;         // which of the docked ships it belongs to
        public double amount, max;
    }

    public sealed class PumpWatch
    {
        /// <summary>So much of a tank has to move before anybody talks about it. KSP moves a tank in 20 s.</summary>
        public const double RealMove = 0.03;
        /// <summary>Slower than this share of a tank per second is a drill or a leak in the numbers, no pump.</summary>
        public const double SlowPump = 0.003;
        /// <summary>The player opens the next tank, so a pause this long is not the end, s.</summary>
        public const double Pause = 12;
        /// <summary>So long after a talk about it nobody starts again, s.</summary>
        public const double Again = 180;

        readonly Dictionary<int, double[]> flows = new Dictionary<int, double[]>();
        double[] before = new double[0];
        bool known;
        double moved, crossed, idle;
        double refuelFor = double.PositiveInfinity, moveFor = double.PositiveInfinity;   // since the last talk about each
        bool on, saidRefuel, saidMove;

        /// <summary>Fuel is on the move, or was just now.</summary>
        public bool Busy { get { return on; } }
        /// <summary>It moves at this moment.</summary>
        public bool Flows { get; private set; }

        /// <summary>Another ship.</summary>
        public void Reset()
        {
            NewParts();
            refuelFor = moveFor = double.PositiveInfinity;
            End();
        }

        /// <summary>The same ship with other parts, so the tanks can't be compared with the last time.</summary>
        public void NewParts() { known = false; Flows = false; }

        void End() { on = saidRefuel = saidMove = Flows = false; moved = crossed = idle = 0; }

        /// <summary>The tanks, always in the same order. real: seconds since the last call, game: the same in game time.</summary>
        public PumpMoment Update(List<FuelTank> tanks, double real, double game)
        {
            refuelFor += real;
            moveFor += real;
            Flows = false;
            if (known && before.Length == tanks.Count && game > 0) Compare(tanks, game);
            if (before.Length != tanks.Count) before = new double[tanks.Count];
            for (int k = 0; k < before.Length; k++) before[k] = tanks[k].amount;
            known = true;

            if (Flows) { on = true; idle = 0; }
            else if (on && (idle += real) >= Pause)
            {
                bool tell = saidRefuel;
                End();
                if (tell) refuelFor = 0;
                return tell ? PumpMoment.Done : PumpMoment.None;
            }
            if (!on) return PumpMoment.None;
            if (!saidRefuel && crossed >= RealMove && refuelFor >= Again)
            {
                saidRefuel = true;
                refuelFor = moveFor = 0;
                return PumpMoment.Refuel;
            }
            // a transfer to the other ship is no moving around, also when nobody talks about it
            if (!saidRefuel && !saidMove && moved - crossed >= RealMove && crossed < RealMove && moveFor >= Again)
            {
                saidMove = true;
                moveFor = 0;
                return PumpMoment.Move;
            }
            return PumpMoment.None;
        }

        void Compare(List<FuelTank> tanks, double game)
        {
            foreach (int resource in Kinds(tanks))
            {
                double gain = 0, loss = 0, most = 0;
                flows.Clear();
                for (int k = 0; k < tanks.Count; k++)
                {
                    FuelTank t = tanks[k];
                    double d = t.amount - before[k];
                    if (t.resource != resource || !(t.max > 0) || double.IsNaN(d)) continue;
                    if (d > 0) { gain += d; most = Math.Max(most, d / t.max); } else loss -= d;
                    double[] f;
                    if (!flows.TryGetValue(t.ship, out f)) flows[t.ship] = f = new double[1];
                    f[0] += d;
                }
                // fuel that comes from a drill or a launch pad leaves no other tank
                if (most < SlowPump * game || gain > loss * 1.05) continue;
                Flows = true;
                moved += most;
                double into = 0;
                foreach (double[] f in flows.Values) into += Math.Max(0, f[0]);
                if (into > gain * 0.5) crossed += most;
            }
        }

        readonly List<int> kinds = new List<int>();

        List<int> Kinds(List<FuelTank> tanks)
        {
            kinds.Clear();
            for (int k = 0; k < tanks.Count; k++) if (!kinds.Contains(tanks[k].resource)) kinds.Add(tanks[k].resource);
            return kinds;
        }
    }
}
