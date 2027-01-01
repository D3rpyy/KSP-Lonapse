// Offline tests for planes: the stress of a plane, the takeoff, the launch calls, the tower and the cockpit warnings. Part of Tests.cs, run with tests/run.sh.
using System;
using System.Collections.Generic;
using Lonapse;

public static partial class Tests
{
    static void PlaneTests()
    {
        RocketStays("launch", new[] {
            Air(5, 100, 95, 500, 1.6, .05, .34, 320, 1.1, .9, 1, "launch"), Air(30, 450, 350, 10000, 2.2, .1, .42, 450, .29, .6, 1, "ascent"),
            Air(42, 900, 500, 17000, 2.8, .1, .6, 1200, .08, .4, 1, "ascent"), Air(38, 1300, 400, 20000, 3.1, .1, .7, 1600, .04, .2, 1, "ascent"),
            Air(2, 2000, 150, 40000, 2.5, .05, .6, 1500, .001, .1, 1, "ascent") },
            new[] { 0.116878, 0.296127, 0.728721, 0.782814, 0.561264 });
        RocketStays("tumble", new[] { Air(30, 450, 200, 10000, 4, 5, .42, 450, .29, .6, 1, "ascent") }, new[] { 0.968422 });
        RocketStays("reentry", new[] {
            Air(5, 2200, -120, 45000, 1, .1, .6, 1800, .002, .1, 0, "reentry"), Air(30, 1500, -250, 25000, 5, .2, .8, 1900, .03, .1, 0, "reentry"),
            Air(12, 300, -200, 8000, 2, .2, .5, 500, .35, .1, 0, "descent") }, new[] { 0.375882, 0.536413, 0.209746 });
        RocketStays("capsule landing", new[] {
            Air(.5, 30, -25, 1500, 1, .1, .35, 310, 1.1, .1, 0, "descent"), Air(.03, 7, -7, 100, 1, .1, .34, 310, 1.2, .1, 0, "descent") },
            new[] { 0.116878, 0.054839 });
        RocketStays("dive", new[] { Air(40, 280, -250, 1500, 1, .3, .4, 360, 1.0, .1, 0, "descent") }, new[] { 0.918547 });

        // steady flight, a minute each
        float low = PlaneStress(Air(34, 250, 0, 1000, 1, 0, .35, 330, 1.09, .6, 1, "cruise"), 60f);
        float fast = PlaneStress(Air(59, 320, 0, 500, 1, 0, .37, 350, 1.15, .6, 1, "cruise"), 60f);
        float run = PlaneStress(Air(43, 1200, 0, 18000, 1.1, 0, .60, 1300, .06, .6, 1, "cruise"), 60f);
        float hot = PlaneStress(Air(39, 1400, 0, 20000, 1.1, 0, .75, 1700, .04, .6, 1, "cruise"), 60f);
        Check(CrewBand(low, 0.1f) == Band.Calm && CrewBand(fast, 0.1f) == Band.Calm && CrewBand(run, 0.5f) == Band.Calm,
              "plane: the crew is calm in steady fast flight", low + " " + fast + " " + run);
        Check(CrewBand(hot, 0.5f) != Band.Panic && CrewBand(hot, 0.1f) != Band.Panic, "plane: a warm speed run is no panic", hot.ToString());
        FlightSample roll = Air(17, 200, 0, 3000, 1.2, 3, .33, 320, .85, .6, 1, "cruise"); roll.rollRate = 3;
        Check(CrewBand(PlaneStress(roll, 10f), 0.5f) == Band.Calm, "plane: an aileron roll stays calm", null);

        // low and wild, like the first flight in the game: turns at 5 G, fast in thick air, down and up again
        float turns = PlaneStress(Air(38, 250, 10, 200, 5, .8, .36, 340, 1.2, .6, 1, "cruise"), 60f);
        float swoop = PlaneStress(Air(25, 200, -25, 250, 3, .5, .36, 340, 1.2, .6, 1, "cruise"), 10f);
        float final = PlaneStress(Air(9, 125, -12, 50, 1.1, .1, .35, 330, 1.2, .6, .2, "descent"), 10f);
        Check(CrewBand(turns, 0.3f) == Band.Calm && CrewBand(swoop, 0.3f) == Band.Calm && CrewBand(final, 0.3f) == Band.Calm,
              "plane: hard turns, a swoop and a fast approach stay calm", turns + " " + swoop + " " + final);

        // real danger
        FlightSample tumble = roll; tumble.omega = 5; tumble.rollRate = 0.5;
        float tumbling = PlaneStress(tumble, 20f);
        float burning = PlaneStress(Air(39, 1400, 0, 20000, 1.1, 0, .95, 1700, .04, .6, 1, "cruise"), 60f);
        float diving = PlaneStress(Air(30, 280, -250, 1500, 1, .3, .4, 360, 1.0, .5, 0, "descent"), 5f);
        Check(CrewBand(tumbling, 0.5f) == Band.Panic && CrewBand(burning, 0.5f) == Band.Panic && CrewBand(diving, 0.5f) == Band.Panic,
              "plane: a tumble, overheating and a dive at the ground still panic", tumbling + " " + burning + " " + diving);

        // who is a plane
        PlaneInput g = new PlaneInput(); g.onGround = true; g.inAir = true;
        Func<PlaneInput, double, double, PlaneInput> fly = (i, speed, climb) => { i.onGround = false; i.srfSpeed = speed; i.vs = climb; return i; };
        Func<PlaneInput, PlaneInput, double, bool> after = (stand, air, time) =>
        {
            PlaneWatch w = new PlaneWatch(); w.Update(stand, 0.1);
            for (double t = 0; t < time; t += 0.1) w.Update(air, 0.1);
            return w.Plane;
        };
        PlaneInput marked = g; marked.marked = true;
        PlaneInput jet = g; jet.mayBePlane = jet.wings = jet.jets = true;
        PlaneInput glider = g; glider.mayBePlane = glider.wings = true;
        PlaneInput rocket = glider; rocket.noseUp = true;
        PlaneInput cockpitRocket = marked; cockpitRocket.noseUp = true;
        PlaneInput rover = jet; rover.mayBePlane = false;
        PlaneWatch pw = new PlaneWatch();
        Check(pw.Update(marked, 0.1) && new PlaneWatch().Update(jet, 0.1) && !new PlaneWatch().Update(glider, 0.1)
              && !new PlaneWatch().Update(cockpitRocket, 0.1) && !new PlaneWatch().Update(rover, 0.1),
              "plane: on the ground by type or by wings and jets, not with the nose up", null);
        Check(after(glider, fly(glider, 90, 10), 1) && !after(rocket, fly(rocket, 30, 30), 1) && !after(rover, fly(rover, 30, 3), 20),
              "plane: a runway takeoff with wings makes one, a pad launch and a jumping rover do not", null);
        PlaneWatch finned = new PlaneWatch();
        finned.Update(rocket, 0.1);
        for (int i = 0; i < 100; i++) finned.Update(fly(rocket, 30, 30), 0.1);
        for (int i = 0; i < 6000; i++) finned.Update(fly(rocket, 1500, 100), 0.1);
        Check(!finned.Plane, "plane: a finned rocket that flies level without jets stays a rocket", null);
        Check(!after(cockpitRocket, fly(cockpitRocket, 400, 350), 120) && after(cockpitRocket, fly(cockpitRocket, 400, 20), 6),
              "plane: a cockpit on a rocket is a plane only after level flight", null);
        Func<PlaneInput, bool, bool, bool, PlaneInput> with = (i, thrust, jetThrust, inAir) => { i.thrust = thrust; i.jetThrust = jetThrust; i.inAir = inAir; return i; };
        Action<PlaneWatch, PlaneInput, double> run2 = (w, i, time) => { for (double t = 0; t < time; t += 0.1) w.Update(i, 0.1); };
        // a rocket on a capsule with a cockpit under it: KSP says Plane, but it is none, also not after a short hop
        PlaneInput podded = cockpitRocket; podded.capsule = podded.wings = true;
        PlaneWatch hop = new PlaneWatch();
        run2(hop, podded, 1); run2(hop, with(fly(podded, 100, 95), true, false, true), 20);
        bool never = !hop.Plane;
        run2(hop, with(fly(podded, 200, 20), false, false, true), 30); never &= !hop.Plane;
        run2(hop, with(fly(podded, 190, -150), false, false, true), 30); never &= !hop.Plane && !hop.Craft;
        PlaneInput podJet = marked; podJet.capsule = podJet.wings = podJet.jets = true;
        Check(never && new PlaneWatch().Update(podJet, 0.1), "plane: a cockpit on a craft built from a capsule makes no plane, wings and jets on a runway do", null);
        PlaneInput turn = fly(cockpitRocket, 900, 200);   // a gravity turn, well below 30 degrees
        PlaneWatch shuttle = new PlaneWatch();
        run2(shuttle, cockpitRocket, 1); run2(shuttle, with(fly(cockpitRocket, 100, 95), true, false, true), 20);
        run2(shuttle, with(turn, true, false, true), 120);
        bool launching = !shuttle.Plane;
        run2(shuttle, with(turn, false, false, true), 3); run2(shuttle, with(turn, true, false, true), 30);
        Check(launching && !shuttle.Plane, "plane: a gravity turn under thrust is still a launch, also after a short staging gap", null);
        run2(shuttle, with(fly(cockpitRocket, 2200, 0), true, false, false), 60);
        bool space = !shuttle.Plane;
        run2(shuttle, with(fly(cockpitRocket, 2000, -80), false, false, true), 6);
        Check(space && shuttle.Plane, "plane: a shuttle marked as Plane is one on the way back from space", null);
        PlaneWatch aborted = new PlaneWatch();
        run2(aborted, cockpitRocket, 1); run2(aborted, with(turn, true, false, true), 20); run2(aborted, with(turn, false, false, true), 6);
        PlaneWatch vtol = new PlaneWatch();
        run2(vtol, marked, 1); run2(vtol, with(fly(marked, 5, 5), true, true, true), 5);
        bool rising = vtol.Plane;
        foreach (PlaneInput aircraft in new[] { jet, new PlaneInput { marked = true, wings = true, onGround = true, inAir = true } })
        {
            var watch = new PlaneWatch();
            watch.Update(aircraft, .02);
            bool stays = watch.Update(fly(aircraft, 0, 0), .02);
            run2(watch, fly(aircraft, 210, -199), 60);
            Check(stays && watch.Plane && after(aircraft, fly(aircraft, 12, 1), 1),
                  "plane: a marked plane or jet probe stays a plane after a move, dive or slow takeoff", null);
        }
        Check(new PlaneWatch().Update(fly(jet, 100, 90), .02), "plane: reload a climbing jet probe", null);
        run2(vtol, with(fly(marked, 120, 5), true, true, true), 6);
        Check(aborted.Plane && rising && vtol.Plane, "plane: an aborted launch recovers and a level VTOL stays a plane", null);
        // a cheat puts a rocket with fins from the pad into an orbit, with a lifting capsule it stays no plane
        PlaneWatch moved = new PlaneWatch();
        moved.Update(rocket, 0.1);
        PlaneInput orbit = fly(rocket, 550, 0); orbit.inAir = false; orbit.airless = true; orbit.noseUp = false;
        run2(moved, orbit, 20);
        Check(!moved.Plane, "plane: a rocket that jumps from the pad into orbit is none", null);
        // a lander with a plane cockpit, loaded in orbit
        PlaneWatch cockpitLander = new PlaneWatch();
        PlaneInput over = orbit; over.marked = true;
        run2(cockpitLander, over, 5);
        bool gliding = cockpitLander.Plane;
        over.vs = -20; over.srfSpeed = 21; over.noseUp = over.thrust = true;
        run2(cockpitLander, over, 3);
        Check(gliding && !cockpitLander.Plane, "plane: on its engines over the Mun it is a lander", null);
        over.noseUp = false; over.onGround = true; over.srfSpeed = over.vs = 0;
        run2(cockpitLander, over, 1);
        Check(cockpitLander.Plane, "plane: on its wheels there it is a plane again", null);
        Check(!PlaneWatch.RunwayTakeoff(5, 0) && !PlaneWatch.RunwayTakeoff(50, 50) && PlaneWatch.RunwayTakeoff(80, 8), "plane: RunwayTakeoff", null);

        // phases of a plane
        FlightPhaseClassifier c = new FlightPhaseClassifier();
        double clock = 0;
        var path = new List<string>();
        Action<double, PhaseSituation, double, double, double, double> leg = (sec, sit, climb, alt, mach, thr) =>
        {
            for (double end = clock + sec; clock < end; clock += 0.5)
            {
                PhaseInput i = new PhaseInput();
                i.situation = sit; i.verticalSpeed = climb; i.altitude = alt; i.height = Math.Max(0, alt - 70); i.atmosphereDepth = 70000;
                i.atmDensity = 0.5; i.mach = mach; i.throttle = thr; i.srfSpeed = mach * 320; i.plane = true;
                string p = c.Update(i, clock);
                if (path.Count == 0 || path[path.Count - 1] != p) path.Add(p);
            }
        };
        leg(5, PhaseSituation.PRELAUNCH, 0, 70, 0, 0.5); leg(15, PhaseSituation.LANDED, 0, 70, 0.2, 1);
        leg(60, PhaseSituation.FLYING, 15, 600, 0.6, 1); leg(300, PhaseSituation.FLYING, 0, 5000, 0.7, 0.6);
        leg(60, PhaseSituation.FLYING, -5, 4500, 0.7, 0.5); leg(60, PhaseSituation.FLYING, 0, 20000, 4.5, 1);
        leg(30, PhaseSituation.FLYING, -3, 20000, 4.5, 1); leg(60, PhaseSituation.FLYING, -5, 900, 0.4, 0.2);
        leg(10, PhaseSituation.LANDED, 0, 70, 0.1, 0);
        string flown = string.Join(" ", path.ToArray());
        Check(flown == "prelaunch landed cruise descent landed", "plane phases: a flight is cruise until the approach", flown);
        path.Clear();
        leg(30, PhaseSituation.FLYING, 100, 22000, 4.5, 1); leg(30, PhaseSituation.ORBITING, 0, 80000, 0, 0);
        leg(60, PhaseSituation.FLYING, -60, 45000, 6, 0); leg(60, PhaseSituation.FLYING, -20, 12000, 0.9, 0);
        leg(60, PhaseSituation.FLYING, -6, 800, 0.3, 0); leg(10, PhaseSituation.LANDED, 0, 70, 0.1, 0);
        flown = string.Join(" ", path.ToArray());
        Check(flown == "landed ascent orbit reentry cruise descent landed", "plane phases: to orbit and back", flown);
        Check(FlightPhase.IsIdle(FlightPhase.Cruise) && !FlightPhase.IsSerious(FlightPhase.Cruise), "plane phases: cruise is idle", null);
        Check(!PhraseTable.PartTopicOk("rocket", false, false, false, false, true) && PhraseTable.PartTopicOk("rocket", false, false, false, false),
              "plane: rocket scenes are for rockets", null);
        Check(PhraseTable.IsSpaceScene("im_052") && !PhraseTable.IsSpaceScene("im_001"), "plane: space scenes are known by their id", null);
    }

