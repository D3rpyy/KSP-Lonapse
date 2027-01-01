using System;

namespace Lonapse
{
    // Real danger: no jokes, no small news, and the worst problem first. See DangerWatch.
    public partial class ChatterDirector
    {
        readonly DangerWatch danger = new DangerWatch();

        void DangerTick(float dt)
        {
            FlightSample s = host.sample;
            StressModel st = host.stress;
            bool was = danger.On;
            bool starts = danger.Update(new DangerInput
            {
                valid = s.valid && !s.eva && !s.packed && !AftermathOn, landed = s.landed, engineOut = s.engineOut, vs = s.vs,
                panic = KerbalVoice.AnyPanic(host.roster.voices), fuelFear = st.fuelFear,
                ground = st.comp[StressModel.Ground], spin = st.comp[StressModel.Spin], heat = st.comp[StressModel.Heat],
            }, dt);
            if (starts)
            {
                Log.Info("Danger: " + (danger.Cause ?? "panic") + ", no jokes and small news waits");
                if (HasChatItems()) DropChat("danger");
            }
            else if (was && !danger.On) Log.Info("Danger is over");
            if (!danger.Spins) spinTold = false;
        }

        const float SpinNews = 2f;   // s, a quick turn or a flick roll is no news
        bool spinTold;

        /// <summary>Every frame. The first words about a spin come at once, because the normal talk can be half a minute away. After
        /// that the normal talk goes on about it. hold: something else has the air.</summary>
        void SpinNewsTick(bool hold)
        {
            FlightSample s = host.sample;
            if (spinTold || danger.Cause != "spin" || danger.CauseTime < SpinNews || hold || airEventPrio > 0 || ScreamOnAir || s.rover && !s.roverFlies) return;
            if (!host.settings.radioEnabled || radioSilent) return;
            if (host.probeMode) { ProbeSpinNews(); return; }
            if (!CauseFresh("spin")) { spinTold = true; return; }   // the normal talk was first
            KerbalVoice sp = PickRested();
            if (sp == null) return;
            spinTold = true;
            PhraseScene sc = PickSpinScene(sp, s.heli);
            if (sc != null) PreemptChatter(false);
            bool ok = sc != null && EnqueueRadioScene(sc, sp, 0f);
            Log.Info("Spin: " + (ok ? sc.Id + " (" + sp.displayName + ")" : "no line fits"));
            if (!ok) return;
            NoteCause(sc);
            StampBadass(sp);
            holdoff = Math.Max(holdoff, 4f);
        }

        /// <summary>The voice can be calm still when the spin has just begun, but the line never is.</summary>
        PhraseScene PickSpinScene(KerbalVoice sp, bool heli)
        {
            string band = BandOf(sp, host.stress.stress);
            if (band == KerbalVoice.BandNames[0]) band = "tense";
            bool link = host.signal.connected && !McUnreachable;
            Predicate<PhraseScene> fits = x => x.Cause == "spin" && !x.IsIntercom && x.GenderOk(sp.isFemale) && FitsSpeaker(x, sp) && (link || x.McLines == 0);
            Predicate<PhraseScene> own = x => fits(x) && x.Lines[0].Asks("heli=1");
            PhraseScene sc = heli && rng.NextDouble() < 0.6 ? PickCore("chatter", band, "spin", false, own) : null;
            if (sc == null) sc = PickCore("chatter", band, "spin", false, fits);
            if (sc == null && band == "panic") sc = PickCore("chatter", "tense", "spin", false, fits);
            return sc;
        }

        void ProbeSpinNews()
        {
            Settings cfg = host.settings;
            if (!cfg.probeStressTalk || !cfg.probePetTalk || !host.signal.connected || ProbeAsleep || probeContextPending || !AirFree) return;
            spinTold = true;
            PhraseScene sc = PickProbeCause(ProbeRules.StressEvent, "spin", x => x.Cause == "spin" && ProbeRules.SceneFits(ProbeRules.ShapeOf(x), false, true));
            bool ok = EnqueueProbeScene(sc, 0f);
            Log.Info("Spin: " + (ok ? sc.Id + " (probe)" : "no probe line fits"));
            if (ok) holdoff = Math.Max(holdoff, 4f);
        }
    }
}
