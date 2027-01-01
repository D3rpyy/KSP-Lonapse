// The talk in a rover. RoverReader sees what happens on the drive and RoverPace decides how much is said about it.
// The road and the small talk stay between the driver and the passengers. Mission Control only joins when they set off, for
// trouble, for the distance and when they arrive. The lines are the events rover_* in Phrases/Crew/rover.tsv and probe_rover*
// in Phrases/Probe/rover.tsv.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float RoadWait = 5f, RoverWait = 25f;    // s for free air. A bump is old news after a few seconds
        const float PlaceWait = 45f;

        readonly RoverPace roverPace = new RoverPace();
        RoverRecord roverShip;
        string roverEvent;
        RoverMoment roverMoment;
        float roverAt;
        bool roverDrove, roverMark;     // roverMark: a distance waits for its turn
        int roverPlace;

        static bool IsRoad(RoverMoment m)
        {
            return m == RoverMoment.Bump || m == RoverMoment.Jump || m == RoverMoment.Slope || m == RoverMoment.Fast || m == RoverMoment.Slide || m == RoverMoment.Idle;
        }

        static string RoverEventOf(RoverMoment m)
        {
            switch (m)
            {
                case RoverMoment.Go: return "rover_go";
                case RoverMoment.Bump: return "rover_bump";
                case RoverMoment.Jump: return "rover_jump";
                case RoverMoment.Slope: return "rover_slope";
                case RoverMoment.Fast: return "rover_fast";
                case RoverMoment.Slide: return "rover_slide";
                case RoverMoment.Wheel: return "rover_wheel";
                case RoverMoment.Fixed: return "rover_fixed";
                case RoverMoment.Rolled: return "rover_rolled";
                case RoverMoment.Upright: return "rover_upright";
                case RoverMoment.Mark: return "rover_mark";
            }
            return null;
        }

        /// <summary>The topic of probe_rover for a moment on the road.</summary>
        static string RoadTopic(RoverMoment m)
        {
            return m == RoverMoment.Jump ? "air" : m == RoverMoment.Slope ? "tilt" : m.ToString().ToLowerInvariant();
        }

        const double RoverNear = 500;       // m, somebody who fell off still talks about the rover
        Vessel placeVessel, lastRover;
        int placeParts;

        /// <summary>Not for a rocket or a lander stage with the type Rover while it flies.</summary>
        bool RoverNow { get { return host.rover != null && host.rover.watch.IsRover && host.sample.rover; } }

        /// <summary>Tells the tables which small talk fits here.</summary>
        void PlaceTick()
        {
            Vessel v = ActiveVessel;
            bool rover = RoverNow;
            if (rover) lastRover = v;
            else if (host.evaMode && v != null && lastRover != null && lastRover.loaded) rover = (lastRover.CoMD - v.CoMD).sqrMagnitude < RoverNear * RoverNear;
            DialogueTable.InRover = rover;
            int parts = v != null && v.parts != null ? v.parts.Count : 0;
            if (ReferenceEquals(v, placeVessel) && parts == placeParts) return;
            placeVessel = v;
            placeParts = parts;
            DialogueTable.OpenSeats = SeatedKerbal.AllOf(v);
        }

        /// <summary>A kerbal in a command seat has a helmet on and no cabin around it, so the intercom is its suit radio.</summary>
        bool SuitRadio(KerbalVoice k)
        {
            if (host.settings.intercomRadioFx || DialogueTable.OpenSeats) return true;
            ProtoCrewMember pcm;
            return k != null && SeatedKerbal.Find(k.name, out pcm) != null;
        }

        bool SitsInRover(KerbalVoice k)
        {
            if (k == null || k.onEva) return false;
            Vessel v = FlightGlobals.VesselsLoaded.Find(x => x != null && x.id == k.vesselId);
            if (v != null && ReferenceEquals(v, ActiveVessel)) return RoverNow;
            return v != null && v.vesselType == VesselType.Rover;
        }

        void RoverValues(Dictionary<string, double> nums)
        {
            RoverReader r = host.rover;
            nums["fell"] = seatFalls.Off.Count;
            nums["falls"] = seatFalls.Count;
            if (r == null) return;
            RoverWatch w = r.watch;
            nums["rover"] = RoverNow ? 1 : 0;
            if (!w.IsRover && !host.evaMode) return;
            // the distance that was reached and not the one of now, a line is filled in a moment later
            nums["drive_km"] = w.LastMark;
            nums["jump_s"] = Math.Floor(w.LastJump);
            nums["wheels_broken"] = w.Broken;
            nums["rover_said"] = roverPace.Said + 1;
            nums["uphill"] = w.Uphill ? 1 : 0;
            nums["arrive_kind"] = roverPlace;
        }

        readonly SeatFalls seatFalls = new SeatFalls();
        public bool SeatFallTalk { get { return host.settings.roverTalk && seatFalls.Recent(clock); } }

        /// <summary>From the addon: somebody fell off a command seat, or got in one.</summary>
        public void NoteSeat(Part kerbal, string name, bool fell)
        {
            if (lastRover == null || !lastRover.loaded || (lastRover.CoMD - (Vector3d)kerbal.transform.position).sqrMagnitude > 100 * 100) return;
            if (fell)
            {
                seatFalls.Fell(name, clock);
                Log.Info("Rover: " + name + " fell off, fall " + seatFalls.Count + ", roughest so far " + (host.rover != null ? host.rover.watch.Roughest : 0).ToString("0.0"));
            }
            else if (seatFalls.BackIn(name) && host.settings.roverTalk && !host.probeMode) { boarded = name; seatAt = clock; }
        }
        float seatAt = -1f;

        void FallTick(bool hold, bool on)
        {
            // the roster and the active vessel need a moment after somebody got in
            if (seatAt >= 0f && clock - seatAt > 2f)
            {
                seatAt = -1f;
                if (on && !host.evaMode && roverEvent == null) RoverSoon("rover_seat", RoverMoment.None);
            }
            if (!seatFalls.Due(clock) || !on || hold || AftermathOn || Somber || host.railsWarp || !TakeoffAirFree || RadioAudible || airEventPrio > 0) return;
            if (SayFall()) { seatFalls.Spoke(clock); holdoff = Math.Max(holdoff, 6f); }
        }

        /// <summary>kerbal_a is always the one who fell, kerbal_b fell too or is still in the seat.</summary>
        bool SayFall()
        {
            if (host.probeMode) return SayEvent("rover_fall", ReadWay.Probe);
            if (!host.CanStartAudio || !host.settings.radioEnabled || radioSilent) return false;
            KerbalVoice a = null, b = null, own = host.roster.Own;
            foreach (string name in seatFalls.Off)
            {
                KerbalVoice k = host.roster.Find(name);
                if (k == null || !CanChat(k)) continue;
                if (a == null) a = k;
                else if (ReferenceEquals(k, own)) { b = a; a = k; }
                else if (b == null) b = k;
            }
            if (a == null) return false;
            if (b == null && lastRover != null)
            {
                Predicate<KerbalVoice> seated = k => k != null && !k.onEva && k.vesselId == lastRover.id && !ReferenceEquals(k, a) && CanChat(k);
                b = host.roster.voices.Find(seated) ?? host.roster.radio.Find(seated);
            }
            rtNumbersAt = -100f;
            PhraseScene sc = null;
            bool control = ReadSignal && host.roster.voices.Contains(a) && (b == null || rng.NextDouble() < 0.4);
            if (control) sc = PickScene("rover_fall", null, x => x.McLines > 0);
            if (sc == null && b != null) sc = PickScene("rover_fall", null, x => x.McLines == 0 && HasPartner(x));
            if (sc == null) sc = PickScene("rover_fall", null, x => x.McLines == 0 && x.Lines.Count == 1);
            if (sc == null) return false;
            List<PhraseEntry> l = PlayLines(sc);
            bool ok = HasPartner(sc) ? l.Count > 0 && QueueRadioChat(a, b, l) : EnqueueRadioScene(sc, a, 0f);
            Log.Info("Rover talk: rover_fall " + sc.Id + (ok ? " queued" : " not queued"));
            return ok;
        }

        void RoverSoon(string ev, RoverMoment m)
        {
            roverEvent = ev;
            roverMoment = m;
            roverAt = clock;
        }

        /// <summary>Every frame. hold: something else has the air.</summary>
        void RoverTick(bool hold)
        {
            RoverReader r = host.rover;
            Vessel v = ActiveVessel;
            if (r == null || v == null) return;
            bool on = host.probeMode ? host.settings.probeRover : host.settings.roverTalk;
            FallTick(hold, on);
            if (r.FixedOutside)
            {
                r.FixedOutside = false;
                roverPace.Solved();
                if (on && host.evaMode) RoverSoon("rover_fixed", RoverMoment.Fixed);
            }
            if (!ReferenceEquals(r.watch.Record, roverShip))
            {
                roverShip = r.watch.Record;
                roverDrove = roverMark = false;
                roverPace.Reset();
                if (roverMoment != RoverMoment.Fixed || !host.evaMode) roverEvent = null;
            }
            roverPace.Pause = Tu.roverMomentCooldown;
            RoverWatch w = r.watch;
            bool mute = !on || host.railsWarp || AftermathOn || InWreck(v) || Somber;
            if (w.Driving != roverDrove)
            {
                roverDrove = w.Driving;
                if (roverDrove) roverPace.NewDrive(clock, rng.NextDouble()); else roverPace.EndDrive();
            }
            while (r.Moments.Count > 0) RoverHappened(r.Moments.Dequeue(), mute);
            if (r.Arrived != 0)
            {
                roverPlace = r.Arrived;
                r.Arrived = 0;
                if (!mute && w.IsRover && !w.Rolled && (roverEvent == null || IsRoad(roverMoment))) RoverSoon(r.ArrivedBack ? "rover_back" : "rover_arrive", RoverMoment.None);
            }
            if (mute) { roverEvent = null; return; }

            bool trouble = w.Rolled ? roverPace.About == RoverMoment.Rolled : w.Broken > 0 && roverPace.About == RoverMoment.Wheel;
            if (roverEvent == null && trouble && roverPace.Again(clock)) RoverSoon(RoverEventOf(roverPace.About), roverPace.About);
            if (roverEvent == null && roverMark) { roverMark = false; if (!trouble) RoverSoon("rover_mark", RoverMoment.Mark); }
            bool free = !hold && TakeoffAirFree && !RadioAudible && airEventPrio == 0;
            if (roverEvent == null)
            {
                // no jokes with a broken wheel, and nobody chats while the rover stands still
                if (!free || !w.IsRover || !w.Driving || !roverPace.TalkDue(clock) || w.Rolled || w.Broken > 0 || host.sample.srfSpeed < 1 || !host.sample.landed
                    || CriticalNow || host.stress.stress > Tu.intercomMaxStress) return;
                bool said = SayRover("rover_talk", false);
                roverPace.SpokeTalk(clock, rng.NextDouble());
                if (said) holdoff = Math.Max(holdoff, 8f);
                return;
            }
            bool road = IsRoad(roverMoment);
            if (clock - roverAt > (road ? RoadWait : roverMoment == RoverMoment.None ? PlaceWait : RoverWait))
            {
                Log.Info("Rover talk: " + roverEvent + " dropped, no free air");
                roverEvent = null;
                return;
            }
            holdoff = Math.Max(holdoff, 0.5f);
            if (!free) return;
            string ev = roverEvent;
            RoverMoment m = roverMoment;
            bool troubleNow = m == RoverMoment.Wheel || m == RoverMoment.Rolled;
            rtNumbersAt = -100f;
            // the first and the last time about the same trouble Mission Control is there, in between it is theirs
            if (!SayRover(ev, !road && !(troubleNow && roverPace.Said == 1))) return;
            roverEvent = null;
            roverMoment = RoverMoment.None;
            rtNumbersAt = -100f;
            if (road) roverPace.SpokeRoad(clock, rng.NextDouble());
            else if (troubleNow) roverPace.SpokeTrouble(clock, rng.NextDouble(), true);
            else roverPace.Later(clock, rng.NextDouble());
            holdoff = Math.Max(holdoff, 6f);
        }

        void RoverHappened(RoverMoment m, bool mute)
        {
            if (m == RoverMoment.Fixed || m == RoverMoment.Upright) roverPace.Solved();
            if (mute) return;
            if (IsRoad(m))
            {
                if (m == RoverMoment.Idle && !host.probeMode) return;      // a crew that stands still has its normal talk
                if (roverEvent != null || !roverPace.RoadFree(clock)) return;
                if (!host.probeMode) { RoverSoon(RoverEventOf(m), m); return; }
                string topic = RoadTopic(m);
                Log.Info("Probe rover moment: " + topic);
                EventRequest e = EventWatchers.Make(ProbeRules.RoverEvent, "calm", topic, host.sample.body, false, 10f, EventPriority.Soi);
                e.bodyName = Names.OfBody(ActiveVessel.mainBody);
                PlayEvent(e);
                roverPace.SpokeRoad(clock, rng.NextDouble());
                return;
            }
            if ((m == RoverMoment.Wheel || m == RoverMoment.Rolled) && !roverPace.Start(m)) return;
            if (m == RoverMoment.Mark && roverEvent != null) { roverMark = true; return; }
            RoverSoon(RoverEventOf(m), m);
        }

        /// <summary>True when it was queued. control: Mission Control may answer, when there is a signal.</summary>
        bool SayRover(string ev, bool control)
        {
            ReadWay way = TalkWay();
            if (way == ReadWay.None) return false;
            if (way == ReadWay.Pair && control && ReadSignal) way = ReadWay.Control;
            // somebody alone does not call Mission Control about a bump
            if (way == ReadWay.Control && !control) { if (readPilot == null || !CanChat(readPilot)) return false; way = ReadWay.Alone; }
            Predicate<PhraseScene> only = null;
            if (!control) only = x => x.IsIntercom;
            return SayEvent(ev, way, only);
        }
    }
}