    // Flies a plane through PlaneWarnings. Each leg changes the input per step, a sound takes 1.2 s.
    sealed class WarningFlight
    {
        public readonly PlaneWarnings rules = new PlaneWarnings();
        public readonly List<string> said = new List<string>();
        public WarningInput i;
        public int rattles;
        private PlaneWarning playing;
        private double left;

        public WarningFlight(double gravity, GearState gear)
        {
            i.plane = i.ready = i.inAir = true;
            i.gravity = gravity; i.gear = gear; i.load = 1; i.height = 1000; i.speed = 100; i.mach = 0.3; i.alpha = 4;
            i.wallTime = double.PositiveInfinity;
            Fly(5, 0);   // past the quiet start, and long enough to know the nose
        }

        public WarningFlight Fly(double seconds, double vs)
        {
            const double dt = 0.02;
            i.vs = vs;
            for (double t = 0; t < seconds && i.height > 0; t += dt)
            {
                i.height += i.vs * dt;
                left -= dt;
                if (left <= 0) playing = PlaneWarning.None;
                PlaneWarning w = rules.Update(i, dt, dt, playing);
                if (rules.Rattle) rattles++;
                if (w == PlaneWarning.None) continue;
                said.Add(PlaneWarnings.FileName(w)); playing = w; left = w >= PlaneWarning.Height500 ? 0.66 : 1.2;   // the longest height takes 0.66 s
            }
            return this;
        }

        public WarningFlight DownTo(double height, double vs) { return Fly((i.height - height) / -vs, vs); }
        public string Said { get { return string.Join(" ", said.ToArray()); } }
        public int Count(string w) { int n = 0; foreach (string x in said) if (x == w) n++; return n; }
    }

    // Flies legs through PlaneRadio: seconds, climb, distance to the tower at the end of the leg.
    sealed class RadioFlight
    {
        public readonly PlaneRadio radio = new PlaneRadio();
        public readonly List<string> said = new List<string>();
        public PlaneRadioInput i;
        public RadioFlight(double towerDist, bool onGround)
        {
            i.plane = i.ready = true; i.gear = GearState.Down; i.onGround = onGround; i.towerDist = towerDist; i.speed = 100;
        }
        public RadioFlight Leg(double seconds, double vs, double towerDist)
        {
            const double dt = 0.02;
            double step = double.IsInfinity(towerDist) ? 0 : (towerDist - i.towerDist) / (seconds / dt);
            i.vs = vs;
            for (double t = 0; t < seconds; t += dt)
            {
                if (!i.onGround) i.height = Math.Max(0.1, i.height + vs * dt);
                i.towerDist += step;
                string e = PlaneRadio.Event(radio.Update(i, dt), radio.Zone);
                if (e != null) said.Add(e);
            }
            return this;
        }
        public string Said { get { return string.Join(" ", said.ToArray()); } }
    }

    // Flies legs through PlaneMoments.
    sealed class MomentFlight
    {
        public readonly PlaneMoments m = new PlaneMoments();
        public readonly List<string> said = new List<string>();
        public MomentInput i;
        public MomentFlight(double height) { i.plane = i.ready = i.thrust = true; i.parts = 30; i.height = height; i.onGround = height <= 0; Leg(10, 0); }
        public MomentFlight Leg(double seconds, double vs)
        {
            const double dt = 0.02;
            for (double t = 0; t < seconds; t += dt)
            {
                i.vs = vs;
                if (!i.onGround) i.height = Math.Max(0, i.height + vs * dt);
                PlaneMoment x = m.Update(i, dt);
                i.broke = i.brokeBig = false;
                if (x != PlaneMoment.None) said.Add(x.ToString());
            }
            return this;
        }
        public MomentFlight Touch(double sink, double seconds) { i.onGround = false; Leg(1, -sink); i.onGround = true; i.height = 0; return Leg(seconds, 0); }
        public string Said { get { return string.Join(" ", said.ToArray()); } }
    }

