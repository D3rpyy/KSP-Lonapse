// The cockpit computer of a plane: reads the vessel, asks PlaneWarnings what to say and plays it.
// Own sounds of the player in GameData/LonapseCustom/Warnings replace the ones of Lonapse.
using System;
using System.Collections.Generic;
using System.IO;
using ModuleWheels;
using UnityEngine;

namespace Lonapse
{
    public sealed class CockpitWarnings
    {
        public const string CustomFolder = "LonapseCustom/Warnings";
        private const string Speaker = "Cockpit";     // speaker label of the subtitles
        private const string OwnPrefix = ClipLibrary.Prefix + "warnings/";
        internal const int SceneryMask = 1 << 15;      // terrain, KSC buildings and statics, the layer KSP measures height on
        private const float HoldAfter = 1.5f;         // s the crew and Mission Control wait after a warning

        public readonly VoiceChannel voice, shaker;
        public readonly PlaneWarnings rules = new PlaneWarnings();
        private readonly PlaneWarnings unheard = new PlaneWarnings();   // with the warnings switched off the crew still feels a stall
        public bool Stalled { get { return rules.Stalled || unheard.Stalled; } }
        public WarningInput input = WarningInput.None;
        private readonly LonapseAddon host;
        private PlaneWarning playing;
        private float holdLeft, boost = 1f;

        private Vessel vessel;
        private int partCount = -1;
        private float scanLeft, lookLeft;
        private double drop, restHeight = double.NaN;
        private readonly List<ModuleWheelDeployment> gear = new List<ModuleWheelDeployment>();
        private readonly List<ModuleEngines> engines = new List<ModuleEngines>();
        private readonly HashSet<Guid> companions = new HashSet<Guid>();
        private bool companionsKnown;

        public CockpitWarnings(LonapseAddon host, Transform parent)
        {
            this.host = host;
            voice = new VoiceChannel(parent, "cockpitWarning", ChannelKind.Sfx, 30, 10f, 22000f, 0f, false);
            shaker = new VoiceChannel(parent, "stallRattle", ChannelKind.Sfx, 35, 10f, 22000f, 0f, false);
        }

        /// <summary>A warning sounds or just did: no other talk starts.</summary>
        public bool HoldsAir { get { return holdLeft > 0f; } }

        public void Reset()
        {
            rules.Reset();
            unheard.Reset();
            vessel = null;
            input = WarningInput.None;
            lookLeft = 0f;
            partCount = -1;
            playing = PlaneWarning.None;
            holdLeft = 0f;
            restHeight = double.NaN;
            companions.Clear();
            companionsKnown = false;
            voice.FadeOutOnce(0.1f);
            shaker.FadeOutOnce(0.1f);
        }

        public void Update(Vessel v, ref FlightSample s, bool inIva, float dt, float realDt)
        {
            Settings cfg = host.settings;
            holdLeft = Math.Max(0f, holdLeft - realDt);
            if (!voice.Busy) playing = PlaneWarning.None;
            voice.userGain = shaker.userGain = cfg.warningVolume / Settings.SfxVolumeDefault;
            boost = PlaneWarnings.Boost(host.gameGain);
            if (!ReferenceEquals(v, vessel)) { Reset(); vessel = v; }

            // the radio of the plane (PlaneTick) uses the same readings, so they go on with the warnings switched off
            if (host.railsWarp || v == null || !s.valid || !(s.plane || (s.planeCraft && !(s.atmDepth > 0))) || !Read(v, ref s, dt))
            {
                input = WarningInput.None;
                lookLeft = 0f;   // the next reading looks ahead right away
            }
            rules.Feet = cfg.heightsInFeet;
            bool on = cfg.cockpitWarnings && host.CanStartSounds && input.plane;
            PlaneWarning say = rules.Update(on ? input : WarningInput.None, dt, realDt, playing);

            unheard.Update(on ? WarningInput.None : input, dt, realDt, PlaneWarning.None);

            // the rules run on outside the cockpit too, so nothing old is said on the way back in
            bool heard = on && (inIva || !cfg.warningsIvaOnly);
            // a late burn is planned and gets a countdown, and without fuel pulling up is no help. The crew talks then
            if (host.director != null && host.director.GroundIsKnown && say != PlaneWarning.None) say = PlaneWarning.None;
            // without air somebody reads the landing step by step, then the heights are theirs
            bool read = host.director != null && host.director.LandingRead;
            if ((!cfg.heightCallouts || read) && say >= PlaneWarning.Height500) say = PlaneWarning.None;
            if (heard && say != PlaneWarning.None) Play(say);
            else if (!heard) voice.FadeOutOnce(0.1f);

            if (heard && rules.Rattle)
            {
                if (!shaker.Busy || shaker.FadingOut)
                {
                    AudioClip c = Find(PlaneWarnings.RattleFile);
                    if (c != null) { shaker.Play(c, 0.7f * boost, 1f, true, 0.03f); Log.Info("Cockpit warning: stall rattle"); Subtitle(PlaneWarnings.RattleSubtitle, 1f); }
                }
                holdLeft = Math.Max(holdLeft, HoldAfter);
            }
            else shaker.FadeOutOnce(0.12f);
        }

