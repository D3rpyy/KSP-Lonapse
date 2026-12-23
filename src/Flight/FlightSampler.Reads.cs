// What the sampler, the director and the event hub read straight from the parts of a ship. Apart from the sampler, so the
// offline tests run this code against a small stand-in for KSP (tests/ShipTests.cs).
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public partial class FlightSampler
    {
        /// <summary>Height of the vessel above the ground or the water, m.</summary>
        public static double Height(Vessel v)
        {
            CelestialBody b = v.mainBody;
            return DcMath.GroundHeight(DcMath.Finite(v.radarAltitude), DcMath.Finite(v.altitude), DcMath.Finite(v.terrainAltitude), b == null || b.ocean);
        }

        internal static bool Solid(ModuleEngines e)
        {
            if (e.propellants == null) return false;
            for (int k = 0; k < e.propellants.Count; k++)
                if (e.propellants[k] != null && e.propellants[k].name == "SolidFuel") return true;
            return false;
        }

        internal static bool BreathesAir(ModuleEngines e)
        {
            if (e.propellants == null) return false;
            for (int k = 0; k < e.propellants.Count; k++)
                if (e.propellants[k] != null && e.propellants[k].name == "IntakeAir") return true;
            return false;
        }

        /// <summary>A propellant of the engine is gone. Air does not count.</summary>
        internal static bool RanDry(Part p, ModuleEngines e)
        {
            if (e.propellants == null) return false;
            for (int k = 0; k < e.propellants.Count; k++)
            {
                Propellant pr = e.propellants[k];
                if (pr == null || pr.ignoreForIsp || pr.name == "IntakeAir") continue;
                double amount, max;
                p.GetConnectedResourceTotals(pr.id, pr.GetFlowMode(), out amount, out max, true);
                if (!(DcMath.Finite(amount) > pr.minResToLeave + 0.01)) return true;
            }
            return false;
        }

        internal const double SmallSolid = 150;         // m/s. Solid motors that add less are separation motors or an escape tower

        internal static double Push(double mass, double fuel, double isp)
        {
            return fuel > 0 && isp > 0 ? isp * 9.80665 * Math.Log(mass / Math.Max(mass * 0.05, mass - fuel)) : 0;
        }

        /// <summary>An engine waits in a later stage (not ignited, not flamed out): the fuel of this stage is not the
        /// last. Small separation motors and an escape tower are no such engine.</summary>
        internal static bool LaterEngineStage(Vessel v)
        {
            try
            {
                double solid = 0, isp = 0;
                foreach (Part p in v.parts)
                {
                    if (p.inverseStage >= v.currentStage) continue;
                    foreach (PartModule m in p.Modules)
                    {
                        var e = m as ModuleEngines;
                        if (e == null || e.EngineIgnited || e.flameout) continue;
                        if (!Solid(e)) return true;
                        foreach (PartResource r in p.Resources)
                            if (r.resourceName == "SolidFuel") solid += r.amount * r.info.density;
                        if (e.atmosphereCurve != null) isp = Math.Max(isp, e.atmosphereCurve.Evaluate(0f));
                    }
                }
                return Push(v.totalMass, solid, isp) >= SmallSolid;
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>Any node on the plan, also one that was flown or left behind.</summary>
        internal static bool HasNode(Vessel v) { return v.patchedConicSolver != null && v.patchedConicSolver.maneuverNodes.Count > 0; }

        /// <summary>A joint gave way. A decoupler and an undocking give the same event, but without a force.</summary>
        internal static bool JointBroke(float force) { return force > 0f; }

        /// <summary>The plane needs this part, or one that hangs on it: a wing, a control surface or an engine.</summary>
        internal static bool FliesThePlane(Part p)
        {
            if (p == null) return false;
            if (p.FindModuleImplementing<ModuleLiftingSurface>() != null || p.FindModuleImplementing<ModuleEngines>() != null
                || p.Modules.Contains("FARWingAerodynamicModel") || p.Modules.Contains("FARControllableSurface")) return true;
            foreach (Part c in p.children) if (FliesThePlane(c)) return true;
            return false;
        }

        // ---------------- fuel tanks ----------------

        static readonly string[] StockFuels = { "LiquidFuel", "Oxidizer", "MonoPropellant", "XenonGas" };
        static readonly string[] NoFuels = { "SolidFuel", "IntakeAir", "ElectricCharge" };

        /// <summary>A port or a claw of p that holds on to other. Ports that were put together in the editor are one ship.</summary>
        static bool Holds(Part p, Part other)
        {
            foreach (PartModule m in p.Modules)
            {
                var port = m as ModuleDockingNode;
                if (port != null && (port.state == "Docked (docker)" || port.state == "Docked (dockee)") && port.dockedPartUId == other.flightID) return true;
                var claw = m as ModuleGrappleNode;
                if (claw != null && claw.state == "Grappled" && claw.dockedPartUId == other.flightID) return true;
            }
            return false;
        }

        /// <summary>The number of the docked ship that this part belongs to: the first part of it.</summary>
        internal static int ShipOf(Part p)
        {
            while (p.parent != null && !Holds(p, p.parent) && !Holds(p.parent, p)) p = p.parent;
            return unchecked((int)p.flightID);
        }

        /// <summary>All tanks with something that an engine or a thruster burns, and the docked ship each belongs to.</summary>
        internal static void FuelTanks(Vessel v, List<PartResource> tanks, List<int> ships)
        {
            tanks.Clear();
            ships.Clear();
            var fuels = new HashSet<string>(StockFuels);   // a tanker can carry what it does not burn itself
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    var e = m as ModuleEngines;
                    var r = m as ModuleRCS;
                    List<Propellant> burns = e != null ? e.propellants : r != null ? r.propellants : null;
                    if (burns != null) foreach (Propellant b in burns) if (b != null) fuels.Add(b.name);
                }
            fuels.ExceptWith(NoFuels);
            foreach (Part p in v.parts)
            {
                int ship = 0;
                bool found = false;
                foreach (PartResource r in p.Resources)
                {
                    if (r == null || r.info == null || !fuels.Contains(r.resourceName)) continue;
                    if (!found) { ship = ShipOf(p); found = true; }
                    tanks.Add(r);
                    ships.Add(ship);
                }
            }
        }
    }
}
