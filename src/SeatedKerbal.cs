// Kerbals in an external command seat.
//
// MouthDriver and FaceDriver find a kerbal's model in two places: the IVA model (ProtoCrewMember.KerbalRef) of the
// active vessel's crew, or the root part of a loaded vessel of type EVA. A kerbal sitting in a command seat is neither.
// Its kerbalEVA part is coupled into the seat's vessel, so it is ordinary vessel crew without a KerbalRef, and its
// vessel is not an EVA vessel. Find() covers that case: the loaded part that carries a KerbalEVA module and has the
// named kerbal as its crew.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    internal static class SeatedKerbal
    {
        /// <summary>The kerbal's own part (the kerbalEVA model) in a loaded vessel, or null. Never throws.</summary>
        public static Part Find(string name, out ProtoCrewMember pcm)
        {
            pcm = null;
            try
            {
                if (string.IsNullOrEmpty(name)) return null;
                Vessel active = FlightGlobals.ActiveVessel;
                Part p = InVessel(active, name, out pcm);
                if (p != null) return p;
                List<Vessel> loaded = FlightGlobals.VesselsLoaded;
                if (loaded == null) return null;
                for (int i = 0; i < loaded.Count; i++)
                {
                    Vessel v = loaded[i];
                    if (ReferenceEquals(v, active)) continue;
                    p = InVessel(v, name, out pcm);
                    if (p != null) return p;
                }
            }
            catch (Exception e) { Log.Exception("SeatedKerbal.Find", e); }
            pcm = null;
            return null;
        }

        private static Part InVessel(Vessel v, string name, out ProtoCrewMember pcm)
        {
            pcm = null;
            if (v == null || !v.loaded || v.parts == null) return null;
            List<Part> parts = v.parts;
            for (int i = 0; i < parts.Count; i++)
            {
                Part p = parts[i];
                if (p == null || p.protoModuleCrew == null) continue;
                List<ProtoCrewMember> crew = p.protoModuleCrew;
                for (int j = 0; j < crew.Count; j++)
                {
                    if (crew[j] == null || crew[j].name != name) continue;
                    // only a kerbal's own part has the EVA model, a pod with this crew member has an IVA instead
                    if (p.FindModuleImplementing<KerbalEVA>() == null) return null;
                    pcm = crew[j];
                    return p;
                }
            }
            return null;
        }
    }
}