        private void Play(PlaneWarning w)
        {
            AudioClip c = Find(PlaneWarnings.FileName(w));
            if (c == null) return;
            voice.Play(c, boost, 1f, false, 0f);
            playing = w;
            Subtitle(PlaneWarnings.Subtitle(w, rules.Feet), c.length);
            holdLeft = c.length + HoldAfter;
            Log.Info("Cockpit warning: " + w + " at " + input.height.ToString("0") + " m, vs " + input.vs.ToString("0.0") + ", speed "
                     + input.speed.ToString("0") + ", alpha " + input.alpha.ToString("0") + ", bank " + input.bank.ToString("0")
                     + ", gear " + input.gear);
        }

        private void Subtitle(string text, float seconds)
        {
            if (host.settings.subtitles && host.subtitles != null) host.subtitles.ShowInPlace(Speaker, text, seconds);
        }

        private AudioClip Find(string name)
        {
            GameDatabase db = GameDatabase.Instance;
            if (db == null || name == null) return null;
            string own = CustomFolder + "/" + name;
            if (db.ExistsAudioClip(own)) return db.GetAudioClip(own);
            string url = OwnPrefix + name + (name == PlaneWarnings.RattleFile ? "" : host.EnglishActive ? "_en" : "_lo");
            if (db.ExistsAudioClip(url)) return db.GetAudioClip(url);
            Log.WarnOnce("warning-clip:" + url, "Cockpit warning has no sound: " + url);
            return null;
        }

        /// <summary>Makes the folder for own sounds with a short readme and opens it.</summary>
        public static void OpenCustomFolder()
        {
            try
            {
                string dir = Path.Combine(KSPUtil.ApplicationRootPath, "GameData/" + CustomFolder);
                Directory.CreateDirectory(dir);
                string readme = Path.Combine(dir, "readme.txt");
                if (!File.Exists(readme))
                {
                    var names = new List<string>();
                    foreach (PlaneWarning w in Enum.GetValues(typeof(PlaneWarning))) if (w != PlaneWarning.None) names.Add(PlaneWarnings.FileName(w));
                    names.Add(PlaneWarnings.RattleFile);
                    File.WriteAllText(readme, "Put your own cockpit warning sounds here, as .wav or .ogg. Restart KSP after a change.\n"
                        + "A file replaces the whole sound of Lonapse, the beep and the voice. Leave one out to keep ours.\n\nFile names:\n  "
                        + string.Join("\n  ", names.ToArray()) + "\n\nstall_rattle plays in a loop. The heights are in meters, or in feet when you chose that in the Sound tab.\n");
                }
                Application.OpenURL(new Uri(Path.GetFullPath(dir)).AbsoluteUri);
            }
            catch (Exception e) { Log.Warn("Could not open the folder for own warning sounds: " + e.Message); }
        }

        // ---------------------------------------------------------------- reading the vessel

        private bool Read(Vessel v, ref FlightSample s, float dt)
        {
            try
            {
                Transform t = v.ReferenceTransform;
                if (t == null || v.mainBody == null) return false;
                Vector3 up = (Vector3)v.upAxis, vel = (Vector3)v.srf_velocity;
                bool ground = FlightPhaseClassifier.OnGround((PhaseSituation)s.situation);
                scanLeft -= dt;
                if (v.parts.Count != partCount || scanLeft <= 0f) Scan(v, up);

                // KSP measures from the root part. Standing still on the wheels tells exactly how far that is off the ground.
                // A ship on rails can be moved anywhere (an air launch, a spawn by another mod), so what it stood on is forgotten
                if (s.packed) restHeight = double.NaN;
                else if (ground && s.srfSpeed < 1 && input.gear != GearState.Up)
                {
                    double h = FlightSampler.Height(v);
                    if (PlaneWarnings.RestHeightValid(h, drop)) restHeight = h;
                }

                WarningInput i = input;
                i.plane = true;
                i.ready = !s.packed && !s.eva && v.loaded;
                i.onGround = ground;
                i.inAir = s.atmDepth > 0 && s.alt < s.atmDepth;
                i.overWater = v.mainBody.ocean && v.terrainAltitude < 0;
                i.chute = s.chuteOpen;
                i.reentry = s.classifiedPhase == FlightPhase.Reentry;
                i.height = Math.Max(0, FlightSampler.Height(v) - (double.IsNaN(restHeight) ? drop : restHeight));
                i.vs = s.vs;
                i.speed = s.srfSpeed;
                i.mach = s.mach;
                double r = v.mainBody.Radius + s.alt;
                i.gravity = v.mainBody.gravParameter / (r * r);
                i.load = s.g * 9.81 / Math.Max(0.1, i.gravity);

                // a plane is controlled along its nose (up), with its belly forward
                float pitch = Vector3.Dot(t.up, up);
                i.noseUp = pitch > 0.7f;
                i.alpha = Math.Atan2(Vector3.Dot(vel, t.forward), Vector3.Dot(vel, t.up)) * 180 / Math.PI;
                i.bank = Math.Abs(pitch) > 0.7f ? 0 : Math.Abs(Math.Atan2(Vector3.Dot(t.right, up), Vector3.Dot(-t.forward, up)) * 180 / Math.PI);
                i.controlPoint = t.GetInstanceID();
                i.gear = ReadGear();
                i.rotorLift = s.heli || s.rotorLift && s.rotorUpright || RotorReader.EnginesLift(v, engines);
                i.thrustLift = ThrustUp(up) / Math.Max(0.01, (double)v.totalMass * i.gravity);

                lookLeft -= dt;
                if (lookLeft <= 0f)
                {
                    lookLeft = 0.25f;
                    i.wallTime = LookAhead(v, up, vel);
                    i.trafficNear = LookForTraffic(v);
                }
                input = i;
                return true;
            }
            catch (Exception e) { Log.Exception("CockpitWarnings.Read", e); return false; }
        }

