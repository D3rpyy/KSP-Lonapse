// The player gives the vessel a new name in flight. Pure C#, for the offline tests.
using System;

namespace Lonapse
{
    /// <summary>Watches the name of the active vessel. KSP also renames a vessel by itself when it docks, undocks or loses
    /// parts, so a new name around a change of parts or right after a switch is no news.</summary>
    public sealed class RenameWatch
    {
        /// <summary>The name has to stay this long, so a corrected typo gives one reaction.</summary>
        public const double Settle = 2;
        /// <summary>After another vessel or other parts, seconds in which a new name is taken without a word.</summary>
        public const double Quiet = 3;

        private Guid id;
        private int parts;
        private string name, from;
        private double changedAt, quietUntil;

        public string Old { get; private set; }
        public string New { get; private set; }

        /// <summary>True once when the player renamed the vessel, with the names in Old and New.</summary>
        public bool Update(double now, Guid vessel, string vesselName, int partCount)
        {
            if (vessel != id || name == null)
            {
                id = vessel; name = vesselName; parts = partCount; from = null;
                quietUntil = now + Quiet;
                return false;
            }
            if (partCount != parts) { parts = partCount; quietUntil = now + Quiet; }
            if (vesselName != name)
            {
                if (now >= quietUntil) { if (from == null) from = name; changedAt = now; }
                else from = null;
                name = vesselName;
            }
            if (from == null || now - changedAt < Settle) return false;
            Old = from; New = name; from = null;
            return Old != New;
        }
    }
}
