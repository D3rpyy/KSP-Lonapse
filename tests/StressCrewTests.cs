// Offline tests for the stress and crew model. Part of Tests.cs, run with tests/run.sh.
using System;
using System.Collections.Generic;
using Lonapse;

public static partial class Tests
{
    // ==== stress and crew model (Rover, Eva, DockImpulse, launch cap, gender pitch) ====
    static class StressCrewTests
    {
        static readonly Band[] AllBands = { Band.Calm, Band.Tense, Band.Panic };

        public static void Run()
        {
            Tuning t = new Tuning();

            // ---- component indices and names ----
            Check(StressModel.Count == 10 && StressModel.Names.Length == 10, "v2 stress: Count 10 and 10 names", null);
            Check(StressModel.Spin == 0 && StressModel.Impulse == 7 && StressModel.Rover == 8 && StressModel.Eva == 9
                  && StressModel.Names[StressModel.Rover] == "rover" && StressModel.Names[StressModel.Eva] == "eva",
                  "v2 stress: old indices kept, Rover 8, Eva 9", null);

            // ---- rover ----
            Near(StressModel.RoverComponent(5f, 0f, 0f, 0f, t), 0, 1e-6, "rover: flat road at 5 m/s gives 0");
            Near(StressModel.RoverComponent(25f, 3f, 0f, 0f, t), 1, 1e-6, "rover: 25 m/s over rough ground (roughness 3) gives 1");
            Near(StressModel.RoverComponent(25f, 0.5f, 0f, 0f, t), 0, 1e-6, "rover: speed alone on smooth ground gives 0");
            Near(StressModel.RoverComponent(0f, 0f, 1.5f, 0f, t), 1, 1e-6, "rover: air time 1.5 s gives 1");
            Near(StressModel.RoverComponent(0f, 0f, 0.9f, 0f, t), 0.5, 1e-6, "rover: air time 0.9 s gives half");
            Near(StressModel.RoverComponent(0f, 0f, 0f, 45f, t), 1, 1e-6, "rover: tilt 45 deg gives 1");
            FlightSample rv = Calm(); rv.rover = true; rv.srfSpeed = 25; rv.roverRough = 3f;
            StressModel rm = Fresh(); Tests.Run(rm, rv, 1f, 0.1f);
            Near(rm.comp[StressModel.Rover], 1, 1e-6, "rover: Tick sets the Rover component for a crewed rover");
            rv.roverAirTime = 30f; rv.roverTilt = 60f; rv.roverFlies = true;
            StressModel rf = Fresh(); Tests.Run(rf, rv, 10f, 0.1f);
            Check(rf.comp[StressModel.Rover] == 0f && !rf.realDanger && rf.stress < 0.1f, "rover: a rocket with the type Rover is not scared of its own flight", "stress " + rf.stress.ToString("0.000"));
            rv.roverFlies = false;
            StressModel rj = Fresh(); Tests.Run(rj, rv, 10f, 0.1f);
            Check(rj.realDanger, "rover: a wild jump is still a danger", null);
            RoverAir air = new RoverAir();
            Check(air.Flies, "rover air: in the air from the start is no jump", null);
            air.Update(true, false, 0f, 0.1f);
            for (int i = 0; i < 20; i++) air.Update(false, false, 0f, 0.1f);
            Check(!air.Flies && air.Time > 1.9f, "rover air: two seconds without an engine is a jump", null);
            air.Update(true, true, 0f, 0.1f); air.Update(false, true, 0f, 0.1f);
            Check(air.Flies, "rover air: under thrust it flies", null);
            air.Update(false, false, 0f, 0.1f);
            Check(air.Flies, "rover air: it still flies after the engine cutoff", null);
            air.Update(true, false, 0f, 0.1f);
            Check(!air.Flies && air.Time == 0f, "rover air: on the ground it drives again", null);
            for (int i = 0; i < 620; i++) air.Update(false, false, 0f, 0.1f);
            Check(air.Flies, "rover air: a minute in the air is no jump", null);
            // a lander stage with a rover on it, type Rover
            air = new RoverAir();
            Action<bool, bool, float, float> go = (landed, lifted, pace, sec) => { for (float gone = 0; gone < sec; gone += 0.1f) air.Update(landed, lifted, pace, 0.1f); };
            Check(air.Ship, "rover air: a switch to one in flight finds a ship", null);
            go(true, false, 0f, 1f); Check(!air.Ship, "rover air: one that stands on the ground is a rover", null);
            go(false, false, 10f, 5f); Check(!air.Ship, "rover air: also in a jump", null);
            go(true, false, 5f, 1f); go(false, true, 5f, 1f); Check(!air.Ship, "rover air: a bounce with thrusters on is no flight", null);
            go(true, false, 0f, 1f); go(false, true, 20f, 10f); go(false, false, 20f, 30f); Check(air.Ship, "rover air: a lander stage is a ship, also while it coasts", null);
            go(true, false, 0f, 60f); Check(air.Ship, "rover air: and after the landing until it drives", null);
            go(true, false, 5f, 3f); Check(air.Ship, "rover air: sliding a bit is no drive", null);
            go(true, false, 5f, 2f); Check(!air.Ship, "rover air: then it is a rover", null);
            go(false, true, 20f, 10f); air.Split(); Check(air.Ship, "rover air: a stage that drops in flight changes nothing", null);
            go(true, false, 0f, 1f); air.Split(); Check(!air.Ship, "rover air: without its lander stage it is a rover at once", null);
            var rotor = new RotorWatch();
            var ri = new RotorInput { turns = true, down = true, air = true, felt = 9.81, gravity = 9.81 };
            Action<double> turn = sec => { for (double at = 0; at < sec; at += 0.02) rotor.Update(ri, 0.02); };
            turn(10); Check(!rotor.Lifts, "rotor: on the ground it has shown nothing yet", null);
            ri.down = false; ri.vs = 2; turn(1); Check(rotor.Lifts, "rotor: it holds the ship in the air", null);
            ri.vs = -20; ri.felt = 6; turn(5); Check(rotor.Lifts, "rotor: a fast descent does not take that away", null);
            ri.down = true; turn(5); ri.down = false; turn(0.1); Check(rotor.Lifts, "rotor: still known after a landing with the rotor on", null);
            ri.turns = false; turn(0.5); Check(rotor.Lifts, "rotor: one slow reading is no stop", null);
            turn(1); Check(!rotor.Lifts, "rotor: a stopped rotor carries nothing", null);
            ri.turns = true; ri.vs = -15; turn(5); Check(!rotor.Lifts, "rotor: a falling ship with a turning rotor has shown nothing", null);
            ri.vs = 5; ri.felt = 0.5; turn(5); Check(!rotor.Lifts, "rotor: a free fall upwards is no lift", null);
            ri.felt = 9.81; ri.thrust = true; turn(5); Check(!rotor.Lifts, "rotor: an engine that burns gets the credit", null);

            // a plane on a propeller or an engine that Lonapse does not know: height and speed tell that something pushes
            var push = new PushWatch();
            double alt = 1000, speed = 60;
            Action<double, double, double> fly = (sec, sink, slower) =>
            {
                for (double at = 0; at < sec; at += 0.02) { alt -= sink * 0.02; speed -= slower * 0.02; push.Update(true, alt, speed, 9.81, 2, 1, 0.02); }
            };
            fly(5, 0, 0); Check(push.Pushes, "push: level at a steady speed", null);
            fly(5, 4, 0); Check(!push.Pushes, "push: a good glider sinks", null);
            fly(5, 0, 0.8); Check(!push.Pushes, "push: a plane that holds its height gets slower without an engine", null);
            fly(5, -5, 0); Check(push.Pushes, "push: a climb at a steady speed", null);
            push.Update(true, alt, speed, 9.81, 2, 0, 0.02); Check(!push.Pushes, "push: a free fall shows nothing", null);
            // height and sink of descents that a player flew and survived, where the crew screamed
            double[][] flown = { new[] { 280, -35.1 }, new[] { 185, -39.2 }, new[] { 52, -21.5 }, new[] { 123, -35.0 }, new[] { 43, -20.1 }, new[] { 305, -38.2 }, new[] { 200, -43.4 }, new[] { 97, -38.6 } };
            bool wasDoomed = true, doomed = false;
            foreach (double[] d in flown)
            {
                var sinks = new ScreamInput { ready = true, air = true, height = d[0], vs = d[1], gravity = 9.81, stopAccel = 0, stopSpeed = double.NaN };
                wasDoomed &= ScreamRules.Doomed(sinks);
                sinks.stopAccel = RotorWatch.Lift * 9.81;
                doomed |= ScreamRules.Doomed(sinks);
            }
            Check(wasDoomed && !doomed, "rotor: a fast descent of a helicopter is no certain crash", null);
            FlightSample heli = Calm(); heli.vs = -5; heli.h = 20; heli.gravity = 9.81; heli.atmDensity = 1.2;
            StressModel hs = Fresh(); hs.stopAccel = RotorWatch.Lift * 9.81; Tests.Run(hs, heli, 10f, 0.1f);
            Check(!hs.realDanger && hs.stress < 0.1f, "rotor: a soft landing is calm", "stress " + hs.stress.ToString("0.000"));
            heli.vs = -40; heli.h = 40; Tests.Run(hs, heli, 2f, 0.1f);
            Check(hs.realDanger, "rotor: too fast and too low is still a danger", null);
            StressModel rm2 = Fresh(); Tests.Run(rm2, Calm(), 1f, 0.1f);
            Check(rm2.comp[StressModel.Rover] == 0f && rm2.comp[StressModel.Eva] == 0f, "rover and eva: zero for a plain ship", null);

            // ---- docking impulse ----
            Near(StressModel.DockImpulse(0.2f, 0.2f, 0.5f, 0.35f), 0, 1e-6, "dock impulse: soft capture at 0.2 m/s gives 0");
            Near(StressModel.DockImpulse(0.1f, 0.2f, 0.5f, 0.35f), 0, 1e-6, "dock impulse: slower than soft gives 0");
            Near(StressModel.DockImpulse(0.5f, 0.2f, 0.5f, 0.35f), 0.35, 1e-6, "dock impulse: hard dock at 0.5 m/s gives the full impulse");
            Near(StressModel.DockImpulse(3f, 0.2f, 0.5f, 0.35f), 0.35, 1e-6, "dock impulse: faster stays at the full impulse");
            Near(StressModel.DockImpulse(0.35f, 0.2f, 0.5f, 0.35f), 0.175, 1e-5, "dock impulse: halfway gives half");
            StressModel dm = Fresh();
            dm.QuietMotion(2f);
            dm.AddImpulse(StressModel.DockImpulse(0.1f, 0.2f, 0.5f, 0.35f), false);
            Check(dm.impulse == 0f, "dock impulse: soft capture inside the quiet window adds nothing", null);
            dm.AddImpulse(StressModel.DockImpulse(0.5f, 0.2f, 0.5f, 0.35f), true);
            Check(dm.impulse > 0.34f, "dock impulse: hard dock inside the quiet window is critical and counts", "impulse " + dm.impulse.ToString("0.000"));

            // ---- EVA ----
            FlightSample jet = Calm();
            jet.eva = true; jet.omega = 1.0; jet.evaThrusting = true; jet.fuelFrac = 1; jet.evaPropFrac = 1; jet.evaEcFrac = 1; jet.crewDist = 50;
            StressModel jm = Fresh(); Tests.Run(jm, jet, 5f, 0.1f);
            Check(jm.weight[StressModel.Spin] == 0.3f, "eva: spin weight is evaSpinWeight (0.3) on EVA", null);
            Check(jm.raw < 0.2f && jm.comp[StressModel.Eva] == 0f, "eva: normal jetpack spin at 1 rad/s stays under 0.2", "raw " + jm.raw.ToString("0.000"));
            FlightSample low = Calm();
            low.eva = true; low.omega = 0.2; low.evaThrusting = true; low.fuelFrac = 0.05; low.evaPropFrac = 0.05; low.evaEcFrac = 1; low.crewDist = 50;
            StressModel lm = Fresh(); Tests.Run(lm, low, 2f, 0.1f);
            Check(lm.comp[StressModel.Eva] > 0.5f, "eva: low jetpack propellant while thrusting gives an EVA component above 0.5", "comp " + lm.comp[StressModel.Eva].ToString("0.000"));
            Check(lm.comp[StressModel.Fuel] == 0f, "eva: Fuel component stays 0 on EVA (no double count)", null);
            low.evaThrusting = false;
            StressModel lm2 = Fresh(); Tests.Run(lm2, low, 2f, 0.1f);
            Check(lm2.comp[StressModel.Eva] == 0f, "eva: low propellant but not thrusting gives 0", null);
            FlightSample rag = Calm();
            rag.eva = true; rag.evaRagdoll = true; rag.omega = 4.0; rag.g = 6; rag.evaPropFrac = 1; rag.evaEcFrac = 1; rag.crewDist = 50;
            StressModel rgm = Fresh(); Tests.Run(rgm, rag, 3f, 0.1f);
            Check(rgm.weight[StressModel.Spin] == 0f && rgm.weight[StressModel.GForce] == 0f && rgm.raw < 0.05f,
                  "eva: ragdoll tumble does not count as spin or G", "raw " + rgm.raw.ToString("0.000"));
            Check(jm.weight[StressModel.GForce] < t.wG, "eva: G weight is damped on EVA", null);
            FlightSample fall = Calm();
            fall.eva = true; fall.landed = true; fall.omega = 4.0; fall.g = 6; fall.evaPropFrac = 1; fall.evaEcFrac = 1; fall.crewDist = 50;
            StressModel fm = Fresh(); Tests.Run(fm, fall, 3f, 0.1f);
            Check(fm.weight[StressModel.Spin] == 0f && fm.raw < 0.05f, "eva: tumbling on the ground does not count as spin", "raw " + fm.raw.ToString("0.000"));
            StressModel sm = Fresh(); Tests.Run(sm, rag, 1f, 0.1f);
            FlightSample up = rag; up.evaRagdoll = false;
            Tests.Run(sm, up, 1f, 0.1f);
            Check(sm.weight[StressModel.Spin] == 0f, "eva: right after a ragdoll (settle time) spin still counts as nothing", null);
            Tests.Run(sm, up, 3f, 0.1f);
            Check(sm.weight[StressModel.Spin] == 0.3f, "eva: after the settle time the EVA spin weight is back", null);
            FlightSample hop = Calm();
            hop.eva = true; hop.evaPropFrac = 1; hop.evaEcFrac = 1; hop.crewDist = 50;
            StressModel hm = Fresh(); Tests.Run(hm, hop, 6f, 0.1f); hm.AddImpulse(0.5f, true); Tests.Run(hm, hop, 0.2f, 0.1f);
            Check(hm.comp[StressModel.Impulse] == 0f, "eva: an impulse never counts on EVA (nothing hit the kerbal)", null);
            Check(StressModel.EvaComponent(0.05, false, 1, double.PositiveInfinity, 0.15f, 0.1f, 200f) == 0f,
                  "eva: low propellant without thrust gives 0 (direct)", null);
            Near(StressModel.EvaComponent(1, false, 0.05, 500, 0.15f, 0.1f, 200f), 0.5, 1e-6, "eva: low EC with no crewed vessel within 200 m gives 0.5");
            Check(StressModel.EvaComponent(1, false, 0.05, 100, 0.15f, 0.1f, 200f) == 0f, "eva: low EC but a crewed vessel at 100 m gives 0", null);
            Check(StressModel.EvaComponent(1, false, 0.05, double.PositiveInfinity, 0.15f, 0.1f, 200f) > 0f,
                  "eva: low EC with no other crewed vessel at all counts as far", null);
            Near(FuelMath.EvaFraction(50, 100), 0.5, 1e-9, "eva fuel: mono 50 of 100 gives 0.5");
            Near(FuelMath.EvaFraction(0, 0), 1, 1e-9, "eva fuel: no mono max gives 1 (no stress)");
            Near(FuelMath.EvaFraction(200, 100), 1, 1e-9, "eva fuel: clamped to 1");

            // ---- launch cap ----
            Check(KerbalVoice.LaunchMaxBand(true, 5000, 10000, false) == Band.Tense, "launch cap: Tense below 10 km with no failure", null);
            Check(KerbalVoice.LaunchMaxBand(true, 5000, 10000, true) == Band.Panic, "launch cap: a real failure lifts the cap", null);
            Check(KerbalVoice.LaunchMaxBand(true, 12000, 10000, false) == Band.Panic, "launch cap: above 10 km there is no cap", null);
            Check(KerbalVoice.LaunchMaxBand(false, 5000, 10000, false) == Band.Panic, "launch cap: off means no cap", null);
            bool capHolds = true, unchanged = true;
            foreach (Band start in AllBands)
            {
                Band b = start;
                for (int i = 0; i <= 200; i++)
                {
                    float sk = i / 200f;
                    b = KerbalVoice.NextBand(b, sk, 0.3f, 0.68f, Band.Tense);
                    if (b == Band.Panic) capHolds = false;
                }
                for (int i = 0; i <= 100; i++)
                {
                    float sk = i / 100f;
                    if (KerbalVoice.NextBand(start, sk, 0.3f, 0.68f, Band.Panic) != KerbalVoice.NextBand(start, sk, 0.3f, 0.68f)) unchanged = false;
                }
            }
            Check(capHolds, "launch cap: never Panic under a Tense cap, even at sk 1 going up and down", null);
            Check(unchanged, "launch cap: maxBand Panic gives the same band as the plain NextBand", null);
            Check(KerbalVoice.NextBand(Band.Calm, 0.99f, 0.3f, 0.68f, Band.Panic) == Band.Panic, "launch cap: no cap, sk 0.99 gives Panic", null);
            Check(StressModel.RealFailure(true, false, 0f), "failure: a part at its limit is real", null);
            Check(!StressModel.RealFailure(false, false, 1.9f), "failure: no part at its limit and loss of control under 2 s is not", null);
            Check(StressModel.RealFailure(false, true, 0f), "failure: an engine flameout is real", null);
            Check(StressModel.RealFailure(false, false, 2f), "failure: loss of control for 2 s is real", null);
            StressModel lc = Fresh();
            FlightSample spin = Calm(); spin.omega = 4.5;
            Tests.Run(lc, spin, 1.5f, 0.1f);
            Check(!StressModel.RealFailure(false, false, lc.lossOfControlTime) && lc.lossOfControlTime > 1.4f,
                  "loss of control: 1.5 s at 4.5 rad/s is not yet a failure", "time " + lc.lossOfControlTime.ToString("0.00"));
            Tests.Run(lc, spin, 1f, 0.1f);
            Check(StressModel.RealFailure(false, false, lc.lossOfControlTime), "loss of control: 2.5 s at 4.5 rad/s is a failure", "time " + lc.lossOfControlTime.ToString("0.00"));

            // ---- only a real danger is scary ----
            StressModel busy = Fresh();
            FlightSample climb = Calm(); climb.throttle = 1; climb.g = 3.5; climb.qKPa = 40; climb.fuelFrac = 0.01;
            for (int i = 0; i < 3; i++) { busy.AddImpulse(t.impulseStage); Tests.Run(busy, climb, 1f, 0.1f); }
            Check(busy.stress > 0.5f && !busy.realDanger, "danger: pressure, G, staging and a low tank together are no danger", "stress " + busy.stress.ToString("0.00"));
            StressModel tumble = Fresh();
            FlightSample wild = Calm(); wild.omega = 4.5;
            Tests.Run(tumble, wild, 10f, 0.1f);
            Check(tumble.realDanger && tumble.stress > 0.8f, "danger: a tumble is one", null);
            Tests.Run(tumble, Calm(), 2f, 0.1f);
            Check(tumble.realDanger, "danger: the fear stays for a moment", null);
            Tests.Run(tumble, Calm(), 2f, 0.1f);
            Check(!tumble.realDanger, "danger: over 4 s after the tumble", null);
            StressModel part = Fresh(); part.AddImpulse(t.impulsePartDie, true); Tests.Run(part, Calm(), 1f, 0.1f);
            Check(part.realDanger, "danger: a lost part counts", null);
            Tests.Run(part, Calm(), 6f, 0.1f);
            Check(!part.realDanger, "danger: a lost part is old news after 6 s", null);
            StressModel falls = Fresh();
            FlightSample drop = Calm(); drop.vs = -150; drop.h = 600; drop.gravity = 9.81;
            Tests.Run(falls, drop, 0.2f, 0.1f);
            Check(falls.realDanger, "danger: falling at the ground counts at once", null);
            StressModel suit = Fresh();
            FlightSample jetSpin = Calm(); jetSpin.eva = true; jetSpin.omega = 4.5; jetSpin.evaPropFrac = 1; jetSpin.evaEcFrac = 1;
            Tests.Run(suit, jetSpin, 5f, 0.1f);
            Check(!suit.realDanger, "danger: a spin on the jetpack is none", null);

            // ---- gender pitch and cooldown key ----
            // the ranges of the English voices, the loñapsE voices have their own below
            bool wasEnglish = RuntimeSpeech.English;
            RuntimeSpeech.English = true;
            KerbalVoice fem = KerbalVoice.Create("Valentina Kerman", 0.5f, 0.5f, true, true);
            KerbalVoice mal = KerbalVoice.Create("Bill Kerman", 0.5f, 0.5f, false, false);
            KerbalVoice val4 = KerbalVoice.Create("Valentina Kerman", 0.5f, 0.5f, true);
            KerbalVoice bill4 = KerbalVoice.Create("Bill Kerman", 0.5f, 0.5f, false);
            Near(fem.basePitch, 0.95 + (val4.basePitch - 0.90) / 0.22 * 0.17, 1e-5, "gender: a female pitch fills the playable range");
            var heard = new HashSet<int>(); int atLimit = 0;
            for (int n = 0; n < 300; n++)
            {
                KerbalVoice w = KerbalVoice.Create("Test" + n + " Kerman", 0.5f, 0.5f, false, true);
                float p = DcMath.CrewVoicePitch(w.basePitch, true, 0f, 0f, 0f, 1.12f, DcMath.GenderPitchFemale, DcMath.GenderPitchMale, 1f, false);
                heard.Add((int)Math.Round((p - 0.95f) * 200)); if (p >= 1.1199f || p <= 0.9501f) atLimit++;
            }
            Check(heard.Count >= 20 && atLimit < 9, "gender: women do not pile up at the pitch limit", heard.Count + " pitches, " + atLimit + " at the limit");
            Near(DcMath.CrewVoicePitch(0.5f, true, 0f, 1f, 0f, 1.12f, DcMath.GenderPitchFemale, DcMath.GenderPitchMale, 1f, false), 0.95, 1e-5, "gender: a woman never sounds lower than her own floor, also under G");
            Near(DcMath.CrewVoicePitch(0.5f, false, 0f, 1f, 0f, 1.12f, DcMath.GenderPitchFemale, DcMath.GenderPitchMale, 1f, false), 0.85, 1e-5, "gender: men keep the lower floor");
            Near(mal.basePitch, bill4.basePitch * 0.96, 1e-5, "gender: male pitch is base x 0.96");
            Check(fem.isFemale && !mal.isFemale && !val4.isFemale, "gender: flag set for female only", null);
            Check(fem.tremRate == val4.tremRate && fem.timbre == val4.timbre && fem.rngSeed == val4.rngSeed,
                  "gender: hash profile (tremolo, timbre, seed) unchanged by gender", null);
            Near(KerbalVoice.Create("Valentina Kerman", 0.5f, 0.5f, true, true, 1.2f, 0.8f).basePitch, fem.basePitch * 1.2 / 1.06, 1e-5, "gender: custom female factor is applied");
            Near(KerbalVoice.Create("Bob Kerman", 0.5f, 0.5f, false, false, 1f, 1f).basePitch, KerbalVoice.Create("Bob Kerman", 0.5f, 0.5f, false).basePitch, 1e-5,
                 "gender: factors 1 give the hash pitch");
            KerbalVoice moved = KerbalVoice.Create("Valentina Kerman", 0.5f, 0.5f, true, true);
            RuntimeSpeech.English = false;
            float wLo = 9f, wHi = 0f, mLo = 9f, mHi = 0f;
            for (int n = 0; n < 300; n++)
            {
                float w = KerbalVoice.Create("Test" + n + " Kerman", 0.5f, 0.5f, false, true).basePitch, g = KerbalVoice.Create("Test" + n + " Kerman", 0.5f, 0.5f, false, false).basePitch;
                wLo = Math.Min(wLo, w); wHi = Math.Max(wHi, w); mLo = Math.Min(mLo, g); mHi = Math.Max(mHi, g);
            }
            Check(wLo >= 0.98f && wLo < 0.985f && wHi <= 1.0801f && wHi > 1.07f && mLo >= 0.917f && mLo < 0.925f && mHi <= 1.0753f && mHi > 1.065f,
                  "gender: the loñapsE voices fill the range picked by ear", string.Format("women {0:0.000} to {1:0.000}, men {2:0.000} to {3:0.000}", wLo, wHi, mLo, mHi));
            Near(DcMath.CrewVoicePitch(0.5f, false, 0f, 1f, 0f, 1.12f, DcMath.GenderPitchFemale, DcMath.GenderPitchMale, 1f, false), 0.917, 1e-5, "gender: Noiro never goes under his floor, also under G");
            Near(DcMath.CrewVoicePitch(0.5f, true, 0f, 1f, 0f, 1.12f, DcMath.GenderPitchFemale, DcMath.GenderPitchMale, 1f, false), 0.98, 1e-5, "gender: Seratna never goes under her floor, also under G");
            Check(1.07f * DcMath.CrewPairNudge(1.06f, true, 1.07f, true, 0.05f, 1.12f) <= 1.0801f, "gender: a talk between two women stays under Seratna's ceiling", null);
            {
                // three women aboard, with the pitches of a real crew
                var crew = new List<KerbalVoice>();
                foreach (string n in new[] { "Valentina Kerman", "Tangel Kerman", "Valpond Kerman" }) crew.Add(KerbalVoice.Create(n, 0.5f, 0.5f, false, true));
                var own = crew.ConvertAll(k => k.basePitch).ToArray();
                float[] mul = DcMath.SpreadPitches(own, DcMath.CrewPitchGap(true), DcMath.CrewFloor(true), DcMath.CrewTop(true));
                string shown = ""; float lowest = 9f, moves = 0f;
                for (int i = 0; i < own.Length; i++) { lowest = Math.Min(lowest, own[i] * mul[i]); moves = Math.Max(moves, Math.Abs(own[i] * mul[i] - own[i])); shown += own[i].ToString("0.000") + ">" + (own[i] * mul[i]).ToString("0.000") + " "; }
                Check(lowest >= 1f && moves < 0.04f, "gender: three women aboard keep close to their own pitch", shown);
            }
            float english = moved.basePitch; moved.PlacePitch();
            Near(moved.basePitch, KerbalVoice.Create("Valentina Kerman", 0.5f, 0.5f, true, true).basePitch, 1e-6, "gender: after a language change a kerbal moves to the range of the new voice");
            Check(moved.basePitch != english, "gender: the two languages have a different range", null);
            RuntimeSpeech.English = wasEnglish;
            Check(bill4.CooldownKey == "sk:Bill Kerman", "cooldown key: sk:<name>", bill4.CooldownKey);
        }
    }
}
