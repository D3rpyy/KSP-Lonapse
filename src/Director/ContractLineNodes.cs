// The KSP side of ContractLines: the names of a contract, the LONAPSE_CONTRACT_LINE nodes of GameData and the lines the
// player wrote in the Contracts tab (saved per career in LonapseContractLines).
using System;
using System.Collections.Generic;
using System.Reflection;

namespace Lonapse
{
    public static class ContractIdentity
    {
        /// <summary>KSP also sends the event for a failed contract when the player cancels one. That is a choice, so nobody
        /// says that it failed.</summary>
        public static bool Cancelled(Contracts.Contract c) { return c.ContractState == Contracts.Contract.State.Cancelled; }

        /// <summary>The names a line can use for a contract, most specific first: its guid (a line of the player), its
        /// Contract Configurator type, its class name, and last the player's lines for every contract. When the player
        /// lets those beat the packs, they come right after the guid.</summary>
        public static List<string> Keys(Contracts.Contract c)
        {
            var r = PackKeys(c);
            if (c == null) return r;
            LonapseContractLines store = LonapseContractLines.Current;
            if (store != null && store.EveryFirst) r.Insert(0, ContractLines.EveryContract);
            else r.Add(ContractLines.EveryContract);
            r.Insert(0, ContractLines.GuidPrefix + c.ContractGuid.ToString());
            return r;
        }

        /// <summary>The names a contract pack or a mod can use for a contract: its Contract Configurator type and its
        /// class name. Not the player's own names.</summary>
        public static List<string> PackKeys(Contracts.Contract c)
        {
            var r = new List<string>();
            if (c == null) return r;
            string cc = ConfiguredType(c);
            if (!string.IsNullOrEmpty(cc)) r.Add(cc);
            r.Add(c.GetType().Name);
            return r;
        }

        /// <summary>The contract type of a Contract Configurator contract (ConfiguredContract.contractType.name), by
        /// reflection so Lonapse needs no reference to it. Null for any other contract.</summary>
        public static string ConfiguredType(Contracts.Contract c)
        {
            try
            {
                Type t = c.GetType();
                if (t.Name != "ConfiguredContract") return null;
                object type = Member(c, t, "contractType");
                return type == null ? null : Member(type, type.GetType(), "name") as string;
            }
            catch (Exception) { return null; }
        }

