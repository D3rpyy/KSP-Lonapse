// Experimental (runtime voice): the pure part of speaking a line at runtime with Piper. Text: loñapsE with real
// names respelled for a Spanish voice. Sound: the Kerbal pitch shift and the same level shaping as
// audio/build_lonapse.py (trim, fade, pad, gated RMS target with a peak limiter), so a runtime line sounds like a
// pre-rendered one. Pure code: no Unity or KSP references, so it compiles under DC_OFFLINE_TEST.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Lonapse
{
    public static class RuntimeSpeech
    {
        static volatile bool english;
        /// <summary>English mode (the englishVoice setting): lines are spoken in English with the English voices.
        /// Set through RuntimeVoice.SetLanguage, read by the Piper dispatcher thread too.</summary>
        public static bool English { get { return english; } set { english = value; DcMath.EnglishVoices = value; } }

        /// <summary>Marks a name in a Spanish template: "‹Jebediah›, aquí Control." The name is spoken as itself,
        /// the rest becomes loñapsE.</summary>
        public const char NameOpen = '‹', NameClose = '›';

        public static string MarkName(string name) { return NameOpen + (name ?? "") + NameClose; }

        /// <summary>Marks a name that is already spelled for the voice (a stock body from bodies.tsv, a respelled
        /// name): spoken as it is, not reversed and not respelled again.</summary>
        public const char RawOpen = '⟪', RawClose = '⟫';

        public static string MarkRaw(string name) { return RawOpen + (name ?? "") + RawClose; }

        static readonly Dictionary<string, string> written = new Dictionary<string, string>();

        /// <summary>Remembers how a name is really written, for the Spanish subtitles: "Yebedia" is Jebediah.</summary>
        public static void Written(string spoken, string name)
        {
            if (string.IsNullOrEmpty(spoken) || string.IsNullOrEmpty(name)) return;
            lock (written)
            {
                if (written.Count > 2000) written.Clear();
                written[spoken] = name;
            }
        }

        /// <summary>The Spanish as a player reads it: without the marks, and with every name as it is really written.</summary>
        public static string Readable(string template)
        {
            if (string.IsNullOrEmpty(template)) return template ?? "";
            var sb = new StringBuilder(template.Length);
            for (int i = 0; i < template.Length; i++)
            {
                int end = template[i] == RawOpen ? template.IndexOf(RawClose, i) : -1;
                if (end < 0) { sb.Append(template[i]); continue; }
                string said = template.Substring(i + 1, end - i - 1), name;
                lock (written) sb.Append(written.TryGetValue(said, out name) ? name : said);
                i = end;
            }
            return Unmarked(sb.ToString());
        }

        /// <summary>The template with the marks removed (the Spanish as text, for the table entry).</summary>
        public static string Unmarked(string template)
        {
            if (string.IsNullOrEmpty(template)) return template ?? "";
            var sb = new StringBuilder(template.Length);
            foreach (char c in template) if (c != NameOpen && c != NameClose && c != RawOpen && c != RawClose) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>
        /// The text Piper reads: every word outside the marks reversed (LonapseText.ReverseText), every name
        /// respelled for a Spanish voice (Respell) and not reversed, a raw mark as it is. The marks are removed.
        /// </summary>
        public static string Spoken(string template)
        {
            if (string.IsNullOrEmpty(template)) return "";
            var sb = new StringBuilder(template.Length + 8);
            int i = 0;
            while (i < template.Length)
            {
                int a = template.IndexOf(NameOpen, i), b = template.IndexOf(RawOpen, i);
                int open = a < 0 ? b : (b < 0 ? a : Math.Min(a, b));
                if (open < 0) { sb.Append(LonapseText.ReverseText(template.Substring(i))); break; }
                if (open > i) sb.Append(LonapseText.ReverseText(template.Substring(i, open - i)));
                bool raw = template[open] == RawOpen;
                int close = template.IndexOf(raw ? RawClose : NameClose, open + 1);
                if (close < 0) close = template.Length;
                string inner = template.Substring(open + 1, close - open - 1);
                sb.Append(raw ? inner : Respell(inner));
                i = close + 1;
            }
            return sb.ToString();
        }

        // espeak reads "m/s" as "m slash s", "km" as "k m" and "EVA" as one word: these say them in full.
        // A unit only counts right after a number, so "m" in a word or a name stays.
        static readonly KeyValuePair<Regex, string>[] EnglishUnits = {
            new KeyValuePair<Regex, string>(new Regex(@"(?<=\d) ?km/s\b"), " kilometers per second"),
            new KeyValuePair<Regex, string>(new Regex(@"(?<=\d) ?m/s\b"), " meters per second"),
            new KeyValuePair<Regex, string>(new Regex(@"(?<=\d) ?km\b"), " kilometers"),
            new KeyValuePair<Regex, string>(new Regex(@"\bEVA\b"), "E V A"),
        };

        /// <summary>
        /// The text an English voice reads: the English line without the name marks, with units said in full
        /// ("2,240 m/s" becomes "2,240 meters per second"). Names need no respelling, the English voices read them as
        /// they are written.
        /// </summary>
        public static string SpokenEnglish(string english)
        {
            if (string.IsNullOrEmpty(english)) return "";
            string s = ForeignRespelled(Unmarked(english).Trim());
            foreach (var u in EnglishUnits) s = u.Key.Replace(s, u.Value);
            return s;
        }

        static bool IsForeignLetter(char c) { return char.IsLetter(c) && c > '\u024F'; }

        /// <summary>Every run of non-Latin letters (a Russian or Chinese vessel or kerbal name) respelled in Latin
        /// letters with Respell: the English espeak voice cannot read Han at all and reads Cyrillic badly. The
        /// respelling is made for Spanish, an English voice still says it about right ("Союз" becomes "Soyus").</summary>
        public static string ForeignRespelled(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            int i = 0;
            while (i < text.Length && !IsForeignLetter(text[i])) i++;
            if (i == text.Length) return text;
            var sb = new StringBuilder(text.Length + 8);
            sb.Append(text, 0, i);
            while (i < text.Length)
            {
                if (!IsForeignLetter(text[i])) { sb.Append(text[i]); i++; continue; }
                int start = i;
                while (i < text.Length && IsForeignLetter(text[i])) i++;
                string word = Respell(text.Substring(start, i - start));
                // keep words apart: "pack飞机" would run into one word
                if (start > 0 && char.IsLetterOrDigit(text[start - 1])) sb.Append(' ');
                sb.Append(word);
                if (i < text.Length && char.IsLetterOrDigit(text[i])) sb.Append(' ');
            }
            return sb.ToString();
        }

        /// <summary>
        /// A generic {body} line ("el planeta", "the planet", see bodies.tsv) with a real body name instead, for a
        /// body without its own clip (a modded planet). spanishName goes in as it is (put it in a mark), englishName
        /// replaces "the planet" (a capital when it starts the sentence stays a capital name anyway). False unless
        /// both texts hold the generic words exactly once.
        /// </summary>
        public static bool SwapBody(string spanish, string english, string spanishName, string englishName,
                                    out string spanishOut, out string englishOut)
        {
            spanishOut = ReplaceOnce(spanish, "el planeta", spanishName);
            englishOut = ReplaceOnce(english, "the planet", englishName);
            if (spanishOut == null || englishOut == null) { spanishOut = null; englishOut = null; return false; }
            return true;
        }

        static string ReplaceOnce(string text, string what, string with)
        {
            if (string.IsNullOrEmpty(text)) return null;
            int i = text.IndexOf(what, StringComparison.OrdinalIgnoreCase);
            if (i < 0 || text.IndexOf(what, i + what.Length, StringComparison.OrdinalIgnoreCase) >= 0) return null;
            // whole words only ("el planetario" is not the planet)
            if (i > 0 && char.IsLetter(text[i - 1])) return null;
            int end = i + what.Length;
            if (end < text.Length && char.IsLetter(text[end])) return null;
            return text.Substring(0, i) + with + text.Substring(end);
        }

        static bool IsVowel(char c) { return "aeiouáéíóú".IndexOf(c) >= 0; }

        /// <summary>
        /// An English, Russian or Chinese (KSP) name spelled so a Spanish voice says it about right: "Jebediah Kerman" becomes
        /// "Yebedia Kerman", "Gilly" "Guili", "Союз" "Soyus". Only letters change, word by word. Each word keeps a
        /// capital only at its start (espeak-ng reads a capital inside a word as a separate letter).
        /// Han characters use bundled Mandarin readings, with one Spanish syllable per character.
        /// </summary>
        public static string Respell(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var sb = new StringBuilder(name.Length + 4);
            int i = 0;
            while (i < name.Length)
            {
                int code = char.IsHighSurrogate(name[i]) && i + 1 < name.Length && char.IsLowSurrogate(name[i + 1])
                           ? char.ConvertToUtf32(name[i], name[i + 1]) : name[i];
                string chinese = ChinesePronunciation.Spell(code);
                if (chinese != null)
                {
                    // Keep syllables and adjacent Latin words separate, so Spanish digraphs cannot form across them.
                    if (sb.Length > 0 && char.IsLetterOrDigit(sb[sb.Length - 1])) sb.Append(' ');
                    sb.Append(chinese);
                    i += code > 0xFFFF ? 2 : 1;
                    if (i < name.Length && (char.IsLetterOrDigit(name[i]) || char.IsHighSurrogate(name[i]))) sb.Append(' ');
                    continue;
                }
                if (!char.IsLetter(name[i])) { sb.Append(name[i]); i++; continue; }
                int j = i;
                while (j < name.Length && char.IsLetter(name[j]) && !ChinesePronunciation.IsHan(name[j])) j++;
                // An unknown Han character stays visible, so validation can reject unsupported names.
                if (j == i) { sb.Append(name[i]); i++; continue; }
                sb.Append(RespellWord(name.Substring(i, j - i)));
                i = j;
            }
            string said = sb.ToString();
            if (said != name) Written(said, name);
            return said;
        }

        static string RespellWord(string word)
        {
            string w = word.ToLowerInvariant();
            var o = new StringBuilder(w.Length + 2);
            for (int i = 0; i < w.Length; i++)
            {
                char c = w[i];
                char n = i + 1 < w.Length ? w[i + 1] : '\0';
                char p = o.Length > 0 ? o[o.Length - 1] : '\0';
                // These are final Spanish spellings. Do not feed them through the English rules below
                // (which would turn y into i, or drop an h). Sounds absent from Spanish stay approximate.
                string russian = RussianSpelling(c, n, i == 0 || "аеёиоуыэюяьъй".IndexOf(w[i - 1]) >= 0);
                if (russian != null)
                {
                    // Spanish ll is a different sound, just as with Bill below.
                    if (c != 'л' || p != 'l') o.Append(russian);
                    continue;
                }
                if (c == 'e' && n == 'e') { o.Append('i'); i++; continue; }          // Eeloo, Jeeb: i
                if (c == 'o' && n == 'o') { o.Append('u'); i++; continue; }          // Jool, Eeloo: u
                if (c == 'p' && n == 'h') { o.Append('f'); i++; continue; }
                if (c == 't' && n == 'h') { o.Append('z'); i++; continue; }
                if (c == 's' && n == 'h') { o.Append("ch"); i++; continue; }
                if (c == 'c' && n == 'k') { o.Append('k'); i++; continue; }
                if (c == n && c != 'e' && c != 'o') { continue; }                    // Bill: Bil (Spanish ll is y)
                switch (c)
                {
                    case 'j': o.Append('y'); break;                                  // Jebediah: Yebedia
                    case 'w': o.Append('u'); break;
                    case 'y': o.Append(i == 0 && IsVowel(n) ? 'y' : 'i'); break;      // Gilly: Guili, Yuri: Yuri
                    case 'h':
                        // a spoken English h (at the start, between vowels) is the Spanish j. After a vowel it is silent.
                        if (i == 0 || (IsVowel(p) && IsVowel(n))) o.Append('j');
                        break;
                    case 'g': o.Append(n == 'e' || n == 'i' || n == 'y' ? "gu" : "g"); break;  // a hard g like Gilly
                    default: o.Append(c); break;
                }
            }
            if (o.Length == 0) return word;
            o[0] = char.ToUpperInvariant(o[0]);
            return o.ToString();
        }

        static string RussianSpelling(char c, char next, bool vowelStart)
        {
            switch (c)
            {
                case 'а': return "a";
                case 'б': return "b";
                case 'в': return "v";
                case 'г': return "еиэ".IndexOf(next) >= 0 ? "gu" : "g";
                case 'д': return "d";
                case 'е': return vowelStart ? "ye" : "e";
                case 'ё': return "yo";
                case 'ж': case 'ш': case 'щ': return "ch";
                case 'з': return "s";
                case 'и': case 'й': case 'ы': return "i";
                case 'к': return "k";
                case 'л': return "l";
                case 'м': return "m";
                case 'н': return "n";
                case 'о': return "o";
                case 'п': return "p";
                case 'р': return "r";
                case 'с': return "s";
                case 'т': return "t";
                case 'у': return "u";
                case 'ф': return "f";
                case 'х': return "j";
                case 'ц': return "ts";
                case 'ч': return "ch";
                case 'ъ': case 'ь': return "";
                case 'э': return "e";
                case 'ю': return "yu";
                case 'я': return "ya";
                default: return null;
            }
        }

        // a line that already ends on a radio word gets no name after it ("Copy, over, Jebediah.")
        static readonly string[] EndWords = { "over", "out", "cambio", "corto", "fuera" };

        /// <summary>
        /// The line with a name added at the end of its last sentence: "Good work." becomes "Good work, Jebediah.",
        /// "¿Todo bien?" becomes "¿Todo bien, Jebediah?". At the end, so no capital has to change. Null when the line
        /// does not take a name: empty, a slot, versions or quotes left, it ends on a symbol or a radio word, or the
        /// name is already in it.
        /// </summary>
        public static string AddName(string text, string name)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(name)) return null;
            string t = text.TrimEnd();
            if (t.IndexOfAny(new[] { '"', '{', '}', '|', '“', '”', '«', '»' }) >= 0) return null;
            string bare = name.Trim(NameOpen, NameClose, RawOpen, RawClose);
            if (bare.Length > 0 && t.IndexOf(bare, StringComparison.OrdinalIgnoreCase) >= 0) return null;
            int end = t.Length;
            while (end > 0 && ".!?…".IndexOf(t[end - 1]) >= 0) end--;
            if (end == 0 || !char.IsLetterOrDigit(t[end - 1])) return null;
            int w = end;
            while (w > 0 && char.IsLetter(t[w - 1])) w--;
            string last = t.Substring(w, end - w).ToLowerInvariant();
            if (Array.IndexOf(EndWords, last) >= 0) return null;
            return t.Substring(0, end) + ", " + name + t.Substring(end);
        }

        /// <summary>JSON string literal for Piper's --json-input (quotes, backslashes and control characters).</summary>
        public static string Json(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        // ------------------------------------------------------------------------------------------------------
        // Sound
        // ------------------------------------------------------------------------------------------------------
        public const int OutRate = 44100;
        const int Frame = 441;                // 10 ms
        const double SilenceDb = -50.0, RmsTargetDb = -20.0, PeakBuildDb = -1.9, FadeS = 0.008, PadS = 0.015;

        /// <summary>16-bit mono PCM of a WAV file as floats, and its rate. Null when it is not 16-bit PCM.</summary>
        public static float[] ReadWav(byte[] b, out int rate)
        {
            rate = 0;
            if (b == null || b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF") return null;
            int pos = 12, channels = 1, bits = 16;
            while (pos + 8 <= b.Length)
            {
                string id = Encoding.ASCII.GetString(b, pos, 4);
                int len = BitConverter.ToInt32(b, pos + 4);
                int body = pos + 8;
                if (id == "fmt " && body + 16 <= b.Length)
                {
                    channels = BitConverter.ToInt16(b, body + 2);
                    rate = BitConverter.ToInt32(b, body + 4);
                    bits = BitConverter.ToInt16(b, body + 14);
                }
                else if (id == "data")
                {
                    if (bits != 16 || channels < 1) return null;
                    int end = Math.Min(b.Length, body + Math.Max(0, len));
                    int n = (end - body) / (2 * channels);
                    var x = new float[n];
                    for (int i = 0; i < n; i++) x[i] = BitConverter.ToInt16(b, body + i * 2 * channels) / 32768f;
                    return x;
                }
                pos = body + Math.Max(0, len) + (len & 1);
            }
            return null;
        }

        /// <summary>
        /// The Kerbal shift of the build (ffmpeg asetrate=rate*ratio, aresample=44100): the samples are played
        /// ratio times faster, which raises pitch and tempo together, then resampled to 44.1 kHz (cubic Hermite).
        /// </summary>
        public static float[] Shift(float[] x, int rate, double ratio)
        {
            if (x == null || x.Length == 0 || rate <= 0 || ratio <= 0) return new float[0];
            double step = rate * ratio / OutRate;      // input samples per output sample
            int n = (int)Math.Floor((x.Length - 1) / step);
            var y = new float[Math.Max(0, n)];
            for (int k = 0; k < y.Length; k++)
            {
                double t = k * step;
                int i = (int)t;
                double f = t - i;
                double xm1 = x[Math.Max(0, i - 1)], x0 = x[i], x1 = x[Math.Min(x.Length - 1, i + 1)], x2 = x[Math.Min(x.Length - 1, i + 2)];
                double c1 = 0.5 * (x1 - xm1), c2 = xm1 - 2.5 * x0 + 2 * x1 - 0.5 * x2, c3 = 0.5 * (x2 - xm1) + 1.5 * (x0 - x1);
                y[k] = (float)(((c3 * f + c2) * f + c1) * f + x0);
            }
            return y;
        }

        static double Db(double v) { return 20.0 * Math.Log10(Math.Max(v, 1e-12)); }

        static double[] FrameDb(float[] x)
        {
            int nf = x.Length / Frame;
            var r = new double[nf];
            for (int f = 0; f < nf; f++)
            {
                double s = 0;
                for (int j = 0; j < Frame; j++) { double v = x[f * Frame + j]; s += v * v; }
                r[f] = Db(Math.Sqrt(s / Frame));
            }
            return r;
        }

        /// <summary>Gated RMS in dB: 10 ms frames above max(-50 dBFS, loudest frame - 30 dB), as gated_rms_db.</summary>
        public static double GatedRmsDb(float[] x)
        {
            int nf = x.Length / Frame;
            if (nf == 0) return -240.0;
            var p = new double[nf];
            double max = 0;
            for (int f = 0; f < nf; f++)
            {
                double s = 0;
                for (int j = 0; j < Frame; j++) { double v = x[f * Frame + j]; s += v * v; }
                p[f] = s / Frame;
                if (p[f] > max) max = p[f];
            }
            double gate = Math.Max(Math.Pow(10, SilenceDb / 10.0), max * 1e-3), sum = 0;
            int c = 0;
            for (int f = 0; f < nf; f++) if (p[f] >= gate) { sum += p[f]; c++; }
            return c > 0 ? 10.0 * Math.Log10(sum / c) : -240.0;
        }

        /// <summary>Block lookahead peak limiter (64-sample blocks, fast release), as limit() in the build.</summary>
        public static float[] Limit(float[] x, double ceilingDb)
        {
            double t = Math.Pow(10, ceilingDb / 20.0);
            const int B = 64;
            int nb = (x.Length + B - 1) / B;
            var req = new double[nb];
            for (int b = 0; b < nb; b++)
            {
                double pk = 0;
                for (int i = b * B; i < Math.Min(x.Length, (b + 1) * B); i++) pk = Math.Max(pk, Math.Abs(x[i]));
                req[b] = pk <= t ? 1.0 : t / pk;
            }
            var env = new double[nb];
            for (int k = 0; k < nb; k++) env[k] = Math.Min(req[Math.Max(0, k - 1)], Math.Min(req[k], req[Math.Min(nb - 1, k + 1)]));
            const double rel = 0.02;
            for (int k = 1; k < nb; k++) env[k] = Math.Min(env[k], env[k - 1] + rel);
            for (int k = nb - 2; k >= 0; k--) env[k] = Math.Min(env[k], env[k + 1] + rel);
            var y = new float[x.Length];
            for (int k = 0; k < nb; k++)
            {
                double g0 = env[k], g1 = Math.Min(k + 1 < nb ? env[k + 1] : env[k], req[k]);
                for (int j = 0; j < B; j++)
                {
                    int i = k * B + j;
                    if (i >= x.Length) break;
                    double v = x[i] * (g0 + (g1 - g0) * j / B);
                    y[i] = (float)Math.Max(-t, Math.Min(t, v));
                }
            }
            return y;
        }

        /// <summary>
        /// shape() of the build: trim the quiet ends (30 dB under the loudest frame), 8 ms fades, 15 ms silence on
        /// both ends, gain to -20 dB gated RMS with the peak under -1.9 dBFS, then cut long quiet edges. Null when
        /// there is no speech.
        /// </summary>
        public static float[] Shape(float[] x, double louderDb = 0)
        {
            if (x == null) return null;
            double[] fdb = FrameDb(x);
            if (fdb.Length == 0) return null;
            double loud = double.MinValue;
            foreach (double d in fdb) loud = Math.Max(loud, d);
            double cut = Math.Max(SilenceDb + 5.0, loud - 30.0);
            int a = -1, z = -1;
            for (int f = 0; f < fdb.Length; f++) if (fdb[f] > cut) { if (a < 0) a = f; z = f; }
            if (a < 0) return null;
            int len = (z - a + 1) * Frame;
            int fade = (int)Math.Round(FadeS * OutRate), pad = (int)Math.Round(PadS * OutRate);
            var s = new float[len + 2 * pad];
            Array.Copy(x, a * Frame, s, pad, len);
            for (int i = 0; i < Math.Min(fade, len); i++)
            {
                float g = i / (float)fade;
                s[pad + i] *= g;
                s[pad + len - 1 - i] *= g;
            }
            double target = RmsTargetDb + louderDb, gDb = target - GatedRmsDb(s);
            float[] y = s;
            for (int it = 0; it < 12; it++)
            {
                float g = (float)Math.Pow(10, gDb / 20.0);
                var t = new float[s.Length];
                for (int i = 0; i < s.Length; i++) t[i] = s[i] * g;
                y = Limit(t, PeakBuildDb);
                double err = target - GatedRmsDb(y);
                if (Math.Abs(err) < 0.2) break;
                gDb += err;
            }
            return EdgeTrim(y, 3);
        }

        static float[] EdgeTrim(float[] y, int keep)
        {
            double[] fdb = FrameDb(y);
            int nf = fdb.Length;
            if (nf <= 2 * keep) return y;
            int lead = 0, trail = 0;
            while (lead < nf && fdb[lead] <= SilenceDb) lead++;
            while (trail < nf && fdb[nf - 1 - trail] <= SilenceDb) trail++;
            if (lead >= nf) return y;
            int start = Math.Max(0, lead - keep) * Frame, end = y.Length - Math.Max(0, trail - keep) * Frame;
            var r = new float[end - start];
            Array.Copy(y, start, r, 0, r.Length);
            return r;
        }

        /// <summary>The whole chain for one Piper WAV: read, fresh hiss, Kerbal shift, high cut (0: none), sharper starts, shape, louderDb over the other lines. Null when it fails.</summary>
        public static float[] FromPiperWav(byte[] wav, double pitchSemitones, double highCutHz = 0, bool sharpen = false, double louderDb = 0, bool freshHiss = false)
        {
            int rate;
            float[] x = ReadWav(wav, out rate);
            if (x == null || rate <= 0) return null;
            if (freshHiss) x = FreshHiss(x, rate);
            float[] y = Shift(x, rate, Math.Pow(2.0, pitchSemitones / 12.0));
            if (highCutHz > 0) y = LowPass(y, OutRate, highCutHz);
            if (sharpen) y = Sharpen(y, OutRate);
            return Shape(y, louderDb);
        }

        // One piece is as long as one step of Piper, so the repeat does not fit in it and can not survive.
        const int HissFrame = 256, HissHop = 64, HissLevelWindow = 400;
        const double HissFromHz = 3500, VoiceFromHz = 90, VoiceToHz = 900;

        /// <summary>Gives every s sound fresh noise. Piper makes a hiss by repeating nearly the same bit of noise 86 times
        /// per second, most of all when it speaks slowly, and that is heard as a buzz. The new noise keeps the colour and
        /// the loudness of the hiss. A voiced sound stays as it was. For the voice before the Kerbal shift.</summary>
        public static float[] FreshHiss(float[] x, int rate)
        {
            if (x == null || rate <= 0 || x.Length < HissFrame) return x;
            int half = HissFrame / 2, frames = x.Length / HissHop + 1;
            double binHz = rate / (double)HissFrame;
            var window = new double[HissFrame];
            for (int i = 0; i < HissFrame; i++) window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / HissFrame);
            var re = new double[HissFrame];
            var im = new double[HissFrame];
            var noise = new double[x.Length];
            var weight = new double[x.Length];
            var hiss = new double[frames];
            var voiced = new double[frames];
            uint seed = 2463534242;   // always the same noise, so a line sounds the same each time
            for (int f = 0; f < frames; f++)
            {
                int start = f * HissHop - half;
                for (int i = 0; i < HissFrame; i++)
                {
                    int at = start + i;
                    re[i] = at >= 0 && at < x.Length ? x[at] * window[i] : 0;
                    im[i] = 0;
                }
                Fft(re, im);
                double hi = 0, lo = 0;
                for (int k = 1; k < half; k++)
                {
                    double hz = k * binHz, power = re[k] * re[k] + im[k] * im[k], size = Math.Sqrt(power);
                    if (hz > HissFromHz) hi += power;
                    else if (hz > VoiceFromHz && hz < VoiceToHz) lo += power;
                    seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                    double phase = 2 * Math.PI * (seed / 4294967296.0);
                    // mirrored, so the way back gives a real sound. With random phases the direction does not matter
                    re[k] = re[HissFrame - k] = size * Math.Cos(phase);
                    im[k] = size * Math.Sin(phase);
                    im[HissFrame - k] = -im[k];
                }
                re[0] = im[0] = re[half] = im[half] = 0;
                hiss[f] = Math.Sqrt(hi);
                voiced[f] = Math.Sqrt(lo);
                Fft(re, im);
                for (int i = 0; i < HissFrame; i++)
                {
                    int at = start + i;
                    if (at < 0 || at >= x.Length) continue;
                    noise[at] += re[i] / HissFrame * window[i];
                    weight[at] += window[i] * window[i];
                }
            }
            for (int i = 0; i < x.Length; i++) noise[i] /= Math.Max(weight[i], 1e-3);

            // how much of each frame is hiss: 0 when the voice is as loud, 1 from 9 dB over it
            var loudness = new double[frames];
            for (int f = 0; f < frames; f++) loudness[f] = hiss[f] + voiced[f];
            Array.Sort(loudness);
            double quiet = 0.05 * loudness[(int)(0.9 * (frames - 1))];
            var part = new double[frames];
            bool any = false;
            for (int f = 0; f < frames; f++)
            {
                if (hiss[f] <= quiet) continue;
                double db = 20 * Math.Log10((hiss[f] + 1e-9) / (voiced[f] + 1e-9));
                part[f] = Math.Max(0, Math.Min(1, (db - 3) / 6));
                any |= part[f] > 0;
            }
            if (!any) return x;
            var smooth = new double[frames];   // over 5 frames, a switch at once would click
            for (int f = 0; f < frames; f++)
                for (int d = -2; d <= 2; d++)
                    if (f + d >= 0 && f + d < frames) smooth[f] += part[f + d] / 5;

            double[] was = MeanPower(x, null), now = MeanPower(null, noise);
            var y = new float[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                int f = i / HissHop;
                double t = (i % HissHop) / (double)HissHop, m = smooth[f] + (smooth[Math.Min(f + 1, frames - 1)] - smooth[f]) * t;
                if (m <= 0) { y[i] = x[i]; continue; }
                double level = Math.Min(4, Math.Sqrt(was[i] / now[i]));
                y[i] = (float)(x[i] * Math.Sqrt(1 - m) + noise[i] * level * Math.Sqrt(m));
            }
            return y;
        }

        /// <summary>The mean power around every sample, over HissLevelWindow samples. Give one of the two.</summary>
        static double[] MeanPower(float[] a, double[] b)
        {
            int n = a != null ? a.Length : b.Length, half = HissLevelWindow / 2;
            var sum = new double[n + 1];
            for (int i = 0; i < n; i++) { double v = a != null ? a[i] : b[i]; sum[i + 1] = sum[i] + v * v; }
            var r = new double[n];
            for (int i = 0; i < n; i++)
                r[i] = Math.Max(0, sum[Math.Min(n, i + half)] - sum[Math.Max(0, i - half)]) / HissLevelWindow + 1e-10;
            return r;
        }

        /// <summary>Fourier transform in place. The length has to be a power of two.</summary>
        static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j |= bit;
                if (i >= j) continue;
                double t = re[i]; re[i] = re[j]; re[j] = t;
                t = im[i]; im[i] = im[j]; im[j] = t;
            }
            for (int size = 2; size <= n; size <<= 1)
            {
                int half = size / 2;
                for (int k = 0; k < half; k++)
                {
                    double angle = -2 * Math.PI * k / size, c = Math.Cos(angle), s = Math.Sin(angle);
                    for (int i = k; i < n; i += size)
                    {
                        double a = re[i + half] * c - im[i + half] * s, b = re[i + half] * s + im[i + half] * c;
                        re[i + half] = re[i] - a; im[i + half] = im[i] - b;
                        re[i] += a; im[i] += b;
                    }
                }
            }
        }

        // Picked by ear on a clip that was sharpened after the radio sound. The radio rounds a part off again, so here it is a bit stronger.
        const double SharpSplitHz = 1800, SharpAmount = 1.6, SharpLowShare = 0.6, SharpMaxDb = 11;

        /// <summary>Gives the start of every sound a short push, the consonants (above 1.8 kHz) more than the vowels.
        /// The push is how far a fast level meter is ahead of a slow one. The fast meter also stays a bit ahead in a held
        /// sound, so that gets about 4 dB and a start up to 11. Shape comes after this and gives the line its loudness back.</summary>
        public static float[] Sharpen(float[] x, int rate)
        {
            if (x == null || x.Length == 0 || rate <= 0) return x;
            // forward and backward, so the low part does not lag and the two parts add up to the line again
            float[] low = LowPass(x, rate, SharpSplitHz);
            Array.Reverse(low);
            low = LowPass(low, rate, SharpSplitHz);
            Array.Reverse(low);
            var high = new float[x.Length];
            for (int i = 0; i < x.Length; i++) high[i] = x[i] - low[i];
            float[] a = PushStarts(low, rate, SharpAmount * SharpLowShare), b = PushStarts(high, rate, SharpAmount);
            for (int i = 0; i < a.Length; i++) a[i] += b[i];
            return a;
        }

        static float[] PushStarts(float[] x, int rate, double amount)
        {
            float[] fast = Level(x, rate, 0.001), slow = Level(x, rate, 0.025);
            var sorted = (float[])fast.Clone();
            Array.Sort(sorted);
            // the floor keeps the quiet between two words from being pushed
            double floor = sorted[(int)(0.9 * (sorted.Length - 1))] * 0.02 + 1e-9, sum = 0;
            int smooth = Math.Max(1, rate / 500);   // 2 ms, a gain that jumps would click
            var gain = new double[x.Length];
            for (int i = 0; i < x.Length; i++)
                gain[i] = Math.Max(0, Math.Min(SharpMaxDb, 20 * Math.Log10((fast[i] + floor) / (slow[i] + floor)) * amount));
            var y = new float[x.Length];
            int half = smooth / 2;
            for (int i = -half; i < x.Length; i++)
            {
                if (i + half < x.Length) sum += gain[i + half];
                if (i + half - smooth >= 0) sum -= gain[i + half - smooth];
                if (i >= 0) y[i] = (float)(x[i] * Math.Pow(10, sum / smooth / 20));
            }
            return y;
        }

        /// <summary>The level of a sound over time. It rises in riseS seconds and falls in 30 ms.</summary>
        static float[] Level(float[] x, int rate, double riseS)
        {
            double up = Math.Exp(-1.0 / (riseS * rate)), down = Math.Exp(-1.0 / (0.03 * rate)), v = 0;
            var y = new float[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                double z = Math.Abs(x[i]), k = z > v ? up : down;
                v = k * v + (1 - k) * z;
                y[i] = (float)v;
            }
            return y;
        }

        /// <summary>Second order low-pass (RBJ biquad, Q 0.707). Before Shape, so the line keeps its loudness.</summary>
        public static float[] LowPass(float[] x, int rate, double hz)
        {
            if (x == null || rate <= 0 || hz <= 0 || hz >= rate / 2.0) return x;
            double w = 2 * Math.PI * hz / rate, c = Math.Cos(w), al = Math.Sin(w) / (2 * 0.7071);
            double a0 = 1 + al, b0 = (1 - c) / 2 / a0, b1 = (1 - c) / a0, b2 = b0, a1 = -2 * c / a0, a2 = (1 - al) / a0;
            var y = new float[x.Length];
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double v = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x[i]; y2 = y1; y1 = v;
                y[i] = (float)v;
            }
            return y;
        }
    }

    /// <summary>Experimental (runtime voice): how one speaker kind sounds, from DELIVERY and BAND_DELIVERY in
    /// audio/build_lonapse.py for the calm band. Piper renders slower by the pitch ratio, so after the shift the
    /// tempo is the natural one times Tempo.</summary>
    public sealed class RuntimeDelivery
    {
        public string Kind, Voice;
        public double PitchSt, Tempo = 1.0, NoiseScale = 0.667, NoiseW = 0.8;
        /// <summary>The speaker in a voice with more than one (Piper speaker_id), -1 for a voice with one.</summary>
        public int SpeakerId = -1;
        /// <summary>How much faster the line ends up than Piper's own speed. Piper speaks slower by the pitch shift
        /// divided by this, and the shift speeds it up again. 1: the speed stays (loñapsE). English sounded choppy
        /// when stretched all the way, and too fast in game without any stretch (x1.41 at 6 semitones, with the tense
        /// tempo and the kerbal's own pitch on top).</summary>
        public double SpeedUp = 1.0;
        /// <summary>Low-pass after the shift in Hz, 0 for none (RuntimeSpeech.LowPass).</summary>
        public double HighCutHz;
        /// <summary>Sharper starts of sounds (RuntimeSpeech.Sharpen).</summary>
        public bool Sharpen;
        /// <summary>Fresh noise in every s sound (RuntimeSpeech.FreshHiss). Only for the loñapsE voices, the English ones were not checked for it.</summary>
        public bool FreshHiss;
        /// <summary>A line in which the voice breaks is said again (VoiceCracks). Only Seratna needs it. Not for a callout, that has
        /// to be heard at once.</summary>
        public bool SayAgain;
        /// <summary>How often one line is said at most.</summary>
        public const int MostTakes = 3;

        public double LengthScale { get { return Math.Max(1.0, Math.Pow(2.0, PitchSt / 12.0) / SpeedUp) / Tempo; } }

        /// <summary>DELIVERY in build_lonapse.py: the voice and the Kerbal shift per speaker.</summary>
        public static readonly RuntimeDelivery[] All = {
            // Voices trained on loñapsE itself. Noiro and Seratna have three moods: speaker 0 calm, 1 tense, 2 scared.
            // Lortnoc is calm. A sad mood is in the voice file itself, see SadSpeakers.
            new RuntimeDelivery { Kind = "m", Voice = "lonapse-noiro-medium", SpeakerId = 0, PitchSt = 7.0, NoiseScale = KerbalNoise, NoiseW = KerbalNoiseW },
            new RuntimeDelivery { Kind = "f", Voice = "lonapse-seratna-medium", SpeakerId = 0, PitchSt = 4.5, NoiseScale = KerbalNoise, NoiseW = KerbalNoiseW },
            new RuntimeDelivery { Kind = "mc", Voice = "lonapse-lortnoc-medium", SpeakerId = 0, PitchSt = 4.5, NoiseScale = KerbalNoise, NoiseW = KerbalNoiseW },
            // the tower is the voice of Mission Control, lower and on an airband radio (RadioVoice.Tower)
            new RuntimeDelivery { Kind = "tower", Voice = "lonapse-lortnoc-medium", SpeakerId = 0, PitchSt = 3.0, NoiseScale = KerbalNoise, NoiseW = KerbalNoiseW },
        };

        /// <summary>The voices of English mode (RuntimeVoice.English), picked by ear from sample lines. The men are
        /// two speakers of libritts (CC BY 4.0, 904 speakers), the woman is ljspeech (public domain). Both are high
        /// quality and trained from scratch: the medium English voices said words one by one. Only a little stretch
        /// and a lower noise_w, the full stretch and the default rhythm sounded choppy in English. The men are one semitone
        /// higher than loñapsE, these voices are deeper. The woman is at 3, like in loñapsE: ljspeech is a high voice, at 5 semitones and a
        /// high kerbal pitch on top its s sounds hissed. The cut at 7.5 kHz takes away the rest of that hiss.</summary>
        public static readonly RuntimeDelivery[] AllEnglish = {
            new RuntimeDelivery { Kind = "m", Voice = "en_US-libritts-high", SpeakerId = 410, PitchSt = 8.0, NoiseW = 0.5, SpeedUp = 1.15 },
            new RuntimeDelivery { Kind = "f", Voice = "en_US-ljspeech-high", PitchSt = 3.0, NoiseW = 0.5, SpeedUp = 1.15, HighCutHz = 7500 },
            new RuntimeDelivery { Kind = "mc", Voice = "en_US-libritts-high", SpeakerId = 400, PitchSt = 4.0, NoiseW = 0.5, SpeedUp = 1.15 },
            new RuntimeDelivery { Kind = "tower", Voice = "en_US-libritts-high", SpeakerId = 400, PitchSt = 2.5, NoiseW = 0.5, SpeedUp = 1.15 },
        };

        // BAND_DELIVERY, MC_LIVELY_* and PANIC_NOISE_* in build_lonapse.py: a runtime line must sound like the
        // recorded lines of the same band. Tempo factor and extra semitones per delivery band. Only the English voices
        // use them, the loñapsE voices were trained with their own pace.
        static readonly Dictionary<string, double[]> Bands = new Dictionary<string, double[]> {
            { "calm", new[] { 1.00, 0.0 } }, { "tense", new[] { 1.10, 0.0 } }, { "panic", new[] { 1.10, 0.0 } },
            { "mc_panic", new[] { 0.95, 0.3 } }, { "sad", new[] { 1.00, 0.0 } }, { "callout", new[] { 1.08, 0.5 } },
        };
        public const double McLivelyTempo = 1.04, McLivelyNoise = 0.80, McLivelyNoiseW = 0.90;

        /// <summary>Every kind KindFor gives: Mission Control calm, tense, panic and callout, and the calm, tense (also
        /// panic) and callout voice of both genders. Each is one Piper process, all loaded at the save start.</summary>
        public static readonly string[] Kinds = { "mc", "mc.tense", "mc.mc_panic", "mc.callout", "m", "m.tense", "m.callout",
                                                  "f", "f.tense", "f.callout", "tower" };

        public static bool TowerFor(PhraseEntry e)
        {
            if (e != null && e.PreparedTower.HasValue) return e.PreparedTower.Value;
            return TowerSpeaks(e != null ? e.Event : null);
        }

        public static string PrepareControlVoice(PhraseEntry e)
        {
            string kind = KindFor("mc", e.Band, e.Severity, e.Event);
            e.PreparedTower = BaseKind(kind) == "tower";
            return kind;
        }

        /// <summary>The plane is in the radius of the tower: the tower speaks every line of Mission Control, so there is
        /// one voice on the air. Set by ChatterDirector.PlaneTick.</summary>
        public static bool TowerOnAir;

        /// <summary>The tower speaks Mission Control's part of this event now. A craft that is gone has no tower.</summary>
        public static bool TowerSpeaks(string ev)
        {
            return IsTowerEvent(ev) || (TowerOnAir && ev != "vessel_lost" && !PhraseTable.IsProbeEvent(ev));
        }

        public static bool IsTowerEvent(string ev) { return ev != null && ev.StartsWith("tower_", StringComparison.Ordinal); }
        public const double PanicNoise = 0.90, PanicNoiseW = 1.10;
        /// <summary>Noise of the kerbal voice in every mood, picked by ear. Its moods are in the training, and with more
        /// noise the voice cracked.</summary>
        public const double KerbalNoise = 0.50, KerbalNoiseW = 0.333;
        public const int KerbalTense = 1, KerbalScared = 2;
        /// <summary>The speaker number of the sad mood per voice, read from the config of the voice (RuntimeVoice.Init). A voice
        /// that is not in here never learned it, and then its lines about a loss sound like any other line.</summary>
        public static readonly Dictionary<string, int> SadSpeakers = new Dictionary<string, int>();

        /// <summary>The number of a mood in the config of a Piper voice, -1 when the voice does not have it.</summary>
        public static int SpeakerNamed(string config, string mood)
        {
            var m = System.Text.RegularExpressions.Regex.Match(config ?? "", "\"speaker_id_map\"\\s*:\\s*\\{[^}]*\"" + mood + "\"\\s*:\\s*(\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        /// <summary>Events about a kerbal, a ship or a probe that is gone, in flight and at the Space Center. A debrief that
        /// only tells what broke is not one of them.</summary>
        public static bool Mourns(string ev) { return ev != null && Array.IndexOf(Mourning, ev) >= 0; }
        static readonly string[] Mourning = { "crew_lost", "vessel_lost", "after_loss",
                                              "open_sad", "close_sad", "mate_lost", "lost", "lost_at", "probe_lost", "probe_lost_at" };

        static bool SadVoice(string speaker)
        {
            if (RuntimeSpeech.English) return false;
            foreach (RuntimeDelivery d in All) if (d.Kind == speaker) return SadSpeakers.ContainsKey(d.Voice);
            return false;
        }

        /// <summary>How much louder a calm line is that is one exclamation. Piper and Shape make every line equally loud. Picked by ear.</summary>
        public const double ExclaimDb = 4.0;

        /// <summary>A calm line that is an exclamation from start to end ("¡Tenemos empuje!"). The loñapsE voices learned to say those
        /// livelier. A line with a normal sentence in it stays as it is, or that sentence would be loud too.</summary>
        public static bool Exclaims(string kind, string spanish, bool english)
        {
            if (english || kind == null || kind != BaseKind(kind) || spanish == null) return false;
            string t = spanish.Trim();
            return t.Length > 2 && t[0] == '¡' && t[t.Length - 1] == '!' && t.IndexOf('.') < 0 && t.IndexOf('?') < 0;
        }

        /// <summary>The Piper process that speaks a kind. The speed is fixed per process and the speaker goes along with
        /// every line. The scared mood of the crew and the sad mood have the speed of the calm one, so they need no process
        /// of their own. The English voices have no moods, there panic is the same as tense.</summary>
        public static string ProcessKind(string kind) { return ProcessKind(kind, RuntimeSpeech.English); }

        public static string ProcessKind(string kind, bool english) { return !CrewPanic(kind) && !Sad(kind) ? kind : english ? BaseKind(kind) + ".tense" : BaseKind(kind); }

        static bool Sad(string kind) { return kind != null && kind.EndsWith(".sad", StringComparison.Ordinal); }

        static bool CrewPanic(string kind) { return kind == "m.panic" || kind == "f.panic"; }

        /// <summary>noise_scale of a tense line, crew and Mission Control, both languages: the intonation varies more,
        /// so a tense line sounds less like it is read out. Picked by ear over 0.667 and 1.1.</summary>
        public const double TenseNoise = 0.90;

        /// <summary>
        /// The kind for one line, like delivery() in build_lonapse.py: "m", "f" or "mc" with the delivery band after a
        /// dot ("m.tense", "mc.mc_panic", "f.callout"). Calm and none give the plain kind. A line about a loss is sad in
        /// every band ("m.sad"), when the voice learned that.
        /// Panic of the crew is a mood of their voice, in the calm process (ProcessKind). Every other kind is a Piper process of its own, and with m.panic and f.panic there were 11 crew kinds for
        /// RuntimeVoice.MaxCrewWorkers (9). A tense flight then stopped one and loaded another, and loading a model
        /// takes all cores for a moment: the audio cut out.
        /// The countdown has fixed recordings and does not request runtime synthesis.
        /// </summary>
        public static string KindFor(string speaker, string band, string severity, string ev)
        {
            if (ev == "countdown") return null;
            bool mc = speaker == "mc";
            bool sad = Mourns(ev) && severity != "callout";
            // calm or sad, so one Piper process is enough
            if (mc && TowerSpeaks(ev)) return sad && SadVoice("tower") ? "tower.sad" : "tower";
            if (sad && SadVoice(speaker)) return speaker + ".sad";
            string b;
            if (severity == "callout") b = "callout";
            else if (band == "panic" && mc) b = "mc_panic";
            else if (band == "panic" && !mc) b = "panic";
            else if (band == "tense" || band == "panic") b = "tense";
            else b = "calm";
            return b == "calm" ? speaker : speaker + "." + b;
        }

        /// <summary>The base kind of a kind: "m.tense" gives "m".</summary>
        public static string BaseKind(string kind)
        {
            if (kind == null) return null;
            int dot = kind.IndexOf('.');
            return dot < 0 ? kind : kind.Substring(0, dot);
        }

        /// <summary>The delivery of a kind (see KindFor). Null for an unknown kind.</summary>
        public static RuntimeDelivery For(string kind) { return For(kind, RuntimeSpeech.English); }

        public static RuntimeDelivery For(string kind, bool english)
        {
            string b = BaseKind(kind);
            RuntimeDelivery basis = null;
            foreach (RuntimeDelivery d in english ? AllEnglish : All) if (d.Kind == b) basis = d;
            if (basis == null) return null;
            string band = b == kind ? "calm" : kind.Substring(b.Length + 1);
            double[] bd;
            if (!Bands.TryGetValue(band, out bd)) return null;
            bool mc = b == "mc" || b == "tower";
            var r = new RuntimeDelivery { Kind = kind, Voice = basis.Voice, PitchSt = basis.PitchSt + bd[1], Tempo = bd[0],
                                          NoiseScale = basis.NoiseScale, NoiseW = basis.NoiseW, SpeakerId = basis.SpeakerId, SpeedUp = basis.SpeedUp,
                                          HighCutHz = basis.HighCutHz };
            // a looser rhythm made English choppy, so the English voices keep their own noise_w in every band
            if (mc && band != "mc_panic") { r.Tempo *= McLivelyTempo; r.NoiseScale = McLivelyNoise; if (!english) r.NoiseW = McLivelyNoiseW; }
            else if (!mc && band == "panic") { r.NoiseScale = PanicNoise; if (!english) r.NoiseW = PanicNoiseW; }
            if (band == "tense") r.NoiseScale = TenseNoise;
            if (!mc && band == "panic" && english) { r.NoiseScale = TenseNoise; r.NoiseW = basis.NoiseW; }   // the English voices have no moods
            if (!english)
            {
                // the pace and the moods are in the training, so every band speaks as it was picked by ear
                r.FreshHiss = true;
                r.SayAgain = b == "f" && band != "callout";
                r.PitchSt = basis.PitchSt; r.Tempo = 1.0; r.NoiseScale = basis.NoiseScale; r.NoiseW = basis.NoiseW;
                if (!mc && band == "panic") r.SpeakerId = KerbalScared;
                int sadSpeaker;
                if (band == "sad" && SadSpeakers.TryGetValue(basis.Voice, out sadSpeaker)) r.SpeakerId = sadSpeaker;
                if (!mc && band == "tense")
                {
                    // this mood learned the Kerbal pitch and its pace itself. Spoken slowly and raised like the others, it
                    // cracked, and slower lines that were sped up here lost their crisp sound
                    r.SpeakerId = KerbalTense; r.PitchSt = 0; r.Sharpen = true;
                }
            }
            return r;
        }
    }
}
