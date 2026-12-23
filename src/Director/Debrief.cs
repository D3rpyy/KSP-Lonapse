// The talk at the Space Center after a flight: which flight is next, what of it is worth talking about, and the lines.
// Everything comes out of the flight log, so nobody asks about a landing that a revert took back.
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
        /// <summary>The names of the home world and its star, as the flight log writes them.</summary>
        public string Home, Star;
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
        public const double ShortFlight = 300, LongDays = 20;   // s, days
        public const double HardG = 6, NonsenseG = 50;          // a glitch or a teleport gives numbers nobody survives

        public const string Prefix = "center.";
        /// <summary>The triggers of Phrases/SpaceCenter, after the prefix.</summary>
        public static readonly string[] Topics = {
            "open", "land_body", "orbit_body", "flyby", "orbit_home", "space", "land_home", "splash", "quiet", "short", "long", "g", "faint", "panic",
            "part_lost", "dock", "eva_space", "eva_ground", "flag", "experiment", "close", "open_sad", "mate_lost", "close_sad", "lost",
            "probe_open", "probe_land", "probe_orbit", "probe_flyby", "probe_space", "probe_splash", "probe_quiet", "probe_short", "probe_long", "probe_g",
            "probe_part_lost", "probe_dock", "probe_experiment", "probe_close", "probe_lost",
            "contract_done", "contract_funds", "contract_failed", "contract_cost" };

        public static bool Known(string trigger)
        {
            return trigger != null && trigger.StartsWith(Prefix, StringComparison.Ordinal) && Array.IndexOf(Topics, trigger.Substring(Prefix.Length)) >= 0;
        }

        // ---------------- which flight ----------------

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

        sealed class Topic
        {
            public string Id, Body, Other, Target;
            public Trip Who;
            public double Weight;
        }

        /// <summary>What happened on this flight, the most remarkable first and the rest in any order.</summary>
        static List<Topic> Remarkable(DebriefJob job, DebriefWorld world, Random rng)
        {
            var l = new List<Topic>();
            string home = world.Home;
            string p = job.Probe ? "probe_" : "";
            bool far = false, orbit = false, space = false;
            foreach (Trip t in job.Trips)
            {
                Action<string, double, string, string> add = (id, weight, body, target) =>
                {
                    Topic had = l.Find(x => x.Id == id);
                    if (had != null && rng.Next(2) == 0) return;    // somebody else of the crew can tell it too
                    if (had != null) l.Remove(had);
                    l.Add(new Topic { Id = id, Weight = weight, Body = body, Target = target, Who = t });
                };
                foreach (TripMoment m in t.moments)
                {
                    bool away = m.detail.Length > 0 && m.detail != home;
                    switch (m.kind)
                    {
                        case "mate_lost": if (!job.Probe) l.Add(new Topic { Id = "mate_lost", Weight = 1000, Other = m.detail, Who = t }); break;
                        case "land": case "splash":
                            if (away) { add(p + (job.Probe ? "land" : "land_body"), 90, m.detail, null); far = true; }
                            else if (m.kind == "splash") add(p + "splash", 30, null, null);
                            else if (!job.Probe) add("land_home", 25, null, null);
                            break;
                        case "orbit": if (away) { add(p + (job.Probe ? "orbit" : "orbit_body"), 60, m.detail, null); far = true; } else orbit = true; break;
                        case "arrive":
                            if (!away) break;
                            far = true;
                            if (m.detail != world.Star) add(p + "flyby", 52, m.detail, null);
                            break;
                        case "space": space = true; break;
                        case "faint": if (!job.Probe) add("faint", 75, null, null); break;
                        case "panic": if (!job.Probe) add("panic", 60, null, null); break;
                        case "part_lost": add(p + "part_lost", 65, null, null); break;
                        case "dock": add(p + "dock", 55, null, m.detail); break;
                        case "flag": add("flag", 50, m.detail, null); break;
                        case "experiment": add(p + "experiment", 40, null, null); break;
                        case "eva":
                            if (job.Probe) break;
                            if (m.detail.StartsWith("space ", StringComparison.Ordinal)) add("eva_space", 58, m.detail.Substring(6), null);
                            else if (m.detail.StartsWith("ground ", StringComparison.Ordinal) && m.detail.Substring(7) != home)
                                add("eva_ground", 58, m.detail.Substring(7), null);
                            break;
                    }
                }
                double g = t.Num("max_g"), lasted = t.end - t.start;
                if (g >= HardG && g <= NonsenseG) add(p + "g", 50, null, null);
                if (!t.joined && world.Day > 0 && lasted >= LongDays * world.Day) add(p + "long", 55, null, null);
                if (!t.joined && !space && !far && lasted >= 0 && lasted <= ShortFlight) add(p + "short", 45, null, null);
            }
            // a landing or an orbit says more than the passing by before it
            if (l.Exists(x => x.Id == "land_body" || x.Id == "orbit_body" || x.Id == "probe_land" || x.Id == "probe_orbit")) l.RemoveAll(x => x.Id == p + "flyby");
            if (!far && orbit) l.Add(new Topic { Id = job.Probe ? "probe_space" : "orbit_home", Weight = 45, Body = home, Who = job.Trips[rng.Next(job.Trips.Count)] });
            else if (!far && space) l.Add(new Topic { Id = p + "space", Weight = 45, Who = job.Trips[rng.Next(job.Trips.Count)] });
            // the landing at home is always there, so it does not count as something to talk about
            if (!l.Exists(x => x.Id != "land_home" && x.Id != p + "short"))
                l.Add(new Topic { Id = p + "quiet", Weight = 40, Who = job.Trips[rng.Next(job.Trips.Count)] });
            foreach (Topic t in l) if (t.Weight < 1000) t.Weight *= 0.75 + 0.5 * rng.NextDouble();
            l.Sort((a, b) => b.Weight.CompareTo(a.Weight));
            // the biggest thing goes first. After that anything can come up, or a big mission always gives the same talk
            for (int i = l.Count - 1; i > 1; i--)
            {
                int j = 1 + rng.Next(i);
                Topic swap = l[i]; l[i] = l[j]; l[j] = swap;
            }
            return l;
        }

        /// <summary>The lines of the talk, empty when the table has none that fit.</summary>
        public static List<CenterLine> Write(DialogueTable table, DebriefJob job, DebriefWorld world, SceneMemory mem, Random rng)
        {
            var lines = new List<CenterLine>();
            if (table == null || job == null || job.Trips.Count == 0) return lines;
            Trip first = job.Trips[rng.Next(job.Trips.Count)];
            if (job.Lost)
            {
                Say(table, job.Probe ? "probe_lost" : "lost", new Topic { Who = first }, job, world, mem, rng, MaxLines, lines);
                return lines;
            }
            List<Topic> topics = Remarkable(job, world, rng);
            Topic sad = topics.Find(t => t.Id == "mate_lost");
            if (sad != null)
            {
                // no jokes about anything else on a day like this
                Say(table, "open_sad", new Topic { Who = sad.Who }, job, world, mem, rng, MaxLines, lines);
                Say(table, sad.Id, sad, job, world, mem, rng, MaxLines - lines.Count, lines);
                Say(table, "close_sad", new Topic { Who = sad.Who }, job, world, mem, rng, MaxLines - lines.Count, lines);
                return lines;
            }
            const int closing = 2;     // lines kept free for the end of the talk
            Say(table, job.Probe ? "probe_open" : "open", new Topic { Who = first }, job, world, mem, rng, MaxLines - closing, lines);
            int told = 0;
            foreach (Topic t in topics)
            {
                if (told == MaxTopics) break;
                if (Say(table, t.Id, t, job, world, mem, rng, MaxLines - closing - lines.Count, lines)) told++;
            }
            Say(table, job.Probe ? "probe_close" : "close", new Topic { Who = first }, job, world, mem, rng, MaxLines - lines.Count, lines);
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
            Pick(table, topic, nums, new Dictionary<string, string[]>(), null, null, false, mem, rng, 1, lines);
            return lines.Count > 0 ? lines[0] : null;
        }

        static bool Say(DialogueTable table, string id, Topic t, DebriefJob job, DebriefWorld world, SceneMemory mem, Random rng, int room,
                        List<CenterLine> into)
        {
            var nums = new Dictionary<string, double> { { "crew", job.Trips.Count } };
            var names = new Dictionary<string, string[]>();
            Trip who = t.Who;
            nums["trip_g"] = who.Num("max_g");
            nums["trip_min"] = (who.end - who.start) / 60;
            if (world.Day > 0) nums["trip_days"] = Math.Floor((who.end - who.start) / world.Day);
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
            return Pick(table, id, nums, names, job.Probe ? null : who.key, other != null ? other.key : null,
                        !job.Probe && !job.Lost && job.Trips.Count == 1, mem, rng, room, into);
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
                         bool alone, SceneMemory mem, Random rng, int room, List<CenterLine> into)
        {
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
