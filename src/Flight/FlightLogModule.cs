// Keeps the flight log in the save and ends the trips.
//
// Going back to the Space Center is no end: only a recovery is. KSP sends onVesselRecovered for a recovery from a flight
// when the Space Center has loaded, after it saved the game. It sends the same event when it clears the launch site for a
// new launch, in the flight scene or the editor. Those trips end without a debrief.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.SPACECENTER, GameScenes.TRACKSTATION)]
    public sealed class FlightLogModule : ScenarioModule
    {
        public static FlightLogModule Current;
        public readonly FlightLogBook book = new FlightLogBook();
        /// <summary>What came out of the save, for the log window. This shows if a revert really went back.</summary>
        public string loadNote = "nothing loaded yet";

        const float SettleTime = 5f;    // s in the scene before trips without a recovery are checked
        const float SeedTime = 1f;      // s, KSP loads its own progress in the same moment as this log
        const string SeedVersion = "2";
        float aliveFor, seedWait;
        bool settled, subscribed;

        public const string ProbeKey = "probe:";

        public override void OnAwake()
        {
            base.OnAwake();
            Current = this;
            if (subscribed) return;
            subscribed = true;
            GameEvents.onVesselRecovered.Add(OnRecovered);
            GameEvents.onKerbalStatusChange.Add(OnStatusChange);
        }

        public void OnDestroy()
        {
            if (subscribed)
            {
                GameEvents.onVesselRecovered.Remove(OnRecovered);
                GameEvents.onKerbalStatusChange.Remove(OnStatusChange);
                subscribed = false;
            }
            if (ReferenceEquals(Current, this)) Current = null;
        }

        public override void OnLoad(ConfigNode node)
        {
            Current = this;
            book.Clear();
            seedWait = 0f;
            try
            {
                foreach (ConfigNode n in node.GetNodes("TRIP"))
                {
                    var values = new List<KeyValuePair<string, string>>();
                    foreach (ConfigNode.Value v in n.values) values.Add(new KeyValuePair<string, string>(v.name, v.value));
                    Trip t = Trip.FromValues(values);
                    if (t == null) continue;
                    if (t.how == TripEnd.Open) { if (book.Find(t.key) == null) book.open.Add(t); }
                    else book.done.Add(t);
                }
                foreach (string v in node.GetValues("rover")) book.Keep(RoverRecord.FromValue(v));
                ConfigNode h = node.GetNode("HISTORY");
                if (h != null)
                {
                    book.past.Read(h.GetValues("n"));
                    // an older head start misses what this one reads, so it is done again on top
                    book.past.Started = h.GetValue("seed") == SeedVersion;
                    book.past.Sure = h.GetValue("sure") == "True";
                }
                loadNote = "loaded at " + Trip.Span(Now()) + ": " + book.open.Count + " going on, " + book.done.Count + " finished";
                Log.Info("Flight log: " + loadNote + " (" + HighLogic.LoadedScene + ")");
            }
            catch (Exception e) { Log.Exception("FlightLogModule.OnLoad", e); }
        }

        public override void OnSave(ConfigNode node)
        {
            try
            {
                foreach (Trip t in book.open) Write(node, t);
                foreach (Trip t in book.done) Write(node, t);
                foreach (RoverRecord r in book.rovers) node.AddValue("rover", r.ToValue());
                if (!book.past.Started) return;
                ConfigNode h = node.AddNode("HISTORY");
                h.AddValue("seed", SeedVersion);
                h.AddValue("sure", book.past.Sure ? "True" : "False");
                foreach (string v in book.past.ToValues()) h.AddValue("n", v);
            }
            catch (Exception e) { Log.Exception("FlightLogModule.OnSave", e); }
        }

        static void Write(ConfigNode node, Trip t)
        {
            ConfigNode n = node.AddNode("TRIP");
            foreach (KeyValuePair<string, string> kv in t.ToValues()) n.AddValue(kv.Key, kv.Value);
        }

        internal static double Now()
        {
            try { return Planetarium.GetUniversalTime(); } catch (Exception) { return 0; }
        }

        private void Update()
        {
            if (!book.past.Started && (seedWait += Mathf.Min(Time.unscaledDeltaTime, 0.1f)) > SeedTime)
            {
                try { Seed(); }
                catch (Exception e) { Log.Exception("FlightLogModule.Seed", e); }
            }
            if (settled || HighLogic.LoadedSceneIsFlight) return;
            aliveFor += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (aliveFor < SettleTime) return;
            settled = true;
            try { Settle(); }
            catch (Exception e) { Log.Exception("FlightLogModule.Settle", e); }
        }

        /// <summary>The head start of a save that is older than this log. KSP remembers per world what a crew and a probe did,
        /// and per kerbal where they were. It does not say how often.</summary>
        void Seed()
        {
            FlightHistory h = book.past;
            h.Started = true;
            ProgressTracking p = ProgressTracking.Instance;
            h.Sure = p != null;
            if (p == null) { Log.Info("Flight log: no progress in this game, so nothing counts as a first"); return; }
            Seed(h, "space", "", p.reachSpace);
            bool space = p.reachSpace != null && p.reachSpace.IsReached;
            foreach (CelestialBody b in FlightGlobals.Bodies)
            {
                KSPAchievements.CelestialBodySubtree t = p.GetBodyTree(b);
                if (t == null) continue;
                string name = Names.OfBody(b);
                Seed(h, "arrive", name, t.flyBy);
                Seed(h, "orbit", name, t.orbit);
                Seed(h, "land", name, t.landing);
                Seed(h, "land", name, t.splashdown);
                Seed(h, "flag", name, t.flagPlant);
                Seed(h, "eva_ground", name, t.surfaceEVA);
                Seed(h, "eva_space", "", t.spacewalk);
                Seed(h, "dock", "", t.docking);
                space |= t.orbit != null && t.orbit.IsReached;
            }
            Game g = HighLogic.CurrentGame;
            bool flew = false;
            if (g != null && g.CrewRoster != null)
                foreach (ProtoCrewMember pcm in g.CrewRoster.Crew)
                {
                    if (pcm == null) continue;
                    foreach (KeyValuePair<string, CelestialBody> e in Entries(pcm.careerLog))
                    {
                        string name = Names.OfBody(e.Value);
                        // what a kerbal did, a crew did
                        foreach (string who in new[] { FlightHistory.Kerbal + pcm.name, FlightHistory.Crew }) h.Seed(who, e.Key, e.Key == "space" ? "" : name);
                        flew |= e.Key == "space" || e.Key == "orbit";
                    }
                }
            // kerbals were in space and the progress knows nothing about it. Then it can't say what is a first either
            if (flew && !space) h.Sure = false;
            Bests(h);
            Log.Info("Flight log: the history starts with " + h.Size + " things from KSP's own progress");
        }

        /// <summary>How far and how long the flights before this log may have been. KSP does not keep that. The distance comes
        /// from the worlds they were at, and no flight is longer than the game is old.</summary>
        static void Bests(FlightHistory h)
        {
            CelestialBody home = FlightGlobals.GetHomeBody();
            foreach (string who in new[] { FlightHistory.Crew, FlightHistory.Probe })
            {
                if (h.Size == 0) return;
                h.SeedBest(who, "time", Now());
                foreach (CelestialBody b in FlightGlobals.Bodies)
                    if (!ReferenceEquals(b, home) && (h.Count(who, "arrive", Names.OfBody(b)) > 0 || h.Hinted(who, "arrive", Names.OfBody(b), Names.OfHome())))
                        h.SeedBest(who, "far", FarthestAt(b, home));
            }
        }

        /// <summary>The most a ship at this world can be away from home, in m.</summary>
        static double FarthestAt(CelestialBody b, CelestialBody home)
        {
            if (home == null) return 0;
            CelestialBody planet = Planet(b), ours = Planet(home);
            double out1 = ours.orbit != null ? ours.orbit.ApR : 0;
            // around the star a ship can be on the other side of it
            if (FlightLogWatcher.IsStar(b)) return 2 * out1;
            if (!ReferenceEquals(planet, ours)) return (planet.orbit != null ? planet.orbit.ApR : 0) + out1;
            double moon = b.orbit != null && !ReferenceEquals(b, ours) ? b.orbit.ApR : 0, own = home.orbit != null && !ReferenceEquals(home, ours) ? home.orbit.ApR : 0;
            return moon + own + Math.Min(b.sphereOfInfluence, moon + own);
        }

        /// <summary>The planet a moon belongs to, or the world itself.</summary>
        static CelestialBody Planet(CelestialBody b)
        {
            for (int i = 0; i < 8 && b.referenceBody != null && !ReferenceEquals(b.referenceBody, b) && !FlightLogWatcher.IsStar(b) && !FlightLogWatcher.IsStar(b.referenceBody); i++) b = b.referenceBody;
            return b;
        }

        /// <summary>KSP's log of a kerbal in the words of this one.</summary>
        internal static List<KeyValuePair<string, CelestialBody>> Entries(FlightLog log)
        {
            var l = new List<KeyValuePair<string, CelestialBody>>();
            if (log == null) return l;
            foreach (FlightLog.Entry e in log.Entries)
            {
                CelestialBody b = string.IsNullOrEmpty(e.target) ? null : FlightGlobals.GetBodyByName(e.target);
                if (b == null) continue;
                string what = e.type == "Land" ? "land" : e.type == "Orbit" ? "orbit" : e.type == "Flyby" ? "arrive" : e.type == "PlantFlag" ? "flag" : null;
                if (what != null) l.Add(new KeyValuePair<string, CelestialBody>(what, b));
                if (e.type == "Orbit" || e.type == "Suborbit" || e.type == "Flyby") l.Add(new KeyValuePair<string, CelestialBody>("space", b));
            }
            return l;
        }

        static void Seed(FlightHistory h, string what, string body, ProgressNode n)
        {
            if (n == null || !n.IsReached) return;
            bool crew = n.IsCompleteManned, probe = n.IsCompleteUnmanned;
            // reached, and KSP does not say by whom
            if (crew || !probe) h.Seed(FlightHistory.Crew, what, body);
            if (probe || !crew) h.Seed(FlightHistory.Probe, what, body);
        }

        /// <summary>Trips that ended while nobody looked, like a ship that burned up out of range.</summary>
        void Settle()
        {
            Game g = HighLogic.CurrentGame;
            if (g == null || g.CrewRoster == null || g.flightState == null) return;
            foreach (Trip t in book.open.ToArray())
            {
                if (t.probe)
                {
                    bool there = false;
                    foreach (ProtoVessel pv in g.flightState.protoVessels) there |= pv != null && ProbeKey + pv.vesselID == t.key;
                    if (!there) End(t.key, TripEnd.Gone, null);
                    continue;
                }
                ProtoCrewMember pcm = g.CrewRoster[t.key];
                if (pcm == null) { End(t.key, TripEnd.Gone, null); continue; }
                if (pcm.type == ProtoCrewMember.KerbalType.Unowned) continue;   // frozen by DeepFreeze
                if (pcm.rosterStatus == ProtoCrewMember.RosterStatus.Available) End(t.key, TripEnd.Home, null);
                else if (IsLost(pcm.rosterStatus)) End(t.key, TripEnd.Lost, null);
            }
        }

        static bool IsLost(ProtoCrewMember.RosterStatus s)
        {
            return s == ProtoCrewMember.RosterStatus.Dead || s == ProtoCrewMember.RosterStatus.Missing;
        }

        internal Trip End(string key, TripEnd how, string group)
        {
            Trip t = book.Finish(key, Now(), how, group);
            if (t != null) Log.Info("Flight log: trip ended, " + t.Describe(t.end));
            return t;
        }

        private void OnRecovered(ProtoVessel pv, bool quick)
        {
            try
            {
                if (pv == null) return;
                bool home = HighLogic.LoadedScene == GameScenes.SPACECENTER || HighLogic.LoadedScene == GameScenes.TRACKSTATION;
                TripEnd how = home ? TripEnd.Recovered : TripEnd.Cleared;
                string group = pv.vesselID.ToString("N");
                foreach (ProtoCrewMember pcm in pv.GetVesselCrew()) if (pcm != null) End(pcm.name, how, group);
                End(ProbeKey + pv.vesselID, how, group);
            }
            catch (Exception e) { Log.Exception("FlightLogModule.OnRecovered", e); }
        }

        private void OnStatusChange(ProtoCrewMember pcm, ProtoCrewMember.RosterStatus from, ProtoCrewMember.RosterStatus to)
        {
            try
            {
                if (pcm == null || from == to || !IsLost(to) || pcm.type == ProtoCrewMember.KerbalType.Unowned) return;
                Trip t = End(pcm.name, TripEnd.Lost, null);
                if (t == null) return;
                foreach (Trip o in book.open)
                    if (!o.probe && o.ship == t.ship) o.Note(t.end, "mate_lost", t.name, false);
            }
            catch (Exception e) { Log.Exception("FlightLogModule.OnStatusChange", e); }
        }
    }
}
