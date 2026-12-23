// Line memory (players hear the same lines too often). A shuffle bag that works with the
// changing lists the director picks from: lines that were never heard come first, then only the quarter of the
// list that was heard longest ago. With a fixed list every line plays once before any line repeats, and a line
// never comes back within about three quarters of the list. Kept between game sessions (PluginData/played.txt).
// Pure code: no Unity or KSP references, so it compiles under DC_OFFLINE_TEST.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Lonapse
{
    public sealed class SceneMemory
    {
        private readonly Dictionary<string, long> last = new Dictionary<string, long>();
        private long seq;

        /// <summary>Most ids kept (scenes, slot values and subtitle versions). The oldest are forgotten first, so
        /// they count as new again.</summary>
        public const int MaxEntries = 20000;
        private int limit = MaxEntries;

        // Reserve room for installed dialogue plus the usual allowance for slot values and old packs.
        public void Reserve(int identities)
        {
            limit = Math.Max(limit, MaxEntries + identities);
        }
        /// <summary>Prefix of a slot value in the memory (procedural talk): "slot:thing:helmet".</summary>
        public const string SlotPrefix = "slot:";
        /// <summary>Pool name SubtitleSlots uses for the subtitle versions of a line: "version:&lt;clip key&gt;".
        /// The values are version indices, "0" is the original sentence.</summary>
        public const string VersionPool = "version:";
        public const string OriginalVersion = "0";

        /// <summary>
        /// Procedural talk: picks one value of a slot pool and remembers it. A value never used comes first (at
        /// random among those), else the one used longest ago. So "Who took my {thing}?" goes through the whole pool
        /// before a thing comes back. For the subtitle versions of a line the original sentence ("0") comes last
        /// among the new ones, so a player sees the new wording first. Null or empty gives null.
        /// </summary>
        public string TakeValue(string pool, IList<string> values, Random rng)
        {
            if (values == null || values.Count == 0) return null;
            string p;
            if (values.Count == 1) p = values[0];
            else
            {
                var fresh = new List<string>();
                for (int i = 0; i < values.Count; i++) if (LastSeq(SlotPrefix + pool + ":" + values[i]) < 0) fresh.Add(values[i]);
                if (fresh.Count > 1 && pool != null && pool.StartsWith(VersionPool, StringComparison.Ordinal))
                    fresh.Remove(OriginalVersion);
                if (fresh.Count > 0) p = fresh[rng != null ? rng.Next(fresh.Count) : 0];
                else
                {
                    p = values[0];
                    for (int i = 1; i < values.Count; i++)
                        if (LastSeq(SlotPrefix + pool + ":" + values[i]) < LastSeq(SlotPrefix + pool + ":" + p)) p = values[i];
                }
            }
            Stamp(SlotPrefix + pool + ":" + p);
            return p;
        }

        /// <summary>After every line was heard: pick from this share of the list, the ones heard longest ago.</summary>
        public const int OldestShareDivisor = 4;

        public int Count { get { return last.Count; } }
        public long Sequence { get { return seq; } }

        /// <summary>When the scene was last picked (a counter, not a time), -1 for never.</summary>
        // Normalize identities inside saved scene, version and probe-choice keys without resetting history.
        static string MemoryKey(string key)
        {
            if (key == null) return key;
            if (!key.StartsWith(SlotPrefix, StringComparison.Ordinal)) return RuntimeLines.CanonicalId(key);
            // Only these pools contain dialogue identities. Other pool values may be arbitrary user text.
            foreach (string prefix in new[] { SlotPrefix + VersionPool, SlotPrefix + "probe:" })
            {
                if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string rest = key.Substring(prefix.Length);
                int separator = rest.IndexOf(':');
                return prefix + RuntimeLines.CanonicalId(separator < 0 ? rest : rest.Substring(0, separator))
                    + (separator < 0 ? "" : rest.Substring(separator));
            }
            return key;
        }

        public long LastSeq(string id)
        {
            long s;
            return id != null && last.TryGetValue(MemoryKey(id), out s) ? s : -1;
        }

        public void Stamp(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            last[MemoryKey(id)] = ++seq;
            if (last.Count > limit) Trim(limit - MaxEntries / 10);
        }

        public void Clear()
        {
            last.Clear();
            seq = 0;
        }

        /// <summary>
        /// The part of <paramref name="list"/> to pick from: the scenes never heard when there are any, else the
        /// quarter heard longest ago (at least one). The order of the list is kept. Null or empty gives empty.
        /// </summary>
        public List<PhraseScene> Freshest(IList<PhraseScene> list)
        {
            return Freshest(list, scene => scene.Id);
        }

        // The caller supplies only eligible choices. Keep one timestamp per identity, independent
        // of how many vessels, speakers, mod combinations or overlapping pools can use it.
        public List<T> Freshest<T>(IList<T> list, Func<T, string> identity)
        {
            var fresh = new List<T>();
            if (list == null || list.Count == 0) return fresh;
            var ages = new long[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                ages[i] = LastSeq(identity(list[i]));
                if (ages[i] < 0) fresh.Add(list[i]);
            }
            if (fresh.Count > 0) return fresh;

            // Sort numbers only. Resolving aliases in the sort comparator is expensive for large packs.
            int k = (list.Count + OldestShareDivisor - 1) / OldestShareDivisor;
            var sorted = (long[])ages.Clone();
            Array.Sort(sorted);
            long cutoff = sorted[k - 1];
            for (int i = 0; i < list.Count; i++) if (ages[i] <= cutoff) fresh.Add(list[i]);
            return fresh;
        }

        // Nonempty pool. Selection is separate from Stamp so failed renders need not consume a turn.
        public T Choose<T>(IList<T> list, Func<T, string> identity, Random rng)
        {
            if (list.Count == 1) return list[0];
            var fresh = Freshest(list, identity);
            return fresh[rng.Next(fresh.Count)];
        }

        /// <summary>
        /// Picks from the freshest part at random and remembers the pick. <paramref name="avoidId"/> (the scene
        /// that played last) is left out when there is another choice. A single scene is returned as it is.
        /// </summary>
        public PhraseScene Take(IList<PhraseScene> list, Random rng, string avoidId)
        {
            if (list == null || list.Count == 0) return null;
            PhraseScene p;
            if (list.Count == 1) p = list[0];
            else
            {
                IList<PhraseScene> from = list;
                if (avoidId != null)
                {
                    var without = new List<PhraseScene>(list.Count);
                    for (int i = 0; i < list.Count; i++) if (list[i].Id != avoidId) without.Add(list[i]);
                    if (without.Count > 0) from = without;
                }
                List<PhraseScene> fresh = Freshest(from);
                p = fresh[rng != null ? rng.Next(fresh.Count) : 0];
            }
            Stamp(p.Id);
            return p;
        }

        // ------------------------------------------------ file

        /// <summary>One line per scene, "id seq", oldest first, after a "# Lonapse line memory" header.</summary>
        public List<string> Serialize()
        {
            var items = new List<KeyValuePair<string, long>>(last);
            items.Sort((a, b) => a.Value.CompareTo(b.Value));
            var r = new List<string>(items.Count + 1) { "# Lonapse line memory: scene id and when it was last picked. Delete this file to start fresh." };
            foreach (var kv in items) r.Add(kv.Key + " " + kv.Value.ToString(CultureInfo.InvariantCulture));
            return r;
        }

        /// <summary>Reads Serialize output. Bad lines are skipped. The counter continues after the highest value.</summary>
        public static SceneMemory Parse(IEnumerable<string> lines, int identities = 0)
        {
            SceneMemory m = new SceneMemory();
            m.Reserve(identities);
            if (lines == null) return m;
            foreach (string raw in lines)
            {
                if (raw == null) continue;
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int sp = line.LastIndexOf(' ');
                long v;
                if (sp <= 0 || !long.TryParse(line.Substring(sp + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) || v < 0) continue;
                string id = line.Substring(0, sp).Trim();
                if (id.Length == 0) continue;
                id = MemoryKey(id);
                long previous;
                if (!m.last.TryGetValue(id, out previous) || v > previous) m.last[id] = v;
                if (v > m.seq) m.seq = v;
            }
            if (m.last.Count > m.limit) m.Trim(m.limit);
            return m;
        }

        private void Trim(int keep)
        {
            var items = new List<KeyValuePair<string, long>>(last);
            items.Sort((a, b) => b.Value.CompareTo(a.Value));   // newest first
            last.Clear();
            for (int i = 0; i < items.Count && i < keep; i++) last[items[i].Key] = items[i].Value;
        }
    }
}
