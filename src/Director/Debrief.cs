// The talk at the Space Center after a flight: which flight is next, what of it is worth talking about, and the lines.
// Everything comes out of the flight log, so nobody asks about a landing that a revert took back.
// A talk is one story: the biggest thing, another side of the same flight, and an end that comes back to it.
// Pure code: no Unity or KSP references, so the offline tests can compile it.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lonapse
{
    /// <summary>One line at the Space Center, filled in and ready to be said.</summary>
    public sealed class CenterLine
    {
        public string Id, Band, Mood = "";
        /// <summary>mc, crew or probe.</summary>
        public string Role;
        /// <summary>The roster name of the kerbal who says it, null for Mission Control and a probe.</summary>
        public string Kerbal;
        public string Spanish, English;
    }

    /// <summary>The flights one talk is about: everybody who came home together, or everybody lost with one ship.</summary>
    public sealed class DebriefJob
    {
        public readonly List<Trip> Trips = new List<Trip>();
        /// <summary>Trips that are told with this talk without a talk of their own, like the kerbal their crew mates miss.</summary>
        public readonly List<Trip> Silent = new List<Trip>();
        public bool Lost, Probe;

        public void MarkTold()
        {
            foreach (Trip t in Trips) t.told = true;
            foreach (Trip t in Silent) t.told = true;
        }
    }

    /// <summary>What the talk has to know about the worlds.</summary>
    public sealed class DebriefWorld
    {
        /// <summary>The name of the home world, as the flight log writes it.</summary>
        public string Home;
        /// <summary>A modded game can have more than one. Coming near a star is no visit.</summary>
        public readonly HashSet<string> Stars = new HashSet<string>();
        public double Day = 21600;      // s
    }

    public static class Debrief
    {
        /// <summary>Talk after a flight stays short, however much happened on it.</summary>
        public const int MaxTopics = 2, MaxLines = 10;
        /// <summary>Flights that wait for a talk at the same time. The older ones are skipped.</summary>
        public const int MaxWaiting = 2;
        /// <summary>s of game time. A flight that ended longer ago is no news any more.</summary>
        public const double MaxAge = 21600;
        public const double ShortFlight = 300;                  // s
        /// <summary>From so many flights on, a flight is compared with the others and not with a fixed limit.</summary>
        public const int Enough = 3, EnoughOld = 10;
        public const double LongDays = 20, HardG = 6;           // only while there are fewer flights
        public const double RecordDays = 1, RecordG = 3;        // less than this is no record worth a word

        public const string Prefix = "center.";
        /// <summary>The triggers of Phrases/SpaceCenter, after the prefix.</summary>
        public static readonly string[] Topics = {
            "open", "land_body", "orbit_body", "flyby", "orbit_home", "space", "land_home", "splash", "quiet", "late", "short", "long", "g", "faint", "panic",
            "part_lost", "dock", "eva_space", "eva_ground", "flag", "experiment", "close", "open_sad", "mate_lost", "close_sad", "lost",
            "probe_open", "probe_land", "probe_orbit", "probe_flyby", "probe_space", "probe_splash", "probe_quiet", "probe_late", "probe_short", "probe_long", "probe_g",
            "probe_part_lost", "probe_dock", "probe_experiment", "probe_close", "probe_lost",
            "contract_done", "contract_funds", "contract_failed", "contract_cost",
            "open_first", "open_rough", "land_first", "land_crew", "land_self", "land_again", "orbit_first", "orbit_crew", "orbit_self", "orbit_again",
            "flyby_first", "flyby_crew", "flyby_self", "flyby_again", "space_first", "space_self", "orbit_home_first", "orbit_home_self",
            "far_record", "long_record", "g_record", "lost_crash", "lost_heat", "lost_g", "lost_pressure", "lost_launch_part", "lost_many",
            "other_ship", "goal_done", "goal_part", "goal_failed", "aim_missed", "turn", "close_first", "close_record", "close_rough", "close_part",
            "lost_launch", "lost_at",
            "probe_open_first", "probe_open_rough", "probe_land_first", "probe_land_again", "probe_orbit_first", "probe_orbit_again",
            "probe_flyby_first", "probe_flyby_again", "probe_space_first", "probe_far_record", "probe_long_record", "probe_g_record",
            "probe_lost_crash", "probe_lost_heat", "probe_lost_g", "probe_goal_done", "probe_goal_part", "probe_goal_failed", "probe_aim_missed",
            "drive", "drive_first", "drive_long", "drive_record", "wheel", "wheel_fixed", "rolled",
            "probe_drive", "probe_drive_first", "probe_drive_long", "probe_drive_record", "probe_wheel", "probe_rolled",
            "probe_turn", "probe_close_first", "probe_close_record", "probe_close_rough", "probe_close_part", "probe_lost_launch", "probe_lost_at" };

        public static bool Known(string trigger)
        {
            return trigger != null && trigger.StartsWith(Prefix, StringComparison.Ordinal) && Array.IndexOf(Topics, trigger.Substring(Prefix.Length)) >= 0;
        }

        // ---------------- which flight ----------------

        // the flight and the moment it ended. Somebody who loads an older save and lands again gets a new talk
        static string HeardKey(Trip t) { return SceneMemory.SlotPrefix + "debrief:" + t.key + ":" + t.group + ":" + t.end.ToString("R", System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>KSP saves right at the recovery, before the talk. A player who quits after the talk has a save that does
        /// not know about it, so what was heard is also kept outside the save.</summary>
        public static void Remember(DebriefJob job, SceneMemory heard)
        {
            foreach (Trip t in job.Trips) heard.Stamp(HeardKey(t));
            foreach (Trip t in job.Silent) heard.Stamp(HeardKey(t));
        }

        /// <summary>Marks the flights in this save that the player already heard about.</summary>
        public static void Recall(FlightLogBook book, SceneMemory heard)
        {
            foreach (Trip t in book.done) if (!t.told && heard.LastSeq(HeardKey(t)) >= 0) t.told = true;
        }

        /// <summary>The next flight to talk about, null when there is none. Flights that are too old, or too many, are
        /// marked as told without a word.</summary>
        public static DebriefJob Next(FlightLogBook book, double now)
        {
            var jobs = new List<DebriefJob>();
            foreach (Trip t in book.done)
            {
                if (t.told) continue;
                if (now - t.end > MaxAge || t.end - now > MaxAge) { t.told = true; continue; }
                bool lost = t.how == TripEnd.Lost;
                DebriefJob job = jobs.Find(j => j.Lost == lost && (lost ? !t.probe && !j.Probe && j.Trips[0].ship == t.ship
                                                                        : t.group.Length > 0 && j.Trips[0].group == t.group));
                if (job == null) jobs.Add(job = new DebriefJob { Lost = lost });
                job.Trips.Add(t);
                job.Probe = !job.Trips.Exists(x => !x.probe);
            }
            foreach (DebriefJob job in jobs)
            {
                // a ship that flew without a crew before they boarded has a log of its own
                if (!job.Probe) foreach (Trip t in job.Trips.FindAll(x => x.probe)) { job.Trips.Remove(t); job.Silent.Add(t); }
            }
            // whoever came home talks about the crew mate who did not
            foreach (DebriefJob home in jobs.FindAll(j => !j.Lost && !j.Probe))
                foreach (DebriefJob lost in jobs.FindAll(j => j.Lost && !j.Probe))
                    foreach (Trip t in lost.Trips.FindAll(x => home.Trips.Exists(h => h.Has("mate_lost", x.name))))
                    { lost.Trips.Remove(t); home.Silent.Add(t); }
            // and as long as the crew mates still fly, that talk can wait for them
            foreach (DebriefJob lost in jobs)
                if (lost.Lost && !lost.Probe) lost.Trips.RemoveAll(x => book.open.Exists(o => o.Has("mate_lost", x.name)));
            jobs.RemoveAll(j => j.Trips.Count == 0);
            while (jobs.Count > MaxWaiting) { jobs[0].MarkTold(); jobs.RemoveAt(0); }
            return jobs.Count > 0 ? jobs[0] : null;
        }

        // ---------------- what of it ----------------

        enum Sort { Deed, Size, Plan, Cost, Daily }
        /// <summary>How new it is. Unknown when nobody can tell what happened before this log.</summary>
        enum News { Unknown, Again, Self, Crew, Ever }

        sealed class Topic
        {
            /// <summary>The triggers that fit, the best one first.</summary>
            public string[] Ids = new string[0];
            public string Body, Other, Target;
            public Trip Who;
            public Sort Kind;
            public News New;
            public double Ratio = 1, Score;
        }

        /// <summary>What happened on one flight, and what it is worth. A thing counts for how new it is, how big it is next to the
        /// other flights of this save, what it cost, and if it was the plan. No world has a place in here: the limits
        /// come from the player's own flights, so a modded system works the same way.</summary>
        sealed class Judge
        {
            readonly DebriefJob job;
            readonly DebriefWorld world;
            readonly FlightHistory past;
            readonly Random rng;
            readonly string who, p;
            public readonly List<Topic> All = new List<Topic>();

            public Judge(DebriefJob job, DebriefWorld world, FlightHistory past, Random rng)
            {
                this.job = job; this.world = world; this.past = past ?? new FlightHistory(); this.rng = rng;
                who = job.Probe ? FlightHistory.Probe : FlightHistory.Crew;
                p = job.Probe ? "probe_" : "";
                Deeds();
                Costs();
                Sizes();
                Rover();
                Plan();
                // the log missed a part of it, so nobody can say that it was a quiet flight
                if (!All.Exists(t => t.Kind != Sort.Daily || t.Score == Unmet)) Add(Sort.Daily, 20, null, job.Trips, job.Trips.Exists(t => t.joined) ? "late" : "quiet");
                // two flights that look the same do not get the same talk
                foreach (Topic t in All) t.Score *= 0.85 + 0.3 * rng.NextDouble();
                All.Sort((a, b) => b.Score.CompareTo(a.Score));
            }

            Topic Add(Sort kind, double score, string body, List<Trip> tellers, params string[] ids)
            {
                var t = new Topic { Kind = kind, Score = score, Body = body, Who = tellers[rng.Next(tellers.Count)], Ids = Array.ConvertAll(ids, x => p + x) };
                All.Add(t);
                return t;
            }

            List<Trip> With(string deed) { return job.Trips.FindAll(t => FlightHistory.Deeds(t).Contains(deed)); }

            /// <summary>A place or a deed, with the lines for how new it is.</summary>
            void Deed(string what, string body, double worth, string name, string plain)
            {
                List<Trip> did = With(what + "|" + (body ?? ""));
                if (did.Count == 0) return;
                News news = News.Unknown;
                double factor = 1;
                if (past.Sure)
                {
                    double crew = past.Count(FlightHistory.Crew, what, body), probes = past.Count(FlightHistory.Probe, what, body);
                    bool crewWas = crew >= 1 || past.Hinted(FlightHistory.Crew, what, body, world.Home), probeWas = probes >= 1 || past.Hinted(FlightHistory.Probe, what, body, world.Home);
                    List<Trip> fresh = job.Probe ? new List<Trip>() : did.FindAll(t => past.Count(FlightHistory.Kerbal + t.key, what, body) < 1
                                                                                   && !past.Hinted(FlightHistory.Kerbal + t.key, what, body, world.Home));
                    if (!crewWas && !probeWas) { news = News.Ever; factor = 3; }
                    else if (!job.Probe && !crewWas) { news = News.Crew; factor = 2.4; }
                    else if (fresh.Count > 0) { news = News.Self; factor = 1.6; did = fresh; }
                    else if (job.Probe && !probeWas) factor = 1.4;     // a crew was there, and no probe yet
                    else if ((job.Probe ? probes : crew) < 1) factor = 0.8;     // they must have been there, but it is not written down
                    else { news = News.Again; factor = Math.Max(0.45, 1 / (1 + 0.35 * (job.Probe ? probes : crew))); }
                }
                // over the home world a first kerbal is a first, a probe up there before does not change that
                bool home = what == "space" || body == world.Home;
                string own = news == News.Ever ? name + "_first" : news == News.Crew ? name + (home ? "_first" : "_crew") : news == News.Self ? name + "_self" : news == News.Again ? name + "_again" : plain;
                // an old place has both kinds of lines
                bool swap = news == News.Again && rng.Next(3) == 0;
                Topic t0 = Add(Sort.Deed, worth * factor, body, did, swap ? plain : own, swap ? own : plain);
                t0.New = news;
            }

            void Deeds()
            {
                string home = world.Home ?? "";
                var deeds = new HashSet<string>();
                foreach (Trip t in job.Trips) deeds.UnionWith(FlightHistory.Deeds(t));
                var landed = new HashSet<string>();
                bool far = false;
                foreach (string d in deeds)
                {
                    string[] c = d.Split('|');
                    if (c[1].Length == 0 || c[1] == home || world.Stars.Contains(c[1])) continue;
                    if (c[0] == "arrive" || c[0] == "orbit" || c[0] == "land") far = true;
                    if (c[0] == "land") landed.Add(c[1]);
                }
                foreach (string d in deeds)
                {
                    string[] c = d.Split('|');
                    string b = c[1];
                    bool star = world.Stars.Contains(b);
                    switch (c[0])
                    {
                        case "land": if (b != home) Deed("land", b, 40, "land", job.Probe ? "land" : "land_body"); break;
                        // a landing says more than the orbit before it, and an orbit more than passing by
                        case "orbit": if (b != home && !star && !landed.Contains(b)) Deed("orbit", b, 28, "orbit", job.Probe ? "orbit" : "orbit_body"); break;
                        case "arrive": if (b != home && !star && !landed.Contains(b) && !deeds.Contains("orbit|" + b)) Deed("arrive", b, 26, "flyby", "flyby"); break;
                        case "flag": if (!job.Probe) Add(Sort.Deed, b == home ? 12 : 24, b, With(d), "flag"); break;
                        case "eva_ground": if (!job.Probe && b != home) Add(Sort.Deed, past.Sure && past.Count(who, c[0], b) < 1 ? 36 : 22, b, With(d), "eva_ground"); break;
                        case "eva_space": if (!job.Probe) Add(Sort.Deed, past.Sure && past.Count(who, c[0], "") < 1 ? 40 : 24, null, With(d), "eva_space"); break;
                    }
                }
                if (!far && !job.Probe && deeds.Contains("orbit|" + home)) Deed("orbit", home, 22, "orbit_home", "orbit_home");
                else if (!far && deeds.Contains("space|")) Deed("space", "", 22, "space", "space");
                foreach (Trip t in job.Trips)
                    foreach (TripMoment m in t.moments)
                    {
                        if (m.kind == "dock" && !All.Exists(x => x.Target == m.detail)) Add(Sort.Deed, 26, null, new List<Trip> { t }, "dock").Target = m.detail;
                        if (m.kind == "experiment" && !All.Exists(x => x.Ids[0] == p + "experiment")) Add(Sort.Deed, 16, null, job.Trips.FindAll(x => x.Num("experiment") > 0), "experiment");
                        if (m.detail != home) continue;
                        // it says nothing about the flight, so it does not count as something to talk about
                        if (m.kind == "splash" && !All.Exists(x => x.Ids[0] == p + "splash")) Add(Sort.Daily, 12, null, job.Trips, "splash");
                        if (m.kind == "land" && !job.Probe && !All.Exists(x => x.Ids[0] == "land_home")) Add(Sort.Daily, 10, null, job.Trips, "land_home");
                    }
                Trip a = job.Trips[0];
                if (!far && !job.Trips.Exists(t => t.joined) && !deeds.Contains("space|") && a.end >= a.start && a.end - a.start <= ShortFlight) Add(Sort.Daily, 14, null, job.Trips, "short");
                Trip moved = job.Probe ? null : job.Trips.Find(ChangedShip);
                if (moved != null) Add(Sort.Plan, 32, null, new List<Trip> { moved }, "other_ship");
            }

            /// <summary>They boarded the ship they came home in. A name alone says nothing, the player can change it.</summary>
            static bool ChangedShip(Trip t)
            {
                if (t.joined || t.from.Length == 0 || t.from == t.ship) return false;
                int i = t.moments.FindLastIndex(m => m.kind == "board");
                return i >= 0 && t.moments[i].detail == t.ship;
            }

            /// <summary>What goes wrong on every flight is no news. 1.3 when it never did, 0.6 when it always does.</summary>
            double Rare(string what)
            {
                double n = past.Flights(who);
                return n < Enough ? 1 : 1.3 - 0.7 * Math.Min(1, past.Count(who, what, "") / n);
            }

            void Costs()
            {
                if (!job.Probe)
                {
                    if (With("faint|").Count > 0) Add(Sort.Cost, 36 * Rare("faint"), null, With("faint|"), "faint");
                    if (With("panic|").Count > 0) Add(Sort.Cost, 26 * Rare("panic"), null, With("panic|"), "panic");
                }
                List<Trip> broke = With("part_lost|");
                if (broke.Count == 0) return;
                double parts = 0;
                string why = "";
                bool launch = false;
                foreach (Trip t in broke)
                {
                    parts = Math.Max(parts, t.Num("part_lost"));
                    foreach (TripMoment m in t.moments)
                    {
                        if (m.kind != "part_lost") continue;
                        if (m.detail.Length > 0) why = m.detail;
                        if (m.phase == "up" && m.body == world.Home && m.ut - t.start < ShortFlight && !t.joined) launch = true;
                    }
                }
                var ids = new List<string>();
                if (why.Length > 0) ids.Add("lost_" + why);
                if (!job.Probe && launch) ids.Insert(rng.Next(ids.Count + 1), "lost_launch_part");
                if (!job.Probe && parts >= 8) ids.Insert(rng.Next(ids.Count + 1), "lost_many");
                ids.Insert(rng.Next(4) == 0 ? 0 : ids.Count, "part_lost");
                Add(Sort.Cost, (30 + 3 * Math.Min(6, parts)) * Rare("part_lost"), null, broke, ids.ToArray());
            }

            public const double LongDrive = 10000;      // m

            /// <summary>KSP does not keep who drove where, so only a save that never flew without this log knows a first. A record
            /// needs other drives to compare with.</summary>
            void Rover()
            {
                Trip most = null;
                foreach (Trip t in job.Trips) if (t.Num("driven") > (most != null ? most.Num("driven") : 0)) most = t;
                string where = null;
                foreach (Trip t in job.Trips) foreach (TripMoment m in t.moments) if (m.kind == "drive" && (where == null || where == world.Home)) where = m.detail;
                if (most == null || where == null) return;
                double v = most.Num("driven"), best = past.Best(who, "driven");
                bool older = past.Older(FlightHistory.Crew) || past.Older(FlightHistory.Probe), home = where == world.Home;
                bool first = !home && past.Sure && !older && past.Count(FlightHistory.Crew, "drive", where) + past.Count(FlightHistory.Probe, "drive", where) < 1;
                List<Trip> drove = With("drive|" + where);
                if (past.Known(who, "driven") >= (older ? EnoughOld : Enough) && best > 0 && v > best * 1.1)
                {
                    Topic t = Add(Sort.Size, 0, where, new List<Trip> { most }, "drive_record", "drive");
                    t.Ratio = v / best;
                    t.Score = 28 * Math.Min(2, t.Ratio);
                }
                else if (v >= LongDrive) Add(Sort.Deed, 32, where, new List<Trip> { most }, "drive_long", "drive");
                else if (first) Add(Sort.Deed, 34, where, drove, "drive_first", "drive");
                else Add(Sort.Deed, home ? 14 : 24, where, drove, "drive");

                List<Trip> broke = With("wheel|"), over = With("rolled|");
                if (over.Count > 0) Add(Sort.Cost, 28 * Rare("rolled"), null, over, "rolled");
                if (broke.Count > 0)
                {
                    bool mended = !job.Probe && broke.Exists(t => t.Num("wheel_fixed") > 0);
                    if (mended) Add(Sort.Cost, 26 * Rare("wheel"), null, broke, "wheel_fixed", "wheel"); else Add(Sort.Cost, 24 * Rare("wheel"), null, broke, "wheel");
                }
            }

            void Sizes()
            {
                foreach (string id in new[] { "g", "far", "time" })
                {
                    Trip most = null;
                    double v = 0;
                    foreach (Trip t in job.Trips)
                    {
                        double x = id == "g" ? t.Num("max_g") : id == "far" ? t.Num("far") : t.joined ? 0 : t.end - t.start;
                        if (id == "g" && x > FlightHistory.NonsenseG) continue;
                        if (x > v) { v = x; most = t; }
                    }
                    double day = world.Day > 0 ? world.Day : 21600;
                    if (most == null || id == "g" && v < RecordG || id == "time" && v < RecordDays * day) continue;
                    var tell = new List<Trip> { most };
                    double best = past.Best(who, id), mean = past.Mean(who, id);
                    string plain = id == "g" ? "g" : id == "time" ? "long" : null;
                    // how hard the flights before the log were is not known, so in an older save a record takes more flights
                    if (past.Known(who, id) < (id == "g" && past.Older(who) ? EnoughOld : Enough))
                    {
                        // too few flights to compare with
                        if (id == "g" && v >= HardG || id == "time" && v >= LongDays * day) Add(Sort.Size, 30, null, tell, plain);
                        continue;
                    }
                    if (best > 0 && v > best * 1.1)
                    {
                        string rec = id == "time" ? "long_record" : id + "_record";
                        Topic t = plain != null ? Add(Sort.Size, 0, null, tell, rec, plain) : Add(Sort.Size, 0, null, tell, rec);
                        t.Ratio = v / best;
                        t.Score = 30 * Math.Min(2, t.Ratio);
                    }
                    else if (plain != null && v >= 1.6 * mean) Add(Sort.Size, 22, null, tell, plain);
                }
            }

            /// <summary>What they did not do is dull next to what they did. So it is the last pick, also after the landing at home.</summary>
            const double Unmet = 5;

            void Plan()
            {
                TripGoal best = null;
                foreach (Trip t in job.Trips)
                    foreach (TripGoal g in t.goals)
                    {
                        if (g.state.Length == 0 && g.done < 1) continue;
                        if (best == null || Rank(g) > Rank(best)) best = g;
                    }
                if (best != null)
                    Add(best.state == "done" ? Sort.Plan : Sort.Daily, best.state == "done" ? 32 : Unmet, null, job.Trips.FindAll(t => t.goals.Exists(g => g.id == best.id)),
                        best.state == "failed" ? "goal_failed" : best.state == "done" ? "goal_done" : "goal_part");
                // a target nobody came near. That is a guess about the plan, so the lines only ask
                // and with a part of the flight missing, they may have been there
                if (job.Trips.Exists(t => t.joined)) return;
                foreach (Trip t in job.Trips)
                {
                    TripMoment m = t.moments.FindLast(x => x.kind == "aim");
                    if (m.kind == null || job.Trips.Exists(x => x.Has("arrive", m.detail))) continue;
                    Add(Sort.Daily, Unmet, m.detail, job.Trips, "aim_missed");
                    break;
                }
            }

            static int Rank(TripGoal g) { return g.state == "failed" ? 3 : g.state == "done" ? 2 : 1; }
        }

        /// <summary>Every topic of the flight with its score, for the log window.</summary>
        public static List<string> Explain(DebriefJob job, DebriefWorld world, FlightHistory past, Random rng)
        {
            return new Judge(job, world, past, rng).All.ConvertAll(t => t.Score.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "  " + string.Join(" or ", t.Ids)
                + (string.IsNullOrEmpty(t.Body) ? "" : " " + t.Body) + (string.IsNullOrEmpty(t.Target) ? "" : " " + t.Target)
                + (t.New > News.Unknown ? ", new: " + t.New.ToString().ToLowerInvariant() : "")
                + (t.Ratio > 1 ? ", " + t.Ratio.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " times the record" : ""));
        }

        // ---------------- the story ----------------

        /// <summary>The lines of the talk, empty when the table has none that fit. past is what was known before this flight.</summary>
        public static List<CenterLine> Write(DialogueTable table, DebriefJob job, DebriefWorld world, FlightHistory past, SceneMemory mem, Random rng)
        {
            var lines = new List<CenterLine>();
            if (table == null || job == null || job.Trips.Count == 0) return lines;
            var tell = new Teller { table = table, job = job, world = world, mem = mem, rng = rng, lines = lines };
            string p = job.Probe ? "probe_" : "";
            Trip first = job.Trips[rng.Next(job.Trips.Count)];
            var plain = new Topic { Who = first };
            if (job.Lost)
            {
                plain.Body = first.body;
                bool away = first.body.Length > 0 && first.body != world.Home && !world.Stars.Contains(first.body);
                bool launch = !first.joined && first.phase == "up" && first.body == world.Home && !first.Has("space", world.Home ?? "") && first.end - first.start < ShortFlight;
                if ((away || launch) && tell.Say(plain, MaxLines, p + (away ? "lost_at" : "lost_launch"))) return lines;
                tell.Say(plain, MaxLines, p + "lost");
                return lines;
            }
            foreach (Trip t in job.Trips)
            {
                TripMoment m = t.moments.Find(x => x.kind == "mate_lost");
                if (job.Probe || m.kind == null) continue;
                // no jokes about anything else on a day like this
                var sad = new Topic { Who = t, Other = m.detail };
                tell.Say(new Topic { Who = t }, MaxLines, "open_sad");
                tell.Say(sad, MaxLines - lines.Count, "mate_lost");
                tell.Say(new Topic { Who = t }, MaxLines - lines.Count, "close_sad");
                return lines;
            }
            List<Topic> topics = new Judge(job, world, past, rng).All;
            Topic main = topics[0];
            Topic cost = topics.Find(t => t.Kind == Sort.Cost);
            bool history = main.New >= News.Crew, rough = cost != null && cost.Score >= 36 && ReferenceEquals(main, cost);

            const int closing = 2;     // lines kept free for the end of the talk
            tell.Say(plain, MaxLines - closing, history ? p + "open_first" : rough ? p + "open_rough" : null, p + "open");

            // the main thing, and then another side of the same flight: what it cost, how it went with the plan, or what was good about it
            var order = new List<Topic>(topics);
            order.Remove(main);
            Topic other = Second(order, main, rng);
            if (other != null) { order.Remove(other); order.Insert(0, other); }
            order.Insert(0, main);
            var told = new List<Topic>();
            foreach (Topic t in order)
            {
                if (told.Count == MaxTopics) break;
                // a flight with something to tell needs no talk about the landing at home, unless it is all there is left
                int room = MaxLines - closing - lines.Count;
                if (told.Count == 1 && t.Kind == Sort.Cost && told[0].Kind != Sort.Cost && room >= 4) { tell.Say(plain, 1, p + "turn"); room = MaxLines - closing - lines.Count; }
                if (tell.Say(t, room, t.Ids)) told.Add(t);
            }

            // the end comes back to what the talk was about
            Topic record = told.Find(t => t.Kind == Sort.Size && t.Ratio > 1), hurt = told.Find(t => t.Kind == Sort.Cost);
            string end = history && told.Contains(main) && !string.IsNullOrEmpty(main.Body) && main.Body != world.Home ? "close_first" : record != null ? "close_record"
                       : hurt != null && !hurt.Ids[0].EndsWith("panic", StringComparison.Ordinal) ? "close_rough" : told.Exists(t => t.Ids[0] == p + "goal_part") ? "close_part" : null;
            var last = new Topic { Who = end == "close_first" ? main.Who : record != null ? record.Who : first, Body = end == "close_first" ? main.Body : null };
            if (end != null && rng.Next(5) == 0) end = null;
            tell.Say(last, MaxLines - lines.Count, end != null ? p + end : null, p + "close");
            return lines;
        }

        /// <summary>Mission Control on a contract that ended at the Space Center. Null when the table has no line.</summary>
        public static CenterLine Contract(DialogueTable table, bool completed, double funds, SceneMemory mem, Random rng)
        {
            var nums = new Dictionary<string, double>();
            if (funds >= 1) nums["funds"] = funds;
            string topic = completed ? (funds >= 1 && rng.NextDouble() < 0.6 ? "contract_funds" : "contract_done")
                                     : funds >= 1 && rng.NextDouble() < 0.5 ? "contract_cost" : "contract_failed";
            var lines = new List<CenterLine>();
            bool number;
            Pick(table, topic, nums, new Dictionary<string, string[]>(), null, null, false, mem, rng, 1, lines, out number);
            return lines.Count > 0 ? lines[0] : null;
        }

        /// <summary>The second topic. A high score has the best chance, and another side of the flight more than more of the same.
        /// With only the highest one a big mission always gives the same talk.</summary>
        static Topic Second(List<Topic> rest, Topic main, Random rng)
        {
            List<Topic> l = rest.FindAll(t => t.Kind != Sort.Daily);
            double all = 0;
            foreach (Topic t in l) all += Chance(t, main);
            double roll = rng.NextDouble() * all;
            foreach (Topic t in l) if ((roll -= Chance(t, main)) <= 0) return t;
            return null;
        }

        static double Chance(Topic t, Topic main) { return t.Score * t.Score * (t.Kind != main.Kind ? 2 : t.Body != null && t.Body == main.Body ? 1.3 : 1); }

        /// <summary>Puts the topics into lines.</summary>
        sealed class Teller
        {
            public DialogueTable table;
            public DebriefJob job;
            public DebriefWorld world;
            public SceneMemory mem;
            public Random rng;
            public List<CenterLine> lines;
            bool counted;       // one number in a talk is enough, more of them is a report

            /// <summary>The first of these triggers with a scene that fits. An empty one is skipped.</summary>
            public bool Say(Topic t, int room, params string[] ids)
            {
                var nums = new Dictionary<string, double> { { "crew", job.Trips.Count } };
                var names = new Dictionary<string, string[]>();
                Trip who = t.Who;
                nums["trip_ratio"] = Math.Floor(t.Ratio * 10) / 10;
                if (!counted)
                {
                    nums["trip_g"] = who.Num("max_g");
                    if (who.Num("driven") >= 1000) nums["trip_km"] = Math.Floor(who.Num("driven") / 1000);
                    if (!who.joined) nums["trip_min"] = (who.end - who.start) / 60;
                    if (!who.joined && world.Day > 0) nums["trip_days"] = Math.Floor((who.end - who.start) / world.Day);
                }
                Trip other = null;
                if (!job.Probe)
                {
                    List<Trip> rest = job.Trips.FindAll(x => !ReferenceEquals(x, who));
                    if (rest.Count > 0) other = rest[rng.Next(rest.Count)];
                    Put(names, "kerbal", First(who.name));
                    Put(names, "other", First(t.Other ?? (other != null ? other.name : null)));
                }
                string say = RuntimeLines.VesselSpeakable(who.ship);
                if (say != null) names["vessel"] = new[] { RuntimeSpeech.Respell(say), RuntimeLines.CleanName(who.ship) };
                string dock = RuntimeLines.VesselSpeakable(t.Target);
                if (dock != null) names["target"] = new[] { RuntimeSpeech.Respell(dock), RuntimeLines.CleanName(t.Target) };
                Body(names, "body", t.Body);
                Body(names, "home", world.Home);
                foreach (string id in ids)
                {
                    if (id == null) continue;
                    bool number;
                    if (!Pick(table, id, nums, names, job.Probe ? null : who.key, other != null ? other.key : null,
                              !job.Probe && !job.Lost && job.Trips.Count == 1, mem, rng, room, lines, out number)) continue;
                    counted |= number;
                    return true;
                }
                return false;
            }
        }

        static string First(string name) { return string.IsNullOrEmpty(name) ? null : RuntimeLines.CleanName(SubtitleSlots.FirstName(name)); }

        static void Put(Dictionary<string, string[]> names, string slot, string name)
        {
            if (!string.IsNullOrEmpty(name)) names[slot] = new[] { RuntimeSpeech.Respell(name), name };
        }

        static void Body(Dictionary<string, string[]> names, string slot, string body)
        {
            if (!string.IsNullOrEmpty(body)) names[slot] = new[] { RuntimeLines.BodySpoken(body), RuntimeLines.BodyEnglish(body) };
        }

        // "the Mun" keeps its article, also when the name opens the sentence
        static readonly Regex SentenceStart = new Regex(@"(^|[.!?] )the ");

        /// <summary>Adds one scene of the topic: one where every line can be said now, of at most room lines.</summary>
        static bool Pick(DialogueTable table, string topic, Dictionary<string, double> nums, Dictionary<string, string[]> names, string a, string b,
                         bool alone, SceneMemory mem, Random rng, int room, List<CenterLine> into, out bool number)
        {
            number = false;
            var scenes = new Dictionary<string, List<DialogueLine>>();
            var order = new List<string>();
            foreach (DialogueLine l in table.Lines)
            {
                if (l.Get("trigger") != Prefix + topic) continue;
                List<DialogueLine> scene;
                if (!scenes.TryGetValue(l.Get("scene"), out scene)) { scenes[l.Get("scene")] = scene = new List<DialogueLine>(); order.Add(l.Get("scene")); }
                scene.Add(l);
            }
            // the flight sets this for its own crew, so it goes back afterwards
            bool lone = DialogueTable.Lone;
            DialogueTable.Lone = alone;
            try
            {
                var fit = order.FindAll(id => scenes[id].Count <= room
                    && scenes[id].TrueForAll(l => (b != null || l.Get("role") != "partner") && l.Matching(nums, names).Count > 0));
                if (fit.Count == 0) return false;
                List<string> fresh = mem != null ? mem.Freshest(fit, x => x) : fit;
                string picked = fresh[rng.Next(fresh.Count)];
                if (mem != null) mem.Stamp(picked);
                List<DialogueLine> said = scenes[picked];
                said.Sort((x, y) => int.Parse(x.Get("seq")).CompareTo(int.Parse(y.Get("seq"))));
                foreach (DialogueLine l in said)
                {
                    List<int> ways = l.Matching(nums, names);
                    DialogueAlternative alt = l.Alternatives[ways[rng.Next(ways.Count)]];
                    number |= alt.English.Contains("{trip_");
                    string es, en;
                    RuntimeLines.FillText(alt.Spanish, alt.English, nums, names, out es, out en);
                    string role = l.Get("role");
                    into.Add(new CenterLine
                    {
                        Id = alt.Id, Role = role == "partner" ? "crew" : role, Kerbal = role == "crew" ? a : role == "partner" ? b : null,
                        Band = l.Get("band"), Mood = l.Get("beep"), Spanish = es, English = SentenceStart.Replace(en, "$1The ")
                    });
                }
                return true;
            }
            finally { DialogueTable.Lone = lone; }
        }
    }
}