    static void MomentTests()
    {
        MomentFlight f = new MomentFlight(0); f.i.onGround = false; f.Leg(60, 8).Leg(100, -4).Touch(1, 10);
        Check(f.Said == "Landed" && Math.Abs(f.m.TouchSink - 1) < 0.1 && f.m.Bounces == 0, "moments: a soft landing", f.Said + " " + f.m.TouchSink);
        f.i.onGround = false; f.Leg(60, 8).Touch(6, 1).Touch(3, 10);
        Check(f.Said == "Landed Landed" && Math.Abs(f.m.TouchSink - 6) < 0.1 && f.m.Bounces == 1, "moments: the hardest touch and the bounce count, not the last landing", f.m.TouchSink + " " + f.m.Bounces);
        f = new MomentFlight(500); f.Touch(8, 1); f.i.onGround = false; f.Leg(30, 8).Touch(2, 10);
        Check(f.Said == "Landed" && f.m.TouchSink < 2.2 && f.m.Bounces == 0, "moments: a touch and go does not count for the next landing", f.m.TouchSink + " " + f.m.Bounces);
        f = new MomentFlight(0); f.i.onGround = false; f.Leg(1, 1); f.i.onGround = true; f.Leg(10, 0);
        Check(f.Said == "", "moments: a hop on the runway is no landing", f.Said);

        f = new MomentFlight(0.8); f.Touch(0.8, 10);
        Check(f.Said == "", "moments: a plane that drops onto the runway when it appears did not land", f.Said);
        var tower = new PlaneRadio(); string calls = "";
        var spawn = new PlaneRadioInput { plane = true, ready = true, height = 0.8, vs = -0.8, towerDist = 500, runway = true };
        for (int n = 0; n < 500; n++) { if (n == 40) { spawn.onGround = true; spawn.height = spawn.vs = 0; } PlaneCall c = tower.Update(spawn, 0.02); if (c != PlaneCall.None) calls += c + " "; }
        Check(calls == "", "tower: no welcome back for a plane that drops onto the runway when it appears", calls);
        f = new MomentFlight(300); f.Leg(60, -4).Touch(1, 10);
        Check(f.Said == "Landed", "moments: a save loaded in the air still lands", f.Said);

        f = new MomentFlight(2000); f.i.engineOut = true; f.i.thrust = false; f.Leg(60, -5);
        Check(f.Said == "Mayday" && f.m.EngineCause && f.m.Emergency, "moments: one mayday for a dead engine", f.Said);
        f.Touch(3, 10); Check(f.Said == "Mayday Landed" && f.m.WasEmergency && !f.m.Emergency, "moments: the landing ends the emergency", f.Said);
        f = new MomentFlight(2000); f.i.thrust = false; f.Leg(60, -5); f.i.engineOut = true; f.Leg(60, -5);
        Check(f.Said == "", "moments: a plane that glides has no mayday", f.Said);
        f = new MomentFlight(25000); f.i.engineOut = true; f.i.thrust = false; f.Leg(60, 5);
        Check(f.Said == "", "moments: running dry on the way to space is normal", f.Said);
        f = new MomentFlight(2000); f.i.engineOut = true; f.Leg(1, 0); f.i.engineOut = false; f.Leg(10, 0);
        Check(f.Said == "", "moments: a hiccup of the engine is no emergency", f.Said);
        f = new MomentFlight(2000); f.i.engineOut = true; f.Leg(10, 0); f.i.engineOut = false; f.Leg(30, 0).Touch(2, 10);
        Check(f.Said == "Mayday Landed" && !f.m.WasEmergency, "moments: an engine that runs again ends the emergency", f.Said);

        f = new MomentFlight(2000); f.i.broke = f.i.brokeBig = true; f.Leg(0.5, 0); f.i.parts = 29; f.Leg(10, 0);
        Check(f.Said == "Mayday" && !f.m.EngineCause, "moments: a wing that breaks off", f.Said);
        f = new MomentFlight(2000); f.i.parts = 10; f.Leg(10, 0); f.i.broke = f.i.brokeBig = true; f.Leg(10, 0);
        Check(f.Said == "", "moments: no mayday for a decoupler or for a strut", f.Said);
        f = new MomentFlight(2000); f.i.broke = true; f.i.parts = 29; f.Leg(10, 0); bool one = f.Said == "";
        for (int n = 0; n < 3; n++) { f.i.broke = true; f.i.parts--; f.Leg(0.2, 0); } f.Leg(5, 0);
        Check(one && f.Said == "Mayday", "moments: one small part is nothing, three are", f.Said);
        f = new MomentFlight(2000); f.i.plane = false; f.i.engineOut = true; f.i.broke = f.i.brokeBig = true; f.i.parts = 5; f.Leg(20, -50);
        Check(f.Said == "", "moments: a rocket has none of this", f.Said);

        // every landing and every emergency has lines: for two kerbals, for one and for a probe
        var count = new Dictionary<string, int>();
        foreach (string file in new[] { "Crew/planes.tsv", "Probe/events.tsv" })
            foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/" + file))
            {
                string[] c = row.Split('\t');
                if (c.Length < 13 || c[3] != "1" || c[0].EndsWith("__v02", StringComparison.Ordinal)) continue;
                string k = c[5].Replace("flight.", "") + " " + c[6] + " " + c[9]; int n; count.TryGetValue(k, out n); count[k] = n + 1;
            }
        string thin = "";
        var need = new List<string>();
        foreach (string w in new[] { "touch_ms<1.5 bounces=0", "touch_ms>=1.5 touch_ms<3.5 bounces=0", "touch_ms>=3.5 touch_ms<7 bounces=0", "touch_ms>=7", "bounces>=1 touch_ms<7" })
            foreach (string e in new[] { "landing_rating intercom ", "landing_rating radio ", "probe_landing radio " }) need.Add(e + w);
        foreach (string e in new[] { "engine_out=0", "engine_out=1" }) { need.Add("mayday radio " + e + " tower_air=0"); need.Add("mayday radio " + e + " tower_air=1"); need.Add("probe_mayday radio " + e); }
        need.AddRange(new[] { "probe_ready radio ", "probe_parked radio ", "probe_again radio ", "probe_takeoff radio ", "probe_approach radio near_field=1", "probe_approach radio near_field=0", "probe_go_around radio ",
                              "probe_touch_go radio ", "probe_passing radio ", "probe_landing radio off_runway=1 touch_ms<7" });
        string silent = "";
        foreach (PlaneCall call in Enum.GetValues(typeof(PlaneCall)))
            foreach (bool near in new[] { true, false })
            {
                string ev = PlaneRadio.ProbeEvent(call, near);
                if (ev != null && Array.IndexOf(PhraseTable.ProbeEvents, ev) < 0) silent += ev + " ";
            }
        Check(silent == "" && PlaneRadio.ProbeEvent(PlaneCall.Ready, false) == null && PlaneRadio.ProbeEvent(PlaneCall.PassBy, false) == null && PlaneRadio.ProbeEvent(PlaneCall.Inbound, true) == null
              && PlaneRadio.ProbeEvent(PlaneCall.Approach, false) == "probe_approach", "probe planes: Mission Control has the calls, and no runway to ask for away from an airfield", silent);
        var home = new AirField { Id = "ksc", Home = true }; var sweet = new AirField { Id = "Desert_Airfield" }; var strip = new AirField { Id = "kk:Grass" };
        Check(!AirFields.Outside(home, "Runway", false, 900) && !AirFields.Outside(home, "KSC", false, 900) && !AirFields.Outside(sweet, "Desert_Airfield", true, 2200) && !AirFields.Outside(sweet, "", false, 2200)
              && !AirFields.Outside(strip, "", true, 800) && !AirFields.Outside(null, "", true, 100), "airfields: on the runway, also on a strip of grass", null);
        Check(AirFields.Outside(home, "", true, 900) && AirFields.Outside(sweet, "", true, 2200) && AirFields.Outside(strip, "", true, 4000) && AirFields.Outside(home, "", false, 12000),
              "airfields: in the grass, in a field or at another base is outside", null);
        need.Add("mayday_down radio "); need.Add("probe_mayday_down radio ");
        foreach (string k in need) if (!count.ContainsKey(k)) thin += k + "; ";
        Check(thin == "", "moments: lines for every landing and emergency, with a crew, a pilot alone and a probe", thin);
    }

    static string TakeoffRun(TakeoffCalls t, double noseAt, double top, double accel)
    {
        var said = new List<string>(); const double dt = 0.02;
        var i = new TakeoffInput { ready = true, onGround = true, pitch = 1 };
        for (double s = 0; s < 1; s += dt) t.Update(i, dt);
        while (i.speed < top) { i.speed += accel * dt; if (i.speed >= noseAt) i.pitch = Math.Min(10, i.pitch + 8 * dt); TakeoffCall c = t.Update(i, dt); if (c != TakeoffCall.None) said.Add(c.ToString()); }
        if (noseAt < top) { i.onGround = false; i.vs = 8; for (double s = 0; s < 20; s += dt) { i.height += 8 * dt; TakeoffCall c = t.Update(i, dt); if (c != TakeoffCall.None) said.Add(c.ToString()); } }
        else while (i.speed > 0) { i.speed -= 10 * dt; TakeoffCall c = t.Update(i, dt); if (c != TakeoffCall.None) said.Add(c.ToString()); }
        return string.Join(" ", said.ToArray());
    }

    static string LaunchRun(LaunchCalls c, double accel, double top, out bool leaving)
    {
        const double dt = 0.02; var said = new List<string>(); leaving = false;
        var i = new LaunchInput { onPad = true, height = 12, alt = 80, atmDepth = 70000 };
        for (int n = 0; n < 50; n++) c.Update(i, dt);
        bool pad = !c.Leaving; i.onPad = false;
        for (double t = 0; t < 400; t += dt)
        {
            i.vs = i.alt < top ? i.vs + accel * dt : i.vs - 9.8 * dt;
            i.height += i.vs * dt; i.alt += i.vs * dt;
            double rho = i.alt < 70000 ? 1.2 * Math.Exp(-i.alt / 5600) : 0;
            i.mach = i.alt < 70000 ? Math.Abs(i.vs) / 320 : 0; i.q = 0.5 * rho * i.vs * i.vs / 1000;
            LaunchCall call = c.Update(i, dt);
            if (t < 2 && t > 1) leaving = pad && c.Leaving;
            if (call != LaunchCall.None) said.Add(call.ToString());
        }
        return string.Join(" ", said.ToArray());
    }

