// The talk at the Space Center after a flight: when there is one, what it is about, and that every topic has lines.
using System;
using System.Collections.Generic;
using System.Linq;
using Lonapse;

static class DebriefTests
{
    static Trip T(string name, string group, TripEnd how, double end, params string[] moments)
    {
        var t = new Trip { key = name, name = name, ship = "Test Ship", group = group, how = how, start = end - 3000, end = end };
        foreach (string m in moments) { int i = m.IndexOf(' '); t.Note(end - 1000, i < 0 ? m : m.Substring(0, i), i < 0 ? "" : m.Substring(i + 1), true); }
        return t;
    }

    static FlightLogBook Book(params Trip[] done) { var b = new FlightLogBook(); b.done.AddRange(done); return b; }

    static string Ids(List<CenterLine> l) { return string.Join(" ", l.Select(x => x.Id).ToArray()); }

    public static void Run(Action<bool, string, string> check)
    {
        string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse/Phrases/SpaceCenter/debrief.tsv"));
        var errors = new List<string>();
        DialogueTable table = DialogueTable.Parse(System.IO.File.ReadAllLines(path), "debrief.tsv", errors);
        check(errors.Count == 0 && table.Lines.Count > 200, "debrief: the table reads without errors", table.Lines.Count + " lines, " + string.Join(", ", errors.ToArray()));
        string[] none = Debrief.Topics.Where(t => !table.Lines.Exists(l => l.Get("trigger") == Debrief.Prefix + t)).ToArray();
        check(none.Length == 0, "debrief: every topic has lines", string.Join(" ", none));

        var world = new DebriefWorld { Home = "Kerbin", Star = "the Sun", Day = 21600 };

        // ---- when ----
        check(Debrief.Next(new FlightLogBook(), 1000) == null, "debrief: an empty log starts nothing", "");
        var going = new FlightLogBook();
        going.Begin("Jebediah Kerman", "Jebediah Kerman", false, "Test Ship", 0, false).Note(100, "space", "Kerbin", false);
        check(Debrief.Next(going, 1000) == null, "debrief: back at the Space Center while the flight goes on starts nothing", "");
        FlightLogBook b = Book(T("Jebediah Kerman", "a", TripEnd.Recovered, 1000), T("Bill Kerman", "a", TripEnd.Recovered, 1000), T("Bob Kerman", "b", TripEnd.Recovered, 1001));
        DebriefJob job = Debrief.Next(b, 1010);
        check(job != null && job.Trips.Count == 2, "debrief: one talk for everybody who came home together", job == null ? "none" : "" + job.Trips.Count);
        job.MarkTold();
        Trip kept = Trip.FromValues(b.done[0].ToValues());
        check(kept.told && !Trip.FromValues(b.done[2].ToValues()).told, "debrief: the save remembers what was told", "");
        job = Debrief.Next(b, 1010);
        check(job != null && job.Trips.Count == 1 && job.Trips[0].name == "Bob Kerman", "debrief: then the next one", "");
        job.MarkTold();
        check(Debrief.Next(b, 1010) == null, "debrief: and never twice", "");
        b = Book(T("Jebediah Kerman", "a", TripEnd.Recovered, 1000));
        check(Debrief.Next(b, 1000 + Debrief.MaxAge + 1) == null && b.done[0].told, "debrief: an old flight is no news", "");
        b = Book(Enumerable.Range(0, 5).Select(i => T("Kerbal" + i, "g" + i, TripEnd.Recovered, 1000 + i)).ToArray());
        Debrief.Next(b, 1010);
        check(b.done.Count(t => !t.told) == Debrief.MaxWaiting, "debrief: a row of recoveries does not give a row of talks", "" + b.done.Count(t => !t.told));

        // ---- the lost ----
        Trip gone = T("Bob Kerman", "", TripEnd.Lost, 900), back = T("Jebediah Kerman", "a", TripEnd.Recovered, 1000, "mate_lost Bob Kerman", "land Mun");
        b = Book(gone);
        b.open.Add(T("Jebediah Kerman", "", TripEnd.Open, 0, "mate_lost Bob Kerman"));
        check(Debrief.Next(b, 1000) == null && !gone.told, "debrief: a loss waits for the crew mates who still fly", "");
        b = Book(gone, back);
        job = Debrief.Next(b, 1010);
        check(job != null && !job.Lost && job.Silent.Contains(gone), "debrief: whoever came home tells about the one who did not", "");
        List<CenterLine> said = Debrief.Write(table, job, world, null, new Random(1));
        check(said.Count > 2 && said.All(l => l.Id.StartsWith("sc_open_sad") || l.Id.StartsWith("sc_mate_lost") || l.Id.StartsWith("sc_close_sad")) && said.Exists(l => l.English.Contains("Bob")),
              "debrief: no jokes when somebody died", Ids(said));
        job = Debrief.Next(Book(T("Bill Kerman", "", TripEnd.Lost, 900), T("Bob Kerman", "", TripEnd.Lost, 901)), 1000);
        said = Debrief.Write(table, job, world, null, new Random(1));
        check(job.Lost && job.Trips.Count == 2 && said.Count == 2 && said.All(l => l.Role == "mc"), "debrief: Mission Control says it when nobody came home", Ids(said));

        // ---- what ----
        Func<Trip[], int, List<CenterLine>> write = (trips, seed) => Debrief.Write(table, Debrief.Next(Book(trips), 1010), world, null, new Random(seed));
        Func<Trip[], string, int> count = (trips, topic) => Enumerable.Range(0, 60).Count(i => write(trips, i).Exists(l => l.Id.StartsWith("sc_" + topic + "_")));
        Trip[] mun = { T("Jebediah Kerman", "a", TripEnd.Recovered, 1000, "space Kerbin", "orbit Kerbin", "arrive Mun", "orbit Mun", "land Mun", "arrive Kerbin", "splash Kerbin") };
        check(count(mun, "land_body") > 50 && count(mun, "orbit_home") == 0 && count(mun, "flyby") == 0, "debrief: a Mun landing is about the Mun", count(mun, "land_body") + " of 60");
        Trip[] pass = { T("Jebediah Kerman", "a", TripEnd.Recovered, 1000, "space Kerbin", "arrive Mun", "arrive Kerbin", "land Kerbin") };
        check(count(pass, "flyby") == 60 && count(pass, "land_body") == 0, "debrief: a flight past the Mun is no landing", "" + count(pass, "flyby"));
        Trip[] sun = { T("Jebediah Kerman", "a", TripEnd.Recovered, 1000, "space Kerbin", "arrive the Sun", "arrive Kerbin") };
        check(count(sun, "flyby") == 0, "debrief: leaving home is no flight past the Sun", "");
        Trip[] calm = { T("Jebediah Kerman", "a", TripEnd.Recovered, 1000, "land Kerbin") };
        check(count(calm, "quiet") > 50, "debrief: a flight without anything special is a quiet one", "" + count(calm, "quiet"));
        Trip[] odd = { T("Jebediah Kerman", "a", TripEnd.Recovered, 1000, "land Kerbin") };
        odd[0].Max("max_g", 4000);
        check(count(odd, "g") == 0, "debrief: numbers of a glitch stay out of the talk", "");
        Trip[] late = { T("Jebediah Kerman", "a", TripEnd.Recovered, 1000, "land Kerbin") };
        late[0].joined = true; late[0].start = 900;
        check(count(late, "short") == 0, "debrief: a log that started halfway knows no flight time", "");

        // everything at once, for one kerbal and for three
        string[] all = { "space Kerbin", "orbit Kerbin", "arrive Mun", "orbit Mun", "land Mun", "eva ground Mun", "eva space Mun", "flag Mun", "panic speed", "faint", "part_lost",
                         "dock Station One", "experiment Goo", "splash Kerbin" };
        foreach (int crew in new[] { 1, 3 })
        {
            Trip[] trips = Enumerable.Range(0, crew).Select(i => T(new[] { "Jebediah Kerman", "Valentina Kerman", "Bob Kerman" }[i], "a", TripEnd.Recovered, 1000, all)).ToArray();
            foreach (Trip t in trips) { t.Max("max_g", 8.4); t.start = -30 * 21600; }
            var seen = new HashSet<string>(); int most = 0, least = 99; string bad = "";
            var mem = new SceneMemory();
            for (int i = 0; i < 400; i++)
            {
                foreach (Trip t in trips) t.told = false;
                List<CenterLine> l = Debrief.Write(table, Debrief.Next(Book(trips), 1010), world, mem, new Random(i));
                most = Math.Max(most, l.Count); least = Math.Min(least, l.Count);
                foreach (CenterLine c in l)
                {
                    seen.Add(c.Id.Substring(3, c.Id.IndexOf('_', c.Id.Length - 6 > 0 ? c.Id.LastIndexOf("_0", StringComparison.Ordinal) : 0) - 3));
                    if (c.English.IndexOf('{') >= 0 || c.Spanish.IndexOf('{') >= 0) bad = c.Id;
                    if (c.English.StartsWith("the ")) bad = c.Id + " starts small";
                    if (crew == 1 && c.Role == "crew" && !LoneWords.Fits("crew", c.English)) bad = c.Id + " says we alone";
                    if (c.Role == "crew" && !trips.Any(t => t.key == c.Kerbal)) bad = c.Id + " has no kerbal";
                }
            }
            string[] want = { "open", "land_body", "orbit_body", "eva_space", "eva_ground", "flag", "panic", "faint", "part_lost", "dock", "experiment", "g", "long", "close" };
            string missing = string.Join(" ", want.Where(w => !seen.Contains(w)).ToArray());
            check(missing.Length == 0 && bad.Length == 0, "debrief: every topic can come up, crew of " + crew, "missing " + missing + ", bad " + bad);
            check(most <= Debrief.MaxLines && least >= 4, "debrief: the talk keeps its maximum, crew of " + crew, least + " to " + most + " lines");
        }

        // ---- probes ----
        Trip probe = T("Test Ship", "a", TripEnd.Recovered, 1000, "space Kerbin", "arrive Mun", "land Mun", "part_lost", "dock Station One", "experiment Goo");
        probe.probe = true; probe.voice = "okto";
        check(Trip.FromValues(probe.ToValues()).voice == "okto", "debrief: the save keeps the beeps of a probe", "");
        bool okProbe = true;
        for (int i = 0; i < 200; i++)
        {
            probe.told = false;
            List<CenterLine> l = write(new[] { probe }, i);
            okProbe &= l.Count >= 4 && l.Count <= Debrief.MaxLines && l.Exists(x => x.Role == "probe" && x.Mood.Length > 0) && l.All(x => x.Role != "crew" && x.Id.StartsWith("sc_probe_"));
        }
        check(okProbe, "debrief: a probe gets its own talk, with beeps and without a crew", "");
        probe.told = false;
        job = Debrief.Next(Book(probe, T("Jebediah Kerman", "a", TripEnd.Recovered, 1000)), 1010);
        check(!job.Probe && job.Trips.Count == 1 && job.Silent.Contains(probe), "debrief: with a crew aboard the crew talks", "");
        Trip dead = T("Test Ship", "", TripEnd.Lost, 1000); dead.probe = true;
        said = write(new[] { dead }, 1);
        check(said.Count == 2 && said.All(l => l.Id.StartsWith("sc_probe_lost")), "debrief: a lost probe gets a word too", Ids(said));

        // ---- contracts ----
        bool okContract = true;
        for (int i = 0; i < 100; i++)
        {
            CenterLine paid = Debrief.Contract(table, true, 25000, null, new Random(i)), free = Debrief.Contract(table, true, 0, null, new Random(i)), failed = Debrief.Contract(table, false, 0, null, new Random(i));
            okContract &= paid != null && free != null && failed != null && free.Id.StartsWith("sc_contract_done") && failed.Id.StartsWith("sc_contract_failed") && !paid.English.Contains("{");
        }
        check(okContract, "debrief: Mission Control has a line for every end of a contract", "");
    }
}
