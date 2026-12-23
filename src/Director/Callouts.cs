// One-word crew callouts (staging, parachutes): shared cooldown and parachute grouping. Pure C#, tested offline.
#if !DC_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Reflection;
#endif

namespace Lonapse
{
    public enum ChuteCallout { None, Semi, Full, Drogue }

    /// <summary>Half is the small first opening that waits for the ground to come closer.</summary>
    public enum ChuteState { None, Stowed, Half, Full, Cut }

    public static class ChuteNames
    {
        /// <summary>A drogue chute by its part name or title: the stock radialDrogue and parachuteDrogue, and mod parts
        /// with drogue in the name or title (RealChute, Kerbalism ...).</summary>
        public static bool IsDrogue(string name, string title)
        {
            return (name != null && name.IndexOf("drogue", System.StringComparison.OrdinalIgnoreCase) >= 0)
                   || (title != null && title.IndexOf("drogue", System.StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>RealChute can put any chute in any part, so there the size tells it: much smaller than the largest one on the
        /// ship. 0 for a chute without a size.</summary>
        public static bool IsDrogue(string name, string title, double size, double largest)
        {
            return IsDrogue(name, title) || (size > 0 && size < largest * 0.4);
        }

        /// <summary>The name of a state in KSP, RealChute or the RealChute in FAR.</summary>
        public static ChuteState State(string name)
        {
            switch (name)
            {
                case "STOWED": case "ACTIVE": return ChuteState.Stowed;
                case "SEMIDEPLOYED": case "PREDEPLOYED": case "LOWDEPLOYED": return ChuteState.Half;
                case "DEPLOYED": return ChuteState.Full;
                case "CUT": return ChuteState.Cut;
                default: return ChuteState.None;
            }
        }

        /// <summary>What a change of one chute counts for. A drogue counts once, when it opens.</summary>
        public static ChuteCallout Change(ChuteState before, ChuteState now, bool drogue)
        {
            bool open = now == ChuteState.Half || now == ChuteState.Full, was = before == ChuteState.Half || before == ChuteState.Full;
            // None is a chute that is still loading
            if (!open || before == now || before == ChuteState.None) return ChuteCallout.None;
            if (drogue) return was ? ChuteCallout.None : ChuteCallout.Drogue;
            return now == ChuteState.Full ? ChuteCallout.Full : was ? ChuteCallout.None : ChuteCallout.Semi;
        }
    }

    public class CalloutGate
    {
        public float lastCallout = -999f;    // any one-word callout (stage or parachute)
        public float lastChuteSemi = -999f;  // start of the last semi-deploy group
        public float lastDrogue = -999f;     // start of the last drogue group, the main chutes have their own
        public float lastChuteFull = -999f;  // start of the last full-deploy group

        /// <summary>Shared cooldown: no two callouts within <paramref name="cooldown"/> seconds.</summary>
        public bool TryShared(float now, float cooldown)
        {
            if (now - lastCallout < cooldown) return false;
            lastCallout = now;
            return true;
        }

        public bool SharedReady(float now, float cooldown) { return now - lastCallout >= cooldown; }

        /// <summary>
        /// Parachute transitions seen in one poll. Several chutes within groupCooldown of a group start count as one
        /// group. A group is consumed even when the shared cooldown suppresses its callout (staging that deploys
        /// chutes gives a single callout). Full deployment speaks only when more than fullMinGap after the semi
        /// deployment of its chutes.
        /// </summary>
        public ChuteCallout OnChutes(float now, int semiTransitions, int fullTransitions,
                                     float groupCooldown, float fullMinGap, float sharedCooldown, int drogues = 0)
        {
            if (drogues > 0 && semiTransitions == 0 && fullTransitions == 0)
            {
                if (now - lastDrogue < groupCooldown) return ChuteCallout.None;
                lastDrogue = now;
                return TryShared(now, sharedCooldown) ? ChuteCallout.Drogue : ChuteCallout.None;
            }
            if (semiTransitions > 0 && now - lastChuteSemi >= groupCooldown)
            {
                lastChuteSemi = now;
                return TryShared(now, sharedCooldown) ? ChuteCallout.Semi : ChuteCallout.None;
            }
            if (fullTransitions > 0 && now - lastChuteFull >= groupCooldown)
            {
                lastChuteFull = now;
                if (now - lastChuteSemi <= fullMinGap) return ChuteCallout.None;
                return TryShared(now, sharedCooldown) ? ChuteCallout.Full : ChuteCallout.None;
            }
            return ChuteCallout.None;
        }
    }

#if !DC_OFFLINE_TEST
    /// <summary>One parachute. A part of RealChute can hold two.</summary>
    public sealed class Chute
    {
        public ChuteState state;
        public bool drogue;
        public bool safe;       // it would survive opening now
        public bool armed;      // packed, but it opens by itself as soon as it can
        public double size;     // diameter in m when open, 0 when the mod does not tell
        public Part part;
        public object source;   // what the mod keeps of it, the same object every time
    }

    /// <summary>Reads the parachutes of KSP, RealChute and the RealChute that comes with FAR. The last two are found through reflection,
    /// there is no dependency. A mod that takes the place of the stock module would otherwise leave a ship without parachutes.</summary>
    public static class ChuteReader
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        sealed class Access
        {
            public FieldInfo list;        // RealChute keeps a list, FAR has the chute in the module itself
            public FieldInfo armed, staged;
            public bool looked;
            public PropertyInfo state;
            public FieldInfo safe, size;

            public void Look(Type t)
            {
                looked = true;
                state = t.GetProperty("DeploymentState", Any);
                safe = t.GetField("safeState", Any);
                size = t.GetField("deployedDiameter", Any);
                Log.Info("Parachutes of " + t.FullName + ": state " + (state != null) + ", safe " + (safe != null) + ", size " + (size != null));
            }
        }

        static readonly Dictionary<Type, Access> known = new Dictionary<Type, Access>();

        // a large ship has thousands of modules, so the parachutes are only looked up now and then
        static readonly List<PartModule> modules = new List<PartModule>();
        static Vessel listOf;
        static int listParts;
        static float listAt;

        static Access For(PartModule m)
        {
            Type t = m.GetType();
            Access a;
            if (known.TryGetValue(t, out a)) return a;
            if (t.FullName == "RealChute.RealChuteModule") a = new Access { list = t.GetField("parachutes", Any) };
            else if (t.FullName == "FerramAerospaceResearch.RealChuteLite.RealChuteFAR") a = new Access();
            if (a != null) { a.armed = t.GetField("armed", Any); a.staged = t.GetField("staged", Any); }
            known[t] = a;
            return a;
        }

        public static bool IsChute(PartModule m) { return m != null && (m is ModuleParachute || For(m) != null); }

        public static void Read(Vessel v, List<Chute> to)
        {
            to.Clear();
            if (v == null || v.parts == null) return;
            float now = UnityEngine.Time.unscaledTime;
            if (!ReferenceEquals(v, listOf) || v.parts.Count != listParts || now > listAt + 5f || now < listAt)
            {
                listOf = v; listParts = v.parts.Count; listAt = now;
                modules.Clear();
                for (int i = 0; i < v.parts.Count; i++)
                {
                    Part p = v.parts[i];
                    if (p == null || p.Modules == null) continue;
                    for (int k = 0; k < p.Modules.Count; k++) if (IsChute(p.Modules[k])) modules.Add(p.Modules[k]);
                }
            }
            double largest = 0;
            {
                for (int k = 0; k < modules.Count; k++)
                {
                    PartModule m = modules[k];
                    if (m == null || m.part == null) continue;   // the part is gone
                    Part p = m.part;
                    var stock = m as ModuleParachute;
                    if (stock != null)
                    {
                        to.Add(new Chute { part = p, source = m, state = ChuteNames.State(stock.deploymentState.ToString()), safe = stock.deploymentSafeState == ModuleParachute.deploymentSafeStates.SAFE,
                                           armed = stock.deploymentState == ModuleParachute.deploymentStates.ACTIVE });
                        continue;
                    }
                    Access a = For(m);
                    if (a == null) continue;
                    try
                    {
                        bool armed = On(a.armed, m) || On(a.staged, m);
                        var several = a.list != null ? a.list.GetValue(m) as System.Collections.IEnumerable : null;
                        if (several != null) { foreach (object o in several) Add(a, p, o, armed, to); }
                        else if (a.list == null) Add(a, p, m, armed, to);
                    }
                    catch (Exception e) { Log.WarnOnce("chutes " + m.GetType().FullName, "Parachutes of " + m.GetType().FullName + " can not be read: " + e.Message); }
                }
            }
            for (int i = 0; i < to.Count; i++) largest = Math.Max(largest, to[i].size);
            for (int i = 0; i < to.Count; i++)
            {
                AvailablePart info = to[i].part.partInfo;
                to[i].drogue = ChuteNames.IsDrogue(info != null ? info.name : null, info != null ? info.title : null, to[i].size, largest);
            }
        }

        static bool On(FieldInfo f, object o) { object b = f != null ? f.GetValue(o) : null; return b is bool && (bool)b; }

        static void Add(Access a, Part p, object o, bool armed, List<Chute> to)
        {
            if (o == null) return;
            if (!a.looked) a.Look(o.GetType());
            if (a.state == null) return;
            object safe = a.safe != null ? a.safe.GetValue(o) : null, size = a.size != null ? a.size.GetValue(o) : null;
            to.Add(new Chute
            {
                part = p, source = o, state = ChuteNames.State(Convert.ToString(a.state.GetValue(o, null))),
                safe = safe == null || safe.ToString() == "SAFE", size = size is float ? (float)size : 0, armed = armed,
            });
        }
    }

    /// <summary>
    /// Parachute state poll on the active vessel. States are remembered so only transitions count, and nothing fires for chutes
    /// that were open already after a load or a vessel change. A staging changes the ship while a chute opens, so the states
    /// stay known then.
    /// </summary>
    public class ChuteTracker
    {
        private readonly List<Chute> chutes = new List<Chute>();
        private Dictionary<object, ChuteState> states = new Dictionary<object, ChuteState>(), next = new Dictionary<object, ChuteState>();
        private Vessel vessel;
        public int Count { get { return chutes.Count; } }

        /// <summary>Another start: what is open now was open already.</summary>
        public void Forget() { vessel = null; states.Clear(); }

        /// <summary>Counts the main chutes that opened half and full, and the drogues that opened.</summary>
        public void Poll(Vessel v, out int semi, out int full, out int drogue)
        {
            semi = 0; full = 0; drogue = 0;
            bool fresh = !ReferenceEquals(v, vessel);
            vessel = v;
            ChuteReader.Read(v, chutes);
            next.Clear();
            for (int i = 0; i < chutes.Count; i++)
            {
                Chute c = chutes[i];
                next[c.source] = c.state;
                ChuteState before;
                if (fresh || !states.TryGetValue(c.source, out before)) continue;
                ChuteCallout what = ChuteNames.Change(before, c.state, c.drogue);
                if (what == ChuteCallout.Drogue) drogue++;
                else if (what == ChuteCallout.Semi) semi++;
                else if (what == ChuteCallout.Full) full++;
            }
            var old = states; states = next; next = old;
        }
    }
#endif
}