    static void LaunchTests()
    {
        bool leaving; string run = LaunchRun(new LaunchCalls(), 8, 1e9, out leaving);
        Check(run == "Clear Mach MaxQ Space" && leaving, "launch calls: all four in order on the way up", run);
        run = LaunchRun(new LaunchCalls(), 5, 1500, out leaving);
        Check(run == "Clear", "launch calls: a hop that falls back says nothing more", run);
        var c = new LaunchCalls(); bool quiet = true;
        for (int n = 0; n < 3000; n++) quiet &= c.Update(new LaunchInput { height = 5000, alt = 5000 + n * 30, atmDepth = 70000, vs = 400, mach = 2, q = 20 }, 0.02) == LaunchCall.None;
        Check(quiet && !c.Leaving, "launch calls: a rocket that did not start on the pad here is silent", null);

        var errors = new List<string>(); string thin = "";
        PhraseTable table = PhraseTable.Parse(DialogueTable.Parse(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/launch.tsv"), "launch.tsv", errors).SceneRows(), errors);
        foreach (string need in new[] { "rocket_ready 16 0", "rocket_poll 0 12", "rocket_clear 8 4", "rocket_mach 8 4", "rocket_maxq 8 4", "rocket_space 8 4" })
        {
            string[] p = need.Split(' '); int cabin = 0, radio = 0;
            foreach (PhraseScene sc in table.ScenesFor(p[0], null, null)) if (sc.IsIntercom) cabin++; else radio++;
            if (cabin < int.Parse(p[1]) || radio < int.Parse(p[2])) thin += p[0] + " " + cabin + "/" + radio + " ";
        }
        // the checklists: enough of them for two kerbals, a kerbal alone and a probe, and of the ones for a longer wait
        string few = "";
        foreach (string file in new[] { "Crew/planes.tsv crew_ready", "Crew/planes.tsv crew_ready_alone", "Crew/launch.tsv rocket_ready", "Crew/launch.tsv rocket_ready_alone", "Probe/events.tsv probe_checklist" })
        {
            string[] p = file.Split(' '); var now = new HashSet<string>(); var later = new HashSet<string>();
            foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/" + p[0]))
            {
                string[] cell = row.Split('\t');
                if (cell.Length < 13 || cell[5] != "flight." + p[1]) continue;
                if (cell[9] != "list_again=1") now.Add(cell[2]);
                if (cell[9] != "list_again=0") later.Add(cell[2]);
            }
            if (now.Count < 30 || later.Count < 12) few += p[1] + " " + now.Count + "/" + later.Count + " ";
        }
        Check(few == "", "checklists: 30 for two kerbals, one kerbal and a probe, and 12 to go over it again", few);
        Check(errors.Count == 0 && thin == "", "launch calls: lines for a crew and for one kerbal", thin + string.Join("; ", errors.ToArray()));
    }

    static void TakeoffTests()
    {
        Check(TakeoffCalls.Reader(false, false, true, true) == TakeoffReader.Copilot
              && TakeoffCalls.Reader(false, false, true, false) == TakeoffReader.Solo
              && TakeoffCalls.Reader(false, true, false, false) == TakeoffReader.None,
              "takeoff calls: copilot first, solo pilot next, no tourist fallback", null);
        Check(TakeoffCalls.Reader(true, true, false, false) == TakeoffReader.Control
              && TakeoffCalls.Reader(true, false, false, false) == TakeoffReader.None,
              "takeoff calls: a probe needs a link to Control", null);
        var source = new PhraseEntry { ClipKey = "speed", Role = "cr", Spanish = "Rota.", English = "Rotate." };
        var mc = TakeoffCalls.ForProbe(source);
        Check(mc.Role == "mc" && mc.English == source.English && mc.RuntimeSpanish == source.Spanish
              && mc.ClipKey != source.ClipKey && source.Role == "cr" && !RuntimeDelivery.TowerFor(mc),
              "takeoff calls: a probe uses the same words with its own Control clip", null);
        var t = new TakeoffCalls();
        string run = TakeoffRun(t, 80, 95, 10);
        Check(run == "Speed V1 Rotate Climb" && Math.Abs(t.RotateSpeed - 83) < 3 && !t.Rolling, "takeoff calls: all four in order, and the speed is remembered", run + " " + t.RotateSpeed);
        run = TakeoffRun(t, 200, 82, 10);
        Check(run == "Speed V1 Rotate" && !t.Rolling, "takeoff calls: a known craft gets its call before the nose comes up, a stop ends it", run);
        t = new TakeoffCalls(); run = TakeoffRun(t, 35, 60, 10);
        Check(run == "Speed Rotate Climb", "takeoff calls: no V1 after an early rotation", run);
        t = new TakeoffCalls(); run = TakeoffRun(t, 200, 24, 5);
        Check(run == "", "takeoff calls: taxiing is silent", run);
        t = new TakeoffCalls(); var land = new TakeoffInput { ready = true, speed = 90, height = 20, vs = -3 }; bool quiet = t.Update(land, 0.02) == TakeoffCall.None;
        land.onGround = true; for (int n = 0; n < 100; n++) { land.pitch = n % 8; quiet &= t.Update(land, 0.02) == TakeoffCall.None; }
        land.onGround = false; land.vs = 8; land.height = 30; for (int n = 0; n < 200; n++) quiet &= t.Update(land, 0.02) == TakeoffCall.None;
        Check(quiet && !t.Rolling, "takeoff calls: a landing or a touch and go has none", null);
    }

    static void PlaneRadioTests()
    {
        InputLockTests();
        const double None = double.PositiveInfinity;
        Action<RadioFlight> takeoff = r => { r.Leg(10, 0, r.i.towerDist); r.i.onGround = false; };

        RadioFlight f = new RadioFlight(1000, true); takeoff(f);
        f.Leg(10, 8, 2000); f.i.gear = GearState.Up; f.Leg(100, 10, 30000).Leg(120, 0, 25000);
        f.Leg(150, -5, 8000); f.i.gear = GearState.Down; f.Leg(60, -5, 2000).Leg(10, -2, 1000);
        Check(f.Said == "tower_airborne tower_handoff control_handoff tower_approach tower_runway tower_final", "plane radio: out and back at the space center", f.Said);

        f = new RadioFlight(1000, true); takeoff(f);
        f.Leg(20, 15, 2000).Leg(60, 0, 4000).Leg(45, -6, 1500); double low = f.i.height; f.Leg(20, 8, 3000);
        Check(low < 100 && f.Said == "tower_airborne tower_approach tower_final tower_go_around", "plane radio: a small circuit and a go-around", low + " " + f.Said);
        f.said.Clear(); f.Leg(30, 2, 5000).Leg(30, -6, 1500);
        Check(f.Said.StartsWith("tower_approach", StringComparison.Ordinal), "plane radio: the next try is announced again", f.Said);

        f = new RadioFlight(None, true); takeoff(f);
        f.Leg(30, 15, None).Leg(60, 0, None).Leg(52, -8.5, None).Leg(15, 8, None);
        Check(f.Said == "plane_takeoff plane_approach plane_go_around", "plane radio: the same on another planet, without the tower", f.Said);

        f = new RadioFlight(None, false); f.i.height = 5000; f.i.gear = GearState.Up;
        f.Leg(200, 0, None).Leg(60, -30, None).Leg(60, 30, None);
        Check(f.Said == "", "plane radio: loaded in flight and only flying around says nothing", f.Said);
        f = new RadioFlight(20000, false); f.i.height = 6000; f.i.gear = GearState.Up; f.Leg(100, 0, 8000).Leg(100, 0, 20000);
        Check(f.Said == "control_handoff tower_handoff", "plane radio: passing the space center is no approach, only two handoffs", f.Said);

        f = new RadioFlight(1000, true); takeoff(f); f.Leg(2, 3, 1000); f.i.onGround = true; f.Leg(1, 0, 1000); f.i.onGround = false; f.i.height = 0.1; f.Leg(1.5, 2, 1000);
        Check(f.Said == "", "plane radio: a bounce on the takeoff run is no takeoff", f.Said);
        f = new RadioFlight(None, false); f.i.height = 50; f.Leg(5, -1, None);
        for (int n = 0; n < 3; n++) { f.i.onGround = true; f.Leg(2.5, 0, None); f.i.onGround = false; f.i.height = 0.1; f.Leg(1.5, 1, None); }
        bool quiet = f.Said == "" && !f.radio.Settling; f.i.onGround = true; f.Leg(2.5, 0, None); quiet &= f.Said == "" && f.radio.Settling; f.Leg(20, 0, None);
        Check(quiet && f.Said == "plane_landed" && !f.radio.Settling, "plane radio: a bouncing landing is called once, when the wheels stay down", f.Said);
        f.i.onGround = false; f.Leg(1.5, 1, None); f.i.onGround = true; f.Leg(10, 0, None);
        Check(f.Said == "plane_landed", "plane radio: a late hop is not another landing", f.Said);
        // touch and go: a short touch, and a longer roll without a stop
        f = new RadioFlight(1000, true); takeoff(f); f.Leg(20, 15, 2000).Leg(60, 0, 4000).Leg(49, -6, 1500);
        f.i.onGround = true; f.i.height = 0; f.Leg(1.5, 0, 1400); f.i.onGround = false; f.Leg(10, 8, 2000);
        Check(f.Said == "tower_airborne tower_approach tower_final tower_touch_go", "plane radio: a short touch and go is no go-around", f.Said);
        f.said.Clear(); f.Leg(60, 0, 4000).Leg(12, -6, 1500); f.i.onGround = true; f.i.height = 0; f.Leg(8, 0, 1400); f.i.onGround = false; f.Leg(10, 8, 2000);
        Check(f.Said.EndsWith("tower_landed tower_touch_go", StringComparison.Ordinal), "plane radio: a long roll and off again is a touch and go", f.Said);

        // a full stop on the runway: one exchange about that, and no clearance until the pilot opens the throttle
        f = new RadioFlight(1000, false); f.i.height = 20; f.Leg(5, -1, 1000); f.i.onGround = true; f.i.height = 0; f.i.runway = true; f.i.throttle = 0.8; f.Leg(30, 0, 1000);
        bool rollOn = f.Said == "tower_landed"; f.i.speed = 0; f.i.throttle = 0; f.Leg(6, 0, 1000); rollOn &= f.Said == "tower_landed"; f.Leg(600, 0, 1000);
        Check(rollOn && f.Said == "tower_landed tower_parked", "plane radio: standing still after a landing asks for no takeoff", f.Said);
        f.i.speed = 10; f.i.throttle = 0.4; f.Leg(60, 0, 1000); bool taxi = !f.radio.RollsOff(10, 0.4); f.i.throttle = 1; f.Leg(3, 0, 1000); taxi &= !f.radio.RollsOff(10, 1) && f.radio.RollsOff(20, 1);
        f.i.speed = 0; f.i.throttle = 0; f.Leg(60, 0, 1000);
        Check(taxi && f.Said == "tower_landed tower_parked", "plane radio: a plane that taxis after a landing is not taking off, full throttle at speed is", f.Said);
        f.i.throttle = 1; f.Leg(0.5, 0, 1000); f.i.throttle = 0; f.Leg(5, 0, 1000); bool tap = f.Said == "tower_landed tower_parked"; f.i.throttle = 1; f.Leg(30, 0, 1000);
        Check(tap && f.Said == "tower_landed tower_parked tower_again", "plane radio: the throttle open on the runway is one new clearance, a tap is none", f.Said);
        f.i.speed = 100; f.i.onGround = false; f.Leg(10, 8, 2000);
        Check(f.Said == "tower_landed tower_parked tower_again tower_airborne", "plane radio: after a stop it is a normal takeoff", f.Said);
        f = new RadioFlight(1000, false); f.i.height = 20; f.Leg(5, -1, 1000); f.i.onGround = true; f.i.height = 0; f.i.throttle = 1; f.Leg(5, 0, 1000); f.i.speed = 0; f.i.runway = true; f.Leg(5, 0, 1000);
        Check(f.Said == "tower_landed", "plane radio: a throttle still open from the landing, or from braking with it, asks for nothing", f.Said);
        f = new RadioFlight(1000, true); f.i.speed = 0; f.i.runway = true; f.Leg(60, 0, 1000); bool fresh = f.Said == "" && f.radio.RollsOff(5, 0.4); f.i.runway = false; f.radio.LandedBefore(); f.Leg(60, 0, 1000); f.i.throttle = 1; f.Leg(5, 0, 1000);
        bool parked = f.Said == ""; f.i.runway = true; f.i.throttle = 0; f.Leg(20, 0, 1000); parked &= f.Said == ""; f.i.throttle = 1; f.Leg(2, 0, 1000);
        Check(fresh && parked && f.Said == "tower_again", "plane radio: no second clearance before a flight or off the runway", f.Said);
        f = new RadioFlight(1000, true); f.i.speed = 0; f.i.runway = true; f.radio.LandedBefore(); f.radio.Cleared(); f.Leg(5, 0, 1000); f.i.throttle = 1; f.Leg(5, 0, 1000);
        Check(f.Said == "", "plane radio: cleared while it rolled is not cleared again", f.Said);
        f = new RadioFlight(1000, true); f.i.plane = false; takeoff(f); f.Leg(60, 100, 5000);
        Check(f.Said == "", "plane radio: a rocket never calls the tower", f.Said);
        Check(Math.Abs(PlaneRadio.GroundDistance(0, -74.5, 0, -73.5, 600000) - 10472) < 1 && PlaneRadio.GroundDistance(10, 179.9, 10, -179.9, 600000) < 2100,
              "plane radio: distance over the ground, also across the date line", null);

        Check(RuntimeDelivery.KindFor("mc", "calm", "chatter", "tower_final") == "tower" && RuntimeDelivery.KindFor("mc", "calm", "chatter", "plane_landed") == "mc"
              && RuntimeDelivery.KindFor("m", "calm", "chatter", "tower_final") == "m" && RuntimeDelivery.For("tower", true).PitchSt == 2.5
              && RuntimeDelivery.For("tower", false).PitchSt == 3.0 && RuntimeDelivery.For("tower", false).Voice == RuntimeDelivery.For("mc", false).Voice, "plane radio: only Mission Control's part gets the tower voice", null);

        f = new RadioFlight(10000, false); f.i.height = 5000; f.i.gear = GearState.Up;
        f.Leg(20, 0, 17000); bool edge = f.radio.Zone; f.Leg(20, 0, 19000); bool left = !f.radio.Zone; f.Leg(20, 0, 17000); bool still = !f.radio.Zone; f.Leg(20, 0, 12000);
        Check(edge && left && still && f.radio.Zone && f.Said == "tower_handoff control_handoff", "plane radio: one handoff each way at the edge of the radius, no flicker", f.Said);
        f = new RadioFlight(3000, false); f.i.height = 5000; f.i.gear = GearState.Up; f.Leg(60, 250, 3000);
        Check(!f.radio.Zone && f.Said == "tower_handoff", "plane radio: climbing out straight up leaves the radius too", f.Said);
        // a fast plane calls minutes before the runway, and turning away again takes it out
        f = new RadioFlight(60000, false); f.i.height = 3000; f.i.gear = GearState.Up; f.i.speed = 230; double called = 0, approachAt = 0;
        for (int n = 0; n < 250 && f.i.towerDist > 5000; n++)
        {
            f.Leg(1, n < 180 ? 0 : -45, f.i.towerDist - 230);
            if (called == 0 && f.said.Contains("control_handoff")) called = f.i.towerDist;
            if (approachAt == 0 && f.said.Contains("tower_approach")) approachAt = f.i.towerDist;
        }
        Check(called > 38000 && called < 43000 && approachAt > 12000 && approachAt < 18500, "plane radio: the first call on the way back leaves minutes, then comes the approach", called + " " + approachAt + " " + f.Said);
        f = new RadioFlight(45000, false); f.i.height = 3000; f.i.gear = GearState.Up; f.i.speed = 200; f.Leg(60, 0, 33000); bool came = f.radio.Zone; f.Leg(25, 0, 38000);
        Check(came && !f.radio.Zone && f.Said == "control_handoff tower_handoff", "plane radio: turning away far out hands the plane back", f.Said);

        // a bigger home planet: the same flight, with a wider radius
        Check(PlaneRadio.Scale(600000) == 1 && PlaneRadio.Scale(200000) == 1 && PlaneRadio.Scale(double.NaN) == 1 && Math.Abs(PlaneRadio.Scale(1600000) - 1.633) < 0.001
              && Math.Abs(PlaneRadio.Scale(6371000) - 3.259) < 0.001, "plane radio: the radius of the tower grows with the planet, never below stock", null);
        foreach (double planet in new[] { 600000.0, 1600000.0, 6371000.0 })
        {
            double wide = PlaneRadio.Scale(planet), outAt = 0, inAt = 0;
            f = new RadioFlight(1000, false); f.i.scale = wide; f.i.height = 1000; f.i.gear = GearState.Up; f.i.speed = 200;
            while (f.radio.Zone || f.i.towerDist < 2000) { f.Leg(1, 0, f.i.towerDist + 200); if (f.i.towerDist > 100000) break; }
            outAt = f.i.towerDist;
            f = new RadioFlight(200000, false); f.i.scale = wide; f.i.height = 1000; f.i.gear = GearState.Up; f.i.speed = 60;
            while (!f.radio.Zone && f.i.towerDist > 1000) f.Leg(1, 0, f.i.towerDist - 60);
            inAt = f.i.towerDist;
            Check(Math.Abs(outAt - PlaneRadio.ZoneOut * wide) < 500 && inAt >= PlaneRadio.ZoneIn * wide - 500 && inAt < PlaneRadio.InboundMin * wide,
                  "plane radio: the handoffs on a planet of " + planet / 1000 + " km", outAt.ToString("0") + " out, " + inAt.ToString("0") + " in");
        }

        // passing a base without landing there
        f = new RadioFlight(20000, false); f.i.height = 4000; f.i.gear = GearState.Up; f.i.speed = 150; f.Leg(120, -3, 2000).Leg(120, -3, 20000);
        Check(f.Said == "control_handoff tower_handoff", "plane radio: a shallow descent high over a base asks for no landing", f.Said);
        f = new RadioFlight(20000, false); f.i.height = 4000; f.i.gear = GearState.Up; f.i.speed = 150; f.Leg(90, -30, 6000); bool asked = f.said.Contains("tower_approach");
        f.Leg(30, 0, 1500).Leg(36, 0, 6900); bool near = !f.said.Contains("tower_passing"); f.Leg(90, 2, 20000);
        Check(asked && near && f.Said == "control_handoff tower_approach tower_runway tower_passing tower_handoff", "plane radio: asked to land and flown on, the pilot tells the tower once", asked + " " + near + " " + f.Said);
        f = new RadioFlight(12000, false); f.i.height = 1500; f.i.speed = 100; f.Leg(60, -15, 6000).Leg(60, 0, 1500).Leg(100, 0, 11000).Leg(90, -5, 1500);
        Check(f.said.Contains("tower_approach") && !f.said.Contains("tower_passing"), "plane radio: a wide circuit with the wheels down is no passing by", f.Said);

        // down from space onto the dessert airfield: the approach comes while the handoff is still on the radio
        f = new RadioFlight(double.PositiveInfinity, false); f.i.gear = GearState.Up; f.i.speed = 260; f.i.height = 6000; f.Leg(50, -30, double.PositiveInfinity);
        f.i.field = 1; f.i.towerDist = 14600; f.Leg(1, -60, 14400);   // low enough for a small field
        bool handed = f.Said == "control_handoff"; f.radio.CheckingIn = true; f.Leg(20, -60, 10500);
        bool held = f.Said == "control_handoff"; f.radio.CheckingIn = false; f.Leg(8, -60, 9000);
        bool spaced = f.Said == "control_handoff"; f.Leg(20, -40, 5500);
        Check(handed && held && spaced && f.Said == "control_handoff tower_approach tower_runway", "plane radio: the approach waits for the first call to the tower", handed + " " + held + " " + spaced + " " + f.Said);
        f = new RadioFlight(14000, false); f.i.height = 250; f.radio.CheckingIn = true; f.Leg(20, -2, 12000);
        Check(f.Said == "tower_approach", "plane radio: close to the ground the approach does not wait", f.Said);

        // critical: the takeoff, the last part of a landing and the roll, not the climb, the cruise or a parked plane
        f = new RadioFlight(1000, true); f.i.speed = 0; f.Leg(5, 0, 1000); bool critical = !f.radio.Critical; f.i.speed = 100; f.i.onGround = false; f.Leg(5, 8, 1500); critical &= f.radio.Critical;
        f.i.gear = GearState.Up; f.Leg(60, 8, 5000); critical &= !f.radio.Critical; f.Leg(40, 8, 7000); critical &= !f.radio.Critical;
        f.i.gear = GearState.Down; f.Leg(60, -10, 1500); critical &= f.radio.Critical; f.Leg(5, 0, 1200); critical &= f.radio.Critical;
        f.i.onGround = true; f.i.height = 0; f.Leg(10, 0, 1000); critical &= f.radio.Critical; f.i.speed = 5; f.Leg(1, 0, 1000); critical &= !f.radio.Critical;
        Check(critical, "plane radio: no small talk from short final until the plane has slowed down", f.Said + " " + f.i.height);

        LaunchTests();
        ClaimTests();
        MomentTests();

        // two airfields, 28 km apart
        f = new RadioFlight(1000, true); takeoff(f); f.Leg(30, 20, 5000).Leg(60, 0, 15500);
        f.i.field = 1; f.i.towerDist = 12500; f.Leg(20, 0, 9000); bool next = f.radio.Zone && f.Said == "tower_airborne tower_transfer";
        f.Leg(40, -8, 3000).Leg(20, -8, 1500);
        Check(next && f.Said.StartsWith("tower_airborne tower_transfer tower_approach", StringComparison.Ordinal), "airfields: from one radius into the next, then an approach there", f.Said);
        f = new RadioFlight(3000, false); f.i.height = 1500; f.i.gear = GearState.Up; f.Leg(60, 0, 15000); f.i.field = 1; f.i.towerDist = 24000; f.Leg(10, 0, 24500);
        Check(f.Said == "tower_handoff" && !f.radio.Zone, "airfields: the next one is too far, Mission Control takes over", f.Said);

        var ksc = new AirField { Id = "ksc", Home = true, Lat = -0.05, Lon = -74.7 }; var isle = new AirField { Id = "Island_Airfield", Name = "Island", Spanish = "Isla", Lat = -1.5, Lon = -71.9 };
        var af = new List<AirField>(); const double R = 600000;
        bool put = AirFields.Add(af, ksc, R) && AirFields.Add(af, isle, R) && !AirFields.Add(af, new AirField { Id = "kk:pad", Lat = -0.1, Lon = -74.6 }, R) && !AirFields.Add(af, new AirField { Id = "kk:none" }, R);
        Check(put && af.Count == 2, "airfields: one per place, and none without a place", af.Count.ToString());
        Check(AirFields.Pick(af, -1.4, -72, 500, false, R, ksc) == isle && AirFields.Pick(af, -1.4, -72, 8000, false, R, ksc) == ksc && AirFields.Pick(af, -1.4, -72, 5000, false, R, isle) == isle
              && AirFields.Pick(af, -0.78, -73.28, 500, false, R, ksc) == ksc && AirFields.Pick(af, -0.78, -73.28, 500, false, R, isle) == isle && AirFields.Pick(new List<AirField>(), 0, 0, 0, true, R, null) == null,
              "airfields: the closest one, small ones only low down, and no flicker halfway", null);
        string shorts = string.Join("|", new[] { AirFields.ShortName("Black Krags Airfield"), AirFields.ShortName("Kojave_Sands Runway 09/27"), AirFields.ShortName("Round Range (KK)"), AirFields.ShortName("Runway"), AirFields.ShortName("The very long name of a base") ?? "none" });
        Check(shorts == "Black Krags|Kojave Sands|Round Range|Runway|none", "airfields: short names for the radio", shorts);
        Check(AirFields.HasRunway("Desert_Airfield") && !AirFields.HasRunway("Desert_Launch_Site") && !AirFields.HasRunway("Woomerang_Launch_Site"), "airfields: a launch pad has no tower", null);
        var firstCall = SubtitleSlots.WithTowerName(new List<PhraseEntry> { new PhraseEntry { English = "Copy.", Spanish = "Recibido." }, new PhraseEntry { English = "Tower, {v}. Tower?", Spanish = "Torre, {v}. ¿Torre?" }, new PhraseEntry { English = "This is Tower.", Spanish = "Aquí Torre." } }, "Island", "Isla");
        Check(firstCall[0].English == "Copy." && firstCall[1].English == "Island Tower, {v}. Tower?" && firstCall[1].RuntimeSpanish == "Torre Isla, {v}. ¿Torre?" && firstCall[2].English == "This is Tower.", "airfields: the first call has the name", firstCall[1].RuntimeSpanish);
        var lineErrors = new List<string>(); string nameless = "";
        DialogueTable planeLines = DialogueTable.Parse(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/planes.tsv"), "planes.tsv", lineErrors);
        PhraseTable planeTable = PhraseTable.Parse(planeLines.SceneRows(), lineErrors);
        foreach (PhraseScene sc in planeTable.ScenesFor("tower_transfer", null, null))
        {
            bool any = false; foreach (PhraseEntry l in sc.Lines) any |= AirFields.NamesTower(l.English, l.SpanishRtVersion(0) ?? l.Spanish);
            if (!any) nameless += sc.Id + " ";
        }
        int away = 0, transfers = planeTable.ScenesFor("tower_transfer", null, null).Count;
        foreach (DialogueLine dl in planeLines.Lines)
            foreach (var alt in dl.Alternatives)
                if (dl.Event != null && (dl.Event.StartsWith("tower_", StringComparison.Ordinal) || dl.Event == "control_handoff") && System.Text.RegularExpressions.Regex.IsMatch(alt.English, @"\b(home|center|space center)\b")) { away++; if (Array.IndexOf((alt.When ?? "").Split(' '), "home_tower=1") < 0) nameless += "not only at home: " + alt.English + " "; }
        Check(lineErrors.Count == 0 && nameless == "" && transfers == 8 && away >= 10, "airfields: every handoff names the next tower", transfers + " " + away + " " + nameless + string.Join("; ", lineErrors.ToArray()));

        string named = PlaneRadio.ForTower("Control, emergency. This is Control. Control to {vessel}. Control is still here.", false) + "/" + PlaneRadio.ForTower("Aquí Control. Control a {vessel}. Gracias, Control.", true);
        Check(named == "Tower, emergency. This is Tower. Tower to {vessel}. Tower is still here./Aquí Torre. Torre a {vessel}. Gracias, Torre.", "plane radio: a crash line calls the tower by its name", named);
        named = PlaneRadio.ForTower("Controls are fine. Attitude control. All of Mission Control.", false);
        Check(named == "Controls are fine. Attitude control. All of Mission Control.", "plane radio: other uses of the word control stay", named);
        Check(PlaneRadio.NamesItself("control_handoff") && PlaneRadio.NamesItself("plane_checkin") && !PlaneRadio.NamesItself("crash") && !PlaneRadio.NamesItself("after_wreck"), "plane radio: a handoff keeps both names", null);
        var plain = new PhraseEntry { ClipKey = "x", English = "Copy.", Spanish = "Recibido." };
        var call = SubtitleSlots.ForTower(new PhraseEntry { ClipKey = "y", Event = "crash", Role = "cr", English = "Control, impact.", Spanish = "Control, impacto." });
        Check(ReferenceEquals(SubtitleSlots.ForTower(plain), plain) && call.English == "Tower, impact." && call.RuntimeSpanish == "Torre, impacto." && call.Event == "crash", "plane radio: voice and subtitle both name the tower", call.English + " " + call.RuntimeSpanish);

        RuntimeDelivery.TowerOnAir = true;
        var prepared = new PhraseEntry { Event = "throttle_full", Severity = "callout" };
        var remote = new PhraseEntry { Event = "probe_approach", Band = "calm" };
        Check(RuntimeDelivery.PrepareControlVoice(prepared) == "tower" && RuntimeDelivery.PrepareControlVoice(remote) == "mc",
              "plane radio: tower for crew, Control for probe approaches", null);
        bool one = RuntimeDelivery.KindFor("mc", "tense", "callout", "throttle_full") == "tower" && RuntimeDelivery.KindFor("mc", "calm", "chatter", "plane_landed") == "tower"
                   && RuntimeDelivery.KindFor("f", "calm", "chatter", "chatter") == "f" && RuntimeDelivery.KindFor("mc", "calm", "warning", "crew_lost") == "tower" && RuntimeDelivery.KindFor("mc", "calm", "warning", "vessel_lost") == "mc";
        RuntimeDelivery.TowerOnAir = false;
        Check(RuntimeDelivery.TowerFor(prepared) && !RuntimeDelivery.TowerFor(remote), "plane radio: prepared replies keep their speaker across a handoff", null);
        Check(one && RuntimeDelivery.KindFor("mc", "calm", "chatter", "throttle_full") == "mc", "plane radio: one voice on the air inside the radius", null);

        TakeoffTests();
        var roleErrors = new List<string>();
        PhraseTable planes = PhraseTable.Parse(DialogueTable.Parse(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/planes.tsv"), "planes.tsv", roleErrors).SceneRows(), roleErrors);
        string notCabin = "";
        foreach (PhraseScene sc in planes.Scenes) if (sc.Event.StartsWith("crew_", StringComparison.Ordinal) != sc.IsIntercom && sc.Event != "chatter" && sc.Event != "landing_rating") notCabin   // a pilot alone rates it on the radio
                += sc.Id + " ";
        Check(notCabin == "", "crew takeoff: every crew event is on the intercom and nothing else", notCabin);
        int pilotFirst = 0, otherFirst = 0, oneSided = 0;
        foreach (PhraseScene sc in planes.ScenesFor("crew_ready", null, null))
        {
            if (!sc.IsIntercom) continue;
            if (sc.Lines[0].DialogueRole == "partner") otherFirst++; else pilotFirst++;
            if (sc.Lines.TrueForAll(l => l.DialogueRole == sc.Lines[0].DialogueRole)) oneSided++;
        }
        Check(roleErrors.Count == 0 && pilotFirst >= 3 && otherFirst >= 2 && oneSided == 0, "crew takeoff: the checklist keeps who flies and who reads, whoever starts",
              pilotFirst + " " + otherFirst + " " + oneSided + " " + string.Join("; ", roleErrors.ToArray()));

        // a rocket can break up on the pad ("other"), in the air or in space, and every place needs lines that fit it
        var places = new Dictionary<string, HashSet<string>>(); string wrongPlace = ""; var exchanges = new HashSet<string>();
        foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/events.tsv"))
        {
            string[] c = row.Split('\t');
            if (!c[0].StartsWith("af_", StringComparison.Ordinal)) continue;
            exchanges.Add(c[2]);
            var at = new List<string>();
            foreach (string t in c[9].Split(' ')) if (Array.IndexOf(RuntimeLines.Situations, t) >= 0) at.Add(t);
            if (at.Count == 0) at.AddRange(RuntimeLines.Situations);
            foreach (string t in at)
            {
                string key = c[5].Substring(7) + " " + t;
                if (!places.ContainsKey(key)) places[key] = new HashSet<string>();
                places[key].Add(c[2]);
                if (t != "landed" && t != "other" && System.Text.RegularExpressions.Regex.IsMatch(c[12], @"crashed|impact|on the ground|Don't move|Rescue|rescue|hatch"))
                    wrongPlace += c[0] + " ";
            }
        }
        foreach (string t in RuntimeLines.Situations)
            foreach (string ev in new[] { "crash 10", "after_wreck 25" })
            {
                string[] p = ev.Split(' '); HashSet<string> have;
                if (!places.TryGetValue(p[0] + " " + t, out have) || have.Count < int.Parse(p[1])) wrongPlace += "few " + p[0] + " " + t + " ";
            }
        Check(exchanges.Count >= 250, "aftermath: at least 250 different exchanges", exchanges.Count.ToString());
        Check(wrongPlace == "", "aftermath: enough lines on the pad, in the air and in space, and no ground lines up there", wrongPlace);

        // a probe: every place and every core has lines, a sleeping probe gets lines without an answer
        var probeErrors = new List<string>(); string probeThin = ""; int noAnswer = 0;
        PhraseTable probeTable = PhraseTable.Parse(DialogueTable.Parse(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Probe/events.tsv"), "events.tsv", probeErrors).SceneRows(), probeErrors);
        var probeWhen = new Dictionary<string, string>(); var probeText = new Dictionary<string, string>();
        foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Probe/events.tsv"))
        {
            string[] c = row.Split('\t');
            if (!c[0].StartsWith("pa_", StringComparison.Ordinal)) continue;
            string t; probeText.TryGetValue(c[2], out t); probeText[c[2]] = t + " " + c[12]; probeWhen[c[2]] = c[9];
        }
        foreach (string t in RuntimeLines.Situations)
        {
            Predicate<PhraseScene> here = x => probeWhen[x.Id].Length == 0 || Array.IndexOf(probeWhen[x.Id].Split(' '), t) >= 0;
            foreach (string core in ProbeCores.Keys)
            {
                var talk = probeTable.ProbeScenesFor("probe_wreck", core, "any", false, x => here(x) && ProbeRules.ShapeOf(x).probe > 0);
                if (talk.Count < 14 || probeTable.ProbeScenesFor("probe_crash", core, "any", false, here).Count < 4
                    || probeTable.ProbeScenesFor("probe_wreck", core, "any", true, here).Count < 2) probeThin += core + " " + t + " ";
                if (t == "orbit") foreach (PhraseScene x in talk)
                    if (System.Text.RegularExpressions.Regex.IsMatch(probeText[x.Id], "crashed|ground|floating|water|parachute")) probeThin += x.Id + " ";
            }
        }
        foreach (PhraseScene x in probeTable.Scenes) if (x.Event == "probe_wreck" && ProbeRules.ShapeOf(x).probe == 0) noAnswer++;
        foreach (string topic in PhraseTable.GoodbyeTopics)
            if (probeTable.ProbeScenesFor("probe_goodbye", "hecs", "any", false, x => x.Topic == topic && x.Lines.Count == 1 && x.McLines == 1).Count < 3) probeThin += "goodbye " + topic + " ";
        Check(probeErrors.Count == 0 && probeThin == "" && noAnswer >= 5, "aftermath: a broken probe has lines for every place and core, asleep or awake", probeThin + string.Join("; ", probeErrors.ToArray()));

        // enough lines: count the exchanges a moment can give, every wording of a line fits every wording of the next
        var lines = new Dictionary<string, Dictionary<string, int>>();   // event, scene and seq, wordings
        foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/planes.tsv"))
        {
            string[] c = row.Split('\t');
            if (!c[0].StartsWith("pl_", StringComparison.Ordinal)) continue;
            string ev = c[5].Substring(7) == "chatter" ? "cruise_" + c[6] : c[5].Substring(7), key = c[2] + "\t" + c[3];
            if (!lines.ContainsKey(ev)) lines[ev] = new Dictionary<string, int>();
            int n; lines[ev].TryGetValue(key, out n); lines[ev][key] = n + 1;
        }
        string thin = "";
        foreach (string ev in new[] { "tower_ready", "tower_airborne", "tower_handoff", "tower_approach", "tower_runway", "tower_final", "tower_go_around", "tower_passing", "tower_touch_go", "tower_landed", "tower_parked", "tower_again", "tower_landed_out",
                                      "control_handoff", "tower_checkin", "tower_departure", "crew_ready", "crew_plane",
                                      "plane_checkin", "plane_takeoff", "plane_approach", "plane_go_around", "plane_touch_go", "plane_landed", "cruise_radio", "cruise_intercom" })
        {
            var scenes = new Dictionary<string, int>();
            if (lines.ContainsKey(ev))
                foreach (var kv in lines[ev]) { string sc = kv.Key.Split('\t')[0]; int n; scenes[sc] = (scenes.TryGetValue(sc, out n) ? n : 1) * kv.Value; }
            int total = 0; foreach (int n in scenes.Values) total += n;
            if (scenes.Count < 6 || total < 24) thin += ev + " " + scenes.Count + "/" + total + " ";
        }
        // the check-in: the crew speaks first, with the altitude, and has lines for climbing, level and descending
        var ways = new Dictionary<string, int>(); bool first = true;
        foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/planes.tsv"))
        {
            string[] c = row.Split('\t');
            if (c[0].StartsWith("pl_", StringComparison.Ordinal) && c[5] == "flight.plane_checkin" && c[3] == "1")
            {
                first &= c[4] == "kerbal_a" && c[12].StartsWith("Control", StringComparison.Ordinal) && c[12].Contains("{alt_km}") && c[11].Contains("{alt_km}");
                int n; ways.TryGetValue(c[9], out n); ways[c[9]] = n + 1;
            }
        }
        Check(first && ways.Count == 3 && ways["climb_ms>5"] >= 8 && ways["climb_ms<-5"] >= 6 && ways["climb_ms>=-5 climb_ms<=5"] >= 8,
              "plane radio: the pilot calls Mission Control first, whatever way the plane goes", string.Join(" ", new List<string>(ways.Keys).ToArray()));
        Check(thin == "", "plane radio: at least 24 different exchanges for every moment", thin);
    }

    static void WarningTests()
    {
        const double Kerbin = 9.81, Duna = 2.94, Eve = 16.7, Mun = 1.63;
        const string Heights = "height_500 height_100 height_50 height_40 height_30 height_20 height_10";
        WarningFlight f;

        foreach (double g in new[] { Kerbin, Duna, Eve })
        {
            f = new WarningFlight(g, GearState.Down); f.i.speed = g == Duna ? 130 : 75;
            f.DownTo(40, -5).DownTo(0, -2);
            Check(f.Said == Heights, "warnings: a normal landing only reads the height, gravity " + g, f.Said);
        }
        f = new WarningFlight(Kerbin, GearState.None); f.DownTo(0, -3);
        Check(f.Said == Heights, "warnings: fixed wheels land without a wheels warning", f.Said);

        // the same numbers in feet
        f = new WarningFlight(Kerbin, GearState.Down); f.rules.Feet = true; f.DownTo(155, -5);
        Check(f.Said == "", "warnings: in feet nothing is said above 500 feet", f.Said);
        f.DownTo(20, -5).DownTo(0, -2);
        Check(f.Said == Heights && PlaneWarnings.Subtitle(PlaneWarning.Height40, true) == "40 feet.", "warnings: a normal landing in feet", f.Said);
        f = new WarningFlight(Kerbin, GearState.Down); f.rules.Feet = true; f.DownTo(0, -8);
        Check(f.said.Contains("height_50") && f.said.Contains("height_20") && f.said.Count < 7, "warnings: a fast landing in feet leaves some out, so no word is cut off", f.Said);
        f = new WarningFlight(Kerbin, GearState.Down); f.rules.Feet = true; f.DownTo(200, -5); f.rules.Feet = false; f.DownTo(110, -5);
        Check(f.Said == "", "warnings: switching to meters in flight says no height that is long past", f.Said);

        // sinking and diving
        f = new WarningFlight(Kerbin, GearState.Down); f.DownTo(30, -60);
        Check(f.Count("pull_up") >= 2 && f.said[0] == "sinking", "warnings: a dive first says sinking, then pull up until it ends", f.Said);
        f.said.Clear(); f.Fly(3, 10);
        Check(f.Count("pull_up") <= 1 && f.rules.Active == PlaneWarning.None, "warnings: climbing away ends the pull up", f.Said);
        Check(PlaneWarnings.PullUpHeight(40, Duna) > PlaneWarnings.PullUpHeight(40, Kerbin) + 100
              && PlaneWarnings.PullUpHeight(40, Eve) < PlaneWarnings.PullUpHeight(40, Kerbin), "warnings: thin air and low gravity warn earlier", null);
        // an RP-1 air launch flags the plane as landed for a moment at the drop height, kilometers up
        Check(PlaneWarnings.RestHeightValid(1.8, 1.5) && PlaneWarnings.RestHeightValid(4, 0)
              && !PlaneWarnings.RestHeightValid(6869, 1.5) && !PlaneWarnings.RestHeightValid(60, 2) && !PlaneWarnings.RestHeightValid(double.NaN, 1),
              "warnings: a height at rest only counts near the ground, not after a ship is moved through the air", null);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.height = 9000; f.DownTo(3000, -60);
        Check(f.Said == "", "warnings: a fast descent high up is silent", f.Said);

        // the approach of the first flight in the game, with the numbers from its log
        f = new WarningFlight(Kerbin, GearState.Up); f.i.speed = 125; f.DownTo(235, -20); f.i.gear = GearState.Down;
        f.DownTo(100, -8.3).DownTo(58, -10).DownTo(35, -12.3).DownTo(25, -9).DownTo(0, -7.7);
        Check(f.Said == "height_100 height_50 height_40 height_30 height_20 height_10", "warnings: a fast approach is no reason to pull up", f.Said);
        f = new WarningFlight(Kerbin, GearState.Down); f.DownTo(0, -18);
        Check(f.Count("pull_up") >= 1 && f.Count("height_100") == 1, "warnings: far too hard with the wheels down still warns", f.Said);
        f = new WarningFlight(Kerbin, GearState.Down); f.i.height = 2; f.Fly(5, 8).Fly(3, 0).DownTo(0, -3);
        Check(f.Said == "height_20 height_10" || f.Said == "height_30 height_20 height_10", "warnings: a short hop reads the heights too", f.Said);
        foreach (PlaneWarning w in Enum.GetValues(typeof(PlaneWarning)))
            if (w != PlaneWarning.None && string.IsNullOrEmpty(PlaneWarnings.Subtitle(w))) Check(false, "warnings: every warning has a subtitle", w.ToString());
        Check(PlaneWarnings.Subtitle(PlaneWarning.Height30) == "30 meters.", "warnings: the subtitle of a height", null);
        Check(PlaneWarnings.Boost(0.25f) == 4f && PlaneWarnings.Boost(1f) == 1.5f && PlaneWarnings.Boost(0f) == 4f, "warnings: louder at KSP's default sliders", null);

        // wheels
        f = new WarningFlight(Kerbin, GearState.Up); f.Fly(15, 0).DownTo(5, -2.5);
        Check(f.Said == "wheels wheels wheels", "warnings: wheels up on approach says it three times and no height", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.overWater = true; f.Fly(15, 0).DownTo(1, -2.5);
        Check(f.Count("wheels") == 0, "warnings: a seaplane lands on water without wheels", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.height = 80; f.Fly(60, 0);
        Check(f.Said == "", "warnings: a low pass with the wheels up is silent", f.Said);

        // stall
        f = new WarningFlight(Kerbin, GearState.Up); f.i.speed = 40; f.i.alpha = 23; f.Fly(2, -1);
        Check(f.Said == "" && f.rattles > 50, "warnings: near the stall only the rattle", f.Said);
        f.i.alpha = 32; f.i.load = 0.7; f.Fly(4, -8);
        Check(f.Count("stall") == 2, "warnings: a stall adds the voice", f.Said);
        f.i.alpha = 5; f.Fly(1, -8); f.rattles = 0; f.Fly(2, -5);
        Check(f.rattles == 0, "warnings: nose down ends the rattle", null);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.alpha = 30; f.i.load = 5; f.i.speed = 200; f.Fly(5, 0);
        Check(f.rattles == 0 && f.Said == "", "warnings: a hard turn is no stall", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.height = 40000; f.i.alpha = 40; f.i.mach = 6; f.i.speed = 1900; f.i.reentry = true; f.Fly(30, -60);
        Check(f.rattles == 0 && f.Said == "", "warnings: an SSTO comes back nose high in silence", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.controlPoint = 7; f.i.alpha = -86; f.i.bank = 90; f.i.height = 200; f.Fly(10, 0);
        Check(f.rattles == 0 && f.Said == "", "warnings: controlled from a docking port on the roof, no false stall or bank", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.farWings = true; f.i.alpha = 16; f.Fly(2, 0);
        Check(f.rattles > 50, "warnings: FAR wings rattle earlier", null);

        // a helicopter, with the numbers from a real flight
        f = new WarningFlight(Kerbin, GearState.Up); f.i.speed = 22; f.i.alpha = -54; f.Fly(4, -5);
        Check(f.rattles > 50 && f.Count("stall") > 0, "warnings: without a rotor that is a stall", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.rotorLift = true; f.i.speed = 22; f.i.alpha = -54; f.Fly(4, -5);
        Check(f.rattles == 0 && f.Said == "" && !f.rules.Stalled, "warnings: a helicopter that sinks with its nose level is no stall", f.Said);
        f.i.speed = 33; f.i.alpha = -33; f.DownTo(20, -26);
        Check(f.Count("stall") == 0 && f.Count("sinking") > 0 && f.Count("pull_up") > 0, "warnings: a helicopter that falls still gets sinking and pull up", f.Said);

        // landings without wings
        f = new WarningFlight(Kerbin, GearState.Down); f.i.speed = 10; f.i.thrustLift = 0.95; f.i.alpha = 80; f.DownTo(0, -8);
        Check(f.Said == Heights && f.rattles == 0, "warnings: a VTOL landing only reads the height", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.noseUp = true; f.i.alpha = 178; f.i.thrustLift = 0.9; f.DownTo(0, -30);
        Check(f.Said == "" && f.rattles == 0, "warnings: an SSTO landing on its tail is silent", f.Said);
        f = new WarningFlight(Duna, GearState.Down); f.i.chute = true; f.i.speed = 30; f.i.alpha = 60; f.DownTo(0, -9);
        Check(f.Said == Heights && f.rattles == 0, "warnings: a plane under a parachute only reads the height", f.Said);
        f = new WarningFlight(Mun, GearState.Down); f.i.inAir = false; f.i.mach = 0; f.i.alpha = 60; f.DownTo(0, -8);
        Check(f.Said == Heights && f.rattles == 0, "warnings: a calm landing without air only reads the height", f.Said);

        f = new WarningFlight(Mun, GearState.Up); f.i.inAir = false; f.i.mach = 0; f.i.speed = 200; f.DownTo(20, -40);
        Check(f.Count("pull_up") >= 2 && f.said[0] == "sinking", "warnings: falling toward the Mun ends in pull up", f.Said);
        f = new WarningFlight(Mun, GearState.Down); f.i.inAir = false; f.i.mach = 0; f.i.thrustLift = 2; f.DownTo(100, -40);
        Check(f.Count("pull_up") == 0 && f.Count("sinking") == 0, "warnings: a braking burn on the Mun is a landing", f.Said);
        f = new WarningFlight(Mun, GearState.Down); f.i.inAir = false; f.i.mach = 0; f.i.noseUp = true; f.i.speed = 40; f.DownTo(100, -40);
        Check(f.Said == "", "warnings: coming down on the tail with the legs out is silent", f.Said);
        f = new WarningFlight(Mun, GearState.Up); f.i.inAir = false; f.i.mach = 0; f.i.speed = 300; f.i.height = 800; f.i.wallTime = 7; f.Fly(2, 0); bool soon = f.Said == "terrain"; f.i.wallTime = 3; f.Fly(1, 0);
        Check(soon && f.Said == "terrain pull_up", "warnings: a crater wall ahead is terrain first, then pull up", f.Said);

        // bases and terrain
        f = new WarningFlight(Kerbin, GearState.Up); f.i.wallTime = 7; f.Fly(2, 0); f.i.wallTime = double.PositiveInfinity; f.Fly(10, 0);
        Check(f.Said == "terrain", "warnings: a mountain further ahead, until the plane turns away", f.Said);
        f = new WarningFlight(Kerbin, GearState.Down); f.DownTo(120, -4); f.said.Clear(); f.i.wallTime = 6; f.Fly(2, -3);
        Check(f.Count("terrain") == 0, "warnings: hills before the runway on an approach are fine", f.Said);
        f = new WarningFlight(Kerbin, GearState.Down); f.DownTo(120, -4); f.said.Clear(); f.i.height = 24; f.Fly(0.2, -4);
        Check(f.Said == "height_30", "warnings: a raised runway sliding under the plane says one height", f.Said);
        f = new WarningFlight(Kerbin, GearState.Down); f.DownTo(28, -4); f.said.Clear(); f.i.wallTime = 2; f.Fly(1.5, -3);
        Check(f.Count("pull_up") == 0, "warnings: a hangar behind the runway on short final is fine", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.wallTime = 3; f.Fly(1, 0);
        Check(f.Said == "pull_up", "warnings: a mountain straight ahead in level flight", f.Said);

        // takeoff, bounces, loading
        f = new WarningFlight(Kerbin, GearState.Down); f.i.onGround = true; f.Fly(5, 0); f.i.onGround = false; f.i.height = 0.5; f.Fly(4, 4);
        f.i.gear = GearState.Up; f.Fly(30, 5);
        Check(f.Said == "", "warnings: a takeoff is silent", f.Said);
        f = new WarningFlight(Kerbin, GearState.Down); f.DownTo(0.1, -4); f.said.Clear(); f.i.onGround = true; f.Fly(0.1, 0); f.i.onGround = false; f.i.height = 3; f.Fly(1, -2.5);
        Check(f.Said == "", "warnings: a bounce is silent", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.rules.Reset(); f.i.height = 300; f.Fly(2.5, -80);
        Check(f.Said == "", "warnings: quiet just after a load", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.plane = false; f.i.alpha = 40; f.DownTo(0, -100);
        Check(f.Said == "" && f.rattles == 0, "warnings: a rocket never gets them", f.Said);

        // bank and traffic
        f = new WarningFlight(Kerbin, GearState.Up); f.i.height = 120; f.i.bank = 70; f.Fly(30, 0);
        Check(f.Said == "bank_angle bank_angle bank_angle", "warnings: a steep bank low down, three times at most", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.bank = 170; f.Fly(10, 0);
        Check(f.Said == "", "warnings: stunts high up are silent", f.Said);
        f = new WarningFlight(Kerbin, GearState.Up); f.i.trafficNear = true; f.Fly(40, 0);
        Check(f.Said == "traffic", "warnings: traffic is said once", f.Said);
        Check(PlaneWarnings.Closing(2000, 50, 0, -200, 0, 0) && !PlaneWarnings.Closing(2000, 600, 0, -200, 0, 0)
              && !PlaneWarnings.Closing(2000, 0, 0, 200, 0, 0) && !PlaneWarnings.Closing(40, 0, 0, -2, 0, 0),
              "warnings: traffic only when it comes close, not in formation", null);

        // every sound is there, for the runtime and for the release
        string dir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "GameData/Lonapse/Sounds/warnings");
        string lost = System.IO.File.Exists(dir + "/" + PlaneWarnings.RattleFile + ".wav") ? "" : PlaneWarnings.RattleFile;
        foreach (PlaneWarning w in Enum.GetValues(typeof(PlaneWarning)))
            if (w != PlaneWarning.None)
                foreach (string lang in new[] { "_lo", "_en" })
                    if (!System.IO.File.Exists(dir + "/" + PlaneWarnings.FileName(w) + lang + ".ogg")) lost += " " + PlaneWarnings.FileName(w) + lang;
        Check(lost == "", "warnings: every sound file exists", lost);
    }
}
