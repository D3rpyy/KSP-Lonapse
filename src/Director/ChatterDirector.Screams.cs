// The screams, gasps and whimpers. ScreamRules and GaspRules decide when, this file picks who and plays the recording with the voice profile of that
// kerbal. A probe shrieks with its own beeps.
using System;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const string ScreamKey = "scream";          // phraseKey of a channel that plays one
        const string GaspKey = "gasp";              // and of one that plays a gasp or a whimper, static does not cut those
        const float GaspGain = 0.7f;                // next to a scream
        const float JetpackAccel = 3f, JetpackSpeed = 600f;   // about what a full jetpack can do, not measured

        readonly ScreamRules screams = new ScreamRules();
        readonly ChuteWatch chutes = new ChuteWatch();
        readonly GaspRules gasps = new GaspRules();
        readonly ReliefWatch relief = new ReliefWatch();
        Vessel screamVessel;
        bool screamPartLost, gaspHardDock;
        struct ScreamTurn { public KerbalVoice who; public Scream kind; public float at, gain; }
        readonly System.Collections.Generic.List<ScreamTurn> screamTurns = new System.Collections.Generic.List<ScreamTurn>();   // in a crash everybody screams, not all in the same instant
        bool wasCertain, wasHolding;
        float probeScreamAt;                        // the next trill of a probe that keeps screaming
        const float ScreamMemory = 600f;            // s that the lines remember a scream
        readonly System.Collections.Generic.Dictionary<string, float> screamedAt = new System.Collections.Generic.Dictionary<string, float>();

        /// <summary>Somebody aboard really screamed a while ago. For the lines with screamed=1 or screamed=0.</summary>
        bool CrewScreamed
        {
            get
            {
                float at;
                foreach (KerbalVoice k in host.roster.voices)
                    if (k != null && screamedAt.TryGetValue(k.name, out at) && clock - at < ScreamMemory) return true;
                return false;
            }
        }

        /// <summary>They are about to crash and nothing helps anymore. No normal line starts now.</summary>
        bool CrashCertain { get { return screams.Certain || screams.Holding; } }

        /// <summary>From the addon: a part of the active ship was destroyed.</summary>
        public void ScreamPartLost() { screamPartLost = true; }

        /// <summary>From the addon: the ship docked much too fast.</summary>
        public void GaspHardDock() { gaspHardDock = true; }

        /// <summary>A scream sounds now. When the ship is gone, static cuts it off.</summary>
        public bool ScreamOnAir
        {
            get
            {
                foreach (VoiceChannel c in host.crew) if (c.Busy && c.phraseKey == ScreamKey) return true;
                return host.beep[1].Busy && host.beep[1].phraseKey == ScreamKey;
            }
        }

        /// <summary>A badass kerbal never screams, with the personality on.</summary>
        bool CanScream(KerbalVoice k)
        {
            return k != null && !k.away && !k.outDueToG && !(Effects && k.persona.badass);
        }

        void ScreamTick(float dt)
        {
            Vessel v = ActiveVessel;
            if (!ReferenceEquals(v, screamVessel)) { screamVessel = v; EndScreams(); wasHolding = false; screams.Reset(); chutes.Reset(); gasps.Reset(); relief.Reset(); screamPartLost = gaspHardDock = false; screamTurns.Clear(); wasCertain = false; }
            FlightSample s = host.sample;
            bool lost = screamPartLost;
            bool dock = gaspHardDock;
            screamPartLost = gaspHardDock = false;
            if (v == null) return;
            WarningInput w = host.warnings != null ? host.warnings.input : WarningInput.None;
            double wall = w.WallAhead;
            bool sky = s.atmDepth > 0;   // without air a parachute does nothing
            if (s.packed || host.railsWarp || !s.valid) chutes.Reset();
            else chutes.Update(sky && s.mainArmed, sky && s.chuteHalf, sky && s.chuteFull, s.vs, dt);
            var i = new ScreamInput
            {
                ready = host.settings.screams && s.valid && !s.packed && !host.railsWarp && host.CanStartAudio && v.vesselType != VesselType.Debris,
                down = s.landed || v.LandedOrSplashed, partLost = lost && !s.eva, plane = s.plane, air = s.atmDensity > 0,
                chuteOpen = chutes.Hope, chuteFull = chutes.Full, slows = chutes.Slows, chutePacked = s.chuteStowed && sky,
                height = s.h, vs = s.vs, gravity = s.gravity,
                side = s.rover ? 0 : Math.Sqrt(Math.Max(0, s.srfSpeed * s.srfSpeed - s.vs * s.vs)),
                stopAccel = s.eva ? (s.evaPropFrac > 0.02 ? JetpackAccel : 0) : host.stress.stopAccel,
                stopSpeed = s.eva ? JetpackSpeed * s.evaPropFrac : host.stress.stopSpeed,
                wallTime = wall,
                spinTime = s.eva ? 0 : host.stress.lossOfControlTime,
            };
            i.spinWait = i.spinTime > 0 && !host.probeMode && ScreamersRest();
            i.longWait = AlarmOnAir || MaydayWaits;
            i.stress = host.stress.stress;
            Scream kind = screams.Update(i, dt);
            // A part can break while the cabin is still falling.
            bool crashed = lost && (screams.ImpactSaid || i.down || s.h < 30);
            if (CrashCertain && !wasCertain)
            {
                Log.Info("Scream: the crash is certain, the talk stops");
                CrewTalkStops();
            }
            if (!CrashCertain && wasCertain && !i.down) screamTurns.Clear();   // saved
            wasCertain = CrashCertain;
            if (kind != Scream.None)
            {
                Log.Info("Scream: " + kind + (screams.LongSpin ? " (long spin)" : "") + " at " + s.h.ToString("0") + " m, vs " + s.vs.ToString("0.0") + ", "
                         + ScreamRules.TimeLeft(i).ToString("0.0") + " s to the ground"
                         + ", brakes " + i.stopAccel.ToString("0.0") + " m/s2, fuel for " + i.stopSpeed.ToString("0") + " m/s"
                         + (i.chuteOpen ? ", a parachute opens" : i.chuteFull ? ", hits at " + ScreamRules.ChuteSpeed(i).ToString("0") + " m/s under the parachute" : "")
                         + (wall > 0 ? ", wall in " + wall.ToString("0.0") + " s" : ""));
                if (host.probeMode) ProbeScream(kind);
                else CrewScream(kind);
            }
            if (wasHolding && !screams.Long) { screamTurns.Clear(); EndScreams(); Log.Info("Scream: it stops"); }
            wasHolding = screams.Long;
            foreach (VoiceChannel c in host.crew)
                if (HoldsScream(c) && c.speaker != null && (c.speaker.outDueToG || !host.roster.voices.Contains(c.speaker))) c.FadeOutOnce(0.3f);
            // a trill is short, so the next one follows right behind it
            if (screams.Long && kind == Scream.None && host.probeMode && i.ready && clock >= probeScreamAt && !host.beep[1].Busy)
                ProbeScream(screams.ImpactSaid ? Scream.Impact : Scream.Fall);
            if (screams.LongSpin && ScreamOnAir) holdUntil = Math.Max(holdUntil, clock + 0.5f);   // no talk through it
            ControlCalls();
            GaspTick(v, s, i, dock, dt);
            relief.Update(kind, CrashCertain || ScreamRules.Doomed(i) || i.spinTime > 0 || ScreamOnAir || screamTurns.Count > 0, !i.ready || crashed || AftermathOn || (i.down && InWreck(v)), dt);
            if (relief.Waiting) holdoff = Math.Max(holdoff, 0.5f);   // no small talk before it
            if (relief.Due) ReliefLine();
            for (int n = screamTurns.Count - 1; n >= 0; n--)
            {
                ScreamTurn turn = screamTurns[n];
                if (clock < turn.at) continue;
                VoiceChannel own = ScreamOf(turn.who);
                if (own != null && !ScreamPose.Held(own.scream)) continue;   // the short one first, then the long one right behind it
                screamTurns.RemoveAt(n);
                if (own != null)
                {
                    // one scream that goes on until the crash
                    if (turn.kind == Scream.Impact) own.scream = Scream.Impact;
                    continue;
                }
                if (host.CanStartAudio && !turn.who.outDueToG) PlayScream(turn.kind, turn.who, turn.gain);
            }
        }

        const float ControlPause = 1f;              // s between two calls of Mission Control
        float controlCallAt = -1f;
        bool controlOverScreams;                    // what is queued now is Mission Control, and it talks through the screams

        static bool ControlPart(UttKind k) { return IsMcItem(k) || k == UttKind.BedStop; }

        /// <summary>The crew only screams from here on. Mission Control finishes what it is saying.</summary>
        void CrewTalkStops()
        {
            // also a mayday (AlarmOnAir), nobody calls that in with seconds to go
            if (!host.control.Busy) { PreemptChatter(false); return; }
            foreach (VoiceChannel c in host.crew) if (!c.intercom && !HoldsScream(c)) c.FadeOutOnce(0.15f);
            // the rest of this call stays, up to the first answer of the crew
            int rest = 0;
            while (rest < count && ControlPart(queue[(head + rest) % Capacity].who)) rest++;
            for (; count > rest; count--)
            {
                Utterance u = queue[(head + count - 1) % Capacity];
                u.speaker = null;
                u.entry = null;
            }
            ResetChat();
            DropPendingCallout("they scream");
            controlOverScreams = count > 0;
        }

        /// <summary>Mission Control keeps calling them while they scream.</summary>
        void ControlCalls()
        {
            if (!screams.Holding) { controlCallAt = -1f; return; }
            // first it has to hear them
            if (controlCallAt < 0f) controlCallAt = clock + 1.2f + host.LightDelay;
            if (host.control.Busy || (controlOverScreams && count > 0)) { controlCallAt = Math.Max(controlCallAt, clock + ControlPause); return; }
            if (clock < controlCallAt || !CrashCertain || !ReadSignal || InBlackoutPhase) return;
            controlCallAt = clock + 2f;
            if (count > 0) ClearQueue();   // talk from before the screams
            bool ok;
            PhraseScene sc;
            if (host.probeMode)
            {
                sc = PickProbe("probe_scream_mc", null);
                ok = sc != null && EnqueueProbeScene(sc, 0f, true);
            }
            else
            {
                sc = PickScene("scream_mc", null, x => x.Lines.Count == 1 && x.McLines == 1);
                ok = sc != null && EnqueueRadioScene(sc, null, 0f);
            }
            controlOverScreams = ok;
            Log.Info("Scream: Mission Control calls, " + (sc == null ? "no line" : sc.Id + (ok ? "" : " not queued")));
        }

        static bool HoldsScream(VoiceChannel c) { return c.Busy && !c.FadingOut && c.phraseKey == ScreamKey && ScreamPose.Held(c.scream); }

        /// <summary>The channel this kerbal screams on now, or null.</summary>
        VoiceChannel ScreamOf(KerbalVoice k)
        {
            foreach (VoiceChannel c in host.crew)
                if (c.Busy && !c.FadingOut && c.phraseKey == ScreamKey && ReferenceEquals(c.speaker, k)) return c;
            return null;
        }

        /// <summary>The long screams fade out.</summary>
        void EndScreams()
        {
            foreach (VoiceChannel c in host.crew) if (HoldsScream(c)) c.FadeOutOnce(0.35f);
            if (wasHolding && host.beep[1].Busy && host.beep[1].phraseKey == ScreamKey) host.beep[1].FadeOutOnce(0.2f);
        }

        /// <summary>That was scary. In the cabin or to Mission Control, and a probe beeps about it.</summary>
        void ReliefLine(bool survived = false)
        {
            if (radioSilent || host.ModHoldsAir || MaydayWaits || !TakeoffAirFree || airEventPrio > 0 || pendingEvents.Count > 0) return;
            Settings cfg = host.settings;
            bool ok = false;
            PhraseScene sc = null;
            if (host.probeMode)
            {
                if (cfg.radioEnabled && ProbeLink && !ProbeAsleep) sc = PickProbe("probe_scare_over", null);
                ok = sc != null && EnqueueProbeScene(sc, 0.2f);
            }
            else
            {
                KerbalVoice pilot, other;
                bool cabin = CockpitPair(out pilot, out other) && host.IntercomOn && !host.evaMode;
                bool radio = cfg.radioEnabled && !InBlackoutPhase;
                // with a badass and somebody else, the badass jokes about it or the other one tells Mission Control
                bool mixed = cabin && pilot.BadassEffective != other.BadassEffective, joke = !radio || rng.NextDouble() < 0.5;
                if (mixed && pilot.BadassEffective != joke) { KerbalVoice k = pilot; pilot = other; other = k; }
                rtNumbersAt = -100f;   // after_spin and after_fall
                opens = pilot;
                try
                {
                    sc = PickScene("scare_over", null, x => (x.IsIntercom ? cabin && SuitsPair(x, pilot, other) : radio) &&
                        x.Id.Contains("scare_over_crash_") == survived);
                }
                finally { opens = null; }
                if (sc != null && sc.IsIntercom)
                {
                    var lines = PlayLines(sc);
                    // forced: the stress is still high, and that would end a normal chat
                    ok = lines.Count > 0 && QueueChatTurns(pilot, other, lines, lines.Count, null, true);
                }
                else ok = sc != null && EnqueueRadioScene(sc, null, 0.2f);
            }
            if (!survived) relief.Done();
            else if (ok) holdoff = Math.Max(holdoff, 10f);
            Log.Info("Scream: it went well, " + (sc == null ? "no line" : sc.Id + (ok ? " queued" : " not queued")));
        }

        void GaspTick(Vessel v, FlightSample s, ScreamInput ship, bool dock, float dt)
        {
            ship.ready &= !s.eva;   // there is no cabin to hear it in
            bool silent = Idle && !IntercomAudible && !AlarmOnAir && !MaydayWaits;
            Scream kind = gasps.Update(new GaspInput
            {
                ship = ship, screamed = ScreamOnAir, hardDock = dock, stall = host.warnings != null && host.warnings.Stalled, silent = silent, stress = host.stress.stress,
                engineOut = s.engineOut || (s.plane && s.planeEngineOut),
                wreck = AftermathOn && !OnlyDamaged && aftermath.Kind != AftermathKind.Loss && ship.down && InWreck(v),
            }, dt);
            if (kind == Scream.None) return;
            Log.Info("Scream: " + kind + " at " + s.h.ToString("0") + " m, vs " + s.vs.ToString("0.0") + ", stress " + host.stress.stress.ToString("0.00"));
            if (AlarmOnAir) return;
            if (host.probeMode) { ProbeGasp(kind); return; }
            KerbalVoice k = PickGasper(kind);
            if (k == null) { Log.Info("Scream: nobody has a " + kind); return; }
            PlayScream(kind, k);
        }

        /// <summary>A badass gasps like everybody else, but never whimpers.</summary>
        KerbalVoice PickGasper(Scream kind)
        {
            Predicate<KerbalVoice> ok = k => (kind == Scream.Gasp ? k != null && !k.away && !k.outDueToG : CanScream(k)) && !Talks(k)
                                             && cool.Ready("gasp:" + k.CooldownKey, clock, Math.Max(Tu.screamCooldown, GaspRules.SameKerbal));
            KerbalVoice nervous = rng.NextDouble() < (kind == Scream.Whimper ? 0.8 : 0.5)
                ? KerbalVoice.PickWithTrait(host.roster.voices, null, null, rng, k => ok(k) && k.persona.nervous) : null;
            return nervous ?? KerbalVoice.PickWithTrait(host.roster.voices, null, null, rng, ok);
        }

        internal bool Talks(KerbalVoice k)
        {
            if (k == null) return false;
            if (host.calloutCh != null && host.calloutCh.Busy && ReferenceEquals(host.calloutCh.speaker, k)) return true;
            foreach (VoiceChannel c in host.crew) if (c.Busy && ReferenceEquals(c.speaker, k)) return true;
            return false;
        }

        /// <summary>Somebody aboard would scream, but all of them just did. The spin scream then waits and does not skip a turn.</summary>
        bool ScreamersRest()
        {
            bool any = false;
            foreach (KerbalVoice k in host.roster.voices)
            {
                if (!CanScream(k)) continue;
                if (cool.Ready("scream:" + k.CooldownKey, clock, Tu.screamCooldown)) return false;
                any = true;
            }
            return any;
        }

        KerbalVoice PickScreamer()
        {
            // whoever calls the mayday finishes it
            Predicate<KerbalVoice> ok = k => CanScream(k) && (!AlarmOnAir || !Talks(k)) && (cool.Ready("scream:" + k.CooldownKey, clock, Tu.screamCooldown));
            KerbalVoice nervous = rng.NextDouble() < 0.6 ? KerbalVoice.PickWithTrait(host.roster.voices, null, null, rng, k => ok(k) && k.persona.nervous) : null;
            return nervous ?? KerbalVoice.PickWithTrait(host.roster.voices, null, null, rng, ok);
        }

        /// <summary>Debug tab: everybody aboard makes this sound now, to look at their faces without a crash.</summary>
        public string TestScream(Scream kind)
        {
            if (!host.CanStartAudio) return "gate " + host.gateReason;
            if (host.probeMode) { if (ScreamPose.IsScream(kind)) ProbeScream(kind); else ProbeGasp(kind); return "probe"; }
            screamTurns.Clear();
            foreach (VoiceChannel c in host.crew) if (c.Busy && c.scream != Scream.None) c.FadeOutOnce(0.05f);
            int n = 0;
            foreach (KerbalVoice k in host.roster.voices)
                if (k != null && !k.away && !k.outDueToG && n < host.crew.Length)
                    screamTurns.Add(new ScreamTurn { who = k, kind = kind, gain = 0.6f, at = clock + 0.15f * n++ });
            return n + " kerbals";
        }

        void CrewScream(Scream kind)
        {
            if (kind != Scream.Fall && kind != Scream.Impact)
            {
                KerbalVoice k = PickScreamer();
                if (k == null) Log.Info("Scream: nobody screams");
                else PlayScream(kind, k);
                return;
            }
            // Everybody aboard. A badass stays cool until the last second, then that one screams too.
            screamTurns.Clear();
            var all = new System.Collections.Generic.List<KerbalVoice>();
            foreach (KerbalVoice k in host.roster.voices)
                if (k != null && !k.away && !k.outDueToG && (kind == Scream.Impact || CanScream(k))) all.Insert(rng.Next(all.Count + 1), k);
            if (all.Count == 0) { Log.Info("Scream: nobody screams"); return; }
            int most = Math.Min(all.Count, host.crew.Length);
            // together they are not much louder than one
            float gain = 1f / (float)Math.Pow(most, 0.35);
            for (int n = 0; n < most; n++)
                screamTurns.Add(new ScreamTurn { who = all[n], kind = kind, gain = gain, at = clock + (n == 0 ? 0f : U(0.03f, kind == Scream.Impact ? 0.3f : 0.7f)) });
        }

        bool PlayScream(Scream kind, KerbalVoice k, float gain = 1f)
        {
            Settings cfg = host.settings;
            // in a blackout only the cabin hears it
            bool small = kind == Scream.Gasp || kind == Scream.Whimper;   // only for the cabin, except after a crash
            bool radio = cfg.radioEnabled && !radioSilent && !InBlackoutPhase && (!small || (kind == Scream.Whimper && gasps.Survivors));
            if (!radio && (!host.IntercomOn || host.evaMode)) return false;
            AudioClip clip = ClipLibrary.Next(ScreamRules.Folder(kind, k.isFemale), rng);
            if (clip == null) return false;
            // the own line or the scream before this one ends here
            VoiceChannel c = null;
            foreach (VoiceChannel own in host.crew) if (own.Busy && ReferenceEquals(own.speaker, k)) c = own;
            if (c != null && !ScreamPose.Held(kind)) return false;
            c = c ?? FreeCrewChannel();
            if (c == null && kind == Scream.Impact)
                foreach (VoiceChannel x in host.crew) if (x.phraseKey != ScreamKey) { c = x; break; }
            if (c == null) { Log.Info("Scream: no free channel"); return false; }
            Tuning tu = Tu;
            float gs = host.stress.gStrain;
            // the profile of the kerbal, and a little different every time because there are only a few recordings
            float pitch = CrewPlaybackPitch(k, k.Pitch, k.sk, gs, true) * U(0.96f, 1.04f);
            c.SetPreset(!radio, tu, SuitRadio(k), k.isFemale);
            c.Play(clip, DcMath.CrewVolume(1f) * DcMath.PanicClipGain * (small ? GaspGain : gain), pitch, screams.Long && ScreamPose.Held(kind), 0f);
            c.recordedPanic = true;
            c.scream = kind;
            c.speaker = k;
            c.boost = VoiceBoost * cfg.screamVolume;
            c.compressor = cfg.voiceCompressor;
            c.phraseKey = small ? GaspKey : ScreamKey;
            c.tremRate = k.tremRate;
            if (radio) { c.SetCrewFilters(1f, k.timbre, gs, tu); ApplyProfile(c); StartCrewBed(); }
            else if (c.radioFx) { RadioFxFilters(c, k, gs, tu); StartCrewBed(); }
            else c.SetIntercomFilters(k.timbre, gs, tu);
            cool.Stamp((small ? "gasp:" : "scream:") + k.CooldownKey, clock);
            if (!small) screamedAt[k.name] = clock;
            StampLine(k, radio);
            float said = Math.Min(c.duration, 2.5f);   // a long one mostly ends earlier than its recording
            holdUntil = Math.Max(holdUntil, clock + said + 0.5f);
            if (cfg.subtitles && host.subtitles != null) host.subtitles.Show(k.displayName, ScreamRules.Subtitle(kind), said);
            lastLine = k.displayName + ": " + ScreamKey + " " + kind;
            Audit.Add("crew " + lastLine);
            Log.Info("Scream from " + k.displayName + ": " + c.clipName + ", pitch " + pitch.ToString("0.00"));
            return true;
        }

        /// <summary>A short startled chirp, or a slow and low one that sounds sad.</summary>
        void ProbeGasp(Scream kind)
        {
            VoiceChannel b = host.beep[1];
            if (!ProbeLink || ProbeAsleep || !host.settings.radioEnabled || radioSilent || b.Busy) return;
            bool gasp = kind == Scream.Gasp;
            AudioClip clip = host.settings.beepsEnabled ? VoiceClip(host.probeVoice, gasp ? "curious" : "sleepy") : null;
            string text = gasp ? "[beeps, startled]" : "[beeps sadly]";
            if (clip == null) { ShowProbeSubtitle(host.ProbeDisplayName, text, 2.5f); return; }
            RadioProfile p = Profile;
            b.SetBand(p.HighPassHz, p.LowPassHz);
            b.Play(clip, 0.6f, gasp ? 1.4f : 0.85f, false, 0f);
            b.probeBeep = true;
            b.phraseKey = GaspKey;
            b.dropout = host.Dropout;
            StartProbeCarrier();
            holdUntil = Math.Max(holdUntil, clock + b.duration + 0.5f);
            ShowProbeSubtitle(host.ProbeDisplayName, text, b.duration + 1f);
            Log.Info("Scream from the probe: " + kind + ", " + b.clipName);
        }

        /// <summary>The trills follow each other several times a second. They share one subtitle, or they push the lines of
        /// Mission Control off the screen.</summary>
        void ShowPanic(string who, float seconds)
        {
            if (host.settings.subtitles && host.subtitles != null) host.subtitles.ShowCount(who, "[beeps in panic]", seconds, true);
        }

        /// <summary>The scared trill of the probe, higher and broken up. The closer to the ground the worse.</summary>
        void ProbeScream(Scream kind)
        {
            if (!ProbeLink || ProbeAsleep || !host.settings.radioEnabled || radioSilent) return;
            VoiceChannel b = host.beep[1];
            if (b.Busy && b.phraseKey == ScreamKey && !b.FadingOut && kind == Scream.Impact)
            {
                // the same scream goes on, only higher and more broken up
                b.src.pitch = 1.5f;
                b.dropout = Math.Max(b.dropout, 0.6f);
                return;
            }
            if (b.Busy && kind != Scream.Impact) return;
            probeScreamAt = clock + 2.5f;
            string who = host.ProbeDisplayName;
            AudioClip clip = host.settings.beepsEnabled ? VoiceClip(host.probeVoice, ProbeRules.ScaredMood) : null;
            if (clip == null) { ShowPanic(who, 2.5f); return; }
            RadioProfile p = Profile;
            b.SetBand(p.HighPassHz, p.LowPassHz);
            b.Play(clip, 0.8f, kind == Scream.Impact ? 1.5f : kind == Scream.Fall ? 1.35f : 1.25f, false, 0f);
            probeScreamAt = 0f;
            b.probeBeep = true;
            b.phraseKey = ScreamKey;
            b.baseDistortion = 0.3f;
            b.dropout = Math.Max(host.Dropout, kind == Scream.Impact ? 0.6f : 0.25f);
            StartProbeCarrier();
            holdUntil = Math.Max(holdUntil, clock + b.duration + 0.5f);
            ShowPanic(who, b.duration + 1f);
            Log.Info("Scream from the probe: " + b.clipName);
        }
    }
}
