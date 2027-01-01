// An experiment that is reset. The data is thrown away, so nobody talks about the result. The crew says that it was reset
// (trigger science_talk or chat with on=reset), a probe gets probe.science_reset. A restored experiment goes the same way with
// on=restore, see ChatterDirector.EvaScience.cs.
//
// KSP has no event for a reset. The experiments of the active vessel are looked at a few times per second: an experiment that
// lost its data was reset, unless the data was sent, went to a lab or was put somewhere else in the ship.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float ResetLook = 0.25f;
        /// <summary>Several resets this close together get one talk.</summary>
        const float ResetQuiet = 1f;
        /// <summary>A reset that could not be told by then is old news.</summary>
        const float ResetMaxWait = 25f;
        /// <summary>At most one talk in this many seconds, whatever the radio amount is.</summary>
        const float ResetGap = 30f;

        readonly Dictionary<ModuleScienceExperiment, string> dataIn = new Dictionary<ModuleScienceExperiment, string>();
        readonly List<ModuleScienceExperiment> dataGone = new List<ModuleScienceExperiment>();
        readonly HashSet<string> dataSent = new HashSet<string>();
        readonly List<string> resets = new List<string>();
        Vessel dataVessel;
        float resetLookAt, resetAt, resetTryAt, resetSaidAt = -999f;

        static FieldInfo resettingField;
        static bool resettingRead;

        /// <summary>KSP is busy resetting this experiment. It first closes the doors of a goo canister or a materials bay and only
        /// then drops the data, so until then the data looks kept.</summary>
        internal static bool Resetting(object container)
        {
            var m = container as ModuleScienceExperiment;
            if (m == null) return false;
            if (!resettingRead)
            {
                resettingRead = true;
                resettingField = typeof(ModuleScienceExperiment).GetField("resettingExperiment", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (resettingField == null) Log.Info("Science: KSP does not tell when it resets an experiment, a slow reset may still get a talk");
            }
            return resettingField != null && (bool)resettingField.GetValue(m);
        }

        void ScienceResetTick()
        {
            try
            {
                LookForResets();
                TellResets();
            }
            catch (Exception e) { resets.Clear(); restored.Clear(); Log.Exception("Science reset", e); }
        }

        void LookForResets()
        {
            if (clock < resetLookAt) return;
            resetLookAt = clock + ResetLook;
            Vessel v = ActiveVessel;
            // another ship: what happened to the data of the old one is not known
            if (!ReferenceEquals(v, dataVessel)) { dataVessel = v; dataIn.Clear(); dataSent.Clear(); resets.Clear(); usedUp.Clear(); restored.Clear(); }
            if (v == null) return;
            List<Vessel> ships = DataVessels(v);
            dataGone.Clear();
            foreach (var kv in dataIn)
                if (kv.Key == null || !ships.Contains(kv.Key.vessel) || !HasData(kv.Key)) dataGone.Add(kv.Key);
            foreach (ModuleScienceExperiment m in dataGone)
            {
                string id = dataIn[m];
                dataIn.Remove(m);
                // a part that broke off or was destroyed is no reset. An experiment that can run once is used up after sending.
                if (m == null || !ships.Contains(m.vessel) || m.Inoperable || usedUp.Contains(m) || !ByHand(m, v)) continue;
                if (dataSent.Contains(id) || ships.Exists(s => StillThere(s, id))) continue;
                Log.Info("Science: " + id + " was reset");
                if (!resets.Contains(id)) resets.Add(id);
                resetAt = clock;
            }
            foreach (Vessel ship in ships) foreach (ModuleScienceExperiment m in ship.FindPartModulesImplementing<ModuleScienceExperiment>())
            {
                NoteUsedUp(m, v);
                if (Resetting(m)) continue;
                ScienceData[] d = m.GetData();
                if (d != null && d.Length > 0 && d[0] != null) dataIn[m] = d[0].subjectID;
            }
        }

        static bool HasData(ModuleScienceExperiment m)
        {
            ScienceData[] d = m.GetData();
            return d != null && d.Length > 0;
        }

        /// <summary>The data is in a lab, in another part of the ship, or an antenna may be sending it.</summary>
        static bool StillThere(Vessel v, string id)
        {
            foreach (IScienceDataTransmitter t in v.FindPartModulesImplementing<IScienceDataTransmitter>())
                if (t != null && t.IsBusy()) return true;
            foreach (ModuleScienceLab l in v.FindPartModulesImplementing<ModuleScienceLab>())
                if (l.ExperimentData != null && l.ExperimentData.Contains(id)) return true;
            foreach (IScienceDataContainer c in v.FindPartModulesImplementing<IScienceDataContainer>())
            {
                if (Resetting(c)) continue;
                ScienceData[] data = c.GetData();
                if (data != null) foreach (ScienceData d in data) if (d != null && d.subjectID == id) return true;
            }
            return false;
        }

        void TellResets()
        {
            if ((resets.Count == 0 && restored.Count == 0) || clock < resetTryAt) return;
            resetTryAt = clock + 0.5f;
            bool again = restored.Count > 0;    // the better news goes first
            List<string> what = again ? restored : resets;
            float since = clock - (again ? restoredAt : resetAt);
            if (since > ResetMaxWait || clock - resetSaidAt < ResetGap || !RuntimeOn || !host.settings.runtimeScience || !host.settings.eventScience
                || radioSilent || !host.settings.radioEnabled || Somber || (AftermathOn && !OnlyDamaged)) { what.Clear(); return; }
            if (since < ResetQuiet || ResultsDialogOpen || sciBatch != null || sciPhase != SciPhase.None || runtimeChatPending) return;
            var b = new SciBatch { first = clock, last = clock, body = BodyName, dataSent = 0 };
            foreach (string id in what) { b.subjects.Add(id); b.amounts.Add(0f); }
            if (host.probeMode ? ProbeReset(b) : CrewReset(b, again ? "restore" : "reset"))
            {
                Log.Info("Science: talk about " + b.subjects.Count + (again ? " restored" : " reset") + " experiment(s)");
                resetSaidAt = clock;
                what.Clear();
            }
        }

        bool CrewReset(SciBatch b, string topic)
        {
            KerbalVoice k = ScienceKerbal();
            if (k == null) return false;
            SciBatch many = b.subjects.Count > 1 ? b : null;
            if (!McUnreachable && host.signal.connected)
            {
                sciSentNow = 0;   // Mission Control has no data, so it says nothing about points
                try { return ScienceTalk(topic, b.subjects[0], 0f, b.body, k, many); }
                finally { sciSentNow = double.NaN; }
            }
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]> { { "exp", ExpNames(b.subjects[0]) } };
            if (many != null) BatchValues(b, nums, names);
            KerbalVoice partner = PartnerOf(k);
            ScienceChatStarting();
            bool ok = EventChat(topic, k, partner, names, ScienceChatQueued, nums)
                      || (partner != null && EventChat(topic, k, null, names, ScienceChatQueued, nums));
            if (!ok) ScienceChatFailed();
            return ok;
        }

        bool ProbeReset(SciBatch b)
        {
            Vessel v = ActiveVessel;
            if (v == null || !ProbeLink) return false;
            var nums = new Dictionary<string, double>();
            var names = new Dictionary<string, string[]>();
            CollectValues(v, SituationOf(v) ?? "other", nums, names);
            BatchValues(b, nums, names);
            return ContextExchange("science-reset", "Datos de {exp_list} borrados. Listo para repetir.", "{exp_list} data cleared. Ready to go again.",
                "bored", nums, names, true);
        }
    }
}
