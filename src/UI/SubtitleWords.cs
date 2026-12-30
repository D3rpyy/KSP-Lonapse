// Spanish for the subtitles that are no spoken line: the beeps of a probe, telemetry and the cockpit warnings.
// The table is Phrases/subtitles_es.tsv. Pure C#, for the offline tests.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lonapse
{
    public sealed class SubtitleWords
    {
        /// <summary>The shipped table, set when the game loads it. Empty before that.</summary>
        public static SubtitleWords Shipped = new SubtitleWords();

        static readonly Regex Number = new Regex(@"\d+(?:\.\d+)?");
        readonly Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);

        public int Count { get { return map.Count; } }

        /// <summary>Rows of "english, tab, spanish" under a header. A # at the start of a row with nothing in the second column is a comment.</summary>
        public static SubtitleWords Parse(IList<string> rows, List<string> errors)
        {
            var w = new SubtitleWords();
            for (int i = 1; rows != null && i < rows.Count; i++)
            {
                string[] f = (rows[i] ?? "").TrimEnd('\r').Split('\t');
                string en = f[0].Trim(), es = f.Length > 1 ? f[1].Trim() : "";
                if (en.Length == 0 || en[0] == '#' && es.Length == 0) continue;
                if (es.Length == 0) { errors.Add("line " + (i + 1) + ": no spanish"); continue; }
                if (w.map.ContainsKey(en)) { errors.Add("line " + (i + 1) + ": '" + en + "' is listed twice"); continue; }
                w.map[en] = es;
            }
            return w;
        }

        /// <summary>The Spanish of a fixed subtitle, or the text itself when it is not in the table.</summary>
        public string Spanish(string text)
        {
            string es;
            if (string.IsNullOrEmpty(text)) return text;
            if (map.TryGetValue(text, out es)) return es;
            Match m = Number.Match(text);
            return m.Success && map.TryGetValue(text.Substring(0, m.Index) + "#" + text.Substring(m.Index + m.Length), out es) ? es.Replace("#", m.Value) : text;
        }
    }
}
