// Lines for one contract type or one contract, without the 28 columns of a table. A contract pack (or a player) writes
// LONAPSE_CONTRACT_LINE config nodes, the Contracts tab writes the player's lines into the save. Both become normal
// table rows here: a contract registration row (its id is the contract) and the lines with on= its topic, so they load,
// get checked and play like the contract rows of a mod's .tsv file.
// A contract is named by its Contract Configurator type (ConfiguredContract.contractType.name), its class name, or for
// a line of the player by "guid-" and its ContractGuid. The player's lines for every contract use the name
// "every-contract", the last name of each contract, so any line made for the contract itself comes first. The English text is enough: without Spanish the dictionary of
// the action voicelines (EnglishSpanish) makes it.
// A slot is written <funds>, not {funds}: KSP reads a brace in a config value as the start or end of a node, in a
// LONAPSE_CONTRACT_LINE node and in the save alike.
// Pure code: no Unity or KSP references, so it compiles under DC_OFFLINE_TEST.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Lonapse
{
    public sealed class ContractLineSpec
    {
        /// <summary>The contract: a Contract Configurator type name, a contract class name or "guid-" and a ContractGuid.</summary>
        public string Contract;
        /// <summary>completed or failed.</summary>
        public string On = "completed";
        public string English = "", Spanish = "";
        /// <summary>Where it comes from, for errors and the Mods tab ("MyPack/Lonapse/lines.cfg").</summary>
        public string Where = "";
    }

    public static class ContractLines
    {
        /// <summary>The topic prefix of these lines. A contract with lines of its own always plays one of them, never one of
        /// the general contract lines (a mod's .tsv contract row keeps the 70 percent of its own lines).</summary>
        public const string TopicPrefix = "contractline.";

        public const string GuidPrefix = "guid-";

        /// <summary>The name of the player's lines for every contract. It is the last name ContractIdentity.Keys gives a
        /// contract, so the player's line of the contract itself and the lines of a contract pack go first.</summary>
        public const string EveryContract = "every-contract";

        static readonly Regex ContractRe = new Regex(@"^[A-Za-z0-9_.\-]+$");
        static readonly Regex SlotRe = new Regex(@"\{[a-z_]+\}");

        public static bool ValidContract(string name) { return !string.IsNullOrEmpty(name) && ContractRe.IsMatch(name); }

        /// <summary>The topic of a contract: lowercase letters, digits and underscores, with a hash so two names that
        /// only differ in case or punctuation keep their own topic.</summary>
        public static string Topic(string contract)
        {
            var sb = new StringBuilder();
            foreach (char c in (contract ?? "").ToLowerInvariant()) sb.Append((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ? c : '_');
            string s = sb.ToString();
            if (s.Length > 40) s = s.Substring(0, 40);
            return TopicPrefix + s + "_" + (StableHash.Fnv1a(contract ?? "") & 0xffffff).ToString("x6");
        }

        public static bool IsOwnTopic(string topic) { return topic != null && topic.StartsWith(TopicPrefix, StringComparison.Ordinal); }

        /// <summary>One line of text for a cell: no tabs or line breaks, no spaces at the ends.</summary>
        public static string Cell(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(c == '\t' || c == '\r' || c == '\n' ? ' ' : c);
            return sb.ToString().Trim();
        }

        static readonly Regex AngleSlotRe = new Regex(@"<([A-Za-z_]+)>");

        /// <summary>The values a contract line can say, by the name a player types, to the slot of the tables.
        /// science and rep are the names in the Lonapse window, con_sci and con_rep the names of the tables.</summary>
        static readonly Dictionary<string, string> ValueSlots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "funds", "funds" }, { "science", "con_sci" }, { "rep", "con_rep" }, { "reputation", "con_rep" },
            { "con_sci", "con_sci" }, { "con_rep", "con_rep" },
            { "vessel", "vessel" }, { "body", "body" }, { "day", "day" }, { "contracts", "contracts" }, { "funds_total", "funds_total" },
        };

        /// <summary>The value names in a line (&lt;name&gt; or {name}) that Lonapse does not know, as typed.</summary>
        public static List<string> UnknownValues(string s)
        {
            var bad = new List<string>();
            foreach (string name in ValueNames(s))
                if (!ValueSlots.ContainsKey(name) && !bad.Contains(name)) bad.Add(name);
            return bad;
        }

        /// <summary>The slots a line needs (funds, con_sci, con_rep, ...), known names only.</summary>
        public static List<string> UsedSlots(string s)
        {
            var used = new List<string>();
            string slot;
            foreach (string name in ValueNames(s))
                if (ValueSlots.TryGetValue(name, out slot) && !used.Contains(slot)) used.Add(slot);
            return used;
        }

        static IEnumerable<string> ValueNames(string s)
        {
            if (string.IsNullOrEmpty(s)) yield break;
            foreach (Match m in AngleSlotRe.Matches(s)) yield return m.Groups[1].Value;
            foreach (Match m in SlotReAny.Matches(s)) yield return m.Groups[1].Value;
        }

        static readonly Regex SlotReAny = new Regex(@"\{([A-Za-z_]+)\}");

        /// <summary>The text as a config value: slots as &lt;funds&gt;, no other braces.</summary>
        public static string Storable(string s)
        {
            s = SlotReAny.Replace(Cell(s), m => "<" + m.Groups[1].Value + ">");
            return s.Replace("{", "").Replace("}", "");
        }

        /// <summary>
        /// Why a player's line would not play for this contract, null when it can. funds, sci and rep are what it pays,
        /// for a failed line what failing costs (no science). Same limits as ChatterDirector.RuntimeContract.
        /// </summary>
        public static string Problem(string line, bool failed, double funds, double sci, double rep)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            List<string> unknown = UnknownValues(line);
            if (unknown.Count > 0)
                return "<" + string.Join(">, <", unknown.ToArray()) + "> " + (unknown.Count == 1 ? "isn't a value" : "aren't values")
                     + ". Use " + ValueList + ".";
            foreach (string slot in UsedSlots(line))
            {
                bool has = slot == "funds" ? Math.Abs(funds) >= 1 : slot == "con_sci" ? !failed && sci >= 0.05
                         : slot == "con_rep" ? Math.Abs(rep) >= 0.5 : true;
                if (has) continue;
                string word = slot == "funds" ? "funds" : slot == "con_sci" ? "science" : "reputation";
                string tag = slot == "funds" ? "<funds>" : slot == "con_sci" ? "<science>" : "<rep>";
                return (failed ? (slot == "con_sci" ? "A failed contract pays no science" : "Failing this contract costs no " + word)
                               : "This contract pays no " + word)
                     + ", so this line would never play. Take out " + tag + ".";
            }
            return null;
        }

        /// <summary>Why a line for every contract would not play, null when it can. What a contract pays is not known
        /// yet, so only the value names are checked, and science in a failed line. A contract that does not pay a value
        /// says 0 for it (ChatterDirector.RuntimeContract).</summary>
        public static string ProblemForEvery(string line, bool failed)
        {
            return Problem(line, failed, 1, 1, 1);
        }

        /// <summary>The value names to show a player.</summary>
        public const string ValueList = "<funds>, <science>, <rep>, <vessel>, <body>, <day>, <contracts> or <funds_total>";

        /// <summary>The text for a table cell: slots as {funds} (science and rep as their slots), no other braces.</summary>
        public static string TableText(string s)
        {
            return AngleSlotRe.Replace(Storable(s), m =>
            {
                string slot;
                return ValueSlots.TryGetValue(m.Groups[1].Value, out slot) ? "{" + slot + "}" : "{" + m.Groups[1].Value.ToLowerInvariant() + "}";
            });
        }

        /// <summary>Spanish from English with the dictionary, the slots ({funds}) left as they are.</summary>
        public static string ToSpanish(string english, EnglishSpanish dictionary)
        {
            if (string.IsNullOrEmpty(english)) return "";
            if (dictionary == null) return english;
            var slots = new List<string>();
            string masked = SlotRe.Replace(english, m => { slots.Add(m.Value); return "{" + (slots.Count - 1) + "}"; });
            string spanish = dictionary.Translate(masked);
            return Regex.Replace(spanish, @"\{(\d+)\}", m =>
            {
                int i = int.Parse(m.Groups[1].Value);
                return i < slots.Count ? slots[i] : m.Value;
            });
        }

        static readonly string[] Header = { "id", "line", "scene", "seq", "speaker", "trigger", "channel", "on", "when", "spanish", "english", "registration" };

        /// <summary>
        /// The table rows (with a header) for the specs of one source: per contract a registration row and one line per
        /// spec. A completed line that names {funds} only plays for a contract that pays funds. Bad specs go to errors
        /// and are left out.
        /// </summary>
        public static List<string> Rows(IList<ContractLineSpec> specs, EnglishSpanish dictionary, List<string> errors)
        {
            var rows = new List<string> { string.Join("\t", Header) };
            if (specs == null) return rows;
            var byContract = new Dictionary<string, List<ContractLineSpec>>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            foreach (ContractLineSpec s in specs)
            {
                if (s == null) continue;
                string where = string.IsNullOrEmpty(s.Where) ? "contract line" : s.Where;
                if (!ValidContract(s.Contract))
                {
                    if (errors != null) errors.Add(where + ": contract '" + s.Contract + "' is not a contract name (letters, digits, _ . -)");
                    continue;
                }
                string on = (s.On ?? "completed").Trim().ToLowerInvariant();
                if (on != "completed" && on != "failed")
                {
                    if (errors != null) errors.Add(where + " (" + s.Contract + "): on = " + s.On + ", it must be completed or failed");
                    continue;
                }
                if (TableText(s.English).Length == 0)
                {
                    if (errors != null) errors.Add(where + " (" + s.Contract + "): no english line");
                    continue;
                }
                List<string> unknown = UnknownValues(s.English);
                unknown.AddRange(UnknownValues(s.Spanish));
                if (unknown.Count > 0)
                {
                    if (errors != null) errors.Add(where + " (" + s.Contract + "): unknown value <" + string.Join(">, <", unknown.ToArray())
                                                   + ">, use " + ValueList);
                    continue;
                }
                List<ContractLineSpec> list;
                if (!byContract.TryGetValue(s.Contract, out list)) { byContract[s.Contract] = list = new List<ContractLineSpec>(); order.Add(s.Contract); }
                list.Add(s);
            }
            foreach (string contract in order)
            {
                string topic = Topic(contract);
                string baseId = "cl_" + topic.Substring(TopicPrefix.Length);
                rows.Add(Row(baseId + "_reg", "", "contract", topic, "el contrato", "the contract", contract));
                int n = 0;
                foreach (ContractLineSpec s in byContract[contract])
                {
                    string english = TableText(s.English);
                    string spanish = TableText(s.Spanish).Length > 0 ? TableText(s.Spanish) : TableText(ToSpanish(english, dictionary));
                    string on = (s.On ?? "completed").Trim().ToLowerInvariant();
                    string trigger = on == "failed" ? "contract_failed" : english.Contains("{funds}") ? "contract_funds" : "contract_done";
                    rows.Add(Row(baseId + "_" + (++n), "mission_control", trigger, topic, spanish, english, ""));
                }
            }
            return rows;
        }

        static string Row(string id, string speaker, string trigger, string topic, string spanish, string english, string registration)
        {
            return string.Join("\t", new[] { id, id, id, "1", speaker, trigger, "radio", topic, "", spanish, english, registration });
        }
    }
}
