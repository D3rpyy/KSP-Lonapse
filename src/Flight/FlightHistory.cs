// What all the flights of this save did together: how often a crew or a probe was somewhere, and their best numbers. A
// debrief compares a flight with it, so a first landing is something else than the tenth.
// It is a part of the flight log and only lives in the save, for the same reason.
// Pure code: no Unity or KSP references, so the offline tests can compile it.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Lonapse
{
    public sealed class FlightHistory
    {
        public const string Crew = "crew", Probe = "probe", Kerbal = "k:";
        /// <summary>More g than this is a glitch or a teleport, nobody survives it.</summary>
        public const double NonsenseG = 50;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        readonly SortedDictionary<string, double> values = new SortedDictionary<string, double>(StringComparer.Ordinal);

        /// <summary>The head start from KSP's own progress was done, or there was nothing to read.</summary>
        public bool Started;
        /// <summary>It also knows the flights from before this log. Without that nobody may say that something is a first.</summary>
        public bool Sure;

        static string Key(string who, string what, string body) { return Trip.Clean(who) + "|" + what + "|" + Trip.Clean(body); }

        double Get(string key) { double v; return values.TryGetValue(key, out v) ? v : 0; }

        /// <summary>It was never written down, but something else says that it must have happened or may have. KSP misses things
        /// too, like the flyby of a world where a ship landed. Then nobody says that it is a first, and also not that it is
        /// old news.</summary>
        public bool Hinted(string who, string what, string body, string home)
        {
            string start = Trip.Clean(who) + "|";
            body = Trip.Clean(body); home = Trip.Clean(home);
            foreach (KeyValuePair<string, double> v in values)
            {
                if (v.Value < 1 || !v.Key.StartsWith(start, StringComparison.Ordinal)) continue;
                string[] k = v.Key.Split('|');
                bool stood = k[1] == "land" || k[1] == "flag" || k[1] == "eva_ground", been = stood || k[1] == "orbit" || k[1] == "arrive";
                bool away = been && k[2].Length > 0 && k[2] != home, up = away || k[1] == "orbit" || k[1] == "eva_space" || k[1] == "dock";
                if (what == "space" ? up
                    : what == "orbit" && body == home ? away || k[1] == "eva_space" || k[1] == "dock"
                    : k[2] == body && (what == "arrive" ? been : (what == "land" || what == "orbit") && stood)) return true;
            }
            return false;
        }

        /// <summary>On how many flights this happened.</summary>
        public double Count(string who, string what, string body) { return Get(Key(who, what, body)); }
        public double Flights(string who) { return Count(who, "flight", ""); }
        public double Best(string who, string id) { return Math.Max(Get(Key(who, "best_" + id, "")), Get(Key(who, "old_" + id, ""))); }
        /// <summary>How many flights are behind the best and the mean.</summary>
        public double Known(string who, string id) { return Get(Key(who, "n_" + id, "")); }
        public double Mean(string who, string id) { double n = Known(who, id); return n > 0 ? Get(Key(who, "sum_" + id, "")) / n : 0; }

        /// <summary>It happened before this log, nobody knows how often.</summary>
        public void Seed(string who, string what, string body)
        {
            string k = Key(who, what, body);
            if (Get(k) < 1) values[k] = 1;
        }

        /// <summary>What flights from before this log may have done at most. A record has to be more than that.</summary>
        public void SeedBest(string who, string id, double v)
        {
            if (!(v > 0) || double.IsInfinity(v)) return;
            string k = Key(who, "old_" + id, "");
            values[k] = Math.Max(Get(k), v);
        }

        /// <summary>Somebody flew in this save before the log started.</summary>
        public bool Older(string who) { return Get(Key(who, "old_time", "")) > 0; }

        void Plus(string who, string what, string body) { string k = Key(who, what, body); values[k] = Get(k) + 1; }

        void Measure(string who, string id, double v)
        {
            if (!(v > 0) || double.IsInfinity(v)) return;
            string k = Key(who, "best_" + id, "");
            values[k] = Math.Max(Get(k), v);
            Plus(who, "n_" + id, "");
            k = Key(who, "sum_" + id, "");
            values[k] = Get(k) + v;
        }

        public FlightHistory Clone()
        {
            var h = new FlightHistory { Started = Started, Sure = Sure };
            foreach (KeyValuePair<string, double> v in values) h.values[v.Key] = v.Value;
            return h;
        }

        // ---------------- flights ----------------

        /// <summary>What a trip did, every thing once, as what and body.</summary>
        public static HashSet<string> Deeds(Trip t)
        {
            var l = new HashSet<string>();
            foreach (TripMoment m in t.moments)
                switch (m.kind)
                {
                    case "land": case "splash": l.Add("land|" + m.detail); break;
                    case "orbit": case "arrive": case "flag": case "drive": l.Add(m.kind + "|" + m.detail); break;
                    case "space": case "dock": case "part_lost": case "faint": case "panic": case "wheel": case "rolled": l.Add(m.kind + "|"); break;
                    case "eva":
                        if (m.detail.StartsWith("space ", StringComparison.Ordinal)) l.Add("eva_space|");
                        else if (m.detail.StartsWith("ground ", StringComparison.Ordinal)) l.Add("eva_ground|" + m.detail.Substring(7));
                        break;
                }
            return l;
        }

        /// <summary>Two trips of one flight: they came home together, or were lost with the same ship.</summary>
        public static bool SameFlight(Trip a, Trip b)
        {
            if (a.how != b.how) return false;
            if (a.how == TripEnd.Recovered) return a.group.Length > 0 && a.group == b.group;
            return a.probe == b.probe && a.ship == b.ship && Math.Abs(a.end - b.end) < 600;
        }

        /// <summary>One flight, with everybody who was on it. The crew counts as one, and every kerbal keeps a count too.</summary>
        public void Add(List<Trip> flight)
        {
            foreach (bool probe in new[] { false, true })
            {
                List<Trip> trips = flight.FindAll(t => t.probe == probe);
                if (trips.Count == 0) continue;
                string who = probe ? Probe : Crew;
                var all = new HashSet<string>();
                double g = 0, far = 0, time = 0, driven = 0;
                foreach (Trip t in trips)
                {
                    HashSet<string> own = Deeds(t);
                    all.UnionWith(own);
                    if (!probe) foreach (string d in own) { string[] p = d.Split('|'); Plus(Kerbal + t.key, p[0], p[1]); }
                    // the last numbers of a crash say nothing about flying
                    if (t.how != TripEnd.Recovered) continue;
                    if (t.Num("max_g") <= NonsenseG) g = Math.Max(g, t.Num("max_g"));
                    far = Math.Max(far, t.Num("far"));
                    driven = Math.Max(driven, t.Num("driven"));
                    if (!t.joined) time = Math.Max(time, t.end - t.start);
                }
                Plus(who, "flight", "");
                foreach (string d in all) { string[] p = d.Split('|'); Plus(who, p[0], p[1]); }
                Measure(who, "g", g);
                Measure(who, "far", far);
                Measure(who, "time", time);
                Measure(who, "driven", driven);
            }
        }

        // ---------------- save ----------------

        public List<string> ToValues()
        {
            var l = new List<string>();
            foreach (KeyValuePair<string, double> v in values) l.Add(v.Key + "|" + v.Value.ToString("R", Inv));
            return l;
        }

        /// <summary>A value that makes no sense is skipped.</summary>
        public void Read(IEnumerable<string> saved)
        {
            foreach (string s in saved)
            {
                string[] p = (s ?? "").Split('|');
                double d;
                if (p.Length == 4 && p[0].Length > 0 && p[1].Length > 0 && double.TryParse(p[3], NumberStyles.Float, Inv, out d) && d > 0 && !double.IsInfinity(d))
                    values[p[0] + "|" + p[1] + "|" + p[2]] = d;
            }
        }

        public void Clear() { values.Clear(); Started = Sure = false; }

        public int Size { get { return values.Count; } }
    }
}
