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
        float aliveFor;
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
            try
            {
                foreach (ConfigNode n in node.GetNodes("TRIP"))
                {
                    var values = new List<KeyValuePair<string, string>>();
                    foreach (ConfigNode.Value v in n.values) values.Add(new KeyValuePair<string, string>(v.name, v.value));
                    Trip t = Trip.FromValues(values);
                    if (t == null) continue;
                    if (t.how == TripEnd.Open) { if (book.Find(t.key) == null) book.open.Add(t); }
                    else if (book.done.Count < FlightLogBook.MaxDone) book.done.Add(t);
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
            if (settled || HighLogic.LoadedSceneIsFlight) return;
            aliveFor += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (aliveFor < SettleTime) return;
            settled = true;
            try { Settle(); }
            catch (Exception e) { Log.Exception("FlightLogModule.Settle", e); }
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
