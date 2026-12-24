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
            if (!InWreck(v)) return Math.Max(1, v.GetCrewCount());
            int n = 0;
            List<Vessel> loaded = FlightGlobals.VesselsLoaded;
            for (int i = 0; i < loaded.Count; i++)
            {
                Vessel o = loaded[i];
                if (o != null && (o.isEVA ? InWreck(o) : ReferenceEquals(o, v) || PieceOfWreck(o))) n += o.GetCrewCount();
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
            foreach (ProtoCrewMember m in v.GetVesselCrew()) if (m != null) wreckCrew.Remove(m.name);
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
            if (!v.isEVA)
            {
                if (!ReferenceEquals(v, arrivalShip)) TakeArrival(v);
                if (!ReferenceEquals(v.mainBody, arrivalWorld)) { arrivalWorld = v.mainBody; arrival.OtherBody(); }
                Arrives(v, arrival, dt);
            }
            // the player often switches to the ones who wait before the ship stands still
            else if (arrival.Coming) Arrives(arrivalShip, arrival, dt);
            if (leftArrival.Coming) Arrives(leftShip, leftArrival, dt);
            if (rescueShip == null) RoofStands(v);
            if (rescueShip == null) return;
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
            rescueShip = null;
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
            rescueCrew.Clear();
            rescueCrew.Add(own.name);
            // who stands next to this one hears it as well
            foreach (KerbalVoice k in host.roster.radio)
            {
                if (k == null || !k.onEva || leftCabin.Contains(k.name)) continue;
                Vessel o = VesselOf(k);
                if (o != null && Vector3d.Distance(o.GetWorldPos3D(), v.GetWorldPos3D()) <= ArrivalWatch.Near) rescueCrew.Add(k.name);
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
            if (v == null || v.mainBody == null || v.mainBody.isHomeWorld || !v.LandedOrSplashed || leftCabin.Contains(k.name)) return null;
            try
            {
                if (!v.isEVA)
                {
                    Refuge own = ReadRefuge(v, true);
                    if (own.cabin || own.flies) return null;
                }
                Haven h = HavenNow(v);
                bool rescue = h == Haven.Ride && ComingIn(havenShip);   // it only just came down, so the greeting is still to come
                // the next look is for the active vessel again
                havenAt = -100f;
                return rescue && !ownFlies ? "start_stuck" : ownFlies || h == Haven.Ride ? null : h == Haven.Shelter ? "roof" : "start_stuck";
            }
            catch (Exception e) { Log.Exception("StuckMood", e); return null; }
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
                foreach (ProtoCrewMember m in o.GetVesselCrew())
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
                KerbalVoice own = host.roster.Own;
                return v.isEVA && own != null && rescueCrew.Contains(own.name) && rescueShip.GetVesselCrew().Count == 0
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
