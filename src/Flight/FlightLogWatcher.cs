// Writes what happens to the active vessel into the flight log. The log itself is in the save (FlightLogModule), so this
// only keeps what it needs to see a change. The addon makes a new one for every flight scene.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public sealed class FlightLogWatcher : IDisposable
    {
        const float Every = 0.5f;
        const double LateJoin = 60;     // s of mission time. A trip that starts later than this missed the launch
        const double PanicGap = 30;     // s
        const double AimTime = 10;      // s. A world that was a target for a moment was no plan
        const double CauseTime = 0.5;   // s between a part that dies and the reason KSP gives

        readonly LonapseAddon host;
        readonly TripWatch watch = new TripWatch();
        readonly List<KeyValuePair<string, string>> found = new List<KeyValuePair<string, string>>();
        readonly List<Trip> riders = new List<Trip>();
        readonly HashSet<string> panicking = new HashSet<string>(), fainted = new HashSet<string>();
        readonly Dictionary<string, double> panicAt = new Dictionary<string, double>();
        readonly HashSet<string> experiments = new HashSet<string>();
        Vessel lastVessel;
        string aim, cause;
        double aimSince, causeAt = -100, diedAt = -100;
        float left;
        bool subscribed, onPad;

        public FlightLogWatcher(LonapseAddon host)
        {
            this.host = host;
            subscribed = true;
            GameEvents.onPartDie.Add(OnPartDie);
            GameEvents.onPartCouple.Add(OnCouple);
            GameEvents.onCrewOnEva.Add(OnEva);
            GameEvents.onCrewBoardVessel.Add(OnBoard);
            GameEvents.afterFlagPlanted.Add(OnFlag);
            GameEvents.OnExperimentDeployed.Add(OnExperiment);
            GameEvents.onCrash.Add(OnCrash);
            GameEvents.onCrashSplashdown.Add(OnCrash);
            GameEvents.onOverheat.Add(OnHeat);
            GameEvents.onOverG.Add(OnG);
            GameEvents.onOverPressure.Add(OnPressure);
            GameEvents.Contract.onParameterChange.Add(OnGoal);
            GameEvents.Contract.onCompleted.Add(OnContractDone);
            GameEvents.Contract.onFailed.Add(OnContractFailed);
        }

        public void Dispose()
        {
            if (!subscribed) return;
            subscribed = false;
            GameEvents.onPartDie.Remove(OnPartDie);
            GameEvents.onPartCouple.Remove(OnCouple);
            GameEvents.onCrewOnEva.Remove(OnEva);
            GameEvents.onCrewBoardVessel.Remove(OnBoard);
            GameEvents.afterFlagPlanted.Remove(OnFlag);
            GameEvents.OnExperimentDeployed.Remove(OnExperiment);
            GameEvents.onCrash.Remove(OnCrash);
            GameEvents.onCrashSplashdown.Remove(OnCrash);
            GameEvents.onOverheat.Remove(OnHeat);
            GameEvents.onOverG.Remove(OnG);
            GameEvents.onOverPressure.Remove(OnPressure);
            GameEvents.Contract.onParameterChange.Remove(OnGoal);
            GameEvents.Contract.onCompleted.Remove(OnContractDone);
            GameEvents.Contract.onFailed.Remove(OnContractFailed);
            riders.Clear();
            lastVessel = null;
        }

        static FlightLogBook Book { get { return FlightLogModule.Current != null ? FlightLogModule.Current.book : null; } }

        public string Status
        {
            get
            {
                FlightLogBook b = Book;
                return b == null ? "flight log: not in this save yet"
                     : "flight log: " + riders.Count + " aboard, " + b.open.Count + " going on, " + b.done.Count + " finished" + (host.rover != null ? host.rover.Status : "");
            }
        }

        public void Tick(float dt, Vessel v)
        {
            if ((left -= dt) > 0f) return;
            left = Every;
            try { Look(v); }
            catch (Exception e) { Log.Exception("FlightLogWatcher.Tick", e); }
        }

        void Look(Vessel v)
        {
            FlightLogBook b = Book;
            FlightSample s = host.sample;
            if (b == null || v == null || !FlightGlobals.ready || !v.loaded || !s.valid) return;
            if (!ReferenceEquals(v, lastVessel)) { lastVessel = v; watch.Reset(); onPad = false; aim = null; }
            riders.Clear();
            // on the pad nothing happened yet
            if (v.situation == Vessel.Situations.PRELAUNCH)
            {
                watch.Reset();
                onPad = true;
                // an old ship that KSP cleared from the editor ended its trip where this log does not run
                foreach (ProtoCrewMember pcm in v.GetVesselCrew()) if (pcm != null) FlightLogModule.Current.End(pcm.name, TripEnd.Home, null);
                return;
            }

            bool launched = onPad;
            onPad = false;
            double ut = Planetarium.GetUniversalTime();
            string ship = Names.Of(v);
            List<ProtoCrewMember> crew = v.GetVesselCrew();
            foreach (ProtoCrewMember pcm in crew) if (pcm != null) AddRider(b, pcm.name, Names.Localize(pcm.name), false, ship, ut, v);
            if (crew.Count == 0 && host.probeMode) AddRider(b, FlightLogModule.ProbeKey + v.id, ship, true, ship, ut, v);
            if (riders.Count == 0) return;

            CelestialBody body = v.mainBody;
            string phase = v.LandedOrSplashed ? "ground" : body == null || !body.atmosphere || v.altitude > body.atmosphereDepth ? "space"
                         : v.verticalSpeed >= 0 ? "up" : "down";
            foreach (Trip t in riders) { t.body = Trip.Clean(Names.OfBody(body)); t.phase = phase; t.crew = crew.Count; }
            if (launched) Felt("launch");
            Drove(ut, body);
            Aim(v, ut);
            CelestialBody home = FlightGlobals.GetHomeBody();
            double far = home != null ? (v.GetWorldPos3D() - home.position).magnitude - home.Radius : 0;
            found.Clear();
            watch.Update(new TripState
            {
                body = Names.OfBody(body) ?? "",
                landed = v.situation == Vessel.Situations.LANDED,
                splashed = v.situation == Vessel.Situations.SPLASHED,
                orbit = v.situation == Vessel.Situations.ORBITING,
                // a world without air has no edge of space, there the first orbit counts
                space = body != null && body.atmosphere && v.altitude > body.atmosphereDepth,
                height = s.h,
                ut = ut
            }, found);
            foreach (KeyValuePair<string, string> f in found) { NoteAll(ut, f.Key, f.Value, true); Felt(f.Key); }

            foreach (Trip t in riders)
            {
                t.Max("max_g", Math.Round(host.stress.gF, 1));
                t.Max("max_speed", Math.Round(s.srfSpeed));
                t.Max("far", Math.Round(far));
            }
            foreach (KerbalVoice k in host.roster.voices) Feel(b, k, ut);
        }

        void Drove(double ut, CelestialBody body)
        {
            RoverReader r = host.rover;
            if (r == null) return;
            double m = r.TakeDriven();
            foreach (Trip t in riders) t.Plus("driven", m);
            foreach (string n in r.Notes)
            {
                if (n == "drive") NoteAll(ut, "drive", Names.OfBody(body), true);
                else if (n != "upright" && n != "jump") NoteAll(ut, n, "", true);
                if (n != "drive") Felt(n);
            }
            r.Notes.Clear();
        }

        void AddRider(FlightLogBook b, string key, string name, bool probe, string ship, double ut, Vessel v)
        {
            Trip t = b.Find(key);
            if (t == null)
            {
                bool late = v.missionTime > LateJoin;
                t = b.Begin(key, name, probe, ship, late ? ut : ut - Math.Max(0, v.missionTime), late);
                if (t == null) return;
                if (late && !probe) Before(t, key);
                if (!late && !v.isEVA) t.from = Trip.Clean(ship);
                Log.Info("Flight log: trip started, " + t.Describe(ut));
            }
            // a kerbal outside keeps the ship they came from
            if (!v.isEVA && t.ship != Trip.Clean(ship)) { t.ship = Trip.Clean(ship); t.Note(ut, "ship", ship, false); }
            if (probe && host.probeVoice != null) t.voice = host.probeVoice.Name ?? "";
            riders.Add(t);
        }

        /// <summary>This kerbal was already on the way when the log started, like after an update of Lonapse. KSP knows where
        /// they were on this flight. For a probe there is nothing like it.</summary>
        static void Before(Trip t, string key)
        {
            Game g = HighLogic.CurrentGame;
            ProtoCrewMember pcm = g != null && g.CrewRoster != null ? g.CrewRoster[key] : null;
            CelestialBody home = FlightGlobals.GetHomeBody();
            foreach (KeyValuePair<string, CelestialBody> e in FlightLogModule.Entries(pcm != null ? pcm.flightLog : null))
            {
                // the ground at home is where every flight begins
                if (ReferenceEquals(e.Value, home) && e.Key != "orbit") continue;
                t.Before(e.Key, Names.OfBody(e.Value));
            }
        }

        /// <summary>The world the player picked as a target, or where a maneuver goes. It is a guess about the plan, so the
        /// debrief only asks about it.</summary>
        void Aim(Vessel v, double ut)
        {
            CelestialBody b = v.targetObject as CelestialBody;
            if (b == null && v.patchedConicSolver != null && v.patchedConicSolver.maneuverNodes.Count > 0)
            {
                Orbit o = v.patchedConicSolver.maneuverNodes[v.patchedConicSolver.maneuverNodes.Count - 1].nextPatch;
                for (int i = 0; i < 6 && o != null && o.activePatch; i++, o = o.nextPatch) if (Far(o.referenceBody, v)) b = o.referenceBody;
            }
            string name = Far(b, v) ? Names.OfBody(b) : null;
            if (name != aim) { aim = name; aimSince = ut; }
            if (name != null && ut - aimSince >= AimTime) foreach (Trip t in riders) if (!t.Has("aim", Trip.Clean(name))) t.Note(ut, "aim", name, false);
        }

        static bool Far(CelestialBody b, Vessel v)
        {
            return b != null && !ReferenceEquals(b, v.mainBody) && !ReferenceEquals(b, FlightGlobals.GetHomeBody()) && !IsStar(b);
        }

        internal static bool IsStar(CelestialBody b)
        {
            return b != null && (b.isStar || (Planetarium.fetch != null && ReferenceEquals(b, Planetarium.fetch.Sun)));
        }

        void Feel(FlightLogBook b, KerbalVoice k, double ut)
        {
            Trip t = b.Find(k.name);
            if (t == null || !riders.Contains(t)) return;
            if (k.band != Band.Panic) panicking.Remove(k.name);
            else if (panicking.Add(k.name))
            {
                double at;
                if (!panicAt.TryGetValue(k.name, out at) || ut - at > PanicGap || ut < at)
                    t.Note(ut, "panic", (host.director != null ? host.director.DominantCause : null) ?? "", true);
                panicAt[k.name] = ut;
            }
            if (!k.outDueToG) fainted.Remove(k.name);
            else if (fainted.Add(k.name)) t.Note(ut, "faint", "", true);
        }

        /// <summary>The crew also feels it.</summary>
        void Felt(string ev, string only = null) { if (host.face != null) host.face.Happened(ev, only); }

        void NoteAll(double ut, string kind, string detail, bool again)
        {
            foreach (Trip t in riders) t.Note(ut, kind, detail, again);
        }

        // ---- game events. A scene that loads or unloads sends some of these too, FlightGlobals.ready keeps those out ----

        static bool Busy { get { return !FlightGlobals.ready || Book == null; } }

        void OnPartDie(Part p)
        {
            try
            {
                if (Busy || p == null || GameEventHub.IsClamp(p) || p.vessel == null || p.vessel.isEVA || !ReferenceEquals(p.vessel, lastVessel)) return;
                double ut = Planetarium.GetUniversalTime();
                NoteAll(ut, "part_lost", cause != null && ut - causeAt < CauseTime ? cause : "", false);
                diedAt = ut;
                // a probe that loses its root part is gone. Pieces that fly on are vessels of their own
                if (host.probeMode && ReferenceEquals(p, p.vessel.rootPart))
                    FlightLogModule.Current.End(FlightLogModule.ProbeKey + p.vessel.id, TripEnd.Lost, null);
            }
            catch (Exception e) { Log.Exception("FlightLogWatcher.OnPartDie", e); }
        }

        // heat, g and pressure come before the part dies. A crash comes after it
        void OnHeat(EventReport r) { Before(r, "heat"); }
        void OnG(EventReport r) { Before(r, "g"); }
        void OnPressure(EventReport r) { Before(r, "pressure"); }

        void Before(EventReport r, string why)
        {
            try
            {
                if (Busy || r == null || r.origin == null || !ReferenceEquals(r.origin.vessel, lastVessel)) return;
                cause = why;
                causeAt = Planetarium.GetUniversalTime();
            }
            catch (Exception e) { Log.Exception("FlightLogWatcher.Before", e); }
        }

        void OnCrash(EventReport r)
        {
            try
            {
                double ut = Planetarium.GetUniversalTime();
                if (Busy || ut - diedAt > CauseTime) return;
                foreach (Trip t in riders) t.Explain(ut, "part_lost", "crash");
            }
            catch (Exception e) { Log.Exception("FlightLogWatcher.OnCrash", e); }
        }

        void OnGoal(Contracts.Contract c, Contracts.ContractParameter p)
        {
            // a contract can already have goals that are met, so only a new one counts as work of this flight
            if (p != null && p.State == Contracts.ParameterState.Complete) Goal(c, "");
        }

        void OnContractDone(Contracts.Contract c) { Goal(c, "done"); }
        void OnContractFailed(Contracts.Contract c) { if (c != null) Goal(c, ContractIdentity.Cancelled(c) ? "cancelled" : "failed"); }

        void Goal(Contracts.Contract c, string state)
        {
            try
            {
                // KSP accepts the records contracts by itself, those are nobody's plan
                if (Busy || c == null || c.AutoAccept) return;
                int done = Done(c);
                foreach (Trip t in riders) t.Goal(c.ContractGuid.ToString("N"), done, c.ParameterCount, state);
            }
            catch (Exception e) { Log.Exception("FlightLogWatcher.Goal", e); }
        }

        internal static int Done(Contracts.Contract c)
        {
            int n = 0;
            for (int i = 0; i < c.ParameterCount; i++) if (c.GetParameter(i).State == Contracts.ParameterState.Complete) n++;
            return n;
        }

        void OnCouple(GameEvents.FromToAction<Part, Part> a)
        {
            try
            {
                if (Busy || a.from == null || a.to == null) return;
                Vessel x = a.from.vessel, y = a.to.vessel;
                if (x == null || y == null || ReferenceEquals(x, y) || x.isEVA || y.isEVA) return;
                bool first = ReferenceEquals(x, lastVessel);
                if (!first && !ReferenceEquals(y, lastVessel)) return;
                NoteAll(Planetarium.GetUniversalTime(), "dock", Names.Of(first ? y : x), true);
                Felt("dock");
            }
            catch (Exception e) { Log.Exception("FlightLogWatcher.OnCouple", e); }
        }

        void OnEva(GameEvents.FromToAction<Part, Part> a)
        {
            try
            {
                if (Busy || a.to == null) return;
                Vessel ship = a.from != null ? a.from.vessel : null;
                string where = ship == null || ship.mainBody == null ? "" : (ship.LandedOrSplashed ? "ground " : "space ") + Names.OfBody(ship.mainBody);
                NoteCrewOf(a.to, "eva", where, true);
                foreach (ProtoCrewMember pcm in a.to.protoModuleCrew) if (pcm != null) Felt("eva", pcm.name);
            }
            catch (Exception e) { Log.Exception("FlightLogWatcher.OnEva", e); }
        }

        void OnBoard(GameEvents.FromToAction<Part, Part> a)
        {
            try
            {
                if (Busy || a.from == null || a.to == null || a.to.vessel == null) return;
                NoteCrewOf(a.from, "board", Names.Of(a.to.vessel), false);
                foreach (ProtoCrewMember pcm in a.from.protoModuleCrew) if (pcm != null) Felt("board", pcm.name);
            }
            catch (Exception e) { Log.Exception("FlightLogWatcher.OnBoard", e); }
        }

        static void NoteCrewOf(Part p, string kind, string detail, bool again)
        {
            if (p.protoModuleCrew == null) return;
            foreach (ProtoCrewMember pcm in p.protoModuleCrew)
            {
                Trip t = pcm != null ? Book.Find(pcm.name) : null;
                if (t != null) t.Note(Planetarium.GetUniversalTime(), kind, detail, again);
            }
        }

        void OnFlag(FlagSite f)
        {
            try
            {
                if (Busy || f == null) return;
                Vessel v = FlightGlobals.ActiveVessel;
                NoteAll(Planetarium.GetUniversalTime(), "flag", v != null ? Names.OfBody(v.mainBody) : "", true);
                Felt("flag");
            }
            catch (Exception e) { Log.Exception("FlightLogWatcher.OnFlag", e); }
        }

        // counts the experiment when it runs. The player can still throw the data away
        void OnExperiment(ScienceData d)
        {
            try
            {
                if (Busy || d == null || string.IsNullOrEmpty(d.subjectID) || !experiments.Add(d.subjectID)) return;
                NoteAll(Planetarium.GetUniversalTime(), "experiment", d.title, false);
                Felt("experiment");
            }
            catch (Exception e) { Log.Exception("FlightLogWatcher.OnExperiment", e); }
        }
    }
}