        static object Member(object o, Type t, string name)
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo fi = t.GetField(name, f);
            if (fi != null) return fi.GetValue(o);
            PropertyInfo pi = t.GetProperty(name, f);
            return pi != null && pi.GetIndexParameters().Length == 0 ? pi.GetValue(o, null) : null;
        }
    }

    public static class ContractLineNodes
    {
        public const string NodeName = "LONAPSE_CONTRACT_LINE";

        /// <summary>The LONAPSE_CONTRACT_LINE nodes as one table per mod folder ("MyPack/Lonapse/LONAPSE_CONTRACT_LINE"),
        /// so the Mods tab counts and mutes them with the rest of that mod. Works with Module Manager patches.</summary>
        public static List<KeyValuePair<string, IList<string>>> Files()
        {
            var r = new List<KeyValuePair<string, IList<string>>>();
            try
            {
                if (GameDatabase.Instance == null) return r;
                var perMod = new SortedDictionary<string, List<ContractLineSpec>>(StringComparer.Ordinal);
                foreach (UrlDir.UrlConfig cfg in GameDatabase.Instance.GetConfigs(NodeName))
                {
                    string file = cfg.parent != null ? cfg.parent.url : cfg.url;
                    string mod = file.Split('/')[0];
                    if (mod == "Lonapse") mod = "Lonapse_contracts";   // Lonapse's own folder is not a mod (PhraseClips.ModOf)
                    List<ContractLineSpec> list;
                    if (!perMod.TryGetValue(mod, out list)) perMod[mod] = list = new List<ContractLineSpec>();
                    ConfigNode n = cfg.config;
                    list.Add(new ContractLineSpec
                    {
                        Contract = (n.GetValue("contract") ?? "").Trim(),
                        On = n.HasValue("on") ? n.GetValue("on") : "completed",
                        English = n.GetValue("english") ?? "",
                        Spanish = n.GetValue("spanish") ?? "",
                        Where = file + ".cfg",
                    });
                }
                var errors = new List<string>();
                int lines = 0;
                foreach (var kv in perMod)
                {
                    List<string> rows = ContractLines.Rows(kv.Value, ActionVoiceDefaults.Dictionary, errors);
                    lines += kv.Value.Count;
                    r.Add(new KeyValuePair<string, IList<string>>(kv.Key + "/Lonapse/" + NodeName, rows));
                }
                foreach (string e in errors) Log.Warn("Contract lines: " + e);
                if (lines > 0) Log.Info("Contract lines: " + lines + " " + NodeName + " node(s) from " + perMod.Count + " mod(s)");
            }
            catch (Exception e) { Log.Warn("Contract lines: the " + NodeName + " nodes were not read (" + e.Message + ")"); }
            return r;
        }
    }

    /// <summary>The lines the player wrote for one contract in the Contracts tab, saved with the career. A line goes when
    /// its contract ends. Also the player's lines for every contract, which stay. A contract's own line plays instead.</summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.SPACECENTER, GameScenes.TRACKSTATION)]
    public sealed class LonapseContractLines : ScenarioModule
    {
        public static LonapseContractLines Current;
        /// <summary>Per ContractGuid: [0] the line when it is finished, [1] the line when it fails ("" when none).</summary>
        readonly SortedDictionary<string, string[]> lines = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
        /// <summary>The lines for every contract: [0] finished, [1] fails ("" when none).</summary>
        readonly string[] every = { "", "" };
        bool everyFirst;

        /// <summary>The lines for every contract also beat the lines of contract packs and mods. A line the player gave
        /// one contract still beats them.</summary>
        public bool EveryFirst { get { return everyFirst; } set { everyFirst = value; } }

        public override void OnAwake() { base.OnAwake(); Current = this; }
        public void OnDestroy() { if (Current == this) { Current = null; PhraseClips.SetPlayerContractLines(null); } }

        /// <summary>The player's line of a contract (its ContractGuid), "" when none.</summary>
        public string Get(Guid contract, bool failed = false)
        {
            string[] pair;
            return lines.TryGetValue(contract.ToString(), out pair) ? pair[failed ? 1 : 0] : "";
        }

        /// <summary>Sets the line of a contract, "" removes it. Loads it at once.</summary>
        public void Set(Guid contract, string english, bool failed = false)
        {
            Put(contract.ToString(), english, failed);
            Apply();
        }

        /// <summary>Sets both lines of a contract at once, "" removes one.</summary>
        public void Set(Guid contract, string done, string failedLine)
        {
            Put(contract.ToString(), done, false);
            Put(contract.ToString(), failedLine, true);
            Apply();
        }

        void Put(string guid, string english, bool failed)
        {
            english = ContractLines.Storable(english);
            string[] pair;
            if (!lines.TryGetValue(guid, out pair)) pair = new[] { "", "" };
            pair[failed ? 1 : 0] = english;
            if (pair[0].Length == 0 && pair[1].Length == 0) lines.Remove(guid);
            else lines[guid] = pair;
        }

        /// <summary>Forgets the lines of contracts that are no longer active (finished at the Space Center, cancelled).</summary>
        public void Prune(ICollection<Guid> active)
        {
            var gone = new List<string>();
            foreach (string g in lines.Keys)
            {
                bool keep = false;
                foreach (Guid a in active) if (a.ToString() == g) { keep = true; break; }
                if (!keep) gone.Add(g);
            }
            if (gone.Count == 0) return;
            foreach (string g in gone) lines.Remove(g);
            Apply();
        }

        public void Remove(Guid contract) { if (lines.Remove(contract.ToString())) Apply(); }

        /// <summary>The player's line for every contract, "" when none.</summary>
        public string GetEvery(bool failed = false) { return every[failed ? 1 : 0]; }

        /// <summary>Sets both lines for every contract, "" removes one. Loads them at once.</summary>
        public void SetEvery(string done, string failedLine)
        {
            every[0] = ContractLines.Storable(done);
            every[1] = ContractLines.Storable(failedLine);
            Apply();
        }

        /// <summary>How many contracts have a line of the player, for the Debug tab.</summary>
        public int Count { get { return lines.Count; } }

        void Apply()
        {
            var specs = new List<ContractLineSpec>();
            foreach (var kv in lines)
            {
                if (kv.Value[0].Length > 0)
                    specs.Add(new ContractLineSpec { Contract = ContractLines.GuidPrefix + kv.Key, English = kv.Value[0], Where = "Contracts tab" });
                if (kv.Value[1].Length > 0)
                    specs.Add(new ContractLineSpec { Contract = ContractLines.GuidPrefix + kv.Key, On = "failed", English = kv.Value[1], Where = "Contracts tab" });
            }
            if (every[0].Length > 0)
                specs.Add(new ContractLineSpec { Contract = ContractLines.EveryContract, English = every[0], Where = "Contracts tab, every contract" });
            if (every[1].Length > 0)
                specs.Add(new ContractLineSpec { Contract = ContractLines.EveryContract, On = "failed", English = every[1], Where = "Contracts tab, every contract" });
            PhraseClips.SetPlayerContractLines(specs);
        }

        public override void OnLoad(ConfigNode node)
        {
            Current = this;
            lines.Clear();
            ConfigNode e = node.GetNode("EVERY_CONTRACT");
            every[0] = e != null ? ContractLines.Storable(e.GetValue("english") ?? "") : "";
            every[1] = e != null ? ContractLines.Storable(e.GetValue("failed") ?? "") : "";
            everyFirst = false;
            if (e != null && e.HasValue("beatPacks")) bool.TryParse(e.GetValue("beatPacks"), out everyFirst);
            foreach (ConfigNode c in node.GetNodes("CONTRACT"))
            {
                string g = c.GetValue("guid");
                if (string.IsNullOrEmpty(g)) continue;
                Put(g, c.GetValue("english") ?? "", false);
                Put(g, c.GetValue("failed") ?? "", true);
            }
            Apply();
        }

        public override void OnSave(ConfigNode node)
        {
            if (every[0].Length > 0 || every[1].Length > 0 || everyFirst)
            {
                ConfigNode e = node.AddNode("EVERY_CONTRACT");
                if (every[0].Length > 0) e.AddValue("english", every[0]);
                if (every[1].Length > 0) e.AddValue("failed", every[1]);
                if (everyFirst) e.AddValue("beatPacks", true);
            }
            foreach (var kv in lines)
            {
                ConfigNode c = node.AddNode("CONTRACT");
                c.AddValue("guid", kv.Key);
                if (kv.Value[0].Length > 0) c.AddValue("english", kv.Value[0]);
                if (kv.Value[1].Length > 0) c.AddValue("failed", kv.Value[1]);
            }
        }
    }
}
