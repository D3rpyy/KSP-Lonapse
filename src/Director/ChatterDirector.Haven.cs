// Where can a crew go when their own ship is lost? A ship that can take them home, a cabin with power, or a cabin without it.
// KSP only loads ships up to a few km away. The ones behind that are read from the saved data of the game.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float HavenEvery = 2.5f;       // s between two looks around
        const float HavenLate = 40f;         // s in which the line about getting inside still fits
        const double PieceTime = 5;          // s before the crash. A ship that shows up later is a piece of the wreck

        Haven haven;
        bool ownFlies;                       // the crashed ship can still leave, so nobody needs another one
        bool havenBase, havenTug;            // the place is a base, and a ship that can fly is close but has no room
        double havenDist;
        float havenAt = -100f;
        Vessel havenFor, havenShip;

        readonly Dictionary<Guid, float> shipsSeen = new Dictionary<Guid, float>();
        float shipsSeenAt = -100f, wreckAt = -1000f;
        Guid wreckShip;
        bool wreckRover;

        readonly HashSet<string> stuckCrew = new HashSet<string>();   // kerbals who lost their way home
        Guid stuckShip;
        string havenSaid;                    // the wreck or ship that had its line about the place
        float boardedAt = -1000f, insideAt = -1000f;
        string insideEvent;

        struct Refuge { public int room; public bool flies, power, cabin, engines; }
        readonly Dictionary<string, double> tankNow = new Dictionary<string, double>(), tankMax = new Dictionary<string, double>();
        readonly List<ModuleEngines> tankEngines = new List<ModuleEngines>();

        /// <summary>A lander that brought the rover has the same mission number as the wreck. It was a ship of its own before
        /// the crash, a piece was not.</summary>
        void NoteShips()
        {
            if (clock - shipsSeenAt < 2f && clock >= shipsSeenAt) return;
            shipsSeenAt = clock;
            List<Vessel> loaded = FlightGlobals.VesselsLoaded;
            for (int i = 0; i < loaded.Count; i++)
                if (loaded[i] != null && !loaded[i].isEVA && !shipsSeen.ContainsKey(loaded[i].id)) shipsSeen[loaded[i].id] = clock;
        }

        /// <summary>From StartWreck. A second bang of the same crash changes nothing.</summary>
        void NoteWreck(uint before)
        {
            Vessel v = ActiveVessel;
            if (v == null || (before == wreckCraft && clock - wreckAt < 300f && clock >= wreckAt)) return;
            wreckAt = clock;
            havenAt = -100f;
            havenSaid = null;
            wreckShip = v.isEVA ? Guid.Empty : v.id;
            // who fell off a moment before the crash also lost a rover
            wreckRover = host.sample.rover || (v.isEVA && seatFalls.Recent(clock));
            // nobody was in it, so the ones who were already stuck still are
            if (flownEmpty == v.id) return;
            stuckShip = wreckShip;
            stuckCrew.Clear();
            if (!host.probeMode && v.mainBody != null && !v.mainBody.isHomeWorld) stuckCrew.UnionWith(wreckCrew);
        }

        bool PieceOfWreck(Vessel o)
        {
            if (o.id == wreckShip && wreckCraft != 0) return true;
            float seen;
            return InWreck(o) && !(shipsSeen.TryGetValue(o.id, out seen) && seen < wreckAt - PieceTime);
        }

        /// <summary>The best place in reach. Every few seconds, a list with hundreds of ships takes time.</summary>
        Haven HavenNow(Vessel v)
        {
            if (v == null || host.probeMode) return Haven.None;
            if (ReferenceEquals(v, havenFor) && clock - havenAt < HavenEvery && clock >= havenAt) return haven;
            havenFor = v;
            havenAt = clock;
            Haven was = haven;
            haven = Haven.None;
            havenBase = havenTug = ownFlies = false;
            havenDist = double.PositiveInfinity;
            havenShip = null;
            try { LookForHaven(v); }
            catch (Exception e) { haven = Haven.None; Log.Exception("HavenNow", e); }
            if (haven != was) Log.Info("Haven: " + haven + (haven != Haven.None ? (havenBase ? ", a base" : "") + " at " + (havenDist / 1000).ToString("0.0") + " km" : ""));
            return haven;
        }

        void LookForHaven(Vessel v)
        {
            if (v.mainBody == null) return;
            bool ground = NearGround(v);
            if (!v.isEVA && ReadRefuge(v, ground).flies) { ownFlies = true; return; }
            int need = CrewInNeed(v);
            Vector3d here = v.GetWorldPos3D();
            List<Vessel> all = FlightGlobals.Vessels;
            for (int i = 0; i < all.Count; i++)
            {
                Vessel o = all[i];
                if (o == null || ReferenceEquals(o, v) || o.isEVA || !ReferenceEquals(o.mainBody, v.mainBody)) continue;
                if (o.vesselType == VesselType.Flag || o.vesselType == VesselType.Debris || o.vesselType == VesselType.SpaceObject || o.vesselType == VesselType.Unknown
                    || o.vesselType == VesselType.DeployedScienceController || o.vesselType == VesselType.DeployedSciencePart) continue;
                // something that flies over is no help on the ground, and the other way around
                if (ground != o.LandedOrSplashed) continue;
                Vector3d there = o.loaded || !ground ? o.GetWorldPos3D() : (Vector3d)o.mainBody.GetWorldSurfacePosition(o.latitude, o.longitude, o.altitude);
                double d = Vector3d.Distance(there, here);
                if (!(d <= HavenRules.Range)) continue;
                if (!ground && (o.obt_velocity - v.obt_velocity).magnitude > HavenRules.SpaceSpeed) continue;
                bool piece = PieceOfWreck(o);
                if (piece && o.id != wreckShip) continue;
                Refuge r = ReadRefuge(o, ground);
                // a ship that lost a few parts and still works. For its own crew it is no other ship, for somebody else it is a way home
                if (piece && !r.flies) continue;
                if (piece && InWreck(v))
                {
                    if (!v.isEVA || r.room < need) continue;
                    ownFlies = true;
                    haven = Haven.None;
                    return;
                }
                if (r.flies && d <= ShipRange) havenTug = true;
                Haven h = HavenRules.Judge(r.room, need, r.flies, r.power);
                if (!HavenRules.Better(h, d, haven, havenDist)) continue;
                haven = h;
                havenDist = d;
                havenShip = o;
                havenBase = o.vesselType == VesselType.Base;
            }
        }

        static bool NearGround(Vessel v) { return v.LandedOrSplashed || (v.mainBody != null && FlightSampler.Height(v) < 200); }

        /// <summary>How many have to fit. After a crash everybody who is still out there or in a piece of the wreck.</summary>
        int CrewInNeed(Vessel v)
        {
            if (!InWreck(v)) return Math.Max(1, v.RealCrewCount());
            int n = 0;
            List<Vessel> loaded = FlightGlobals.VesselsLoaded;
            for (int i = 0; i < loaded.Count; i++)
            {
                Vessel o = loaded[i];
                if (o != null && (o.isEVA ? InWreck(o) : ReferenceEquals(o, v) || PieceOfWreck(o))) n += o.RealCrewCount();
            }
            return Math.Max(1, n);
        }

        /// <summary>Room, power and whether it can leave. All tanks together count, so a tank that is closed off is not
        /// noticed. Boosters do not count.</summary>
        Refuge ReadRefuge(Vessel o, bool ground)
        {
            tankNow.Clear();
            tankMax.Clear();
            tankEngines.Clear();
            double mass = 0;
            int room = 0;
            bool cabin = false;
            if (o.loaded)
            {
                foreach (Part p in o.parts)
                {
                    if (p == null) continue;
                    if (Cabin(p)) { cabin = true; room += p.CrewCapacity - p.protoModuleCrew.Count; }
                    mass += p.mass;
                    foreach (PartResource r in p.Resources) mass += Tank(r.resourceName, r.amount, r.maxAmount, r.info);
                    EnginesOf(p);
                }
            }
            else
            {
                if (o.protoVessel == null) return new Refuge();
                foreach (ProtoPartSnapshot p in o.protoVessel.protoPartSnapshots)
                {
                    if (p == null) continue;
                    mass += p.mass;
                    foreach (ProtoPartResourceSnapshot r in p.resources) mass += Tank(r.resourceName, r.amount, r.maxAmount, r.definition);
                    Part prefab = p.partInfo != null ? p.partInfo.partPrefab : null;
                    if (prefab == null) continue;
                    if (Cabin(prefab)) { cabin = true; room += prefab.CrewCapacity - p.protoModuleCrew.Count; }
                    EnginesOf(prefab);
                }
            }
            bool air = o.mainBody.atmosphereContainsOxygen;
            double push = 0;
            foreach (ModuleEngines e in tankEngines)
                if (!FlightSampler.Solid(e) && (air || !FlightSampler.BreathesAir(e)) && HasFuel(e)) push += e.maxThrust;
            return new Refuge
            {
                room = room, cabin = cabin, engines = tankEngines.Count > 0, power = Filled("ElectricCharge"),
                flies = HavenRules.Flies(push, mass, ground ? o.mainBody.GeeASL * PhysicsGlobals.GravitationalAcceleration : 0),
            };
        }

        /// <summary>KSP gives a command seat room for one kerbal, like a cabin. It has no walls and no air.</summary>
        static bool Cabin(Part p)
        {
            if (p.CrewCapacity <= 0) return false;
            foreach (PartModule m in p.Modules) if (m is KerbalSeat) return false;
            return true;
        }

        double Tank(string name, double amount, double max, PartResourceDefinition info)
        {
            double a, m;
            tankNow.TryGetValue(name, out a);
            tankMax.TryGetValue(name, out m);
            tankNow[name] = a + amount;
            tankMax[name] = m + max;
            return info != null ? amount * info.density : 0;
        }

        void EnginesOf(Part p)
        {
            foreach (PartModule m in p.Modules)
            {
                var e = m as ModuleEngines;
                if (e != null && e.maxThrust > 0) tankEngines.Add(e);
            }
        }

        bool Filled(string name)
        {
            double a, m;
            return tankNow.TryGetValue(name, out a) && tankMax.TryGetValue(name, out m) && HavenRules.Filled(a, m);
        }

        bool HasFuel(ModuleEngines e)
        {
            if (e.propellants == null) return false;
            for (int k = 0; k < e.propellants.Count; k++)
            {
                Propellant p = e.propellants[k];
                if (p != null && !p.ignoreForIsp && p.name != "IntakeAir" && !Filled(p.name)) return false;
            }
            return true;
        }

        /// <summary>The numbers the rows can use in when. Only for a crew on the ground of another world.</summary>
        void HavenValues(Dictionary<string, double> nums)
        {
            Vessel v = ActiveVessel;
            Haven h = v != null && v.mainBody != null && !v.mainBody.isHomeWorld && NearGround(v) ? HavenNow(v) : Haven.None;
            nums["haven"] = (int)h;
            nums["wreck_rover"] = wreckRover && InWreck(v) ? 1 : 0;
            nums["rescue_crew"] = rescueCrew.Count;
            nums["rescue_room"] = rescueRoom;
            nums["rescue_fits"] = rescueRoom >= rescueCrew.Count ? 1 : 0;
            nums["crash_ride"] = crashRide ? 1 : 0;
            nums["haven_base"] = h != Haven.None && havenBase ? 1 : 0;
            nums["haven_km"] = h != Haven.None && havenDist >= 1000 ? Math.Round(havenDist / 1000) : 0;
        }

        static string HavenEvent(Haven h) { return h == Haven.Ride ? "haven_ride" : h == Haven.Shelter ? "haven_base" : "haven_dark"; }

        string WreckKey { get { return "wreck " + wreckCraft; } }

        /// <summary>Once in the talk after a crash: where they can go.</summary>
        bool HavenLine(KerbalVoice pilot, KerbalVoice other, bool cabin)
        {
            Vessel v = ActiveVessel;
            if (v == null || havenSaid == WreckKey || aftermath.Said < 1 || v.mainBody == null || v.mainBody.isHomeWorld || !v.LandedOrSplashed) return false;
            Haven h = HavenNow(v);
            if (h == Haven.None) return false;
            string ev = HavenEvent(h);
            bool radio = host.settings.radioEnabled, link = radio && host.signal.connected && !mcBlackout;
            PhraseScene sc = null;
            if (link) sc = PickAftermath(ev, x => x.McLines > 0);
            if (sc == null && cabin) sc = PickAftermath(ev, x => x.IsIntercom && x.Lines.Count > 1);
            bool alone = sc == null && host.evaMode && radio;
            if (alone) sc = PickAftermath(ev, x => x.IsIntercom && x.Lines.Count == 1);
            if (sc == null) return false;
            bool ok;
            if (sc.IsIntercom && !alone)
            {
                List<PhraseEntry> lines = PlayLines(sc);
                ok = lines.Count > 0 && QueueChatTurns(pilot, other, lines, lines.Count, null, true);
            }
            else ok = EnqueueRadioScene(sc, host.evaMode ? host.roster.Own : null, 0.2f);
            if (ok) havenSaid = WreckKey;
            return AftermathQueued(sc, ok);
        }

        /// <summary>Every frame. Somebody who was stuck climbed into another ship or base: one line, and the worry is over.</summary>
        void InsideTick(Vessel v, bool hold)
        {
            if (v != null && !v.isEVA && !host.probeMode && stuckCrew.Count > 0 && boarded != null && clock - boardedAt < 10f && clock >= boardedAt
                && v.id != stuckShip && stuckCrew.Contains(boarded) && host.roster.voices.Exists(x => x != null && x.name == boarded)) GotInside(v);
            if (insideEvent == null) return;
            if (v == null || v.isEVA || clock - insideAt > HavenLate || clock < insideAt) { insideEvent = null; return; }
            if (hold || clock - insideAt < 2f || !TakeoffAirFree || RadioAudible || airEventPrio > 0 || pendingEvents.Count > 0 || readRendering > 0) return;
            ReadWay way = TalkWay(true);
            if (way == ReadWay.None) return;
            if (way == ReadWay.Pair && ReadSignal && rng.NextDouble() < 0.5) way = ReadWay.Control;
            SayEvent(insideEvent, way);
            insideEvent = null;
        }

        void GotInside(Vessel v)
        {
            if (v.mainBody == null || v.mainBody.isHomeWorld || !v.LandedOrSplashed || PieceOfWreck(v)) { boardedAt = -1000f; return; }
            // back in their own ship, that is no new place
            if (wreckCraft == 0 && lastOutside == boarded && lastOutsideFrom != 0 && v.parts.Exists(p => p != null && p.missionID == lastOutsideFrom)) { boardedAt = -1000f; return; }
            Refuge r;
            try { r = ReadRefuge(v, true); }
            catch (Exception e) { Log.Exception("GotInside", e); boardedAt = -1000f; return; }
            insideEvent = r.flies ? "haven_in_ride" : r.power ? "haven_in" : "haven_in_dark";
            insideAt = clock;
            Log.Info("Haven: " + boarded + " is inside, " + insideEvent);
            // this line takes the place of the normal one about the hatch
            readTalk = null;
            boardedAt = -1000f;
            if (wreckCraft != 0) strandDone.Add(WreckKey);
            // they know that they are stuck here
            if (!r.flies) strandDone.Add(v.id.ToString());
            foreach (ProtoCrewMember m in v.RealCrew()) if (m != null) wreckCrew.Remove(m.name);
            stuckCrew.Clear();
            if (AftermathOn && aftermath.Kind == AftermathKind.Wreck)
            {
                aftermath.Stop();
                somberUntil = -1f;
                Log.Info("Aftermath: ended, they have a roof again");
            }
            if (host.face != null && (r.flies || r.power)) host.face.Happened("rescued");
        }

        // ---------------- somebody comes to pick them up ----------------

        const float RescueLate = 60f;        // s after the landing in which the greeting still fits
        ArrivalWatch arrival = new ArrivalWatch(), leftArrival = new ArrivalWatch();
        readonly HashSet<string> rescueCrew = new HashSet<string>(), rescueGreeted = new HashSet<string>(), roofGreeted = new HashSet<string>();
        string rescueEvent = "rescue";       // or haven_base and haven_dark, for a cabin that can not leave
        Vessel arrivalShip, leftShip, rescueShip;   // leftShip was coming in when the player took another ship
        CelestialBody arrivalWorld;
        int rescueRoom;
        float rescueAt = -1000f;

        /// <summary>Every frame. A ship with room lands close to kerbals without a way home: one exchange, and nobody is
        /// greeted twice. When it can not fly it is only a place to wait, so a real rescue later still gets its own.</summary>
        void RescueTick(Vessel v, bool hold, float dt)
        {
            if (v == null || v.mainBody == null || host.railsWarp || host.sample.packed) return;
            NoteFlown(v);
            if (!v.isEVA)
            {
                if (!ReferenceEquals(v, arrivalShip)) TakeArrival(v);
                if (!ReferenceEquals(v.mainBody, arrivalWorld)) { arrivalWorld = v.mainBody; arrival.OtherBody(); }
                Arrives(v, arrival, dt);
            }
            // the player often switches to the ones who wait before the ship stands still
            else if (arrival.Coming) Arrives(arrivalShip, arrival, dt);
            if (leftArrival.Coming) Arrives(leftShip, leftArrival, dt);
            if (CrashSeen(v, hold)) return;
            if (rescueShip == null) RoofStands(v);
            if (rescueShip == null) { TellWaiting(v, hold); return; }
            if (clock - rescueAt > RescueLate || clock < rescueAt || !rescueShip.LandedOrSplashed) { rescueShip = null; return; }
            // small talk can wait for a moment, this can not
            if (clock - rescueAt < 20f) holdoff = Math.Max(holdoff, 0.5f);
            if (hold || !TakeoffAirFree || RadioAudible || airEventPrio > 0 || pendingEvents.Count > 0 || readRendering > 0) return;
            ReadWay way = TalkWay(true);
            if (way == ReadWay.None || !SayRescue(v, way)) return;
            StopParty();
            bool ride = rescueEvent == "rescue";
            (ride ? rescueGreeted : roofGreeted).UnionWith(rescueCrew);
            // climbing in gets a line as well
            stuckCrew.UnionWith(rescueCrew);
            if (stuckShip == rescueShip.id) stuckShip = Guid.Empty;
            if (host.face != null && rescueEvent == "haven_base")
            {
                foreach (KerbalVoice k in host.roster.voices) if (rescueCrew.Contains(k.name)) host.face.HappenedTo(k, "roof");
                foreach (KerbalVoice k in host.roster.radio) if (rescueCrew.Contains(k.name)) host.face.HappenedTo(k, "roof");
            }
            if (host.face != null && ride)
            {
                foreach (KerbalVoice k in host.roster.voices) if (rescueCrew.Contains(k.name)) host.face.HappenedTo(k, "rescued");
                foreach (KerbalVoice k in host.roster.radio) if (rescueCrew.Contains(k.name)) host.face.HappenedTo(k, "rescued");
            }
            if (ride && way == ReadWay.Probe)
            {
                // the ones who wait heard nothing of that
                foundShip = rescueShip;
                foundCrew.Clear();
                foundCrew.UnionWith(rescueCrew);
                foundAt = clock;
                toldVessel = null;
            }
            rescueShip = null;
        }

        const float TellFor = 300f;     // s after a probe found them in which the crew still gets the news
        const float TellTime = 5f;      // s, a switch to another ship before that cuts the call off, so it comes again
        readonly HashSet<string> foundCrew = new HashSet<string>();
        Vessel foundShip, toldVessel, foundFor;
        float foundAt, toldAt, foundForAt;

        /// <summary>A probe found them and Mission Control only told the probe. When the player switches to somebody who waits, they get
        /// the call too.</summary>
        void TellWaiting(Vessel v, bool hold)
        {
            if (foundShip == null) return;
            if (toldVessel != null)
            {
                if (ReferenceEquals(v, toldVessel)) { if (clock - toldAt > TellTime) foundShip = null; return; }
                toldVessel = null;
            }
            if (clock - foundAt > TellFor || clock < foundAt || !foundShip.LandedOrSplashed || foundShip.RealCrew().Count > 0) { foundShip = null; return; }
            if (!ReferenceEquals(v, foundFor)) { foundFor = v; foundForAt = clock; }
            if (host.probeMode || ReferenceEquals(v, foundShip) || Waiting(v, foundCrew) == null) return;
            holdoff = Math.Max(holdoff, 0.5f);
            if (hold || clock - foundForAt < 1.5f || !TakeoffAirFree || RadioAudible || airEventPrio > 0 || pendingEvents.Count > 0 || readRendering > 0) return;
            if (TalkWay(true) == ReadWay.None || !SayEvent("rescue_empty", ReadSignal ? ReadWay.Control : ReadWay.Alone)) return;
            Log.Info("Rescue: the crew knows it now too");
            toldVessel = v;
            toldAt = clock;
            if (host.face == null) return;
            foreach (KerbalVoice k in host.roster.voices) if (foundCrew.Contains(k.name)) host.face.HappenedTo(k, "rescued");
            foreach (KerbalVoice k in host.roster.radio) if (foundCrew.Contains(k.name)) host.face.HappenedTo(k, "rescued");
        }

        const double CrashSeenAt = 2300;     // m, as far as KSP loads the ones on the ground
        const float CrashNews = 180f;        // s in which the crash is still news
        readonly HashSet<string> crashCrew = new HashSet<string>();
        Guid flown, flownEmpty, hopeShip, crashShip;     // hopeShip came down without a crew, had room and could fly
        bool crashRide;
        float hopeCheck, crashAt, crashForAt;
        Vessel crashFor;

        /// <summary>After a crash the parts and the crew are gone, so this is remembered before it.</summary>
        void NoteFlown(Vessel v)
        {
            if (v.isEVA)
            {
                if (host.roster.Own != null) { lastOutside = host.roster.Own.name; lastOutsideFrom = CraftOf(v); }
                return;
            }
            int crew = v.RealCrewCount();
            if (v.id != flown) { flown = v.id; flownEmpty = crew == 0 ? v.id : Guid.Empty; hopeCheck = -100f; }
            else if (crew > 0) flownEmpty = Guid.Empty;
            if (flownEmpty != v.id || hopeShip == v.id || !arrival.Coming || !ReferenceEquals(v, arrivalShip) || (clock - hopeCheck < 2f && clock >= hopeCheck)) return;
            hopeCheck = clock;
            try
            {
                Refuge r = ReadRefuge(v, true);
                if (r.flies && r.room > 0) hopeShip = v.id;
            }
            catch (Exception e) { Log.Exception("NoteFlown", e); }
        }

        /// <summary>A ship without a crew crashed. Kerbals on the ground close to it saw that, and maybe it came to pick them up.</summary>
        public void NoteCrash(Vessel v)
        {
            if (v == null || v.isEVA || v.id == crashShip || (v.id != flownEmpty && v.id != hopeShip)) return;
            if (v.mainBody == null || v.mainBody.isHomeWorld || FlightSampler.Height(v) > 200) return;
            try
            {
                var saw = new HashSet<string>();
                bool ride = false;
                Vector3d here = v.GetWorldPos3D();
                foreach (Vessel o in FlightGlobals.VesselsLoaded)
                {
                    if (o == null || ReferenceEquals(o, v) || !o.LandedOrSplashed || Vector3d.Distance(o.GetWorldPos3D(), here) > CrashSeenAt) continue;
                    if (!o.isEVA && o.RealCrewCount() == 0)
                    {
                        // they have another ship to go home with
                        if (o.vesselType != VesselType.Debris && o.vesselType != VesselType.Flag) { Refuge r = ReadRefuge(o, true); ride |= r.flies && r.room > 0; }
                        continue;
                    }
                    foreach (ProtoCrewMember m in o.RealCrew()) if (m != null) saw.Add(m.name);
                    if (!o.isEVA) ride |= ReadRefuge(o, true).flies;
                }
                if (saw.Count == 0) return;
                crashShip = v.id;
                crashRide = v.id == hopeShip && !ride;
                crashCrew.Clear();
                crashCrew.UnionWith(saw);
                crashAt = clock;
                crashFor = null;
                Log.Info("Rescue: an empty ship crashed near " + saw.Count + " kerbals" + (crashRide ? ", and it was their way home" : ""));
            }
            catch (Exception e) { Log.Exception("NoteCrash", e); }
        }

        /// <summary>The player is with somebody who saw the crash: one exchange about it. True while that is still to come.</summary>
        bool CrashSeen(Vessel v, bool hold)
        {
            if (crashCrew.Count == 0) return false;
            if (clock - crashAt > CrashNews || clock < crashAt) { crashCrew.Clear(); return false; }
            if (host.probeMode || v.id == crashShip || Waiting(v, crashCrew) == null) return false;
            if (!ReferenceEquals(v, crashFor)) { crashFor = v; crashForAt = clock; }
            holdoff = Math.Max(holdoff, 0.5f);
            if (hold || clock - crashForAt < 1.5f || !TakeoffAirFree || RadioAudible || airEventPrio > 0 || pendingEvents.Count > 0 || readRendering > 0) return true;
            ReadWay way = TalkWay(true);
            if (way == ReadWay.None) return true;
            if (way == ReadWay.Pair && ReadSignal && rng.NextDouble() < 0.5) way = ReadWay.Control;
            rtNumbersAt = -100f;
            string kind = crashRide ? "_ride_" : "_near_";
            if (SayEvent("rescue_crash", way, x => x.Id.Contains(kind)) && crashRide && host.face != null)
            {
                foreach (KerbalVoice k in host.roster.voices) if (crashCrew.Contains(k.name)) host.face.HappenedTo(k, "stranded");
                foreach (KerbalVoice k in host.roster.radio) if (crashCrew.Contains(k.name)) host.face.HappenedTo(k, "stranded");
            }
            crashCrew.Clear();
            return true;
        }

        /// <summary>KSP gives a kerbal outside the mission number of the ship they came out of, and saves it. So this also works
        /// after a load, when nobody saw them climb out.</summary>
        static bool CameFrom(Vessel kerbal, Vessel ship)
        {
            if (kerbal == null || ship == null || !kerbal.isEVA) return false;
            uint from = CraftOf(kerbal);
            if (from == 0) return false;
            if (ship.loaded) return ship.parts.Exists(p => p != null && p.missionID == from);
            return ship.protoVessel != null && ship.protoVessel.protoPartSnapshots.Exists(p => p != null && p.missionID == from);
        }

        string lastOutside;
        uint lastOutsideFrom;

        /// <summary>Somebody of this crew in the active vessel who waits for a ride, outside or in a ship that can not leave.</summary>
        KerbalVoice Waiting(Vessel v, HashSet<string> crew)
        {
            if (v.isEVA) return host.roster.Own != null && crew.Contains(host.roster.Own.name) ? host.roster.Own : null;
            return host.roster.voices.Find(k => k != null && CanChat(k) && crew.Contains(k.name));
        }

        void Arrives(Vessel ship, ArrivalWatch watch, float dt)
        {
            if (ship == null || ship.mainBody == null) { watch.Reset(); return; }
            if (!watch.Update(ship.LandedOrSplashed, FlightSampler.Height(ship), dt) || ship.mainBody.isHomeWorld) return;
            try { LookForCrew(ship); }
            catch (Exception e) { rescueShip = null; Log.Exception("LookForCrew", e); }
        }

        /// <summary>The player flies another ship now. One that was still coming in keeps its watch.</summary>
        void TakeArrival(Vessel v)
        {
            bool back = ReferenceEquals(v, leftShip);
            if (back || arrival.Coming)
            {
                ArrivalWatch was = arrival;
                arrival = leftArrival;
                leftArrival = was;
                leftShip = arrivalShip;
            }
            if (!back) arrival.Reset();
            arrivalShip = v;
            arrivalWorld = v.mainBody;
        }

        bool ComingIn(Vessel ship)
        {
            return ship != null && (arrival.Coming && ReferenceEquals(ship, arrivalShip) || leftArrival.Coming && ReferenceEquals(ship, leftShip));
        }

        readonly HashSet<string> leftCabin = new HashSet<string>();   // who climbed out of a cabin since the scene was loaded
        Vessel outside;
        float outsideAt;

        public void LeftCabin(string who) { if (who != null) leftCabin.Add(who); }

        /// <summary>A base that already stands there is enough too. Who came out of a cabin a moment ago knows about it and is only
        /// out for a walk. After a load that is not known, so the crew of a base can get this once.</summary>
        void RoofStands(Vessel v)
        {
            if (!ReferenceEquals(v, outside)) { outside = v; outsideAt = clock; }
            if (!v.isEVA || clock - outsideAt < 5f || !v.LandedOrSplashed || v.mainBody.isHomeWorld || InWreck(v)) return;
            KerbalVoice own = host.roster.Own;
            if (own == null || roofGreeted.Contains(own.name) || leftCabin.Contains(own.name)) return;
            Haven h = HavenNow(v);
            if ((h != Haven.Shelter && h != Haven.Dark) || havenShip == null) return;
            // their own ship is no discovery
            if (CameFrom(v, havenShip)) return;
            rescueCrew.Clear();
            rescueCrew.Add(own.name);
            // who stands next to this one hears it as well
            foreach (KerbalVoice k in host.roster.radio)
            {
                if (k == null || !k.onEva || leftCabin.Contains(k.name)) continue;
                Vessel o = VesselOf(k);
                if (o != null && !CameFrom(o, havenShip) && Vector3d.Distance(o.GetWorldPos3D(), v.GetWorldPos3D()) <= ArrivalWatch.Near) rescueCrew.Add(k.name);
            }
            rescueEvent = HavenEvent(h);
            rescueShip = havenShip;
            rescueAt = clock;
            Log.Info("Rescue: " + rescueCrew.Count + " outside with only a cabin in reach, " + rescueEvent);
        }

        /// <summary>The feeling to start with after a load for somebody who can not get home, or null.</summary>
        public string StuckMood(KerbalVoice k)
        {
            Vessel v = VesselOf(k);
            // the ship is there, but nobody told them yet. The greeting makes them happy
            if (rescueShip != null && rescueEvent == "rescue" && rescueCrew.Contains(k.name)) return "start_stuck";
            if (foundShip != null && toldVessel == null && foundCrew.Contains(k.name)) return "start_stuck";
            if (v == null || v.mainBody == null || v.mainBody.isHomeWorld || !v.LandedOrSplashed || leftCabin.Contains(k.name)) return null;
            try
            {
                if (!v.isEVA)
                {
                    Refuge own = ReadRefuge(v, true);
                    if (own.flies) return null;
                    // a cabin is a home, but not when it is their own ship that can not take off anymore
                    if (own.cabin && Lives(v, own)) return null;
                }
                Haven h = HavenNow(v);
                bool rescue = h == Haven.Ride && ComingIn(havenShip);   // it only just came down, so the greeting is still to come
                // the next look is for the active vessel again
                havenAt = -100f;
                return rescue && !ownFlies ? "start_stuck" : ownFlies || h == Haven.Ride ? null
                    : h == Haven.Shelter && !(CameFrom(v, havenShip) && !Lives(havenShip, ReadRefuge(havenShip, true))) ? "roof" : "start_stuck";
            }
            catch (Exception e) { Log.Exception("StuckMood", e); return null; }
        }

        /// <summary>A base, or a cabin that never had an engine. Not a ship that brought them there.</summary>
        static bool Lives(Vessel v, Refuge r)
        {
            return !r.engines || v.vesselType == VesselType.Base || v.vesselType == VesselType.Station || v.vesselType == VesselType.Rover;
        }

        void LookForCrew(Vessel v)
        {
            Refuge mine = ReadRefuge(v, true);
            if (mine.room < 1) return;
            HashSet<string> greeted = mine.flies ? rescueGreeted : roofGreeted;
            var found = new HashSet<string>();
            bool baseNear = false;
            Vector3d here = v.GetWorldPos3D();
            foreach (Vessel o in FlightGlobals.Vessels)
            {
                if (o == null || ReferenceEquals(o, v) || o.vesselType == VesselType.Flag || o.vesselType == VesselType.Debris || o.vesselType == VesselType.SpaceObject
                    || !ReferenceEquals(o.mainBody, v.mainBody) || !o.LandedOrSplashed) continue;
                Vector3d there = o.loaded ? o.GetWorldPos3D() : (Vector3d)o.mainBody.GetWorldSurfacePosition(o.latitude, o.longitude, o.altitude);
                double d = Vector3d.Distance(there, here);
                if (!(d <= HavenRules.Range)) continue;
                bool near = o.loaded && d <= ArrivalWatch.Near, home = o.vesselType == VesselType.Base || o.vesselType == VesselType.Station;
                if (!o.isEVA && o.vesselType != VesselType.EVA)
                {
                    Refuge r = ReadRefuge(o, true);
                    if (r.flies && r.room > 0) { Log.Info("Rescue: they already have a ship that flies"); return; }
                    baseNear |= home && near;
                    // a cabin that never had an engine is where they live
                    if (r.flies || home || !(r.engines || !r.cabin || o.vesselType == VesselType.Rover)) continue;
                }
                if (!near) continue;
                foreach (ProtoCrewMember m in o.RealCrew())
                    if (m != null && !greeted.Contains(m.name)) found.Add(m.name);
            }
            // next to a base they are out for a walk, unless they lost their ship
            if (baseNear) found.RemoveWhere(x => !stuckCrew.Contains(x));
            if (found.Count == 0) return;
            rescueCrew.Clear();
            rescueCrew.UnionWith(found);
            rescueRoom = mine.room;
            rescueEvent = mine.flies ? "rescue" : mine.power ? "haven_base" : "haven_dark";
            rescueShip = v;
            rescueAt = clock;
            Log.Info("Rescue: " + rescueCrew.Count + " waiting within 1 km, room for " + rescueRoom + ", " + rescueEvent);
        }

        /// <summary>Somebody who waits and Mission Control, about the cabin that just came down. A base without a crew says nothing,
        /// then it comes when the player switches to the one who waits.</summary>
        bool SayRoof(Vessel v, ReadWay way)
        {
            if (way == ReadWay.Probe || !host.settings.radioEnabled) return false;
            if (v.isEVA)
                return host.roster.Own != null && rescueCrew.Contains(host.roster.Own.name) && SayEvent(rescueEvent, ReadSignal ? ReadWay.Control : ReadWay.Alone);
            if (!ReferenceEquals(v, rescueShip) || !ReadSignal) return false;
            KerbalVoice waits = host.roster.radio.Find(k => k != null && CanChat(k) && rescueCrew.Contains(k.name));
            PhraseScene sc = waits != null ? PickScene(rescueEvent, null, x => x.McLines > 0) : null;
            bool ok = sc != null && EnqueueRadioScene(sc, waits, 0f);
            if (sc != null) Log.Info("Rescue: " + sc.Id + (ok ? " queued" : " not queued"));
            return ok;
        }

        /// <summary>The pilot and somebody who waits, also when the player already switched to the one who waits.</summary>
        bool SayRescue(Vessel v, ReadWay way)
        {
            if (rescueEvent != "rescue") return SayRoof(v, way);
            if (way == ReadWay.Probe) return ReferenceEquals(v, rescueShip) && SayEvent("rescue", way);
            if (!host.settings.radioEnabled) return false;
            bool there = ReferenceEquals(v, rescueShip);
            KerbalVoice pilot = (there ? host.roster.voices : host.roster.radio).Find(k => k != null && CanChat(k) && !k.onEva && k.vesselId == rescueShip.id);
            KerbalVoice waits = (there ? host.roster.radio : host.roster.voices).Find(k => k != null && CanChat(k) && rescueCrew.Contains(k.name));
            if (pilot == null)
            {
                // a probe brought it, so Mission Control talks to the one who waits
                return !there && Waiting(v, rescueCrew) != null && rescueShip.RealCrew().Count == 0
                    && SayEvent("rescue_empty", ReadSignal ? ReadWay.Control : ReadWay.Alone);
            }
            PhraseScene sc = null;
            if (there && ReadSignal && (waits == null || rng.NextDouble() < 0.25)) sc = PickScene("rescue", null, x => x.McLines > 0);
            bool ok;
            if (sc != null) ok = EnqueueRadioScene(sc, pilot, 0f);
            else
            {
                if (waits == null) return false;
                sc = PickScene("rescue", null, x => x.McLines == 0 && HasPartner(x));
                if (sc == null) return false;
                List<PhraseEntry> lines = PlayLines(sc);
                ok = lines.Count > 0 && QueueRadioChat(pilot, waits, lines);
            }
            Log.Info("Rescue: " + sc.Id + (ok ? " queued" : " not queued"));
            return ok;
        }
    }
}
