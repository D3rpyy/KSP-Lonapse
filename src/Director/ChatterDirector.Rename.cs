// The vessel gets a new name in flight: the crew or Mission Control says the old and the new one, and a probe gets an
// exchange of its own. It goes through the queue of the mod events, so it waits for free air. The lines are in
// Phrases/Crew/events.tsv (lonapse.renamed) and Phrases/Probe/reports.tsv (probe.renamed).
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const string RenamedEvent = "lonapse.renamed";
        readonly RenameWatch renames = new RenameWatch();
        string renamedFrom;   // the old name of the last rename, for when it is renamed again before anyone spoke

        void RenameTick()
        {
            Vessel v = ActiveVessel;
            if (v == null || v.isEVA || !renames.Update(clock, v.id, Names.Of(v), v.parts.Count)) return;
            Remember("named");
            string old = modQueue.Cancel(RenamedEvent) && renamedFrom != null ? renamedFrom : renames.Old;
            if (old == renames.New) { Log.Info("Vessel renamed back before anyone spoke"); return; }
            renamedFrom = old;
            // a | in a name would split it in two languages
            var names = new Dictionary<string, string> { { "x_old", old.Replace('|', ' ') }, { "x_new", renames.New.Replace('|', ' ') } };
            string why = OfferModEvent(RenamedEvent, v, null, null, names);
            Log.Info("Vessel renamed" + (why == null ? "" : ", not played: " + why));
        }

        string givenFrom, given;

        /// <summary>The name the player gave this ship in flight, null when it still has the one from the hangar or no voice can
        /// say it. A probe then goes by it, "HECS" would sound like somebody else.</summary>
        public string GivenName
        {
            get
            {
                Vessel v = ActiveVessel;
                if (v == null || v.isEVA || !Known("named")) return null;
                string full = Names.Of(v);
                if (full != givenFrom)
                {
                    givenFrom = full;
                    given = full.StartsWith("#", StringComparison.Ordinal) || RuntimeLines.VesselSpeakable(full) == null ? null : RuntimeLines.CleanName(full);
                }
                return given;
            }
        }

        /// <summary>The probe's name as the voice says it, and as it is written.</summary>
        string[] ProbeNames()
        {
            string clean = RuntimeLines.CleanName(host.ProbeDisplayName), spoken = RuntimeSpeech.Respell(RuntimeLines.VesselSpeakable(clean) ?? clean);
            RuntimeSpeech.Written(spoken, clean);
            return new[] { spoken, clean };
        }

        bool ProbeRenamed(ModData d)
        {
            Vessel v = ActiveVessel;
            if (v == null) return false;
            var nums = new Dictionary<string, double>(); var names = new Dictionary<string, string[]>();
            CollectValues(v, SituationOf(v) ?? "other", nums, names);
            foreach (var kv in d.names) names[kv.Key] = kv.Value;
            names["probe"] = ProbeNames();
            return ContextExchange("renamed", "Nombre nuevo recibido, sonda.", "New name received, probe.", "curious", nums, names, false);
        }
    }
}