        private void Scan(Vessel v, Vector3 up)
        {
            if (partCount != v.parts.Count) restHeight = double.NaN;
            partCount = v.parts.Count;
            scanLeft = 1f;
            gear.Clear();
            engines.Clear();
            drop = 0;
            bool far = false, wheels = false;
            Vector3 root = v.vesselTransform.position;
            var legs = new List<ModuleWheelDeployment>();
            foreach (Part p in v.parts)
            {
                if (p == null) continue;
                drop = Math.Max(drop, Vector3.Dot(up, root - p.transform.position));
                far |= p.Modules.Contains("FARWingAerodynamicModel") || p.Modules.Contains("FARControllableSurface");
                ModuleWheelBase wheel = p.FindModuleImplementing<ModuleWheelBase>();
                bool leg = wheel != null && wheel.wheelType == WheelType.LEG;
                wheels |= wheel != null && !leg;
                foreach (PartModule m in p.Modules)
                {
                    ModuleEngines e = m as ModuleEngines;
                    if (e != null) engines.Add(e);
                    ModuleWheelDeployment d = m as ModuleWheelDeployment;
                    if (d != null) (leg ? legs : gear).Add(d);
                }
            }
            // landing legs only count on a craft that has no wheels at all
            if (!wheels) gear.AddRange(legs);
            input.farWings = far;
        }

        /// <summary>Up only when every retractable wheel is in. Fixed wheels alone are None.</summary>
        private GearState ReadGear()
        {
            int n = 0;
            foreach (ModuleWheelDeployment d in gear)
            {
                if (d == null || d.fsm == null) continue;
                n++;
                if (d.fsm.CurrentState == d.st_deployed || d.fsm.CurrentState == d.st_deploying) return GearState.Down;
            }
            return n > 0 ? GearState.Up : GearState.None;
        }

        private double ThrustUp(Vector3 up)
        {
            double sum = 0;
            foreach (ModuleEngines e in engines)
            {
                if (e == null || !(e.finalThrust > 0f) || e.thrustTransforms == null || e.thrustTransforms.Count == 0) continue;
                double dir = 0;
                foreach (Transform t in e.thrustTransforms) if (t != null) dir -= Vector3.Dot(t.forward, up);
                sum += e.finalThrust * dir / e.thrustTransforms.Count;
            }
            return Math.Max(0, sum);
        }

        /// <summary>Seconds until the flight path meets a slope or a wall. Flat ground is a landing, the sink rate covers it.</summary>
        private static double LookAhead(Vessel v, Vector3 up, Vector3 vel)
        {
            float speed = vel.magnitude;
            RaycastHit hit;
            if (speed < 40f || !Physics.Raycast(v.CoM, vel, out hit, Math.Min(8000f, speed * 9f), SceneryMask)) return double.PositiveInfinity;
            return Vector3.Dot(hit.normal, up) > 0.9f ? double.PositiveInfinity : hit.distance / speed;
        }

        private bool LookForTraffic(Vessel v)
        {
            bool near = false;
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
            {
                if (o == null || ReferenceEquals(o, v) || o.LandedOrSplashed || o.isEVA) continue;
                if (o.vesselType == VesselType.Debris || o.vesselType == VesselType.SpaceObject || o.vesselType == VesselType.Unknown
                    || o.vesselType == VesselType.Flag) continue;
                Vector3 d = o.CoM - v.CoM, dv = (Vector3)(o.srf_velocity - v.srf_velocity);
                // dropped from this plane, or flying along since the start: a companion until it is 1 km away
                if (d.magnitude > 1000f) companions.Remove(o.id);
                else if (!companionsKnown || d.magnitude < 100f) companions.Add(o.id);
                if (!companions.Contains(o.id) && PlaneWarnings.Closing(d.x, d.y, d.z, dv.x, dv.y, dv.z)) near = true;
            }
            companionsKnown = true;
            return near;
        }
    }
}
