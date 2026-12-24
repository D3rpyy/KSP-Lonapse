// What a kerbal or a probe went through since the launch. The debrief at the Space Center reads it.
// There is one trip per kerbal and not per ship, because kerbals change ships, dock and get rescued. A probe has one per vessel.
//
// The log only lives in the save (FlightLogModule). Reverting, loading a quicksave or going back to the Space Center then
// needs no code of its own: KSP puts the old scenario data back, and the log with it. Never keep a copy in a static, in
// PluginData or in a DontDestroyOnLoad object.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Lonapse
{
    /// <summary>How a trip ended. Only Recovered and Lost are worth a debrief.</summary>
    public enum TripEnd
    {
        Open,
        Recovered,
        Lost,
        Cleared,    // KSP cleared the launch site for a new launch
        Home,       // the kerbal is available again and nobody saw a recovery
        Gone        // the probe no longer exists, it may have docked or been destroyed out of sight
    }

    public struct TripMoment
    {
        public double ut;
        public string kind, detail;
        public string body, phase;      // where it happened: on which world, and going up, down, in space or on the ground
        public int crew;                // kerbals aboard
    }

    /// <summary>A contract that this flight worked on. It is the only plan the log really knows.</summary>
    public sealed class TripGoal
    {
        public string id = "";
        public int done, total;
        public string state = "";       // done or failed, empty while it goes on
    }

    public sealed class Trip
    {
        public const int MaxMoments = 80;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public string key = "", name = "", ship = "";
        public bool probe;
        public bool joined;         // the log started in the middle of the flight, so the launch is missing
        public double start, end;
        public TripEnd how = TripEnd.Open;
        public string group = "";   // the same for everybody who came home in one recovery
        public bool told;           // the Space Center talked about it, or let it pass
        public string voice = "";   // of a probe, the name of its beeps
        public string from = "";    // the ship they left in
        public string body = "", phase = "";    // where they are now, or where it ended
        public int crew;            // kerbals aboard now
        public readonly List<TripGoal> goals = new List<TripGoal>();
        public readonly List<TripMoment> moments = new List<TripMoment>();
        public readonly SortedDictionary<string, double> nums = new SortedDictionary<string, double>(StringComparer.Ordinal);

        public double Num(string id) { double v; return nums.TryGetValue(id, out v) ? v : 0; }

        public bool Has(string kind, string detail)
        {
            for (int i = 0; i < moments.Count; i++) if (moments[i].kind == kind && moments[i].detail == detail) return true;
            return false;
        }

        /// <summary>Counts the kind and keeps the moment. The same moment is kept once, unless again is set.</summary>
        public void Note(double ut, string kind, string detail, bool again)
        {
            kind = Clean(kind);
            detail = Clean(detail);
            if (kind.Length == 0) return;
            nums[kind] = Num(kind) + 1;
            if (moments.Count >= MaxMoments || (!again && Has(kind, detail))) return;
            moments.Add(new TripMoment { ut = ut, kind = kind, detail = detail, body = body, phase = phase, crew = crew });
        }

        /// <summary>Something from before the log saw this flight, out of KSP's own log of the kerbal. When and where in the
        /// flight it was is not known.</summary>
        public void Before(string kind, string where)
        {
            string b = body, p = phase;
            where = kind == "flag" || kind == "land" || kind == "orbit" || kind == "arrive" ? where : "";
            if (Has(kind, Clean(where))) return;
            body = Clean(where); phase = "";
            Note(start, kind, where, false);
            body = b; phase = p;
        }

        /// <summary>KSP says why a part broke after the part is gone, so the reason is filled in later. An older loss without
        /// a reason keeps it that way.</summary>
        public void Explain(double ut, string kind, string reason)
        {
            int i = moments.FindLastIndex(m => m.kind == kind && m.detail.Length == 0 && ut - m.ut < 1);
            if (Has(kind, reason)) { if (i >= 0) moments.RemoveAt(i); return; }
            if (i < 0 && moments.Count >= MaxMoments) return;
            var n = new TripMoment { ut = ut, kind = kind, detail = reason, body = body, phase = phase, crew = crew };
            if (i >= 0) moments[i] = n; else moments.Add(n);
        }

        public void Goal(string id, int done, int total, string state)
        {
            // the player gave this one up, so a debrief does not ask about it
            if (state == "cancelled") { goals.RemoveAll(x => x.id == id); return; }
            TripGoal g = goals.Find(x => x.id == id);
            if (g == null) goals.Add(g = new TripGoal { id = id });
            g.done = done;
            g.total = total;
            g.state = state;
        }

        public void Max(string id, double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return;
            if (v > Num(id)) nums[id] = v;
        }

        public void Plus(string id, double v)
        {
            if (v > 0 && !double.IsInfinity(v)) nums[id] = Num(id) + v;
        }

        /// <summary>KSP reads braces as nodes and // as a comment, and a line break would start a new value.</summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(c == '{' ? '(' : c == '}' ? ')' : c == '|' ? '/' : c < ' ' ? ' ' : c);
            string r = sb.ToString();
            while (r.Contains("//")) r = r.Replace("//", "/");
            return r.Trim();
        }

        public List<KeyValuePair<string, string>> ToValues()
        {
            var l = new List<KeyValuePair<string, string>>();
            Action<string, string> add = (k, v) => l.Add(new KeyValuePair<string, string>(k, v));
            add("key", Clean(key));
            add("name", Clean(name));
            add("ship", Clean(ship));
            add("probe", probe ? "True" : "False");
            add("joined", joined ? "True" : "False");
            add("start", start.ToString("R", Inv));
            add("end", end.ToString("R", Inv));
            add("how", how.ToString());
            add("group", Clean(group));
            if (told) add("told", "True");
            if (voice.Length > 0) add("voice", Clean(voice));
            foreach (KeyValuePair<string, double> n in nums) add("num", n.Key + "|" + n.Value.ToString("R", Inv));
            if (from.Length > 0) add("from", Clean(from));
            if (body.Length > 0) add("body", Clean(body));
            if (phase.Length > 0) add("phase", phase);
            foreach (TripGoal g in goals) add("goal", Clean(g.id) + "|" + g.done.ToString(Inv) + "|" + g.total.ToString(Inv) + "|" + g.state);
            foreach (TripMoment m in moments)
                add("moment", m.ut.ToString("R", Inv) + "|" + m.kind + "|" + m.detail + "|" + Clean(m.body) + "|" + m.phase + "|" + m.crew.ToString(Inv));
            return l;
        }

        /// <summary>Null when there is no key. A value that makes no sense is skipped, the rest of the trip stays.</summary>
        public static Trip FromValues(IEnumerable<KeyValuePair<string, string>> values)
        {
            var t = new Trip();
            foreach (KeyValuePair<string, string> kv in values)
            {
                string v = kv.Value ?? "";
                double d;
                switch (kv.Key)
                {
                    case "key": t.key = v; break;
                    case "name": t.name = v; break;
                    case "ship": t.ship = v; break;
                    case "probe": t.probe = v == "True"; break;
                    case "joined": t.joined = v == "True"; break;
                    case "start": if (Read(v, out d)) t.start = d; break;
                    case "end": if (Read(v, out d)) t.end = d; break;
                    case "how": if (Enum.IsDefined(typeof(TripEnd), v)) t.how = (TripEnd)Enum.Parse(typeof(TripEnd), v); break;
                    case "group": t.group = v; break;
                    case "told": t.told = v == "True"; break;
                    case "voice": t.voice = v; break;
                    case "from": t.from = v; break;
                    case "body": t.body = v; break;
                    case "phase": t.phase = v; break;
                    case "goal":
                    {
                        string[] p = v.Split('|');
                        int a, b;
                        if (p.Length == 4 && p[0].Length > 0 && int.TryParse(p[1], out a) && int.TryParse(p[2], out b)) t.Goal(p[0], a, b, p[3]);
                        break;
                    }
                    case "num":
                    {
                        string[] p = v.Split('|');
                        if (p.Length == 2 && p[0].Length > 0 && Read(p[1], out d)) t.nums[p[0]] = d;
                        break;
                    }
                    case "moment":
                    {
                        string[] p = v.Split('|');
                        int n = 0;
                        bool place = p.Length >= 6;     // an older log has no place
                        if (place) int.TryParse(p[5], out n);
                        if (p.Length >= 3 && p[1].Length > 0 && Read(p[0], out d) && t.moments.Count < MaxMoments)
                            t.moments.Add(new TripMoment { ut = d, kind = p[1], detail = p[2], body = place ? p[3] : "", phase = place ? p[4] : "", crew = n });
                        break;
                    }
                }
            }
            return t.key.Length == 0 ? null : t;
        }

        static bool Read(string s, out double d)
        {
            return double.TryParse(s, NumberStyles.Float, Inv, out d) && !double.IsNaN(d) && !double.IsInfinity(d);
        }

        /// <summary>One line with the numbers, for the log window and KSP.log.</summary>
        public string Describe(double now)
        {
            var sb = new StringBuilder();
            sb.Append(name).Append(probe ? " (probe)" : "").Append(", ").Append(ship).Append(joined ? ", joined in flight" : "");
            sb.Append(", ").Append(Span((how == TripEnd.Open ? now : end) - start));
            if (how != TripEnd.Open) sb.Append(", ").Append(how.ToString().ToLowerInvariant());
            if (told) sb.Append(", talked about");
            foreach (TripGoal g in goals) sb.Append(", contract ").Append(g.done).Append(" of ").Append(g.total).Append(g.state.Length > 0 ? " " + g.state : "");
            foreach (KeyValuePair<string, double> n in nums)
                sb.Append(", ").Append(n.Key).Append(' ').Append(n.Value.ToString(n.Value < 100 ? "0.#" : "0", Inv));
            return sb.ToString();
        }

        /// <summary>Hours, minutes and seconds. No days, because a day is not equally long in every game.</summary>
        public static string Span(double s)
        {
            if (double.IsNaN(s) || s < 0) s = 0;
            long t = (long)s;
            return (t / 3600).ToString(Inv) + ":" + (t / 60 % 60).ToString("00", Inv) + ":" + (t % 60).ToString("00", Inv);
        }
    }

    /// <summary>The trips that are going on and the finished ones for a debrief.</summary>
    public sealed class FlightLogBook
    {
        public const int MaxDone = 12;
        public readonly List<Trip> open = new List<Trip>();
        public readonly List<Trip> done = new List<Trip>();
        /// <summary>What every rover drove, the one that drove last at the end.</summary>
        public readonly List<RoverRecord> rovers = new List<RoverRecord>();

        public RoverRecord FindRover(string id)
        {
            for (int i = 0; i < rovers.Count; i++) if (rovers[i].id == id) return rovers[i];
            return null;
        }

        public void Keep(RoverRecord r)
        {
            if (r == null || r.id.Length == 0 || rovers.Count > 0 && ReferenceEquals(rovers[rovers.Count - 1], r)) return;
            rovers.RemoveAll(x => x.id == r.id);
            rovers.Add(r);
            if (rovers.Count > RoverRecord.MaxRecords) rovers.RemoveAt(0);
        }

        /// <summary>Everything before the finished trips here.</summary>
        public readonly FlightHistory past = new FlightHistory();

        /// <summary>Nobody of this save landed there before, no crew and no probe. own is the trip that lands now. False when
        /// that is not sure.</summary>
        public bool FirstLanding(string body, string home, string own)
        {
            if (!past.Started || !past.Sure || body == home) return false;
            foreach (string who in new[] { FlightHistory.Crew, FlightHistory.Probe })
                if (past.Count(who, "land", body) >= 1 || past.Hinted(who, "land", body, home)) return false;
            string deed = "land|" + Trip.Clean(body);
            return !open.Exists(t => t.key != own && FlightHistory.Deeds(t).Contains(deed)) && !done.Exists(t => FlightHistory.Deeds(t).Contains(deed));
        }

        public void Clear() { open.Clear(); done.Clear(); rovers.Clear(); past.Clear(); }

        /// <summary>The oldest flight goes out of the list and into the history, with everybody who was on it.</summary>
        public void Retire()
        {
            if (done.Count == 0) return;
            Trip oldest = done[0];
            List<Trip> flight = done.FindAll(t => ReferenceEquals(t, oldest) || FlightHistory.SameFlight(t, oldest));
            done.RemoveAll(t => flight.Contains(t));
            past.Add(flight);
        }

        /// <summary>What was known before this flight, so a talk that plays again still says the same.</summary>
        public FlightHistory Before(List<Trip> flight)
        {
            FlightHistory h = past.Clone();
            double end = double.MinValue;
            foreach (Trip t in flight) end = Math.Max(end, t.end);
            List<Trip> rest = done.FindAll(t => t.end <= end && !flight.Exists(x => x.key == t.key && x.end == t.end || FlightHistory.SameFlight(x, t)));
            while (rest.Count > 0)
            {
                Trip a = rest[0];
                List<Trip> one = rest.FindAll(t => ReferenceEquals(t, a) || FlightHistory.SameFlight(t, a));
                rest.RemoveAll(t => one.Contains(t));
                h.Add(one);
            }
            return h;
        }

        public Trip Find(string key)
        {
            for (int i = 0; i < open.Count; i++) if (open[i].key == key) return open[i];
            return null;
        }

        /// <summary>The trip of this key. A new one starts when there is none.</summary>
        public Trip Begin(string key, string name, bool probe, string ship, double ut, bool joined)
        {
            key = Trip.Clean(key);
            if (key.Length == 0) return null;
            Trip t = Find(key);
            if (t != null) return t;
            t = new Trip { key = key, name = Trip.Clean(name), probe = probe, ship = Trip.Clean(ship), start = ut, joined = joined };
            open.Add(t);
            return t;
        }

        /// <summary>Ends a trip. Null when there is none, so a second event for the same kerbal does nothing.</summary>
        public Trip Finish(string key, double ut, TripEnd how, string group)
        {
            Trip t = Find(Trip.Clean(key));
            if (t == null || how == TripEnd.Open) return null;
            open.Remove(t);
            t.end = ut;
            t.how = how;
            t.group = Trip.Clean(group);
            if (how != TripEnd.Recovered && how != TripEnd.Lost) return t;
            done.Add(t);
            // a very big crew stays together, however many they are
            while (done.Count > MaxDone && !ReferenceEquals(done[0], t) && !FlightHistory.SameFlight(done[0], t)) Retire();
            return t;
        }
    }

    /// <summary>The ship as the log sees it, twice a second.</summary>
    public struct TripState
    {
        public string body;
        public bool landed, splashed, orbit, space;
        public double height;       // m above the ground or the water
        public double ut;
    }

    /// <summary>Finds the places of a trip: space, orbits, landings and other worlds. A bounce or a hop is no landing.</summary>
    public sealed class TripWatch
    {
        public const double AirHeight = 50, AirTime = 5, DownTime = 3, OrbitTime = 5;
        TripState last;
        bool known, flew, inOrbit;
        double airSince = -1, downSince = -1, orbitSince = -1;

        public void Reset() { known = flew = inOrbit = false; airSince = downSince = orbitSince = -1; }

        /// <summary>Adds what happened to into, as kind and detail. The first state after a reset is only the start.</summary>
        public void Update(TripState s, List<KeyValuePair<string, string>> into)
        {
            string body = s.body ?? "";
            if (!known || s.ut < last.ut)
            {
                Reset();
                known = true;
                inOrbit = s.orbit;
                flew = !s.landed && !s.splashed && s.height > AirHeight;
                last = s;
                return;
            }
            if (body != (last.body ?? "")) { into.Add(Pair("arrive", body)); inOrbit = false; orbitSince = -1; }
            if (s.space && !last.space) into.Add(Pair("space", body));

            if (!s.orbit) { inOrbit = false; orbitSince = -1; }
            else if (!inOrbit)
            {
                if (orbitSince < 0) orbitSince = s.ut;
                if (s.ut - orbitSince >= OrbitTime) { inOrbit = true; into.Add(Pair("orbit", body)); }
            }

            bool down = s.landed || s.splashed;
            if (!down && s.height > AirHeight)
            {
                if (airSince < 0) airSince = s.ut;
                if (s.ut - airSince >= AirTime) flew = true;
            }
            else airSince = -1;
            if (!down) downSince = -1;
            else
            {
                if (downSince < 0) downSince = s.ut;
                if (flew && s.ut - downSince >= DownTime) { flew = false; into.Add(Pair(s.splashed ? "splash" : "land", body)); }
            }
            last = s;
        }

        static KeyValuePair<string, string> Pair(string k, string d) { return new KeyValuePair<string, string>(k, d); }
    }
}
