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

        var world = new DebriefWorld { Home = "Kerbin", Day = 21600 };
        world.Stars.Add("the Sun");

        // ---- when ----
        check(Debrief.Next(new FlightLogBook(), 1000) == null, "debrief: an empty log starts nothing", "");
        // the landing line of a probe
        var fresh = new FlightLogBook();
        bool unsure = fresh.FirstLanding("the Mun", "Kerbin", "probe:a");
        fresh.past.Started = fresh.past.Sure = true;
        bool firstEver = fresh.FirstLanding("the Mun", "Kerbin", "probe:a"), atHome = fresh.FirstLanding("Kerbin", "Kerbin", "probe:a");
        Trip lands = T("probe:a", "", TripEnd.Open, 1000);
        lands.Note(900, "land", "the Mun", false);
        fresh.open.Add(lands);
        check(!unsure && firstEver && !atHome && fresh.FirstLanding("the Mun", "Kerbin", "probe:a") && !fresh.FirstLanding("the Mun", "Kerbin", "probe:b")
              && fresh.FirstLanding("Minmus", "Kerbin", "probe:b"), "first landing: once per save and world, not for every new probe", "");
        fresh.past.Seed(FlightHistory.Crew, "land", "Minmus");
        check(!fresh.FirstLanding("Minmus", "Kerbin", "probe:b"), "first landing: a crew that was there before counts too", "");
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
        // KSP saved at the recovery and the game was closed after the talk
        var heard = new SceneMemory();
        b = Book(T("Bob Kerman", "b", TripEnd.Recovered, 1000.1234567891));
        List<KeyValuePair<string, string>> saved = b.done[0].ToValues();
        Debrief.Remember(Debrief.Next(b, 1010), heard);
        heard = SceneMemory.Parse(heard.Serialize().ToArray());
        b = Book(Trip.FromValues(saved));
        Debrief.Recall(b, heard);
        check(Debrief.Next(b, 1010) == null, "debrief: a save from before the talk does not play it again", "");
        b = Book(T("Bob Kerman", "b", TripEnd.Recovered, 1000.5));
        Debrief.Recall(b, heard);
        check(Debrief.Next(b, 1010) != null, "debrief: flown again from an older save it is a new flight", "");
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
        List<CenterLine> said = Debrief.Write(table, job, world, null, null, new Random(1));
        check(said.Count > 2 && said.All(l => l.Id.StartsWith("sc_open_sad") || l.Id.StartsWith("sc_mate_lost") || l.Id.StartsWith("sc_close_sad")) && said.Exists(l => l.English.Contains("Bob")),
              "debrief: no jokes when somebody died", Ids(said));
        job = Debrief.Next(Book(T("Bill Kerman", "", TripEnd.Lost, 900), T("Bob Kerman", "", TripEnd.Lost, 901)), 1000);
        said = Debrief.Write(table, job, world, null, null, new Random(1));
        check(job.Lost && job.Trips.Count == 2 && said.Count == 2 && said.All(l => l.Role == "mc"), "debrief: Mission Control says it when nobody came home", Ids(said));

        // ---- what ----
        Func<Trip[], int, List<CenterLine>> write = (trips, seed) => Debrief.Write(table, Debrief.Next(Book(trips), 1010), world, null, null, new Random(seed));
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
                List<CenterLine> l = Debrief.Write(table, Debrief.Next(Book(trips), 1010), world, null, mem, new Random(i));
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
            string[] want = { "open", "land_body", "eva_space", "eva_ground", "flag", "panic", "faint", "part_lost", "dock", "experiment", "g", "long", "close" };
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

        // ---- the history ----
        Func<Trip[], FlightHistory> known = trips =>
        {
            var h = new FlightHistory { Started = true, Sure = true };
            foreach (Trip t in trips) h.Add(new List<Trip> { t });
            return h;
        };
        Func<Trip[], FlightHistory, List<string>> score = (trips, h) =>
        {
            var j = new DebriefJob { Probe = trips.All(t => t.probe) };
            j.Trips.AddRange(trips);
            return Debrief.Explain(j, world, h, new Random(3));
        };
        Func<Trip[], FlightHistory, int, List<CenterLine>> talk = (trips, h, seed) =>
        {
            var j = new DebriefJob { Probe = trips.All(t => t.probe) };
            j.Trips.AddRange(trips);
            return Debrief.Write(table, j, world, h, null, new Random(seed));
        };
        Trip onMun = T("Jebediah Kerman", "x", TripEnd.Recovered, 1000, "space Kerbin", "arrive Mun", "orbit Mun", "land Mun", "land Kerbin");
        Trip valMun = T("Valentina Kerman", "y", TripEnd.Recovered, 5000, "space Kerbin", "arrive Mun", "orbit Mun", "land Mun", "land Kerbin");
        Trip probeMun = T("Probe", "z", TripEnd.Recovered, 500, "space Kerbin", "arrive Mun", "land Mun"); probeMun.probe = true;
        string top = score(new[] { onMun }, known(new Trip[0]))[0];
        check(top.Contains("land_first") && top.Contains("Mun"), "history: the first landing anywhere is the main thing", top);
        top = score(new[] { onMun }, known(new[] { probeMun }))[0];
        check(top.Contains("land_crew"), "history: after a probe it is the first crew", top);
        top = score(new[] { valMun }, known(new[] { onMun }))[0];
        check(top.Contains("land_self"), "history: after another kerbal it is their own first", top);
        top = score(new[] { valMun }, new FlightHistory())[0];
        check(top.Contains("land_body") && !top.Contains("new:"), "history: without the past nobody says it is a first", top);
        Trip[] ten = Enumerable.Range(0, 10).Select(i => T("Jebediah Kerman", "m" + i, TripEnd.Recovered, 100 + i, "land Mun", "land Kerbin")).ToArray();
        Trip broken = T("Jebediah Kerman", "n", TripEnd.Recovered, 9000, "land Mun", "part_lost crash", "part_lost", "part_lost", "land Kerbin");
        top = score(new[] { broken }, known(ten))[0];
        check(top.Contains("part_lost"), "history: at the tenth landing the broken ship is the news", string.Join(" / ", score(new[] { broken }, known(ten)).ToArray()));
        top = score(new[] { broken }, known(new Trip[0]))[0];
        check(top.Contains("land_first"), "history: at the first landing the landing is", top);

        // records are ratios of the player's own flights, so the size of the world does not matter
        foreach (double scale in new[] { 0.1, 1, 10.6 })
        {
            Trip[] old = Enumerable.Range(0, 4).Select(i => { Trip t = T("Jebediah Kerman", "o" + i, TripEnd.Recovered, 100 + i, "land Kerbin"); t.Max("far", 100000 * scale); t.Max("max_g", 15); return t; }).ToArray();
            Trip far = T("Jebediah Kerman", "p", TripEnd.Recovered, 9000, "land Kerbin"); far.Max("far", 250000 * scale); far.Max("max_g", 15.5);
            string all2 = string.Join(" / ", score(new[] { far }, known(old)).ToArray());
            check(all2.Contains("far_record") && all2.Contains("2.5 times") && !all2.Contains("g_record") && !all2.Contains(" g"), "history: a record is a ratio, scale " + scale, all2);
        }
        Trip hard = T("Jebediah Kerman", "p", TripEnd.Recovered, 9000, "land Kerbin"); hard.Max("max_g", 8); hard.Max("far", 5e9);
        string few2 = string.Join(" / ", score(new[] { hard }, known(new[] { onMun })).ToArray());
        check(!few2.Contains("record"), "history: no records after one flight", few2);

        // a save that is older than the log: KSP says that they were on Duna and not how often, and it can miss the flyby
        var vets = new FlightHistory { Started = true, Sure = true };
        foreach (string who in new[] { FlightHistory.Crew, FlightHistory.Kerbal + "Jebediah Kerman" }) vets.Seed(who, "land", "Duna");
        vets.SeedBest(FlightHistory.Crew, "time", 9000000); vets.SeedBest(FlightHistory.Crew, "far", 4e10);
        Func<Trip, FlightHistory, string> says = (t, h) => string.Join(" / ", score(new[] { t }, h).ToArray());
        Func<string, string[], Trip> flew = (n, m) => T(n, "old", TripEnd.Recovered, 9000, m);
        string was = says(flew("Jebediah Kerman", new[] { "space Kerbin", "orbit Kerbin", "arrive Duna", "orbit Duna", "land Duna", "land Kerbin" }), vets);
        check(was.Contains("land_again") && !was.Contains("first") && !was.Contains("self"), "older save: another landing on Duna is no first", was);
        was = says(flew("Jebediah Kerman", new[] { "space Kerbin", "arrive Duna", "land Kerbin" }), vets);
        check(was.Contains("flyby Duna") && !was.Contains("new:"), "older save: who landed somewhere also flew by", was);
        was = says(flew("Jebediah Kerman", new[] { "space Kerbin", "orbit Kerbin", "land Kerbin" }), vets);
        check(was.Contains("orbit_home") && !was.Contains("new:"), "older save: who was on Duna was in orbit before", was);
        was = says(flew("Valentina Kerman", new[] { "space Kerbin", "arrive Duna", "orbit Duna", "land Duna", "land Kerbin" }), vets);
        check(was.Contains("land_self") && !was.Contains("first") && !was.Contains("land_crew"), "older save: a kerbal who never went still has a first time", was);
        was = says(flew("Jebediah Kerman", new[] { "arrive Ike", "land Ike" }), vets);
        check(was.Contains("land_first"), "older save: a new world is still a first", was);
        foreach (Trip t in Enumerable.Range(0, 4).Select(i => T("Jebediah Kerman", "h" + i, TripEnd.Recovered, 100 + i, "space Kerbin", "land Kerbin"))) { t.Max("far", 100000); t.Max("max_g", 4); vets.Add(new List<Trip> { t }); }
        Trip toMun = flew("Jebediah Kerman", new[] { "arrive Mun", "land Mun" }); toMun.start = toMun.end - 30 * 21600; toMun.Max("far", 1.2e7); toMun.Max("max_g", 9);
        was = says(toMun, vets);
        check(!was.Contains("record"), "older save: a trip to the Mun is no record for who was on Duna", was);
        Trip eeloo = flew("Jebediah Kerman", new[] { "arrive Eeloo" }); eeloo.start = eeloo.end - 1e7; eeloo.Max("far", 1.2e11);
        was = says(eeloo, vets);
        check(was.Contains("far_record") && was.Contains("long_record"), "older save: farther and longer than anything before is a record", was);

        // they were on the way when the log started
        Trip half = new Trip { key = "Jebediah Kerman", name = "Jebediah Kerman", ship = "Old Ship", group = "u", how = TripEnd.Recovered, start = 8000, end = 9000, joined = true };
        half.Note(8900, "land", "Kerbin", true); half.Note(8100, "aim", "Duna", false);
        was = says(half, vets);
        check(was.Contains("late") && !was.Contains("quiet") && !was.Contains("short") && !was.Contains("aim_missed"), "older save: half a flight is not called quiet", was);
        half.Before("land", "Ike"); half.Before("land", "Ike");
        check(half.Num("land") == 2 && half.Has("land", "Ike") == true && says(half, vets).Contains("land_first or land_body Ike"), "older save: KSP's own log fills in where they were", says(half, vets));

        // moons of moons, a second star and a home with another name
        var modded = new DebriefWorld { Home = "Earth", Day = 86400 }; modded.Stars.Add("the Sun"); modded.Stars.Add("Proxima");
        Trip deep = T("Jebediah Kerman", "q", TripEnd.Recovered, 9000, "space Earth", "arrive the Sun", "arrive Proxima", "orbit Proxima", "arrive Slate", "orbit Slate", "arrive Pebble", "land Pebble", "land Earth");
        var dj = new DebriefJob(); dj.Trips.Add(deep);
        string deepText = string.Join(" / ", Debrief.Explain(dj, modded, known(new Trip[0]), new Random(1)).ToArray());
        check(deepText.Contains("land_first or land_body Pebble") && deepText.Contains("orbit_first or orbit_body Slate") && !deepText.Contains("Proxima") && !deepText.Contains("Earth"), "history: modded worlds go by the same rules", deepText);

        // ---- the plan ----
        Trip job1 = T("Jebediah Kerman", "r", TripEnd.Recovered, 9000, "land Kerbin", "aim Duna"); job1.Goal("abc", 1, 3, "");
        string planText = string.Join(" / ", score(new[] { job1 }, known(ten)).ToArray());
        check(planText.Contains("goal_part") && planText.Contains("aim_missed Duna"), "plan: a contract that is partly done, and a target nobody reached", planText);
        job1.Goal("abc", 3, 3, "done"); job1.Note(1, "arrive", "Duna", false);
        planText = string.Join(" / ", score(new[] { job1 }, known(ten)).ToArray());
        check(planText.Contains("goal_done") && !planText.Contains("aim_missed"), "plan: done, and a target they reached is no question", planText);
        Trip swap = T("Jebediah Kerman", "s", TripEnd.Recovered, 9000, "land Kerbin"); swap.from = "Old Ship";
        bool renamed = string.Join(" ", score(new[] { swap }, known(ten)).ToArray()).Contains("other_ship");
        swap.Note(500, "board", "Test Ship", false);
        check(!renamed && string.Join(" ", score(new[] { swap }, known(ten)).ToArray()).Contains("other_ship"), "plan: another ship home counts when they boarded it, not when its name changed", "");

        // ---- the story ----
        string wrong = ""; var ids2 = new HashSet<string>();
        Trip big = T("Jebediah Kerman", "t", TripEnd.Recovered, 9000, "space Kerbin", "arrive Mun", "land Mun", "flag Mun", "part_lost crash", "faint", "dock Station", "land Kerbin", "aim Duna");
        big.Max("max_g", 9); big.Max("far", 9e7); big.start = -30 * 21600; big.Goal("abc", 1, 2, "");
        Trip bigProbe = T("Mun Probe", "t", TripEnd.Recovered, 9000, "space Kerbin", "arrive Mun", "land Mun", "part_lost heat", "dock Station", "land Kerbin", "aim Duna");
        bigProbe.probe = true; bigProbe.Max("max_g", 9); bigProbe.Max("far", 9e7); bigProbe.start = big.start; bigProbe.Goal("abc", 1, 2, "");
        Trip[] flights = Enumerable.Range(0, 5).SelectMany(i => { Trip a = T("Bob Kerman", "u" + i, TripEnd.Recovered, 100 + i, "land Kerbin"), c = T("P" + i, "v" + i, TripEnd.Recovered, 100 + i, "land Kerbin"); c.probe = true; foreach (Trip t in new[] { a, c }) { t.Max("max_g", 4); t.Max("far", 1e6); t.start = t.end - 2 * 21600; } return new[] { a, c }; }).ToArray();
        foreach (Trip one in new[] { big, bigProbe })
            foreach (FlightHistory h in new[] { null, known(new Trip[0]), known(flights), known(flights.Concat(new[] { probeMun }).ToArray()), known(flights.Concat(new[] { valMun, probeMun }).ToArray()) })
                for (int i = 0; i < 150; i++)
                {
                    List<CenterLine> l = talk(new[] { one }, h, i);
                    if (l.Count > Debrief.MaxLines || l.Count < 4) wrong += l.Count + " lines ";
                    int numbers = l.Count(c => System.Text.RegularExpressions.Regex.IsMatch(c.English, "[0-9]"));
                    if (numbers > 1) wrong += Ids(l) + " has more numbers ";
                    foreach (CenterLine c in l)
                    {
                        ids2.Add(c.Id.Substring(3, c.Id.IndexOf("_0") - 3));
                        if (c.English.Contains("{") || c.Spanish.Contains("{") || one.probe != c.Id.StartsWith("sc_probe_")) wrong += c.Id + " ";
                        if (c.Role == "crew" && !LoneWords.Fits("crew", c.English)) wrong += c.Id + " says we alone ";
                    }
                }
        check(wrong == "", "story: one number at most, " + Debrief.MaxLines + " lines at most, everything filled in", wrong.Length > 300 ? wrong.Substring(0, 300) : wrong);
        string[] seenAll = { "land_first", "land_crew", "land_self", "open_first", "close_first", "close_rough", "far_record", "g_record", "long_record", "lost_crash", "turn", "faint",
                             "probe_land_first", "probe_land_again", "probe_open_first", "probe_close_first", "probe_far_record", "probe_g_record", "probe_long_record", "probe_lost_heat", "probe_turn" };
        string notSeen = string.Join(" ", seenAll.Where(x => !ids2.Contains(x)).ToArray());
        check(notSeen == "", "story: the new topics come up, for a crew and for a probe", notSeen);
        // an unmet contract is the last pick, however often they landed there before
        string dull = "", alone2 = "";
        FlightHistory often = known(Enumerable.Range(0, 9).Select(i => T("Jebediah Kerman", "w" + i, TripEnd.Recovered, 100 + i, "space Kerbin", "arrive Mun", "land Mun", "land Kerbin")).ToArray());
        foreach (string state in new[] { "", "failed" })
            for (int i = 0; i < 100; i++)
            {
                Trip munTrip = T("Jebediah Kerman", "x", TripEnd.Recovered, 9000, "space Kerbin", "arrive Mun", "land Mun", "splash Kerbin", "aim Duna"), nothing = T("Jebediah Kerman", "y", TripEnd.Recovered, 9000);
                munTrip.Goal("abc", 1, 2, state); nothing.Goal("abc", 1, 2, state);
                string t = Ids(talk(new[] { munTrip }, often, i));
                if (!t.Contains("sc_land_") || t.Contains("goal_") || t.Contains("aim_missed")) dull = t;
                t = Ids(talk(new[] { nothing }, often, i));
                if (!t.Contains(state == "" ? "goal_part" : "goal_failed")) alone2 = t;
            }
        check(dull == "", "story: a landing on the Mun goes before a contract that was not met", dull);
        check(alone2 == "", "story: with nothing else to tell, the contract is still worth a word", alone2);
        Trip atMun = T("Bill Kerman", "", TripEnd.Lost, 1000, "arrive Mun"); atMun.body = "Mun"; atMun.phase = "space";
        Trip early2 = T("Bill Kerman", "", TripEnd.Lost, 1000); early2.body = "Kerbin"; early2.phase = "up"; early2.start = 900;
        Func<Trip, string> gone2 = t => { var j = new DebriefJob { Lost = true, Probe = t.probe }; j.Trips.Add(t); return Ids(Debrief.Write(table, j, world, null, null, new Random(1))); };
        string w1 = gone2(atMun), w2 = gone2(early2); atMun.probe = early2.probe = true;
        check(w1.StartsWith("sc_lost_at") && w2.StartsWith("sc_lost_launch") && gone2(atMun).StartsWith("sc_probe_lost_at") && gone2(early2).StartsWith("sc_probe_lost_launch"), "story: a loss says where it was", w1 + " " + w2);

        // ---- the save ----
        var hist = known(new[] { onMun, probeMun, big });
        var again = new FlightHistory(); again.Read(hist.ToValues());
        check(string.Join(";", hist.ToValues().ToArray()) == string.Join(";", again.ToValues().ToArray()) && again.Count(FlightHistory.Crew, "land", "Mun") == 2 && again.Count("k:Jebediah Kerman", "land", "Mun") == 2, "save: the history comes back the same", "" + hist.Size);
        again.Read(new[] { "", "a|b", "crew|land|Mun|x", "|land|Mun|1", "crew|land|Mun|-4" });
        check(again.Count(FlightHistory.Crew, "land", "Mun") == 2, "save: a broken value is skipped", "");
        Trip lone = new Trip { key = "a", name = "a", from = "Old", body = "Mun", phase = "ground", crew = 2 };
        lone.Goal("g1", 1, 3, ""); lone.Note(5, "part_lost", "", false); lone.Explain(5.2, "part_lost", "crash");
        Trip back2 = Trip.FromValues(lone.ToValues());
        check(back2.from == "Old" && back2.body == "Mun" && back2.goals.Count == 1 && back2.goals[0].total == 3 && back2.moments[0].detail == "crash" && back2.moments[0].body == "Mun" && back2.moments[0].crew == 2, "save: a trip keeps its places, its contract and why a part broke", "");
        lone.Note(50, "part_lost", "", false); lone.Explain(80, "part_lost", "heat");
        check(lone.moments.Count(m => m.kind == "part_lost") == 3, "save: an old loss without a reason keeps none", "" + lone.moments.Count);
        Trip older = Trip.FromValues(new Dictionary<string, string> { { "key", "a" }, { "moment", "12|land|Mun" } });
        check(older != null && older.moments.Count == 1 && older.moments[0].detail == "Mun" && older.moments[0].body == "", "save: a log from before still reads", "");

        // the list is short, the history keeps the rest, and a crew leaves the list together
        var full = new FlightLogBook(); full.past.Started = full.past.Sure = true;
        for (int i = 0; i < 9; i++)
            foreach (string n in new[] { "Bob Kerman", "Bill Kerman" }) { full.Begin(n, n, false, "Ship " + i, i * 1000, false).Note(i * 1000, "land", "Mun", false); full.Finish(n, i * 1000 + 500, TripEnd.Recovered, "g" + i); }
        check(full.done.Count == FlightLogBook.MaxDone && full.past.Count(FlightHistory.Crew, "land", "Mun") == 3, "history: a flight that falls out of the list counts once", full.done.Count + " " + full.past.Count(FlightHistory.Crew, "land", "Mun"));
        var bus = new FlightLogBook();
        for (int i = 0; i < 20; i++) { bus.Begin("k" + i, "k" + i, false, "Bus", 0, false); bus.Finish("k" + i, 500, TripEnd.Recovered, "bus"); }
        check(bus.done.Count == 20 && Debrief.Next(bus, 510).Trips.Count == 20, "history: a crew of 20 still gets its talk", "" + bus.done.Count);
        FlightHistory before = full.Before(full.done.FindAll(t => t.group == "g8")), middle = full.Before(full.done.FindAll(t => t.group == "g5"));
        check(before.Count(FlightHistory.Crew, "land", "Mun") == 8 && middle.Count(FlightHistory.Crew, "land", "Mun") == 5 && full.past.Count(FlightHistory.Crew, "land", "Mun") == 3, "history: a flight is only compared with the ones before it", before.Count(FlightHistory.Crew, "land", "Mun") + " " + middle.Count(FlightHistory.Crew, "land", "Mun"));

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
