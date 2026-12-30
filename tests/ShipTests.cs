// Runs the code that reads a real ship (parachutes, stages, joints, nodes, docking ports) against a small stand-in for KSP,
// RealChute and FAR at the bottom of this file. It shows that our side is right. It can't show that KSP itself behaves like
// the stand-in. The last part reads our own source for rules that the compiler doesn't know.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Lonapse;
using UnityEngine;

static class ShipTests
{
    static int passed, failed;

    static void Check(bool good, string name, object detail = null)
    {
        if (good) passed++; else failed++;
        Console.WriteLine((good ? "PASS  " : "FAIL  ") + name + (good || detail == null ? "" : "  (" + detail + ")"));
    }

    static int Main()
    {
        Chutes();
        Stages();
        Height();
        Joints();
        Plans();
        Docking();
        Pumping();
        Events();
        Stranded();
        Havens();
        Source();
        Console.WriteLine("Result: " + passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    // ---------------- parachutes ----------------

    /// <summary>What the crew calls while the chutes go through their states, polled like in the game.</summary>
    sealed class ChuteFlight
    {
        public readonly Vessel v = new Vessel();
        public string Said = "";
        readonly ChuteTracker tracker = new ChuteTracker();
        readonly CalloutGate gate = new CalloutGate();

        public ChuteFlight Poll(int times = 1)
        {
            for (int n = 0; n < times; n++)
            {
                int semi, full, drogue;
                Time.unscaledTime += 0.25f;
                tracker.Poll(v, out semi, out full, out drogue);
                ChuteCallout c = gate.OnChutes(Time.unscaledTime, semi, full, 5f, 3f, 1.5f, drogue);
                if (c != ChuteCallout.None) Said += c + " ";
            }
            return this;
        }

        /// <summary>The safe drogues and mains, and the mains that open by themselves: what the advice in an entry goes by.</summary>
        public string Look()
        {
            var l = new List<Chute>();
            ChuteReader.Read(v, l);
            string s = "";
            foreach (Chute c in l) s += (c.drogue ? "drogue" : "main") + " " + c.state + (c.safe ? " safe" : "") + (c.armed ? " armed" : "") + ", ";
            return s;
        }
    }

    static void Chutes()
    {
        // the parachutes of KSP
        var f = new ChuteFlight();
        var drogue = new ModuleParachute(); var main = new ModuleParachute();
        f.v.Add("radialDrogue", drogue); f.v.Add("parachuteLarge", main);
        f.Poll(4);
        drogue.deploymentState = ModuleParachute.deploymentStates.SEMIDEPLOYED; f.Poll(4);
        drogue.deploymentState = ModuleParachute.deploymentStates.DEPLOYED; f.Poll(8);
        main.deploymentState = ModuleParachute.deploymentStates.SEMIDEPLOYED; f.Poll(40);
        main.deploymentState = ModuleParachute.deploymentStates.DEPLOYED; f.Poll(8);
        Check(f.Said == "Drogue Semi Full ", "chutes: drogues and a few seconds later the mains, both are called", f.Said);

        f = new ChuteFlight();
        drogue = new ModuleParachute { deploymentState = ModuleParachute.deploymentStates.DEPLOYED }; main = new ModuleParachute();
        f.v.Add("radialDrogue", drogue); f.v.Add("parachuteLarge", main);
        f.Poll(20);
        Check(f.Said == "" && f.Look() == "drogue Full safe, main Stowed safe, ", "chutes: only the drogues are open, the main one still waits", f.Said + f.Look());
        main.deploymentState = ModuleParachute.deploymentStates.ACTIVE;
        Check(f.Look() == "drogue Full safe, main Stowed safe armed, ", "chutes: an armed parachute opens by itself", f.Look());
        main.deploymentSafeState = ModuleParachute.deploymentSafeStates.RISKY;
        Check(f.Look() == "drogue Full safe, main Stowed armed, ", "chutes: risky is not safe", f.Look());

        // a staging in the middle of it
        f = new ChuteFlight(); main = new ModuleParachute(); f.v.Add("parachuteLarge", main); f.v.Add("tank");
        f.Poll(4);
        f.v.parts.RemoveAt(1); main.deploymentState = ModuleParachute.deploymentStates.SEMIDEPLOYED; f.Poll(4);
        Check(f.Said == "Semi ", "chutes: a staging in the same moment doesn't hide the parachute", f.Said);

        // RealChute, one part with a drogue and a main parachute in it
        f = new ChuteFlight();
        var rc = new RealChute.RealChuteModule();
        var small = new RealChute.Parachute { deployedDiameter = 6 }; var large = new RealChute.Parachute { deployedDiameter = 50 };
        rc.parachutes.Add(small); rc.parachutes.Add(large);
        f.v.Add("RC_stack", rc);
        f.Poll(4);
        Check(f.Look() == "drogue Stowed safe, main Stowed safe, ", "chutes: RealChute, two in one part, the small one is the drogue", f.Look());
        small.State = "PREDEPLOYED"; f.Poll(4); small.State = "DEPLOYED"; f.Poll(8);
        large.State = "PREDEPLOYED"; f.Poll(40); large.State = "LOWDEPLOYED"; f.Poll(4); large.State = "DEPLOYED"; f.Poll(8);
        Check(f.Said == "Drogue Semi Full ", "chutes: RealChute gets the same calls", f.Said);
        large.State = "CUT"; f.Poll(8);
        Check(f.Said == "Drogue Semi Full ", "chutes: cutting one is no opening", f.Said);
        f = new ChuteFlight(); rc = new RealChute.RealChuteModule { armed = true };
        rc.parachutes.Add(new RealChute.Parachute { deployedDiameter = 50, Safe = RealChute.SafeState.DANGEROUS }); f.v.Add("RC_cone", rc);
        Check(f.Look() == "main Stowed armed, ", "chutes: RealChute armed and not safe", f.Look());

        // FAR brings its own version of it, with the parachute in the module itself
        f = new ChuteFlight(); var far = new FerramAerospaceResearch.RealChuteLite.RealChuteFAR(); f.v.Add("parachuteSingle", far);
        f.Poll(4); far.State = "PREDEPLOYED"; f.Poll(40); far.State = "DEPLOYED"; f.Poll(8);
        Check(f.Said == "Semi Full ", "chutes: FAR without RealChute", f.Said);
        Check(Log.Said("Parachutes of RealChute.Parachute: state True, safe True, size True")
              && Log.Said("Parachutes of FerramAerospaceResearch.RealChuteLite.RealChuteFAR: state True, safe True, size True"), "chutes: everything of RealChute and FAR was found");

        // a ship that comes into view with its parachutes open
        f = new ChuteFlight(); f.v.Add("parachuteLarge", new ModuleParachute { deploymentState = ModuleParachute.deploymentStates.DEPLOYED }); f.Poll(8);
        Check(f.Said == "", "chutes: one that was open already is no news", f.Said);
    }

    // ---------------- engines in later stages ----------------

    static Part Engine(Vessel v, int stage, string fuel, double solid = 0, double isp = 250)
    {
        var e = new ModuleEngines { atmosphereCurve = new FloatCurve { value = (float)isp } };
        e.propellants.Add(new Propellant { name = fuel });
        Part p = v.Add("engine", e);
        p.inverseStage = stage;
        if (solid > 0) p.Resources.Add(new PartResource { resourceName = "SolidFuel", amount = solid, info = new PartResourceDefinition { density = 0.0075f } });
        return p;
    }

    static void Stages()
    {
        Func<Action<Vessel>, bool> later = set =>
        {
            var v = new Vessel { currentStage = 2, totalMass = 20 };
            Part burning = Engine(v, 2, "LiquidFuel"); ((ModuleEngines)burning.Modules[0]).EngineIgnited = true;
            set(v);
            return FlightSampler.LaterEngineStage(v);
        };
        Check(!later(v => { }), "low fuel: the last engine burns, so it is called");
        Check(later(v => Engine(v, 1, "LiquidFuel")), "low fuel: not while a normal engine waits in a later stage");
        Check(later(v => Engine(v, 0, "SolidFuel", 850)), "low fuel: nor while a real solid stage does");
        // a Sepratron holds 8 units
        Check(!later(v => { for (int n = 0; n < 8; n++) Engine(v, 1, "SolidFuel", 8, 154); }), "low fuel: eight separation motors are no next stage");
        Check(!later(v => Engine(v, 1, "SolidFuel", 30, 180)), "low fuel: nor is an escape tower");
        Check(!later(v => ((ModuleEngines)Engine(v, 1, "LiquidFuel").Modules[0]).flameout = true), "low fuel: nor an engine that went out");
    }

    // ---------------- height ----------------

    static void Height()
    {
        // KSP gives the height to the zero line here, and the ground far below it as the terrain
        Func<double, double, double, bool, double> h = (radar, altitude, terrain, ocean) =>
            FlightSampler.Height(new Vessel { radarAltitude = radar, altitude = altitude, terrainAltitude = terrain, mainBody = new CelestialBody { ocean = ocean } });
        Check(h(900, 900, -3000, true) == 900, "height: over deep water it is the height to the water");
        Check(h(900, 900, -3000, false) == 3900, "height: on a dry world the ground can be below zero");
        Check(h(250, 1250, 1000, true) == 250 && h(250, 1250, 1000, false) == 250, "height: over land");
        Check(FlightSampler.Height(new Vessel { radarAltitude = 70, altitude = 70, terrainAltitude = -10 }) == 70, "height: without a body nothing breaks");
    }

    // ---------------- a wing that breaks off, or a stage that is dropped ----------------

    static void Joints()
    {
        Check(!FlightSampler.JointBroke(0) && !FlightSampler.JointBroke(float.NaN) && FlightSampler.JointBroke(120), "mayday: a decoupler gives no force, a break does");
        var v = new Vessel();
        Part strut = v.Add("strut"), tank = v.Add("tank"), wing = v.Add("wing", new ModuleLiftingSurface()), far = v.Add("farWing", new PartModule { moduleName = "FARWingAerodynamicModel" });
        Check(!FlightSampler.FliesThePlane(strut) && FlightSampler.FliesThePlane(wing) && FlightSampler.FliesThePlane(far), "mayday: a wing counts, also one of FAR");
        tank.children.Add(strut);
        bool bare = FlightSampler.FliesThePlane(tank);
        strut.children.Add(wing);
        Check(!bare && FlightSampler.FliesThePlane(tank), "mayday: a tank counts with a wing on it");
    }

    // ---------------- maneuver nodes ----------------

    static void Plans()
    {
        var tu = new Tuning();
        Func<PlanWatcher, Vessel, double, string> run = (w, ship, seconds) =>
        {
            string s = "";
            for (double t = 0; t < seconds; t += 0.1)
            {
                Planetarium.now += 0.1;
                w.Update(0.1f, ship, tu);
                if (w.planDue) { w.planDue = false; s += "plan "; }
                if (w.burnDue) { w.burnDue = false; s += "burn "; }
            }
            return s;
        };
        var v = new Vessel { patchedConicSolver = new PatchedConicSolver() };
        List<ManeuverNode> nodes = v.patchedConicSolver.maneuverNodes;
        var p = new PlanWatcher();
        run(p, v, 5);
        Check(!FlightSampler.HasNode(v) && !FlightSampler.HasNode(new Vessel()), "plan: no node");
        nodes.Add(new ManeuverNode { UT = Planetarium.now + 2000, DeltaV = new Vector3d(100) });
        string one = run(p, v, 10);
        nodes.Add(new ManeuverNode { UT = Planetarium.now + 9000, DeltaV = new Vector3d(50) });
        string two = run(p, v, tu.planRateSec + 10);
        run(p, v, tu.planRateSec + 10);
        nodes.RemoveAt(0);
        string gone = run(p, v, tu.planRateSec + 10);
        Check(one == "plan " && FlightSampler.HasNode(v), "plan: a new node gets its talk", one);
        Check(gone == "", "plan: nobody talks about a new plan after a flown node is deleted", gone);
        nodes[0].DeltaV = new Vector3d(80);
        string moved = run(p, v, 10);
        Check(moved == "plan ", "plan: changing the node that is left is one", two + "/" + moved);

        // another ship and back, close to a burn
        nodes[0].UT = Planetarium.now + tu.burnWarnSec - 5;
        string warned = run(p, v, 3);
        p.Reset(); string other = run(p, new Vessel { patchedConicSolver = new PatchedConicSolver() }, 5);
        p.Reset(); string back = run(p, v, 5);
        Check(warned == "burn " && other == "" && back == "", "plan: switching ships and back gives no talk and no second warning", warned + "/" + other + "/" + back);
    }

    // ---------------- docking ----------------

    static readonly Vector3 X = new Vector3(1, 0, 0), Y = new Vector3(0, 1, 0), Z = new Vector3(0, 0, 1);

    static Part Tank(Vessel v, uint id, Part parent, params object[] fuel)
    {
        Part p = v.Add("tank");
        p.flightID = id;
        p.parent = parent;
        for (int k = 0; k < fuel.Length; k += 2)
            p.Resources.Add(new PartResource { resourceName = (string)fuel[k], amount = (int)fuel[k + 1], maxAmount = 400, info = new PartResourceDefinition { id = fuel[k].GetHashCode(), density = 0.005f } });
        return p;
    }

    static void Pumping()
    {
        // two docked ships: tanks 1 and 2, a port on 2, a port on 3, tanks 3 and 4
        var v = new Vessel();
        Part a = Tank(v, 1, null, "LiquidFuel", 400, "ElectricCharge", 100, "Ore", 50), b = Tank(v, 2, a, "LiquidFuel", 0), c = Tank(v, 3, b, "LiquidFuel", 0, "Oxidizer", 0), d = Tank(v, 4, c, "LiquidFuel", 0, "Karbonite", 0);
        var port = new ModuleDockingNode { part = b, state = "PreAttached", dockedPartUId = 3 };
        b.Modules.Add(port);
        Check(FlightSampler.ShipOf(d) == 1, "fuel: ports that were put together in the editor are one ship", "");
        port.state = "Docked (docker)";
        Check(FlightSampler.ShipOf(b) == 1 && FlightSampler.ShipOf(c) == 3 && FlightSampler.ShipOf(d) == 3, "fuel: the port is where the other ship begins", "");
        port.state = "Ready";
        c.Modules.Add(new ModuleDockingNode { part = c, state = "Docked (dockee)", dockedPartUId = 2 });
        Check(FlightSampler.ShipOf(b) == 1 && FlightSampler.ShipOf(d) == 3, "fuel: also when the port of the other ship knows it", "");
        c.Modules.Clear();
        c.Modules.Add(new ModuleGrappleNode { part = c, state = "Grappled", dockedPartUId = 2 });
        Check(FlightSampler.ShipOf(a) == 1 && FlightSampler.ShipOf(d) == 3, "fuel: a claw holds another ship too", "");

        var parts = new List<PartResource>(); var ships = new List<int>();
        FlightSampler.FuelTanks(v, parts, ships);
        string names = string.Join(" ", parts.ConvertAll(r => r.resourceName).ToArray());
        Check(names == "LiquidFuel LiquidFuel LiquidFuel Oxidizer LiquidFuel", "fuel: no power, no ore and nothing that this ship can't burn", names);
        a.Modules.Add(new ModuleRCS { part = a, propellants = { new Propellant { name = "Karbonite" }, new Propellant { name = "ElectricCharge" } } });
        FlightSampler.FuelTanks(v, parts, ships);
        Check(parts.Count == 6 && parts[5].resourceName == "Karbonite" && ships[5] == 3, "fuel: a fuel of a mod counts when a thruster burns it", parts.Count.ToString());

        // 0 and 1 are on the first ship, 2 and 4 on the other
        PumpWatch w = null;
        Action fill = () => { w = new PumpWatch(); w.Reset(); foreach (PartResource r in parts) r.amount = 200; };
        Func<double, int, int, double, string> run = (time, from, to, perSecond) =>
        {
            string said = "";
            for (double t = 0; t < time; t += 0.5)
            {
                if (from >= 0) parts[from].amount -= perSecond * 0.5;
                if (to >= 0) parts[to].amount += perSecond * 0.5;
                var list = new List<FuelTank>();
                for (int k = 0; k < parts.Count; k++) list.Add(new FuelTank { resource = parts[k].info.id, ship = ships[k], amount = parts[k].amount, max = parts[k].maxAmount });
                PumpMoment m = w.Update(list, 0.5, 0.5);
                if (m != PumpMoment.None) said += m + " ";
            }
            return said;
        };
        fill();
        string s = run(2, -1, -1, 0) + run(8, 0, 2, 20) + run(6, -1, -1, 0) + run(8, 1, 4, 20) + run(30, -1, -1, 0);
        Check(s == "Refuel Done ", "fuel: two tanks for the other ship are one refueling, with one end", s);
        s = run(8, 2, 0, 20) + run(30, -1, -1, 0);
        Check(s == "", "fuel: nobody starts about it again right away", s);
        run(200, -1, -1, 0);
        s = run(8, 0, 2, 20) + run(30, -1, -1, 0);
        Check(s == "Refuel Done ", "fuel: but later they do", s);
        fill(); s = run(2, -1, -1, 0) + run(8, 0, 1, 20) + run(30, -1, -1, 0);
        Check(s == "Move ", "fuel: to another tank of the same ship", s);
        fill(); s = run(2, -1, -1, 0) + run(6, 0, 1, 20) + run(6, 0, 2, 20) + run(30, -1, -1, 0);
        Check(s == "Move Refuel Done ", "fuel: first in the ship and then to the other one", s);
        fill(); s = run(2, -1, -1, 0) + run(9, 0, -1, 20) + run(9, -1, 0, 20) + run(30, -1, -1, 0);
        Check(s == "", "fuel: an engine that burns or a drill that fills is no transfer", s);
        fill(); s = run(2, -1, -1, 0) + run(1, 0, 2, 8) + run(30, -1, -1, 0);
        Check(s == "", "fuel: a short tap is not worth a word", s);
        fill(); s = run(2, -1, -1, 0) + run(60, 0, 2, 0.5) + run(30, -1, -1, 0);
        Check(s == "", "fuel: a trickle is no pump", s);
        fill(); run(2, -1, -1, 0); w.NewParts(); parts[0].amount -= 100; parts[2].amount += 100; s = run(20, -1, -1, 0);
        Check(s == "", "fuel: other parts after a staging or an undocking are no transfer", s);
    }

    static void Docking()
    {
        // the ship: nose up y, right x, top -z. The port points along facing, the target sits ahead of it and off to one side
        var ship = new Transform { up = Y, right = X, forward = Z };
        Func<Transform, Vector3, Vector3, string> side = (t, facing, off) =>
        {
            var i = new DockInput();
            DockingGeometry.Sides(t, facing * 20 + off * 5, facing, ref i);
            return (DockReader.SideCall(i.right, i.up, i.ahead, 1) ?? "none").Replace("dock_", "");
        };
        string nose = side(ship, Y, X) + " " + side(ship, Y, -X) + " " + side(ship, Y, -Z) + " " + side(ship, Y, Z);
        Check(nose == "right left up down", "docking: a port on the nose", nose);
        string top = side(ship, -Z, X) + " " + side(ship, -Z, -X) + " " + side(ship, -Z, Y) + " " + side(ship, -Z, -Y);
        Check(top == "right left forward back", "docking: a port on top of the ship", top);
        string flank = side(ship, X, Y) + " " + side(ship, X, -Y) + " " + side(ship, X, -Z) + " " + side(ship, X, Z);
        Check(flank == "forward back up down", "docking: a port on the right side", flank);
        string rear = side(ship, -Y, X) + " " + side(ship, -Y, -Z) + " " + side(ship, -Y, new Vector3(0, 0, 0));
        Check(rear == "right up none", "docking: a port at the back, and one straight ahead of the port", rear);
        // every attitude of the ship gives the same words
        string turned = "";
        Vector3[] axes = { X, Y, Z, -X, -Y, -Z };
        foreach (Vector3 up in axes)
            foreach (Vector3 right in axes)
            {
                if (Vector3.Dot(up, right) != 0) continue;
                var t = new Transform { up = up, right = right, forward = Vector3.Cross(right, up) };
                string s = side(t, -t.forward, t.right) + " " + side(t, -t.forward, t.up) + " " + side(t, t.up, -t.right) + " " + side(t, t.up, t.forward);
                if (s != "right forward left down") turned += s + "; ";
            }
        Check(turned == "", "docking: the same words however the ship is turned", turned);

        // the speed, measured at the ports
        Vessel a = new Vessel(), b = new Vessel();
        ModuleDockingNode mine = Port(a, new Vector3(0, 0, 0), Y), theirs = Port(b, new Vector3(0, 30, 0), -Y);
        var geo = new DockingGeometry();
        float dist = geo.PortDistance(a, b, theirs);
        int intent = geo.Intent(theirs, 45);
        Vector3 to, face;
        bool best = geo.Best(out to, out face);
        Check(dist == 30 && best && (intent & DockIntent.Compatible) != 0 && (intent & DockIntent.Facing) != 0 && Math.Abs(geo.OffAngle) < 0.1, "docking: two ports that face each other", dist + " " + intent + " " + geo.OffAngle);
        mine.part.Rigidbody = new Rigidbody { velocity = new Vector3(0, 2.1f, 0) }; theirs.part.Rigidbody = new Rigidbody();
        float straight = geo.Closing(new Vector3(0, 0, 0));
        mine.part.Rigidbody.velocity = new Vector3(3, 0.5f, 0);
        float across = geo.Closing(new Vector3(0, 0, 0));
        mine.part.Rigidbody.velocity = new Vector3(0, -1, 0);
        float away = geo.Closing(new Vector3(0, 0, 0));
        Check(Math.Abs(straight - 2.1) < 1e-4 && Math.Abs(across - 0.5) < 1e-4 && Math.Abs(away + 1) < 1e-4, "docking: the speed toward the port, not the speed sideways", straight + " " + across + " " + away);
        var said = new List<ReadCall>(); var r = new DockReader(); string words = "";
        for (double d = 60; d > 45; d -= 2.1 * 0.02)
        {
            r.Update(new DockInput { ready = true, dist = d, closing = straight, angle = 0 }, 0.02, said);
            foreach (ReadCall c in said) if (c.English != null) words += c.English + " ";
            said.Clear();
        }
        Check(words.Contains("Fifty. Closing at two."), "docking: 2.1 m/s is read as two", words);
    }

    static ModuleDockingNode Port(Vessel v, Vector3 at, Vector3 facing)
    {
        var n = new ModuleDockingNode { nodeTransform = new Transform { position = at, forward = facing }, vessel = v };
        v.Add("dockingPort2", n);
        return n;
    }

    // ---------------- events and ship switches ----------------

    static void Events()
    {
        Check(EventPriority.Alarm(EventPriority.PartLost) && EventPriority.Alarm(EventPriority.CrewLost) && EventPriority.Alarm(EventPriority.VesselLost)
              && !EventPriority.Alarm(EventPriority.Power) && !EventPriority.Alarm(EventPriority.Science) && !EventPriority.Alarm(0), "mayday: what counts as one");
        string kept = "";
        foreach (string ev in new[] { EventWatchers.Crash, EventWatchers.ProbeCrash, EventWatchers.CrewLost, EventWatchers.Science, EventWatchers.PartLost, EventWatchers.PowerLow })
            kept += (EventWatchers.KeptOnSwitch(ev, true, false) ? "w" : "-") + (EventWatchers.KeptOnSwitch(ev, false, false) ? "s" : "-") + (EventWatchers.KeptOnSwitch(ev, false, true) ? "e" : "-") + " ";
        Check(kept == "w-- w-- wse --e --- --- ", "crash: the call stays on another piece of the wreck, also of a probe, and not on another ship", kept);
        var crash = EventWatchers.Make(EventWatchers.ProbeCrash, "tense", EventWatchers.Any, "", false, 8, EventPriority.PartLost);
        Check(EventPriority.Alarm(crash.priority), "crash: a probe that crashes is a mayday too");
    }

    // ---------------- stranded ----------------

    static void Stranded()
    {
        Check(StrandWatch.LongFall(false, true, 511) && !StrandWatch.LongFall(true, true, 511)
              && !StrandWatch.LongFall(false, false, 511) && !StrandWatch.LongFall(false, true, 42),
              "stranded: a long dry fall in space away from home leaves time to call for help");
        // Kerbin: 3.5316e12, 600 km, 70 km of air. The Mun: 6.5138e10, 200 km
        double low = WayHome.Lower(3.5316e12, 700000, 700000, 670000), far = WayHome.Lower(3.5316e12, 12000000, 3000000, 670000);
        Check(WayHome.Lower(3.5316e12, 12000000, 640000, 670000) == 0 && low > 10 && low < 40 && far > 100 && far < 300
              && double.IsInfinity(WayHome.Lower(3.5316e12, double.NaN, 3000000, 670000)), "stranded: the speed to come down at home", low + " " + far);
        double leave = WayHome.Escape(6.5138e10, 210000, 210000, 200000, 210000), little = WayHome.Speed(4.5, 0.12, 240);
        Check(leave > 200 && leave < 260 && WayHome.Escape(6.5138e10, 210000, 210000, 200000, -300000) == 0
              && little > 50 && little < 80 && WayHome.Speed(4.5, 0, 240) == 0, "stranded: the RCS fuel of a capsule does not leave an orbit of the Mun", leave + " " + little);
        double inf = double.PositiveInfinity, nan = double.NaN;
        Check(!WayHome.CanMove(false, false, 0, true, 35, false, inf) && !WayHome.CanMove(false, true, 12, true, 35, false, inf)
              && !WayHome.CanMove(false, false, 0, false, 0, false, nan), "stranded: RCS and the last drops do not bring a ship home from Jool");
        Check(WayHome.CanMove(false, true, 500, false, 0, false, inf) && WayHome.CanMove(true, true, 0, false, 0, false, inf)
              && WayHome.CanMove(false, true, 12, true, 35, false, 40) && WayHome.CanMove(false, false, 0, true, 35, false, nan)
              && WayHome.CanMove(false, true, 12, false, 0, true, nan) && !WayHome.CanMove(false, false, 0, true, 35, true, nan), "stranded: with enough fuel nobody is");
        var w = new StrandWatch { HadEngines = true };
        bool probe = w.Counts(false, false, false, true, false);
        w.NewShip();
        bool satellite = w.Counts(false, false, false, true, false), crew = w.Counts(false, false, false, false, false);
        Check(probe && !satellite && crew, "stranded: a satellite without an engine is fine, also after a switch from a ship with one");
        w.HadEngines = true;
        for (double t = 0; t < 30; t += 0.1) w.Update(new StrandInput { ready = true, counts = true, after = 20 }, false, 0.1);
        var dry = new StrandInput { ready = true, counts = true, after = 20 };
        w.Retry();
        Check(w.Update(dry, false, 1) == StrandCall.None && w.Update(dry, false, 2) == StrandCall.Open && w.Said == 0,
              "stranded: retry an unavailable opening without counting it");
        Check(!w.LandingReply(true, false), "stranded: open with a rescue call");
        w.Spoke(StrandCall.Open, 0);
        Check(w.LandingReply(true, false) && !w.LandingReply(false, false) && !w.LandingReply(true, true),
              "stranded: acknowledge the landing only aboard a grounded ship");
        w.Spoke(StrandCall.Talk, 0);
        Check(!w.LandingReply(true, false), "stranded: only one landing exchange");
        bool on = w.Stranded;
        w.Reset();
        Check(on && !w.Stranded && w.HadEngines, "stranded: a probe that threw its engine away stays one that had it");
        w.HadEngines = true;
        Check(!w.Counts(true, false, false, true, false) && !w.Counts(false, true, false, false, true) && w.Counts(false, true, true, false, true) && !w.Counts(false, false, false, true, true),
              "stranded: not a station, a rover that drives or a probe on the ground");
    }

    // ---------------- where a crew without a ship can go ----------------

    static void Havens()
    {
        Check(HavenRules.Judge(2, 2, true, false) == Haven.Ride && HavenRules.Judge(4, 2, false, true) == Haven.Shelter
              && HavenRules.Judge(4, 2, false, false) == Haven.Dark, "haven: a ship that flies, a cabin with power and a dark one");
        Check(HavenRules.Judge(1, 2, true, true) == Haven.None && HavenRules.Judge(0, 0, true, true) == Haven.None,
              "haven: a full base or a ship that leaves somebody behind is no help");
        Check(HavenRules.Better(Haven.Ride, 9000, Haven.Shelter, 100) && !HavenRules.Better(Haven.Dark, 100, Haven.Shelter, 9000)
              && HavenRules.Better(Haven.Shelter, 100, Haven.Shelter, 200) && !HavenRules.Better(Haven.None, 1, Haven.None, 2),
              "haven: the best place wins, then the nearest");
        Check(HavenRules.Flies(60, 5, 1.63) && !HavenRules.Flies(2, 5, 1.63) && !HavenRules.Flies(0, 5, 0) && HavenRules.Flies(2, 5, 0),
              "haven: an ion engine does not lift a ship off the Mun");
        Check(HavenRules.Filled(50, 100) && !HavenRules.Filled(0.5, 100) && !HavenRules.Filled(0, 0), "haven: the last drop is no fuel and no power");
        var a = new ArrivalWatch();
        int landings = 0;
        for (int i = 0; i < 20; i++) if (a.Update(true, 0, 1)) landings++;
        for (int i = 0; i < 20; i++) if (a.Update(i > 10, 400, 1)) landings++;
        Check(landings == 0, "rescue: parked, or a hop next to its own crew, is no arrival", landings);
        for (int i = 0; i < 40; i++) if (a.Update(i > 10, i < 5 ? 5000 : 50, 1)) landings++;
        Check(landings == 1, "rescue: a ship from high up arrives once", landings);
        a.OtherBody();
        Check(a.Coming, "rescue: a ship on its way is still coming in", null);
        Check(!a.Update(false, 7, 1) && !a.Update(true, 0, 1) && !a.Update(true, 0, 1) && a.Update(true, 0, 1), "rescue: from another world, and it has to stand still");
        Check(!a.Coming, "rescue: it is no longer coming in once it stands still", null);
        var seen = new Dictionary<string, HashSet<string>>();
        foreach (string row in File.ReadAllLines("GameData/Lonapse/Phrases/Crew/haven.tsv"))
        {
            string[] c = row.Split('\t');
            // rows with a condition do not count, they can all be off
            if (c.Length < 13 || !c[5].StartsWith("flight.haven_") || c[8] != "") continue;
            string who = c[5] + c[2][c[2].Length - 3];
            if (!seen.ContainsKey(who)) seen[who] = new HashSet<string>();
            seen[who].Add(c[2]);
        }
        string few = "";
        foreach (string e in new[] { "ride", "base", "dark", "in_ride", "in", "in_dark" })
            foreach (char w in "cps")
                if (!seen.ContainsKey("flight.haven_" + e + w) || seen["flight.haven_" + e + w].Count < 3) few += e + " " + w + ", ";
        Check(few == "", "haven: always something to say, with Mission Control, with two and alone", few);
    }

    // ---------------- our own source ----------------

    static void Source()
    {
        var head = new Regex(@"^        (?:\[[^\]]*\] )?(?:(?:public|private|internal|static|override) )*[\w<>\[\],.]+ (\w+)\([^;]*$");
        // these only run from the debug window, choose the event by its priority, or are the preempt itself
        string[] free = { "DebugPlayProbe", "DebugPlayProbeCrew", "DebugPlayRandomCore", "PreemptChatter", "QueueEvent" };
        // every caller that lets this one cut in checks the mayday itself
        string[] callers = { "EnqueueProbeReaction" };
        string open = "", text = "", heights = "";
        int cuts = 0;
        foreach (string file in Directory.GetFiles("src", "*.cs", SearchOption.AllDirectories))
        {
            string[] lines = File.ReadAllLines(file);
            if (file.Contains("ChatterDirector")) text += string.Join("\n", lines);
            string method = ""; int from = 0;
            for (int n = 0; n < lines.Length; n++)
            {
                Match m = head.Match(lines[n]);
                if (m.Success) { method = m.Groups[1].Value; from = n; }
                string code = lines[n].Split(new[] { "//" }, StringSplitOptions.None)[0];
                if (Regex.IsMatch(code, @"\.(radarAltitude|heightFromTerrain)\b") && !file.EndsWith("FlightSampler.Reads.cs", StringComparison.Ordinal)
                    && !code.Contains("MaxAbundanceAltitude")) heights += file + ":" + (n + 1) + " ";
                if (m.Success || !code.Contains("PreemptChatter(") || Array.IndexOf(free, method) >= 0 || Array.IndexOf(callers, method) >= 0) continue;
                cuts++;
                string before = string.Join("\n", lines, from, n - from + 1);
                if (!before.Contains("AlarmOnAir") && !before.Contains("airEventPrio")) open += file + ":" + (n + 1) + " " + method + "; ";
            }
        }
        Check(cuts >= 12 && open == "", "mayday: everything that cuts off talk looks for a mayday first", cuts + " " + open);
        foreach (string name in new[] { "EnqueueRelief", "DockedTalk", "EnqueueBurnSoon" })
        {
            int at = text.IndexOf(" void " + name + "(", StringComparison.Ordinal);
            if (at < 0) at = text.IndexOf(" bool " + name + "(", StringComparison.Ordinal);
            int guard = at < 0 ? -1 : text.IndexOf("AlarmOnAir", at, StringComparison.Ordinal), probe = at < 0 ? -1 : text.IndexOf("host.probeMode", at, StringComparison.Ordinal);
            Check(at > 0 && guard > 0 && guard < probe, "mayday: " + name + " looks for it before the probe reacts", guard + " " + probe);
        }
        int urgent = Regex.Matches(text, @"EnqueueProbeReaction\([^;]*, (true|hard)\)").Count;
        Check(urgent == 3, "mayday: no new probe reaction that cuts in without a look at it", urgent);
        Check(heights == "", "height: nobody reads the height of KSP directly, it is wrong over water or below zero", heights);
        int reset = text.IndexOf("void ResetPacing(", StringComparison.Ordinal), wreck = text.IndexOf("AftermathVesselChanged();", reset, StringComparison.Ordinal),
            events = text.IndexOf("ResetEventsForVessel(", reset, StringComparison.Ordinal);
        Check(reset > 0 && wreck > 0 && wreck < events, "crash: a ship switch looks at the wreck before it drops the events");
    }
}

// ---------------- the stand-in for Unity, KSP, RealChute and FAR ----------------

namespace UnityEngine
{
    public static class Time { public static float unscaledTime = 100; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public float sqrMagnitude { get { return Dot(this, this); } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector3 normalized { get { return this * (1 / magnitude); } }
        public static float Dot(Vector3 a, Vector3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
        public static Vector3 Cross(Vector3 a, Vector3 b) { return new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
        public static Vector3 ProjectOnPlane(Vector3 v, Vector3 n) { return v - n * (Dot(v, n) / Dot(n, n)); }
        public static float Angle(Vector3 a, Vector3 b) { return (float)(Math.Acos(Math.Max(-1, Math.Min(1, Dot(a, b) / (a.magnitude * b.magnitude)))) * 180 / Math.PI); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vector3 operator -(Vector3 a) { return a * -1; }
        public static Vector3 operator *(Vector3 a, float k) { return new Vector3(a.x * k, a.y * k, a.z * k); }
    }
    public class Transform { public Vector3 position, up, right, forward; }
    public class Rigidbody { public Vector3 velocity; public Vector3 GetPointVelocity(Vector3 at) { return velocity; } }
}

public struct Vector3d { public double magnitude; public Vector3d(double m) { magnitude = m; } }
public interface ITargetable { }
public class CelestialBody { public bool ocean; }
public class ManeuverNode { public double UT; public Vector3d DeltaV; }
public class PatchedConicSolver { public List<ManeuverNode> maneuverNodes = new List<ManeuverNode>(); }
public static class Planetarium { public static double now = 1000; public static double GetUniversalTime() { return now; } }
public class FloatCurve { public float value; public float Evaluate(float at) { return value; } }
public class AvailablePart { public string name, title; }
public class PartResourceDefinition { public float density; public int id; }
public class PartResource { public string resourceName; public double amount, maxAmount; public PartResourceDefinition info; }
public enum ResourceFlowMode { ALL_VESSEL }
public class Propellant { public string name; public bool ignoreForIsp; public int id; public double minResToLeave; public ResourceFlowMode GetFlowMode() { return ResourceFlowMode.ALL_VESSEL; } }
public class PartModule { public Part part; public string moduleName; }
public class PartModuleList : List<PartModule> { public bool Contains(string name) { return Exists(m => m.moduleName == name); } }
public class ModuleLiftingSurface : PartModule { }
public class ModuleEngines : PartModule { public bool EngineIgnited, flameout; public List<Propellant> propellants = new List<Propellant>(); public FloatCurve atmosphereCurve; }
public class ModuleDockingNode : PartModule, ITargetable { public Transform nodeTransform; public string state = "Ready", nodeType = "size1"; public Vessel vessel; public uint dockedPartUId; }
public class ModuleGrappleNode : PartModule { public string state = "Ready"; public uint dockedPartUId; }
public class ModuleRCS : PartModule { public List<Propellant> propellants = new List<Propellant>(); }
public class ModuleParachute : PartModule
{
    public enum deploymentStates { STOWED, ACTIVE, SEMIDEPLOYED, DEPLOYED, CUT }
    public enum deploymentSafeStates { SAFE, RISKY, UNSAFE, NONE }
    public deploymentStates deploymentState;
    public deploymentSafeStates deploymentSafeState;
}
public class Part
{
    public PartModuleList Modules = new PartModuleList();
    public List<PartResource> Resources = new List<PartResource>();
    public List<Part> children = new List<Part>();
    public AvailablePart partInfo;
    public int inverseStage;
    public uint flightID;
    public Part parent;
    public Rigidbody Rigidbody;
    public T FindModuleImplementing<T>() where T : class { foreach (PartModule m in Modules) if (m is T) return m as T; return null; }
    public void GetConnectedResourceTotals(int id, ResourceFlowMode mode, out double amount, out double max, bool pulling) { amount = max = 0; }
}
public class Vessel
{
    public Guid id = Guid.NewGuid();
    public List<Part> parts = new List<Part>();
    public PatchedConicSolver patchedConicSolver;
    public CelestialBody mainBody;
    public int currentStage;
    public double totalMass, radarAltitude, altitude, terrainAltitude;
    public bool packed;
    public Part GetReferenceTransformPart() { return null; }
    public Part Add(string name, params PartModule[] modules)
    {
        var p = new Part { partInfo = new AvailablePart { name = name, title = name } };
        foreach (PartModule m in modules) { m.part = p; p.Modules.Add(m); }
        parts.Add(p);
        return p;
    }
}

namespace RealChute
{
    public enum SafeState { SAFE, RISKY, DANGEROUS }
    public class Parachute
    {
        public string State = "STOWED";
        private SafeState safeState;   // private in the real one as well
        public SafeState Safe { set { safeState = value; } get { return safeState; } }
        public float deployedDiameter;
        public string DeploymentState { get { return State; } }
    }
    public class RealChuteModule : PartModule { public List<Parachute> parachutes = new List<Parachute>(); public bool armed, staged; }
}
namespace FerramAerospaceResearch.RealChuteLite
{
    public class RealChuteFAR : PartModule
    {
        public string State = "STOWED";
        private RealChute.SafeState safeState;
        public RealChute.SafeState Safe { set { safeState = value; } get { return safeState; } }
        public float deployedDiameter = 50;
        public bool armed, staged;
        public string DeploymentState { get { return State; } }
    }
}

namespace Lonapse
{
    public static class Log
    {
        static readonly List<string> lines = new List<string>();
        public static bool Said(string line) { return lines.Contains(line); }
        public static void Info(string m) { lines.Add(m); }
        public static void WarnOnce(string key, string m) { throw new Exception(m); }
    }
    public static class RuntimeLines { public static string Number(long n, bool apocope) { return n.ToString(); } }
    /// <summary>Only what these files ask for. The real values are in Settings.cs, which needs more of KSP.</summary>
    public class Tuning
    {
        public float burnWarnSec = 60, planRateSec = 60;
        public float dockApproachDist, dockApproachHold, dockApproachSpeed, dockChatHold, dockCloseDist, dockCloseExit, dockCloseMax, dockCloseMin, dockClosingRate, dockGuardDist, dockGuardMax, dockRearmDist;
    }
}
