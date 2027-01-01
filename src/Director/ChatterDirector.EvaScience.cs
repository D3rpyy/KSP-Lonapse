// Science with the hands: a kerbal outside who runs an experiment of a ship, restores one that was used up, or opens the EVA
// science kit.
//
// On EVA the kerbal is the active vessel and the ship is not, so everything that looks for science data has to look at the ships
// around the kerbal too. KSP has no event for a restore. It only lets a kerbal on EVA with the reset skill (a scientist) do it, and
// then Inoperable goes back to false.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        /// <summary>m from the kerbal to a part. KSP lets a kerbal use an experiment from about 1.5 m, measured to the nearest side of it
        /// and not to its middle.</summary>
        const float HandsReach = 8f;
        /// <summary>A ship experiment that is run from outside mostly gets a talk about that, else one about the experiment.</summary>
        const double OutsideShare = 0.65;

        readonly HashSet<ModuleScienceExperiment> usedUp = new HashSet<ModuleScienceExperiment>();
        readonly List<string> restored = new List<string>();
        float restoredAt;

        static FieldInfo evaActField;
        static bool evaActRead;

        /// <summary>The vessels that can hold the data of what v does: v itself, and for a kerbal outside the ships nearby.</summary>
        internal static List<Vessel> DataVessels(Vessel v)
        {
            var all = new List<Vessel>();
            if (v == null) return all;
            all.Add(v);
            if (!v.isEVA) return all;
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
            {
                if (o == null || ReferenceEquals(o, v) || o.isEVA || o.vesselType == VesselType.Flag) continue;
                if (Vector3d.Distance(o.GetWorldPos3D(), v.GetWorldPos3D()) <= ShipRange) all.Add(o);
            }
            return all;
        }

        /// <summary>The active vessel did this to the experiment: it is a part of it, or the kerbal outside is right beside it.</summary>
        static bool ByHand(ModuleScienceExperiment m, Vessel v)
        {
            if (ReferenceEquals(m.vessel, v)) return true;
            return v.isEVA && m.part != null && UnityEngine.Vector3.Distance(m.part.transform.position, v.transform.position) <= HandsReach;
        }

        /// <summary>Per look: an experiment that was used up and works again was restored.</summary>
        void NoteUsedUp(ModuleScienceExperiment m, Vessel v)
        {
            if (m.Inoperable) { usedUp.Add(m); return; }
            if (!usedUp.Remove(m) || !v.isEVA || !ByHand(m, v)) return;
            dataIn.Remove(m);   // KSP resets it as well, and that is not news of its own
            Log.Info("Science: " + m.experimentID + " was restored");
            if (!restored.Contains(m.experimentID)) restored.Add(m.experimentID);
            restoredAt = clock;
        }

        /// <summary>The kerbal outside ran an experiment of a ship, not one of their own (a report, a sample, the kit).</summary>
        static bool RanFromOutside(Vessel v, string subjectId, string topic)
        {
            if (v == null || !v.isEVA || Array.IndexOf(EvaScience, topic) >= 0 || topic == "asteroidsample" || topic == "cometsample") return false;
            string id = RuntimeLines.ExperimentId(subjectId);
            foreach (ModuleScienceExperiment m in v.FindPartModulesImplementing<ModuleScienceExperiment>())
                if (string.Equals(m.experimentID, id, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>{eva_kit}: what the kerbal does with the EVA science kit. 1 golf, 2 a frozen banana, 3 a part that spins in space,
        /// 0 when it is not known (another mod may add its own).</summary>
        static int EvaKit(Vessel v)
        {
            if (v == null || !v.isEVA) return 0;
            try
            {
                if (!evaActRead)
                {
                    evaActRead = true;
                    evaActField = typeof(ModuleScienceExperiment).GetField("validEvaSituation", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (evaActField == null) Log.Info("Science: KSP does not tell what a kerbal does with the science kit");
                }
                if (evaActField == null) return 0;
                foreach (ModuleScienceExperiment m in v.FindPartModulesImplementing<ModuleScienceExperiment>())
                {
                    if (!string.Equals(m.experimentID, "evaScience", StringComparison.OrdinalIgnoreCase)) continue;
                    var act = evaActField.GetValue(m) as ModuleScienceExperiment.EVASituation;
                    string name = act != null ? act.KerbalAction : null;
                    return name == "PlayGolf" ? 1 : name == "Banana" ? 2 : name == "Dzhanibekov" ? 3 : 0;
                }
            }
            catch (Exception e) { Log.Debug("EVA science kit: " + e.Message); }
            return 0;
        }
    }
}
