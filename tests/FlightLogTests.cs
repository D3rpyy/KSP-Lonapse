// The flight log: what counts as a landing, what comes back out of the save, and what a revert leaves.
using System;
using System.Collections.Generic;
using System.Linq;
using Lonapse;

static class FlightLogTests
{
    static TripWatch watch;
    static double ut;
    static List<string> seen;

    static void New() { watch = new TripWatch(); ut = 1000; seen = new List<string>(); }

    static void Fly(double seconds, TripState s)
    {
        var l = new List<KeyValuePair<string, string>>();
        for (double t = 0; t < seconds; t += 0.5) { ut += 0.5; s.ut = ut; watch.Update(s, l); }
        seen.AddRange(l.Select(x => x.Key + " " + x.Value));
    }

    static string Seen { get { return string.Join(", ", seen.ToArray()); } }

    static List<Trip> Copy(List<Trip> l) { return l.ConvertAll(t => Trip.FromValues(t.ToValues())); }

    public static void Run(Action<bool, string, string> check)
    {
        // a contract the player cancelled is no failure and no plan
        var gave = new Trip();
        gave.Goal("a", 1, 3, "");
        gave.Goal("b", 1, 2, "");
        gave.Goal("a", 1, 3, "cancelled");
        check(gave.goals.Count == 1 && gave.goals[0].id == "b", "flight log: a cancelled contract leaves the trip", gave.goals.Count.ToString());
        var ground = new TripState { body = "Kerbin", landed = true };
        var air = new TripState { body = "Kerbin", height = 5000 };
        var space = new TripState { body = "Kerbin", height = 90000, space = true };
        var orbit = space; orbit.orbit = true;
        var transfer = new TripState { body = "Mun", height = 500000 };
        var munOrbit = transfer; munOrbit.orbit = true;
        var munAir = new TripState { body = "Mun", height = 900 };
        var munGround = new TripState { body = "Mun", landed = true };
        New();
        Fly(5, ground); Fly(60, air); Fly(60, space); Fly(60, orbit); Fly(60, transfer); Fly(60, munOrbit); Fly(60, munAir); Fly(20, munGround);
        check(Seen == "space Kerbin, orbit Kerbin, arrive Mun, orbit Mun, land Mun", "flight log: a trip to the Mun", Seen);

        New();
        Fly(5, ground);
        var hop = air; hop.height = 20;
        for (int i = 0; i < 10; i++) { Fly(3, hop); Fly(5, ground); }
        check(Seen == "", "flight log: hops are no landings", Seen);

        New();
        Fly(20, air);
        for (int i = 0; i < 4; i++) { Fly(1, ground); Fly(1, hop); }
        Fly(10, ground);
        check(Seen == "land Kerbin", "flight log: a bouncy landing counts once", Seen);

        New();
        Fly(30, orbit);
        check(Seen == "", "flight log: a ship that already is in orbit did not just get there", Seen);
        New();
        Fly(30, space);
        for (int i = 0; i < 20; i++) { Fly(1, orbit); Fly(1, space); }
        check(Seen == "", "flight log: an orbit that flickers does not count", Seen);
        New();
        Fly(30, air);
        ut -= 500;
        Fly(1, ground);
        check(Seen == "", "flight log: a clock that goes back starts again", Seen);

        // the save
        var b = new FlightLogBook();
        Trip jeb = b.Begin("Jebediah Kerman", "Jebediah Kerman", false, "Mun {1} // test", 100.125, false);
        check(ReferenceEquals(jeb, b.Begin("Jebediah Kerman", "x", false, "other", 500, true)) && b.open.Count == 1, "flight log: one trip per kerbal", null);
        jeb.Note(200, "land", "Mun", true);
        jeb.Note(300, "land", "Mun", true);
        jeb.Note(310, "part_lost", "", false);
        jeb.Note(311, "part_lost", "", false);
        jeb.Note(320, "dock", "A|B\nC", true);
        jeb.Max("max_g", 4.5); jeb.Max("max_g", 2); jeb.Max("max_g", double.NaN);
        Trip back = Trip.FromValues(jeb.ToValues());
        check(back.key == jeb.key && back.start == 100.125 && back.ship == "Mun (1) / test" && back.Num("land") == 2 && back.Num("part_lost") == 2
              && back.Num("max_g") == 4.5 && back.moments.Count == 4 && back.moments[3].detail == "A/B C" && back.how == TripEnd.Open,
              "flight log: the save gives the same trip back", back.Describe(400));
        check(back.ToValues().SequenceEqual(jeb.ToValues()), "flight log: saving it again changes nothing", null);
        check(jeb.ToValues().All(v => v.Value.IndexOfAny(new[] { '{', '}', '\n' }) < 0 && !v.Value.Contains("//")), "flight log: nothing in it breaks a save file", null);
        var bad = new List<KeyValuePair<string, string>> {
            new KeyValuePair<string, string>("key", "Bob"), new KeyValuePair<string, string>("start", "abc"), new KeyValuePair<string, string>("num", "land"),
            new KeyValuePair<string, string>("num", "land|x"), new KeyValuePair<string, string>("moment", "1|2"), new KeyValuePair<string, string>("how", "Eaten"),
            new KeyValuePair<string, string>("new_in_a_later_version", "1") };
        Trip bob = Trip.FromValues(bad);
        check(bob != null && bob.nums.Count == 0 && bob.moments.Count == 0 && bob.how == TripEnd.Open, "flight log: damaged values are skipped", null);
        check(Trip.FromValues(new List<KeyValuePair<string, string>>()) == null, "flight log: a trip without a key is none", null);

        // a quicksave, then a landing, then the quicksave again
        List<Trip> quicksave = Copy(b.open);
        jeb.Note(900, "land", "Minmus", true);
        b.Finish(jeb.key, 950, TripEnd.Lost, null);
        check(b.open.Count == 0 && b.done.Count == 1, "flight log: a dead kerbal ends the trip", null);
        b.Clear();
        b.open.AddRange(quicksave);
        check(b.done.Count == 0 && b.Find(jeb.key) != null && b.Find(jeb.key).Num("land") == 2, "flight log: after a quickload that never happened", null);

        // how it ends
        check(b.Finish("Nobody", 1, TripEnd.Recovered, null) == null && b.Finish(jeb.key, 1, TripEnd.Open, null) == null, "flight log: nothing ends that did not start", null);
        b.Finish(jeb.key, 1000, TripEnd.Cleared, null);
        b.Begin("Val", "Val", false, "x", 0, false);
        b.Finish("Val", 10, TripEnd.Home, null);
        check(b.open.Count == 0 && b.done.Count == 0, "flight log: a cleared launch site asks for no debrief", null);
        for (int i = 0; i < 30; i++) { b.Begin("k" + i, "k", false, "x", i, false); b.Finish("k" + i, i, TripEnd.Recovered, "g" + i); }
        check(b.done.Count == FlightLogBook.MaxDone && b.done[b.done.Count - 1].key == "k29", "flight log: only the newest finished trips stay", null);
        Trip t = b.Begin("long", "long", false, "x", 0, false);
        for (int i = 0; i < 500; i++) t.Note(i, "land", "Mun", true);
        check(t.moments.Count == Trip.MaxMoments && t.Num("land") == 500, "flight log: a long trip keeps counting without growing the save", null);
    }
}
