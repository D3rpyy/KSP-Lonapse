// Reads the heat of every part and keeps the one that worries the crew most.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public sealed partial class FlightSampler
    {
        sealed class PartHeat { public double ratio, rise; public int seen; }

        const double HeatTau = 2;           // s, the temperature of a thin part jumps around
        readonly Dictionary<Part, PartHeat> heats = new Dictionary<Part, PartHeat>();
        readonly List<Part> heatGone = new List<Part>();
        int heatTurn;
        float heatFear;
        bool heatCabin, heatDoomed;
        Part heatPart;

        /// <summary>A heat shield that still has something to burn off is meant to glow. Its inside still counts.</summary>
        static bool ShieldWorks(Part p)
        {
            ModuleAblator a = p.FindModuleImplementing<ModuleAblator>();
            PartResource r = a != null ? p.Resources.Get(a.ablativeResource) : null;
            return r != null && r.amount > 0;
        }

        void ReadHeat(Vessel v, float dt, Tuning tu)
        {
            heatTurn++;
            double bar = PhysicsGlobals.TemperatureGaugeThreshold, red = PhysicsGlobals.TemperatureGaugeHighlightThreshold;
            float worst = 0f;
            double worstRatio = 0, worstLeft = double.PositiveInfinity, hottest = 0;
            Part worstPart = null;
            foreach (Part p in v.parts)
            {
                if (p == null) continue;
                double skin = p.skinMaxTemp > 0 ? p.skinTemperature / p.skinMaxTemp : 0, inside = p.maxTemp > 0 ? p.temperature / p.maxTemp : 0;
                double start = Math.Max(tu.heatLo, bar * p.gaugeThresholdMult), ratio = Math.Max(skin, inside);
                // a cold part is not followed
                if (!(ratio > 0.7 * start)) continue;
                if (skin > inside && ShieldWorks(p)) ratio = inside;
                hottest = Math.Max(hottest, ratio);
                PartHeat h;
                if (!heats.TryGetValue(p, out h)) heats[p] = h = new PartHeat { ratio = ratio };
                else if (dt > 0) h.rise += ((ratio - h.ratio) / dt - h.rise) * (1 - Math.Exp(-dt / HeatTau));
                h.ratio = ratio;
                h.seen = heatTurn;
                double left = HeatRules.TimeLeft(ratio, h.rise);
                float fear = HeatRules.Fear(ratio, start, red * p.edgeHighlightThresholdMult, tu.heatHi, left, p.protoModuleCrew.Count > 0);
                if (fear > worst) { worst = fear; worstPart = p; worstRatio = ratio; worstLeft = left; }
            }
            heatGone.Clear();
            foreach (KeyValuePair<Part, PartHeat> k in heats) if (k.Value.seen != heatTurn) heatGone.Add(k.Key);
            foreach (Part p in heatGone) heats.Remove(p);

            bool doomed = worst >= HeatRules.DoomedFear;
            if (worstPart != null && (!ReferenceEquals(worstPart, heatPart) || (doomed && !heatDoomed)))
                Log.Info("Heat: " + worstPart.partInfo.title + " at " + (worstRatio * 100).ToString("0") + " % of its limit, "
                         + (double.IsInfinity(worstLeft) ? "not rising" : worstLeft.ToString("0") + " s left") + (worstPart.protoModuleCrew.Count > 0 ? ", crew inside" : ""));
            else if (worstPart == null && heatPart != null) Log.Info("Heat: everything is cool enough");
            heatPart = worstPart;
            heatDoomed = doomed;
            heatFear = worst;
            heatCabin = worstPart != null && worstPart.protoModuleCrew.Count > 0;
            heatRatio = DcMath.Finite(worstPart != null ? worstRatio : hottest);
        }
    }
}
