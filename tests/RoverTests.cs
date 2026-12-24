// Drives with a rover: when a ship counts as one, what happens on the way, and how much is said about it.
using System;
using System.Collections.Generic;
using System.Linq;
using Lonapse;

static class RoverTests
{
    /// <summary>A rover with four motor wheels on flat ground, going ahead along x with y up.</summary>
    sealed class Ride
    {
        public const double Dt = 0.02;
        public readonly RoverWatch w = new RoverWatch();
        public readonly List<string> said = new List<string>();
        public RoverInput i;

        public Ride(bool marked, double gravity, RoverRecord record = null)
        {
            w.Reset(record);
            i = new RoverInput { marked = marked, mayBe = true, wheels = 4, motors = 4, touching = 4, down = true, gravity = gravity, slope = 0, uy = 1, vx = 1, ut = 1000 };
        }

        public Ride Go(double seconds, double speed)
        {
            i.speed = speed;
            double l = Math.Sqrt(i.vx * i.vx + i.vz * i.vz);
            if (l > 0) { i.vx *= Math.Max(speed, 1e-3) / l; i.vz *= Math.Max(speed, 1e-3) / l; }
            for (double t = 0; t < seconds; t += Dt) { i.ut += Dt; RoverMoment m = w.Update(i, Dt); if (m != RoverMoment.None) said.Add(m.ToString()); }
            return this;
        }

        public Ride Air(double seconds) { i.down = false; i.touching = 0; Go(seconds, i.speed); i.down = true; i.touching = 4; return Go(1.5, i.speed); }
        public string Said { get { string s = string.Join(" ", said.ToArray()); said.Clear(); return s; } }
    }

    const double Kerbin = 9.81, Mun = 1.63, Gilly = 0.049;

