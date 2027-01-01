// What tells a helicopter from a plane, and its lines.
using System;
using System.Collections.Generic;
using System.Linq;
using Lonapse;

static class HeliTests
{
    static bool Fly(HeliWatch w, HeliInput i, double time)
    {
        for (double t = 0; t < time; t += 0.02) w.Update(i, 0.02);
        return w.Heli;
    }

    public static void Run(Action<bool, string, string> check)
    {
        var ground = new HeliInput { may = true, onGround = true, rotor = true };
        var air = new HeliInput { may = true, rotor = true, turns = true, carried = true };
        var w = new HeliWatch();
        check(Fly(w, ground, 0.1), "heli: known before the motor is on", "");
        check(Fly(w, air, 60), "heli: and in the air", "");
        var dead = new HeliInput { may = true };
        check(Fly(w, dead, 20), "heli: one that lost its rotor is no glider", "");

        w = new HeliWatch(); Fly(w, ground, 1); Fly(w, air, 10);
        var tilted = new HeliInput { may = true, tilted = true };
        check(Fly(w, tilted, 1) && !Fly(w, tilted, 2), "heli: a tiltrotor becomes a plane", "");
        check(!Fly(w, air, 1) && Fly(w, air, 2), "heli: and a helicopter again", "");

        w = new HeliWatch();
        HeliInput rocket = ground; rocket.pushed = true;
        check(!Fly(w, rocket, 30), "heli: a rocket with a helicopter aboard is a rocket", "");
        HeliInput boost = rocket; boost.onGround = false; boost.turns = false;
        check(!Fly(w, boost, 30), "heli: also in the air", "");
        HeliInput free = air; free.pushed = true;
        check(!Fly(w, free, 1) && Fly(w, free, 2), "heli: until the rotor carries it", "");

        w = new HeliWatch();
        check(!Fly(w, new HeliInput { may = true, onGround = true, tilted = true }, 5), "heli: a propeller plane is a plane", "");
        HeliInput station = ground; station.may = false;
        check(!Fly(w, station, 5), "heli: not a station", "");
        w = new HeliWatch();
        HeliInput rover = ground; rover.drives = true; rover.turns = true;
        check(!Fly(w, rover, 30), "heli: a rover with a small helicopter aboard is a rover", "");
        HeliInput lift = air; lift.drives = true;
        check(Fly(w, lift, 3) && Fly(w, rover, 5), "heli: a rover that flies on its rotor is one, also right after the landing", "");
        rover.turns = false;
        check(!Fly(w, rover, 0.1), "heli: it is a rover again when the rotor stands still", "");
        w = new HeliWatch();
        check(Fly(w, new HeliInput { may = true, rotor = true, turns = true }, 0.1), "heli: the player can switch to one that flies already", "");

        // ---- a spin ----
        Func<double, bool, float> spins = (omega, heli) =>
        {
            var model = new StressModel(new Tuning());
            var s = new FlightSample { valid = true, plane = true, heli = heli, atmDensity = 1, h = 500, gravity = 9.81, g = 1, omega = omega };
            for (double at = 0; at < 20; at += 0.02) model.Tick(ref s, 0.02f);
            return model.comp[StressModel.Spin];
        };
        check(spins(1.6, true) >= DangerWatch.SpinOn && spins(1.6, false) < DangerWatch.SpinOn && spins(0.6, true) == 0f, "spin: a helicopter is out of control sooner, a slow turn is fine", spins(1.6, true) + " " + spins(1.6, false));

        // ---- work on the ship ----
        var hull = new HullWatch();
        Action<bool, double> stand = (near, time) => { for (double t = 0; t < time; t += 0.5) hull.Update(near, 0.5f); };
        stand(true, 10); bool early1 = hull.Ready(true, 300, 1000);
        stand(false, 3); stand(true, 20);
        check(!early1 && hull.Ready(true, 300, 1000) && !hull.Ready(false, 10, 1000), "hull: no maintenance in the first 15 seconds", "");
        stand(false, 10);
        check(!hull.Ready(true, 300, 1000) && hull.Ready(false, 300, 1000), "hull: not after a walk away either", "");
        stand(true, 60); hull.Said(1000); hull.Reset(); stand(true, 60);
        check(!hull.Ready(true, 300, 1100) && hull.Ready(true, 300, 1181), "hull: the wait stays when somebody goes in and out again", "");

        // ---- the suit ----
        var suit = new SuitTalk();
        bool start = suit.Ready; suit.Note(true); bool right = suit.Ready;
        suit.Note(false); suit.Note(false); bool two = suit.Ready; suit.Note(false);
        check(start && !right && !two && suit.Ready, "suit: one in four talks at most", "");

        // ---- blades ----
        var b = new BladeWatch();
        Action<int, int, double, double> blades = (left, lost, vs, time) => { for (double t = 0; t < time; t += 0.02) b.Update(left, lost, true, vs, 0.02); };
        blades(3, 1, -20, 5);
        check(!b.Half && !b.Dead, "blades: one of four gone still flies", "");
        blades(2, 2, -2, 30);
        check(b.Half && !b.Dead, "blades: half of them gone is fine while it holds the ship", "");
        blades(2, 2, -5, 30);
        check(!b.Dead, "blades: also in a normal descent", "");
        blades(2, 2, -12, 0.5); bool soon = b.Dead;
        blades(2, 2, -12, 1); bool late = b.Dead;
        blades(2, 2, -5, 1); bool still = b.Dead;
        blades(2, 2, -1, 0.1);
        check(!soon && late && still && !b.Dead, "blades: it is a dead rotor while the ship falls", "");
        b.Reset();
        bool early = b.TalkDue(1, 100), due = b.TalkDue(1, 102);
        b.Spoke();
        check(!early && due && !b.TalkDue(1, 110), "blades: said once", "");
        check(!b.TalkDue(2, 200) && !b.TalkDue(2, 230) && !b.TalkDue(2, 231), "blades: old news is dropped", "");
        int talks = 0;
        for (int n = 3; n < 20; n++) { b.TalkDue(n, n * 100); if (b.TalkDue(n, n * 100 + 2)) { talks++; b.Spoke(); } }
        check(talks == BladeWatch.MostTalks - 1, "blades: there is a maximum", "" + talks);

        // every moment still has something to say without a runway or wings
        var nums = new Dictionary<string, double> { { "heli", 1 }, { "plane", 1 }, { "hover", 0 }, { "near_field", 1 }, { "tower_air", 1 }, { "list_again", 0 }, { "fuel", 80 }, { "touch_ms", 2 },
                                                    { "bounces", 0 }, { "off_runway", 0 }, { "engine_out", 0 }, { "alt_km", 1 }, { "climb_ms", 8 }, { "no_engine", 3 }, { "blades_lost", 1 }, { "blades_half", 0 } };
        var names = new Dictionary<string, string[]> { { "vessel", new[] { "Wasp", "Wasp" } }, { "body", new[] { "Kerbin", "Kerbin" } } };
        var count = new Dictionary<string, int>();
        string wrong = "";
        foreach (string file in new[] { "Crew/planes.tsv", "Probe/events.tsv", "Crew/readout.tsv", "Probe/readout.tsv" })
        {
            var errors = new List<string>();
            DialogueTable t = DialogueTable.Parse(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/" + file), file, errors);
            foreach (IGrouping<string, DialogueLine> scene in t.Lines.GroupBy(l => l.Get("scene")))
            {
                string ev = scene.First().Get("trigger");
                if (!ev.StartsWith("flight.")) continue;
                ev = ev.Substring(7);
                bool fits = true;
                foreach (DialogueLine l in scene)
                {
                    List<int> m = l.Matching(nums, names);
                    fits &= m.Count > 0;
                    if (ev.StartsWith("tower_") || ev.StartsWith("crew_ready"))
                        foreach (int n in m) if (l.Alternatives[n].English.ToLowerInvariant().Contains("runway") || l.Alternatives[n].English.Contains("V1")) wrong += l.Alternatives[n].English + "; ";
                }
                if (!fits) continue;
                int c; count.TryGetValue(ev, out c); count[ev] = c + 1;
            }
        }
        string few = "";
        foreach (string ev in new[] { "tower_ready", "tower_airborne", "tower_approach", "tower_runway", "tower_final", "tower_go_around", "tower_landed", "tower_again", "tower_passing", "tower_touch_go", "crew_ready", "crew_ready_alone",
                                      "crew_plane", "plane_takeoff", "plane_approach", "plane_landed", "landing_rating", "fuel_out", "fuel_out_alone", "probe_ready", "probe_takeoff", "probe_approach", "probe_landing", "probe_checklist", "probe_fuel_out", "blade_lost", "probe_blade_lost", "tower_landed_out" })
        {
            int c; count.TryGetValue(ev, out c);
            if (c < 3) few += ev + " " + c + "; ";
        }
        check(few == "", "heli: lines for every moment", few);
        check(wrong == "", "heli: nobody talks about a runway or V1", wrong);
    }
}