    public static void Run(Action<bool, string, string> check)
    {
        // ---- is it a rover ----
        var r = new Ride(false, Kerbin); r.Go(9, 10);
        bool early = r.w.IsRover; r.Go(3, 10);
        check(!early && r.w.IsRover && r.Said == "Go", "rover: a ship on motor wheels is one after 100 m", "");
        r.i.down = false; r.i.touching = 0; r.i.thrust = true; r.i.height = 30; r.Go(5, 10);
        check(!r.w.IsRover && !r.w.Record.drives, "rover: until it takes off", "");
        r = new Ride(false, Mun); r.i.motors = 0; r.Go(60, 10);
        check(!r.w.IsRover && r.Said == "", "rover: a lander that slides on its legs is none", "");
        r = new Ride(false, Kerbin); r.i.plane = true; r.Go(60, 15);
        check(!r.w.IsRover && r.Said == "", "rover: a taxiing plane is none, also with motor wheels", "");
        r = new Ride(true, Kerbin); r.i.plane = true; r.Go(60, 15);
        check(!r.w.IsRover && r.Said == "", "rover: what flies as a plane is none", "");
        r = new Ride(false, Mun); r.i.thrust = true; r.Go(60, 10);
        check(!r.w.IsRover, "rover: pushed by an engine is no driving", "");
        r = new Ride(true, Mun); r.Go(1, 0);
        check(r.w.IsRover, "rover: the type Rover always is one", "");

        // ---- the drive ----
        r = new Ride(true, Kerbin); r.Go(4, 10);
        bool none = r.Said == ""; r.Go(3, 10); string go = r.Said; r.Go(40, 0); r.Go(20, 5); string still = r.Said;
        check(none && go == "Go" && still == "", "drive: it starts after 50 m and a short stop does not end it", go + still);
        r.Go(70, 0); bool ended = !r.w.Driving; r.Go(20, 5);
        check(ended && r.w.Driving && r.Said == "", "drive: a minute still ends it, and they do not say again that they leave", "");
        r.Go(70, 0); r.i.ut += 2000; r.Go(20, 5);
        check(r.Said == "Go", "drive: after a long stop they do", "");
        RoverRecord kept = RoverRecord.FromValue(new RoverRecord { id = "a", drives = true, driven = 1234.5, marks = 1, broken = 0, lastDrove = 990, from = "b", away = true }.ToValue());
        check(kept != null && kept.driven == 1234.5 && kept.from == "b" && kept.away && kept.drives, "drive: the save keeps the rover", "");
        check(RoverRecord.FromValue("") == null && RoverRecord.FromValue("a|1|x|0|0|0||0") == null && RoverRecord.FromValue(null) == null, "drive: a broken value is skipped", "");
        r = new Ride(false, Kerbin, kept); r.Go(10, 10);
        check(r.w.IsRover && r.Said == "" && r.w.Record.driven > 1330, "drive: after a load it goes on where it was", "" + r.w.Record.driven);
        r = new Ride(true, Kerbin); r.Go(820, 15);
        string marks = r.Said;
        check(marks == "Go Mark Mark Mark" && r.w.LastMark == 10, "distance: 1, 5 and 10 km, each once", marks);
        r = new Ride(true, Kerbin, new RoverRecord { driven = 30000, broken = 0 }); r.Go(10, 10);
        check(r.Said == "Go Mark" && r.w.LastMark == 25, "distance: only the biggest one that was passed", "" + r.w.LastMark);

        // ---- the road ----
        r = new Ride(true, Kerbin); r.Go(10, 10); r.said.Clear(); r.Air(0.4); string hop = r.Said; r.Air(0.9);
        check(hop == "" && r.Said == "Jump" && r.w.LongestJump > 0.85, "road: a jump on Kerbin", hop);
        r = new Ride(true, Mun); r.Go(20, 5); r.said.Clear(); r.Air(1.2); hop = r.Said; r.Air(2.5);
        check(hop == "" && r.Said == "Jump", "road: on the Mun it takes longer to count as a jump", hop);
        r = new Ride(true, Gilly); r.Go(60, 2); r.said.Clear(); for (int n = 0; n < 20; n++) r.Air(5);
        check(r.Said == "", "road: on a tiny moon every bump floats, and that is no jump", "");
        r = new Ride(true, Kerbin); r.Go(20, 12); r.said.Clear(); r.Go(20, 12); string calm = r.Said; r.Go(6, 20);
        check(calm == "" && r.Said == "Fast", "road: too fast at home", calm);
        r = new Ride(true, Mun); r.Go(20, 6); r.said.Clear(); r.Go(6, 12);
        check(r.Said == "Fast", "road: that is less on the Mun", "");
        r = new Ride(true, Mun); r.Go(20, 5); r.said.Clear(); r.i.slope = 24; r.i.vs = 2; r.Go(20, 5); hop = r.Said; bool up = r.w.Uphill; r.i.slope = 3; r.Go(3, 5); r.i.slope = 24; r.i.vs = -2; r.Go(5, 5);
        check(hop == "Slope" && up && r.Said == "Slope" && !r.w.Uphill, "road: once per hill, up and down", hop);
        r = new Ride(true, Kerbin); r.Go(20, 8); r.said.Clear(); r.i.vx = 0.4; r.i.vz = 1; r.Go(1.2, 8);
        check(r.Said == "Slide", "road: a slide", "");
        r = new Ride(true, Kerbin); r.Go(20, 8); r.said.Clear(); r.i.vx = -1; r.Go(5, 5);
        check(r.Said == "", "road: driving backwards is no slide", "");
        r = new Ride(true, Kerbin); r.Go(20, 8); r.said.Clear(); r.i.rough = 12; r.Go(3, 8); r.i.rough = 1; r.Go(2, 8);
        check(r.Said == "Bump", "road: one hard bump", "");

        // ---- trouble ----
        r = new Ride(true, Kerbin); r.Go(20, 8); r.said.Clear(); r.i.broken = 1; r.Go(2, 8); hop = r.Said; r.i.broken = 0; r.Go(2, 0);
        check(hop == "Wheel" && r.Said == "Fixed", "trouble: a broken wheel and its repair", hop);
        r = new Ride(true, Kerbin, new RoverRecord { id = "a" }); r.i.broken = 2; r.Go(5, 0);
        check(r.Said == "" && r.w.Record.broken == 2, "trouble: a wheel that was broken before is no news", "");
        r = new Ride(true, Kerbin, RoverRecord.FromValue(r.w.Record.ToValue())); r.i.wheels = 0; r.Go(1, 0); hop = r.Said; r.i.wheels = 4; r.i.broken = 1; r.Go(1, 0);
        check(hop == "" && r.Said == "Fixed", "trouble: repaired outside, they see it back in the rover", hop);
        r = new Ride(true, Kerbin); r.i.broken = 1; r.Go(5, 5); r.i.wheels = 3; r.i.touching = 3; r.i.broken = 0; r.Go(5, 5);
        check(!r.Said.Contains("Fixed"), "trouble: a broken wheel that falls off is not repaired", "");
        r = new Ride(true, Kerbin); r.Go(20, 8); r.said.Clear(); r.i.touching = 0; r.i.uy = -1; r.Go(5, 0); r.Go(120, 0); hop = r.Said; bool lies = r.w.Rolled; r.i.touching = 4; r.i.uy = 1; r.Go(4, 0);
        check(hop == "Rolled" && lies && r.Said == "Upright", "trouble: upside down once, and back on its wheels", hop);
        r = new Ride(true, Mun); r.Go(20, 5); r.said.Clear(); r.i.uy = 0.85; r.i.ux = 0.5; r.i.slope = 15; r.Go(30, 3);
        check(r.Said == "", "trouble: a slope is no rollover", "");
        r = new Ride(true, Kerbin); r.Go(601, 0);
        check(r.Said == "Idle", "road: standing still for a long time", "");

        // ---- how much ----
        var p = new RoverPace(); p.NewDrive(0, 0.5);
        int road = 0, talk = 0;
        for (double t = 0; t < 7200; t++) { if (p.RoadFree(t)) { p.SpokeRoad(t, 0.5); road++; } if (p.TalkDue(t)) { p.SpokeTalk(t, 0.5); talk++; } }
        check(road == RoverPace.PerDrive && talk <= 30 && talk >= 20, "pace: six moments in a drive of two hours, however bad the road is", road + " and " + talk);
        int trouble = 0;
        for (int n = 0; n < 9; n++) if (p.Start(RoverMoment.Wheel)) { p.SpokeTrouble(n, 0.5, true); trouble++; }
        check(trouble == RoverPace.PerTrouble && !p.Again(1e9), "pace: three times about broken wheels, however many break", "" + trouble);
        p.Solved();
        check(p.Start(RoverMoment.Wheel), "pace: after a repair it is news again", "");

        // ---- places ----
        var places = new RoverPlaces(); var rec = new RoverRecord(); bool back;
        Func<string, int, double, RoverPlace> at = (id, kind, d) => new RoverPlace { id = id, kind = kind, dist = d };
        places.Start(rec, new List<RoverPlace> { at("lander", RoverPlaces.Ship, 20), at("flag", RoverPlaces.Flag, 5) }, true);
        int here = places.Update(rec, new List<RoverPlace> { at("lander", RoverPlaces.Ship, 60), at("flag", RoverPlaces.Flag, 50) }, 60, 60, 1, out back);
        places.Update(rec, new List<RoverPlace>(), 900, 900, 5, out back);
        int there = places.Update(rec, new List<RoverPlace> { at("other", RoverPlaces.Flag, 30) }, 2000, 2000, 1, out back); bool backThere = back;
        rec = RoverRecord.FromValue(new RoverRecord { id = "x", from = rec.from, away = rec.away }.ToValue());
        places.Start(rec, new List<RoverPlace>(), false);
        int twice = places.Update(rec, new List<RoverPlace> { at("lander", RoverPlaces.Ship, 40) }, 40, 700, 1, out back);
        check(here == 0 && there == RoverPlaces.Flag && !backThere && twice == RoverPlaces.Ship && back, "places: a flag on the way, and back at the lander, also after a load", here + " " + there + " " + twice);
        places.Update(rec, new List<RoverPlace> { at("lander", RoverPlaces.Ship, 40) }, 40, 710, 1, out back);
        check(!back, "places: and only once", "");
        places.Start(rec = new RoverRecord(), new List<RoverPlace>(), true);
        places.Update(rec, new List<RoverPlace> { at("base", RoverPlaces.Base, 40) }, double.PositiveInfinity, 3000, 1, out back);
        check(!back && rec.from == "", "places: nobody says back when nobody knows where they came from", "");

        // ---- lines ----
        // one aboard hears no "we", so every moment needs lines for one as well
        var count = new Dictionary<string, int>();
        Action<string, bool> read = (file, probe) =>
        {
            var errors = new List<string>();
            DialogueTable t = DialogueTable.Parse(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/" + file), file, errors);
            check(errors.Count == 0, "lines: " + file + " reads without errors", string.Join(", ", errors.ToArray()));
            foreach (IGrouping<string, DialogueLine> scene in t.Lines.GroupBy(l => l.Get("scene")))
            {
                DialogueLine l = scene.First();
                string ev = l.Get("trigger").Substring(7), when = " " + l.Alternatives[0].When + " ";
                bool lone = scene.All(x => x.Get("speaker") != "kerbal_b" && x.Alternatives.All(y => LoneWords.Fits(x.Get("speaker") == "mission_control" ? "mc" : "crew", y.English)));
                var keys = new List<string>();
                string who = probe ? "probe" : l.Get("channel") == "radio" ? "control" : scene.Count() > 1 ? "pair" : "one";
                keys.Add(ev + " " + l.Get("topic") + " " + who);
                if (who == "control" && lone) keys.Add(ev + " any lonecontrol");
                foreach (string w in new[] { "rover_said=1", "rover_said>=2", "uphill=0", "uphill=1", "drive_km=1", "arrive_kind=1", "arrive_kind=2", "arrive_kind=3" }) if (when.Contains(" " + w + " ")) keys.Add(ev + " " + who + " " + w);
                foreach (string k in keys) { int n; count.TryGetValue(k, out n); count[k] = n + 1; }
            }
        };
        read("Crew/rover.tsv", false);
        read("Probe/rover.tsv", true);
        Func<string, int> of = k => { int n; return count.TryGetValue(k, out n) ? n : 0; };
        string few = "";
        foreach (string m in new[] { "bump", "jump", "slope", "fast", "slide", "talk" }) foreach (string who in new[] { "pair", "one" }) if (of("rover_" + m + " any " + who) < 7) few += m + " " + who + "; ";
        foreach (string m in new[] { "go", "wheel", "fixed", "rolled", "upright", "mark", "arrive", "back", "fall", "seat" })
        {
            foreach (string who in new[] { "pair", "one", "control", "lonecontrol" }) if (of("rover_" + m + " any " + who) < 3) few += m + " " + who + "; ";
            if (m != "seat" && of("probe_rover_" + m + " any probe") < 4) few += "probe " + m + "; ";
        }
        foreach (string topic in new[] { "fast", "air", "tilt", "bump", "slide", "idle" }) if (of("probe_rover " + topic + " probe") < 8) few += "probe " + topic + "; ";
        foreach (string m in new[] { "rover_wheel", "rover_rolled" }) foreach (string w in new[] { "rover_said=1", "rover_said>=2" }) foreach (string who in new[] { "pair", "control" }) if (of(m + " " + who + " " + w) < 3) few += m + " " + who + " " + w + "; ";
        foreach (string w in new[] { "uphill=0", "uphill=1" }) foreach (string who in new[] { "pair", "one" }) if (of("rover_slope " + who + " " + w) < 4) few += "slope " + who + " " + w + "; ";
        foreach (string who in new[] { "pair", "one", "control" }) if (of("rover_mark " + who + " drive_km=1") < 1) few += "first km " + who + "; ";
        check(few == "", "lines: every moment has them for two, for one, with Mission Control and for a probe", few);

        // ---- falling off ----
        var f = new SeatFalls();
        f.Fell("Bob", 100); f.Fell("Bill", 101);
        bool soon = f.Due(101), due = f.Due(101.6);
        check(!soon && due && f.Off.Count == 2 && f.Count == 1, "fall: two who go off together are one fall", "" + f.Off.Count);
        f.Spoke(103);
        f.Fell("Bob", 120);
        check(!f.Due(122) && !f.Waiting && f.Recent(122) && f.Count == 2, "fall: right after the last talk it stays quiet", "");
        check(!f.BackIn("Jeb") && f.BackIn("Bob") && !f.BackIn("Bob"), "fall: only somebody who fell off comes back", "");
        f.Fell("Bob", 200);
        check(f.Due(224) && !f.Due(226) && !f.Waiting, "fall: with no free air it is dropped in the end", "");
        int talks = 0;
        for (int n = 0; n < 30; n++) { f.Fell("Bob", 1000 + n * 100); if (f.Due(1002 + n * 100)) { talks++; f.Spoke(1002 + n * 100); } }
        check(talks == SeatFalls.Most - 1, "fall: there is a maximum", "" + talks);

        // ---- small talk that was written for a ship ----
        foreach (string s in new[] { "Control, this ship flies itself. I'm almost offended.", "It doesn't work up here. It's the air.", "I'm down. I'll check the ship.", "{other}, how's the little ship?" })
            check(!RoverWords.FitsRover(s), "words: not in a rover", s);
        foreach (string s in new[] { "Control, I have two bolts left over.", "{vessel}, do you read?", "Did you pack a towel?" })
            check(RoverWords.FitsRover(s) && RoverWords.FitsOpenSeat(s), "words: fine in a rover", s);
        check(!RoverWords.FitsOpenSeat("{other}, look out the window.") && RoverWords.FitsRover("{other}, look out the window."), "words: a window is only missing in an open seat", "");
        check(!RoverWords.SmallTalk("flight.mayday") && !RoverWords.SmallTalk("flight.rover_talk") && !RoverWords.SmallTalk("center.drive"), "words: calls about the flight always stay", "");
        var noNums = new Dictionary<string, double>();
        var noNames = new Dictionary<string, string[]>();
        var wrongLines = new List<string>();
        string left = "";
        foreach (string file in System.IO.Directory.GetFiles("GameData/Lonapse/Phrases/Crew", "*.tsv"))
        {
            DialogueTable t = DialogueTable.Parse(System.IO.File.ReadAllLines(file), file, new List<string>());
            DialogueTable.InRover = DialogueTable.OpenSeats = true;
            try
            {
                foreach (DialogueLine l in t.Lines) if (RoverWords.SmallTalk(l.Get("trigger")))
                    foreach (int n in l.Matching(noNums, noNames)) if (!RoverWords.FitsRover(l.Alternatives[n].English) || !RoverWords.FitsOpenSeat(l.Alternatives[n].English)) wrongLines.Add(l.Alternatives[n].English);
                foreach (IGrouping<string, IGrouping<string, DialogueLine>> g in t.Lines.Where(l => l.Get("trigger") == "chat" || l.Get("trigger") == "flight.chatter").GroupBy(l => l.Get("scene")).GroupBy(x => x.First().Get("trigger") + "/" + x.First().Get("channel")))
                {
                    int all = g.Count(), good = g.Count(x => x.All(l => l.Alternatives.Any(a => RoverWords.FitsRover(a.English) && RoverWords.FitsOpenSeat(a.English))));
                    if (all >= 40 && good < all / 2) left += g.Key + " " + good + " of " + all + "; ";
                }
            }
            finally { DialogueTable.InRover = DialogueTable.OpenSeats = false; }
        }
        check(wrongLines.Count == 0, "words: no ship or cabin in the small talk of a rover", string.Join(" / ", wrongLines.Take(5).ToArray()));
        check(left == "", "words: more than half of the small talk stays", left);

        // ---- the save and the debrief ----
        var book = new FlightLogBook();
        for (int n = 0; n < 60; n++) book.Keep(new RoverRecord { id = "r" + n });
        book.Keep(book.FindRover("r30"));
        check(book.rovers.Count == RoverRecord.MaxRecords && book.FindRover("r0") == null && book.rovers.Last().id == "r30", "save: only the last rovers are kept", "" + book.rovers.Count);
        Func<string, double, double, string, Trip> trip = (name, end, km, where) =>
        {
            var t = new Trip { key = name, name = name, ship = "Rover", group = "g" + end, how = TripEnd.Recovered, start = end - 3000, end = end };
            t.Note(end - 100, "land", "Mun", true);
            if (km > 0) { t.Note(end - 50, "drive", where, true); t.Plus("driven", km * 1000); }
            return t;
        };
        Func<Trip, FlightHistory, string> topics = (t, h) => { var j = new DebriefJob { Probe = t.probe }; j.Trips.Add(t); return string.Join(" / ", Debrief.Explain(j, new DebriefWorld { Home = "Kerbin", Day = 21600 }, h, new Random(1)).ToArray()); };
        var fresh = new FlightHistory { Started = true, Sure = true };
        var old = fresh.Clone(); old.SeedBest(FlightHistory.Crew, "time", 1e6);
        string s1 = topics(trip("Bob", 9000, 2, "Mun"), fresh), s2 = topics(trip("Bob", 9000, 2, "Mun"), old), s3 = topics(trip("Bob", 9000, 12, "Mun"), old), s4 = topics(trip("Bob", 9000, 0, ""), fresh);
        check(s1.Contains("drive_first") && !s2.Contains("drive_first") && s2.Contains("drive Mun") && s3.Contains("drive_long") && !s4.Contains("drive"), "debrief: a first drive, and in an older save nobody claims that", s1 + " | " + s2 + " | " + s3);
        for (int n = 0; n < 3; n++) fresh.Add(new List<Trip> { trip("Bob", 1000 + n, 3 + n, "Mun") });
        s1 = topics(trip("Bob", 9000, 20, "Mun"), fresh); s2 = topics(trip("Bob", 9000, 4, "Mun"), fresh);
        check(s1.Contains("drive_record") && !s2.Contains("record") && s2.Contains("drive Mun"), "debrief: the longest drive needs others to compare with", s1 + " | " + s2);
        Trip hurt = trip("Bob", 9000, 2, "Mun"); hurt.Note(8000, "wheel", "", true); hurt.Note(8100, "wheel_fixed", "", true); hurt.Note(8200, "rolled", "", true);
        s1 = topics(hurt, fresh); hurt.probe = true; s2 = topics(hurt, fresh);
        check(s1.Contains("wheel_fixed or wheel") && s1.Contains("rolled") && s2.Contains("probe_wheel") && !s2.Contains("fixed") && s2.Contains("probe_rolled"), "debrief: a broken wheel and a rollover", s1 + " | " + s2);
    }
}
