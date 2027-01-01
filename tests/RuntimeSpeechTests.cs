// Offline tests for the runtime voice: names, numbers, the spelling and the level shaping. Part of Tests.cs, run with tests/run.sh.
using System;
using System.Collections.Generic;
using Lonapse;

public static partial class Tests
{
    static void RuntimeSpeechTests()
    {
        string[][] names = {
            new[] { "Jebediah Kerman", "Yebedia Kerman" }, new[] { "Bill", "Bil" }, new[] { "Bob", "Bob" },
            new[] { "Valentina", "Valentina" }, new[] { "Gilly", "Guili" }, new[] { "Jool", "Yul" }, new[] { "Eeloo", "Ilu" },
            new[] { "Союз", "Soyus" }, new[] { "ВОСТОК 1", "Vostok 1" }, new[] { "Химки", "Jimki" },
            new[] { "Гелиос", "Guelios" }, new[] { "Гидра", "Guidra" }, new[] { "Гагарин", "Gagarin" },
            new[] { "Ёлка", "Yolka" }, new[] { "Юрий", "Yurii" }, new[] { "Ястреб", "Yastreb" },
            new[] { "Енисей", "Yenisei" }, new[] { "Объект", "Obyekt" }, new[] { "Кирилл", "Kiril" },
            new[] { "Жук", "Chuk" }, new[] { "Шаттл", "Chattl" }, new[] { "Щит", "Chit" },
            new[] { "Цель", "Tsel" }, new[] { "Рысь", "Ris" }, new[] { "Энергия", "Energuiya" },
            new[] { "KSP-Союз II", "Ksp-Soyus I" },
            new[] { "神舟", "Chen Chou" }, new[] { "天宫", "Tien Gong" }, new[] { "天宮", "Tien Gong" },
            new[] { "嫦娥", "Chang E" }, new[] { "中国", "Chong Guo" }, new[] { "中國", "Chong Guo" },
            new[] { "火星", "Juo Ching" }, new[] { "KSP神舟-2", "Ksp Chen Chou-2" },
            new[] { "神舟KSP", "Chen Chou Ksp" }, new[] { "Союз神舟", "Soyus Chen Chou" },
            new[] { "\U00020000", "Je" }, new[] { "〇", "Ling" },
        };
        var bad = new List<string>();
        foreach (string[] n in names) if (RuntimeSpeech.Respell(n[0]) != n[1]) bad.Add(n[0] + " -> " + RuntimeSpeech.Respell(n[0]));
        Check(bad.Count == 0, "runtime voice: names are respelled for a Spanish voice", string.Join(", ", bad.ToArray()));
        string sp = RuntimeSpeech.Spoken(RuntimeSpeech.MarkName("Jebediah") + ", aquí Control.");
        Check(sp == "Yebedia, íuqa lortnoC.", "runtime voice: the name stays a name, the rest is loñapsE", sp);
        string russianName = RuntimeLines.VesselSpeakable("Союз II");
        string russianSpoken = RuntimeSpeech.Respell(russianName);
        Check(russianName == "Союз 2" && russianSpoken == "Soyus 2"
              && RuntimeSpeech.Spoken("Buenos datos, " + RuntimeSpeech.MarkRaw(russianSpoken) + ".") == "soneuB sotad, Soyus 2."
              && RuntimeSpeech.Spoken(RuntimeSpeech.MarkName("Союз")) == "Soyus"
              && RuntimeSpeech.Unmarked(RuntimeSpeech.MarkName("Союз")) == "Союз",
              "runtime voice: Cyrillic vessel names use Spanish respelling without reversal or subtitle changes", russianSpoken);
        Check(RuntimeSpeech.Spoken("Buenos datos, " + RuntimeSpeech.MarkName("神舟") + ".") == "soneuB sotad, Chen Chou."
              && RuntimeSpeech.Spoken(RuntimeSpeech.MarkRaw(RuntimeSpeech.Respell("天宮"))) == "Tien Gong"
              && RuntimeSpeech.Unmarked(RuntimeSpeech.MarkName("神舟")) == "神舟",
              "runtime voice: Chinese names use Spanish syllables and keep the original subtitle", null);
        int chineseCount = 0;
        bool chineseLatin = true;
        for (int code = 0x3007; code <= 0x3347F; code++)
        {
            string syllable = ChinesePronunciation.Spell(code);
            if (syllable == null) continue;
            chineseCount++;
            chineseLatin &= syllable.Length > 0 && RuntimeLines.LatinOnly(syllable);
        }
        Check(chineseCount == 44349 && chineseLatin,
              "runtime voice: all bundled Mandarin readings produce Spanish alphabet syllables", chineseCount.ToString());
        Check(RuntimeSpeech.Spoken("Hola.") == LonapseText.ReverseText("Hola.") && RuntimeSpeech.Spoken(null) == "",
              "runtime voice: without names it is ReverseText", null);
        Check(RuntimeSpeech.Json("a \"b\" \\ c\n") == "\"a \\\"b\\\" \\\\ c\\u000a\"", "runtime voice: JSON string escaping",
              RuntimeSpeech.Json("a \"b\" \\ c\n"));

        // a 1 s 220 Hz tone at 22050 Hz with 0.2 s silence on both ends, as a 16-bit WAV
        int sr = 22050, n0 = sr / 5, n1 = sr;
        var pcm = new short[n0 + n1 + n0];
        for (int i = 0; i < n1; i++) pcm[n0 + i] = (short)(8000 * Math.Sin(2 * Math.PI * 220 * i / sr));
        var ms = new System.IO.MemoryStream();
        var bw = new System.IO.BinaryWriter(ms);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + pcm.Length * 2);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)1);
        bw.Write(sr); bw.Write(sr * 2); bw.Write((short)2); bw.Write((short)16);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("data")); bw.Write(pcm.Length * 2);
        foreach (short v in pcm) bw.Write(v);
        int rate;
        float[] x = RuntimeSpeech.ReadWav(ms.ToArray(), out rate);
        Check(x != null && rate == sr && x.Length == pcm.Length && Math.Abs(x[n0 + 30] - pcm[n0 + 30] / 32768f) < 1e-6,
              "runtime voice: ReadWav gives the 16-bit samples and the rate", x == null ? "null" : x.Length + " @ " + rate);
        double ratio = Math.Pow(2, 3.0 / 12.0);
        float[] y = RuntimeSpeech.FromPiperWav(ms.ToArray(), 3.0);
        double secs = y == null ? 0 : y.Length / 44100.0, want = 1.0 / ratio;
        double rms = y == null ? -240 : RuntimeSpeech.GatedRmsDb(y), peak = 0;
        if (y != null) foreach (float v in y) peak = Math.Max(peak, Math.Abs(v));
        Check(y != null && Math.Abs(secs - want) < 0.06 && Math.Abs(rms + 20.0) < 1.0 && 20 * Math.Log10(peak) <= -1.85,
              "runtime voice: shift by +3 st shortens by the ratio, silence trimmed, -20 dB RMS, peak under -1.9 dBFS",
              string.Format("{0:0.000} s (want about {1:0.000}), rms {2:0.0} dB, peak {3:0.0} dBFS", secs, want, rms, 20 * Math.Log10(Math.Max(peak, 1e-9))));
        {
            // sharper starts: a tone that begins gets louder at its start only, silence stays silent
            var burst = new float[44100];
            for (int i = 22050; i < burst.Length; i++) burst[i] = (float)(0.3 * Math.Sin(2 * Math.PI * 2500 * i / 44100.0));
            float[] sharp = RuntimeSpeech.Sharpen(burst, 44100);
            Func<float[], int, double> level = (z, from) => { double s = 0; for (int i = from; i < from + 441; i++) s += z[i] * z[i]; return 10 * Math.Log10(s / 441 + 1e-12); };
            double startUp = level(sharp, 22100) - level(burst, 22100), heldUp = level(sharp, 40000) - level(burst, 40000);
            Check(sharp.Length == burst.Length && startUp < 11.5 && startUp > heldUp + 4 && heldUp > -0.5 && heldUp < 5 && level(sharp, 10000) < -100 && RuntimeSpeech.Sharpen(new float[0], 44100).Length == 0,
                  "runtime voice: sharpen pushes the start of a sound more than the held part, and no silence", string.Format("start {0:0.0} dB, held {1:0.0} dB", startUp, heldUp));
        }
        {
            // fresh hiss: noise that repeats every 256 samples (the buzz of Piper) stops repeating and keeps its loudness, a tone next to it stays as it was
            var rnd = new Random(3);
            var bit = new double[256];
            for (int i = 0; i < 256; i++) bit[i] = rnd.NextDouble() - 0.5;
            var line = new float[22050];
            for (int i = 0; i < line.Length; i++) line[i] = (float)(i < 11025 ? 0.3 * Math.Sin(2 * Math.PI * 300 * i / 22050.0) : 0.2 * (bit[i % 256] - bit[(i + 255) % 256]));
            float[] fresh = RuntimeSpeech.FreshHiss(line, 22050);
            Func<float[], double> repeat = z => { double ab = 0, aa = 0, bb = 0; for (int i = 13000; i < 20000; i++) { ab += z[i] * z[i + 256]; aa += z[i] * z[i]; bb += z[i + 256] * z[i + 256]; } return ab / Math.Sqrt(aa * bb); };
            Func<float[], double> loudness = z => { double s = 0; for (int i = 13000; i < 20000; i++) s += z[i] * z[i]; return 10 * Math.Log10(s / 7000); };
            double off = 0, before = repeat(line), after = repeat(fresh), change = loudness(fresh) - loudness(line);
            for (int i = 0; i < 10000; i++) off = Math.Max(off, Math.Abs(fresh[i] - line[i]));
            Check(fresh.Length == line.Length && before > 0.99 && Math.Abs(after) < 0.15 && Math.Abs(change) < 1 && off == 0
                  && RuntimeSpeech.FreshHiss(new float[0], 22050).Length == 0 && RuntimeSpeech.FreshHiss(null, 22050) == null,
                  "runtime voice: fresh hiss takes the repeat out of an s, keeps its loudness and leaves a tone alone",
                  string.Format("repeat {0:0.00} to {1:0.00}, loudness {2:0.0} dB, tone off by {3}", before, after, change, off));
            bool all = true;
            foreach (string kind in new[] { "m", "f", "m.tense", "f.tense", "m.panic", "f.panic", "mc", "mc.mc_panic", "tower" })
                all &= RuntimeDelivery.For(kind, false).FreshHiss && !RuntimeDelivery.For(kind, true).FreshHiss;
            Check(all, "runtime voice: every loñapsE voice gets fresh hiss, the English voices do not", "");
        }
        {
            // the high cut: a 2 kHz tone passes, a 14 kHz tone (the hiss a high kerbal pitch gives) loses more than 15 dB
            Func<double, double> through = toneHz =>
            {
                var tone = new float[44100];
                for (int i = 0; i < tone.Length; i++) tone[i] = (float)Math.Sin(2 * Math.PI * toneHz * i / 44100.0);
                float[] cut = RuntimeSpeech.LowPass(tone, 44100, 7500);
                double pin = 0, pout = 0;
                for (int i = 4410; i < tone.Length; i++) { pin += tone[i] * tone[i]; pout += cut[i] * cut[i]; }
                return 10 * Math.Log10(pout / pin);
            };
            double low = through(2000), high = through(14000);
            Check(Math.Abs(low) < 0.5 && high < -15, "runtime voice: the 7.5 kHz cut keeps 2 kHz and takes the hiss at 14 kHz",
                  string.Format("2 kHz {0:0.0} dB, 14 kHz {1:0.0} dB", low, high));
            float[] cutLine = RuntimeSpeech.FromPiperWav(ms.ToArray(), 3.0, 7500);
            double cutRms = cutLine == null ? -240 : RuntimeSpeech.GatedRmsDb(cutLine);
            Check(cutLine != null && Math.Abs(cutRms + 20.0) < 1.0, "runtime voice: a cut line keeps the -20 dB RMS of the others", cutRms.ToString("0.0") + " dB");
            float[] loud = RuntimeSpeech.FromPiperWav(ms.ToArray(), 3.0, 0, false, RuntimeDelivery.ExclaimDb);
            double loudRms = loud == null ? -240 : RuntimeSpeech.GatedRmsDb(loud), loudPeak = 0;
            if (loud != null) foreach (float v in loud) loudPeak = Math.Max(loudPeak, Math.Abs(v));
            Check(loud != null && Math.Abs(loudRms + 20.0 - RuntimeDelivery.ExclaimDb) < 1.0 && 20 * Math.Log10(loudPeak) <= -1.85,
                  "runtime voice: an exclamation is 4 dB louder and its peak still stays under -1.9 dBFS", loudRms.ToString("0.0") + " dB");
            Check(RuntimeDelivery.Exclaims("m", "¡Tenemos empuje!", false) && RuntimeDelivery.Exclaims("mc", "¡Sonda! ¡Ha funcionado!", false) && RuntimeDelivery.Exclaims("tower", "¡Bienvenidos!", false)
                  && !RuntimeDelivery.Exclaims("m", "Ya está. ¡Tenemos empuje!", false) && !RuntimeDelivery.Exclaims("m", "Tenemos empuje.", false) && !RuntimeDelivery.Exclaims("m", null, false)
                  && !RuntimeDelivery.Exclaims("m.tense", "¡Bajamos!", false) && !RuntimeDelivery.Exclaims("f.panic", "¡Fuego!", false) && !RuntimeDelivery.Exclaims("m", "¡Tenemos empuje!", true),
                  "runtime voice: only a calm loñapsE line that is one exclamation is louder", null);
            RuntimeDelivery f = RuntimeDelivery.For("f.tense", true), fes = RuntimeDelivery.For("f", false), m = RuntimeDelivery.For("m", true);
            Check(f != null && f.HighCutHz == 7500 && f.PitchSt == 3.0 && fes.PitchSt == 4.5 && fes.HighCutHz == 0 && m.HighCutHz == 0,
                  "runtime voice: only the English woman has the high cut, in every band", null);
        }
        // pitch: count zero crossings, 220 Hz times the ratio
        // over the middle half second only, so the padding and fades do not count
        int zc = 0, a = y == null ? 0 : y.Length / 2 - 11025, b = a + 22050;
        if (y != null && a > 0 && b < y.Length) for (int i = a + 1; i < b; i++) if ((y[i - 1] < 0) != (y[i] < 0)) zc++;
        double hz = zc / 2.0 / 0.5;
        Check(Math.Abs(hz - 220 * ratio) < 6, "runtime voice: the shift raises the pitch by the ratio (220 Hz +3 st = 262 Hz)",
              hz.ToString("0.0") + " Hz");
        // crew names at the end of an MC line
        string[][] adds = {
            new[] { "Good work.", "Good work, Bob." }, new[] { "¿Todo bien?", "¿Todo bien, Bob?" },
            new[] { "Copy. Stand by!", "Copy. Stand by, Bob!" }, new[] { "Well...", "Well, Bob..." },
            new[] { "Hold on", "Hold on, Bob" }, new[] { "Copy, over.", null }, new[] { "Recibido. Cambio.", null },
            new[] { "Say \"cheese\".", null }, new[] { "Fuel at 5%.", null }, new[] { "Go {thing}.", null },
            new[] { "A | B", null }, new[] { "Bob, go.", null }, new[] { "", null }, new[] { "...", null },
        };
        var badAdd = new List<string>();
        foreach (string[] ad in adds) if (RuntimeSpeech.AddName(ad[0], "Bob") != ad[1]) badAdd.Add(ad[0] + " -> " + (RuntimeSpeech.AddName(ad[0], "Bob") ?? "null"));
        Check(badAdd.Count == 0, "runtime voice: a name goes at the end of the last sentence, not after a radio word or symbol",
              string.Join(" ; ", badAdd.ToArray()));
        Check(RuntimeSpeech.AddName("Bien hecho.", RuntimeSpeech.MarkName("Bob")) == "Bien hecho, ‹Bob›."
              && RuntimeSpeech.Spoken("Bien hecho, ‹Bob›.") == "neiB ohceh, Bob.", "runtime voice: a marked name in Spanish, spoken",
              RuntimeSpeech.Spoken("Bien hecho, ‹Bob›."));

        // every MC row of the built table: the runtime text is the pre-rendered loñapsE with the name added
        string here = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        string builtPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../audio/build/lonapse/phrases.tsv"));
        if (System.IO.File.Exists(builtPath))
        {
            PhraseTable built = PhraseTable.Parse(new List<string>(System.IO.File.ReadAllLines(builtPath, System.Text.Encoding.UTF8)), new List<string>());
            int mc = 0, named = 0, versionsNamed = 0, versionsAll = 0;
            var off = new List<string>();
            foreach (PhraseEntry pe in built.Entries)
            {
                if (pe.Role != "mc") continue;
                mc++;
                string sp2 = RuntimeSpeech.AddName(pe.Spanish, RuntimeSpeech.MarkName("Bob"));
                bool anyEn = false;
                foreach (string v in SubtitleSlots.Versions(pe.English))
                {
                    versionsAll++;
                    if (RuntimeSpeech.AddName(v, "Bob") != null || SubtitleSlots.NeedsFill(v)) { versionsNamed++; anyEn = true; }
                }
                if (sp2 == null || !anyEn) continue;
                named++;
                string wantSp = RuntimeSpeech.AddName(pe.LonapseText, "Bob");
                if (RuntimeSpeech.Spoken(sp2) != wantSp && off.Count < 5) off.Add(pe.ClipKey + ": " + RuntimeSpeech.Spoken(sp2) + " / " + wantSp);
            }
            Check(off.Count == 0 && named * 2 > mc, "runtime voice: " + named + " of " + mc + " MC lines take a name ("
                  + versionsNamed + " of " + versionsAll + " subtitle versions), spoken text = lonapse_text + name",
                  string.Join(" ; ", off.ToArray()));
        }
        // numbers in Spanish words
        object[][] nums = {
            new object[] { 0L, false, "cero" }, new object[] { 1L, true, "un" }, new object[] { 1L, false, "uno" },
            new object[] { 16L, false, "dieciséis" }, new object[] { 21L, true, "veintiún" }, new object[] { 22L, false, "veintidós" },
            new object[] { 31L, true, "treinta y un" }, new object[] { 45L, false, "cuarenta y cinco" }, new object[] { 100L, false, "cien" },
            new object[] { 101L, false, "ciento uno" }, new object[] { 250L, false, "doscientos cincuenta" },
            new object[] { 999L, false, "novecientos noventa y nueve" }, new object[] { 1000L, false, "mil" },
            new object[] { 2500L, false, "dos mil quinientos" }, new object[] { 21000L, false, "veintiún mil" },
            new object[] { 120000L, false, "ciento veinte mil" }, new object[] { 1000000L, false, "un millón" },
            new object[] { 3200001L, true, "tres millones doscientos mil un" }, new object[] { -5L, false, "menos cinco" },
        };
        var badNum = new List<string>();
        foreach (object[] nn in nums)
        {
            string got = RuntimeLines.Number((long)nn[0], (bool)nn[1]);
            if (got != (string)nn[2]) badNum.Add(nn[0] + " -> " + got);
        }
        Check(badNum.Count == 0, "runtime voice: numbers in Spanish words (apocope before a noun)", string.Join(" ; ", badNum.ToArray()));
        Check(RuntimeLines.Words("alt_km", 12.46) == "doce" && RuntimeLines.Digits("alt_km", 12.46) == "12"
              && RuntimeLines.Words("alt_km", 7.46) == "siete coma cinco" && RuntimeLines.Digits("alt_km", 7.46) == "7.5"
              && RuntimeLines.Words("funds", 43250) == "cuarenta y tres mil" && RuntimeLines.Digits("funds", 43250) == "43,000"
              && RuntimeLines.Words("day", 21) == "veintiuno" && RuntimeLines.Words("speed", 2281.4) == "dos mil doscientos ochenta y un",
              "runtime voice: spoken value and subtitle digits are rounded the same way",
              RuntimeLines.Words("alt_km", 12.46) + " / " + RuntimeLines.Digits("alt_km", 12.46) + " ; " + RuntimeLines.Words("alt_km", 7.46) + " / " + RuntimeLines.Digits("alt_km", 7.46));

        // big numbers stay short (15 000 000 km was a long string of words)
        object[][] big = {
            new object[] { "alt_km", 15000000.0, "quince millones", "15 million" },
            new object[] { "alt_km", 15340000.0, "quince millones", "15 million" },
            new object[] { "alt_km", 2480000.0, "dos coma cinco millones", "2.5 million" },
            new object[] { "funds_total", 1000400.0, "un millón", "1 million" },
            new object[] { "funds_total", 999700.0, "un millón", "1 million" },
            new object[] { "funds_total", 21000000.0, "veintiún millones", "21 million" },
            new object[] { "funds_total", 123456.0, "ciento veintitrés mil", "123,000" },
            new object[] { "speed", 12345.0, "doce mil", "12,000" },
            new object[] { "speed", 9876.0, "nueve mil ochocientos setenta y seis", "9,876" },
            new object[] { "rep", -15000.0, "menos quince mil", "-15,000" },
            new object[] { "alt_km", 7.46, "siete coma cinco", "7.5" },
            new object[] { "alt_km", 2368000000.0, "dos coma cuatro mil millones", "2.4 billion" },
            new object[] { "funds_total", 1000000000.0, "mil millones", "1 billion" },
            new object[] { "alt_km", 13600000000.0, "catorce mil millones", "14 billion" },
        };
        var badBig = new List<string>();
        foreach (object[] bg in big)
        {
            string w = RuntimeLines.Words((string)bg[0], (double)bg[1]), d = RuntimeLines.Digits((string)bg[0], (double)bg[1]);
            if (w != (string)bg[2] || d != (string)bg[3]) badBig.Add(bg[1] + " -> " + w + " / " + d);
        }
        Check(badBig.Count == 0, "runtime voice: big numbers are rounded to thousands and millions, the same in words and digits",
              string.Join(" ; ", badBig.ToArray()));
        // any value from 0 to 10 billion: at most 6 words (the longest below 10 000, like "nueve mil ochocientos setenta y seis")
        var longest = "";
        foreach (string k in new[] { "alt_km", "speed", "funds_total", "dist_m", "sci_total" })
            for (double xv = 0.37; xv < 1e10; xv = xv * 1.37 + 1)
            {
                string w = RuntimeLines.Words(k, xv);
                if (w.Split(' ').Length > longest.Split(' ').Length) longest = w;
            }
        Check(longest.Split(' ').Length <= 6, "runtime voice: no value takes more than 6 words to say", longest);
        // stock body names: the same spelling as bodies.tsv (read forwards), and not changed again by Respell
        string bodiesPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../audio/legacy/lonapse/bodies.tsv"));
        var badBody = new List<string>();
        int bodyRows = 0;
        foreach (string line in System.IO.File.ReadAllLines(bodiesPath, System.Text.Encoding.UTF8))
        {
            if (line.StartsWith("#") || line.StartsWith("key\t") || line.Trim().Length == 0) continue;
            string[] f = line.Split('\t');
            if (f[0] == "generic") continue;
            bodyRows++;
            string want2 = LonapseText.ReverseText(f[1]);
            if (RuntimeLines.BodySpoken(f[0]) != want2) badBody.Add(f[0] + ": " + RuntimeLines.BodySpoken(f[0]) + " / " + want2);
            if (RuntimeLines.BodyEnglish(char.ToUpperInvariant(f[0][0]) + f[0].Substring(1)) != f[2]) badBody.Add(f[0] + " english " + f[2]);
        }
        Check(badBody.Count == 0 && bodyRows == 17, "runtime voice: stock body names are spoken like the pre-rendered clips (" + bodyRows + ")",
              string.Join(" ; ", badBody.ToArray()));
        Check(RuntimeLines.BodySpoken("Rhode^N") == "Rode" && RuntimeLines.BodyEnglish("Rhode^N") == "Rhode",
              "runtime voice: a modded body is respelled, the ^N tag goes", RuntimeLines.BodySpoken("Rhode^N"));
        Check(RuntimeSpeech.Spoken("Sobre " + RuntimeSpeech.MarkRaw("la Mun") + " y " + RuntimeSpeech.MarkName("Jool") + ".") == "erboS la Mun y Yul."
              && RuntimeSpeech.Unmarked("a ⟪b⟫ ‹c›") == "a b c", "runtime voice: a raw mark is spoken as it is, a name mark respelled",
              RuntimeSpeech.Spoken("Sobre " + RuntimeSpeech.MarkRaw("la Mun") + " y " + RuntimeSpeech.MarkName("Jool") + "."));

        // vessel names
        string[][] vessels = {
            new[] { "Kerbal X", "Kerbal X" }, new[] { "Mun Lander II", "Mun Lander 2" }, new[] { "Relay (Probe)", "Relay" },
            new[] { "Jumbo Debris", "Jumbo" }, new[] { "Untitled Space Craft", "Untitled Space Craft" },
            new[] { "A very long ship name with words", "A very long ship name with words" },
            new[] { new string('A', 100), new string('A', 100) },
            new[] { "Очень длинное название корабля Союз II", "Очень длинное название корабля Союз 2" },
            new[] { "", null }, new[] { "I II", "I 2" },
        };
        var badV = new List<string>();
        foreach (string[] vv in vessels) if (RuntimeLines.VesselSpeakable(vv[0]) != vv[1]) badV.Add(vv[0] + " -> " + (RuntimeLines.VesselSpeakable(vv[0]) ?? "null"));
        Check(badV.Count == 0, "runtime voice: vessel names keep long names and clean roman numbers, debris and brackets", string.Join(" ; ", badV.ToArray()));

        // body swap on the generic {body} rows of the built table
        string so, eo;
        Check(RuntimeSpeech.SwapBody("Saludos para el planeta.", "Say hi to the planet.", "⟪Rode⟫", "Rhode", out so, out eo)
              && so == "Saludos para ⟪Rode⟫." && eo == "Say hi to Rhode."
              && !RuntimeSpeech.SwapBody("El planetario.", "The planetarium.", "x", "y", out so, out eo),
              "runtime voice: the generic body words are swapped for a real name, whole words only", so + " / " + eo);
        if (System.IO.File.Exists(builtPath))
        {
            PhraseTable built2 = PhraseTable.Parse(new List<string>(System.IO.File.ReadAllLines(builtPath, System.Text.Encoding.UTF8)), new List<string>());
            int gen = 0, swapped = 0;
            foreach (PhraseEntry pe in built2.Entries)
            {
                if (pe.Body != "generic") continue;
                gen++;
                bool all = true;
                foreach (string v in SubtitleSlots.Versions(pe.English))
                    if (!RuntimeSpeech.SwapBody(pe.Spanish, v, "⟪Rode⟫", "Rhode", out so, out eo)) all = false;
                if (all) swapped++;
            }
            Check(gen > 0 && swapped == gen, "runtime voice: every generic {body} row takes a modded body name (" + swapped + " of " + gen + ")", null);
        }

        // runtime-only lines: every file in GameData/Lonapse/Phrases/Runtime
        string rtDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../GameData/Lonapse/Phrases/Crew"));
        var rtErr = new List<string>();
        var rtFiles = new List<KeyValuePair<string, IList<string>>>();
        string[] rtPaths = System.IO.Directory.GetFiles(rtDir, "*.tsv");
        Array.Sort(rtPaths, StringComparer.Ordinal);
        foreach (string f in rtPaths)
            rtFiles.Add(new KeyValuePair<string, IList<string>>(System.IO.Path.GetFileName(f), RuntimeSceneTable.TemplateRows(System.IO.File.ReadAllLines(f, System.Text.Encoding.UTF8))));
        List<RuntimeTemplate> rtAll = RuntimeLines.ParseAll(rtFiles, rtErr);
        string probeRuntimeDir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(rtDir), "Probe");
        foreach (string path in System.IO.Directory.GetFiles(probeRuntimeDir, "*.tsv"))
            rtAll.AddRange(ProbeRuntimeTable.Parse(System.IO.File.ReadAllLines(path), "Probe/" + System.IO.Path.GetFileName(path), rtErr).Templates);

        {
            var categoryErrors = new List<string>();
            var categoryRows = new List<string> {
                "id\tkind\twhen\tspanish\tenglish",
                "category_1\tscene\tscene=category event=probe_chat role=mc core=okto gender=m\tHola, {probe}. | Batería al {ec} por ciento.\tHello, {probe}. | Battery at {ec} percent.",
                "category_2\tscene\tscene=category seq=2 event=probe_chat role=probe core=okto beep=happy\t\t[beeps happily]",
                "category_report\treport\tec<20\tBatería al {ec} por ciento.\tBattery at {ec} percent." };
            var category = PhraseTable.Parse(RuntimeSceneTable.Compile(categoryRows, "category.tsv", categoryErrors), categoryErrors);
            var categoryTemplates = RuntimeLines.Parse(RuntimeSceneTable.TemplateRows(categoryRows), categoryErrors);
            Check(categoryErrors.Count == 0 && category.Count == 2 && categoryTemplates.Count == 1
                && category.Get("category_1").Scene == "category" && category.Get("category_2").Seq == 2
                && category.Get("category_1").Core == "okto" && category.Get("category_2").Beep == "happy",
                "category tables: five-column scenes preserve speaker order and linesets alongside ordinary runtime templates", string.Join("; ", categoryErrors.ToArray()));
            var badCategoryRows = new List<string>(categoryRows);
            badCategoryRows[1] = badCategoryRows[1].Replace("Hello, {probe}. | Battery at {ec} percent.", "Hello, {probe}.");
            var badCategoryErrors = new List<string>();
            RuntimeSceneTable.Compile(badCategoryRows, "bad-category.tsv", badCategoryErrors);
            Check(badCategoryErrors.Count > 0, "category tables: mismatched spoken and subtitle alternatives are rejected", null);

            var compatibilityErrors = new List<string>();
            var compatible = RuntimeLines.Parse(new List<string> {
                "id\tkind\twhen\tspanish\tenglish",
                "rt_chat_legacy_1\tchat\t\tHola.\tHello.",
                "rt_chat_legacy_2\tchat\t\tBien.\tGood.",
                "rt_legacy_reply\treply\tto=rt_fuel*\tSí.\tYes." }, compatibilityErrors);
            var legacyReply = compatible.Find(t => t.Kind == "reply");
            Check(compatibilityErrors.Count == 0 && RuntimeLines.Chats(compatible).Count == 1
                && RuntimeLines.Answers(legacyReply, "fuel_low", "report") && RuntimeLines.Answers(legacyReply, "rt_fuel_low", "report"),
                "ID migration: legacy mod groups and reply references remain compatible with canonical IDs", string.Join("; ", compatibilityErrors.ToArray()));
            var explicitErrors = new List<string>();
            var explicitTalk = RuntimeLines.Parse(new List<string> {
                "id\tkind\twhen\tspanish\tenglish\tscene\tseq",
                "greeting\tchat\t\tHola.\tHello.\tconversation\t1",
                "answer\tchat\t\tBien.\tGood.\tconversation\t2" }, explicitErrors);
            Check(explicitErrors.Count == 0 && RuntimeLines.Chats(explicitTalk).Count == 1 && RuntimeLines.Chats(explicitTalk)[0][1].Id == "answer",
                "ID migration: explicit scene/seq columns group conversations independently of ID spelling", string.Join("; ", explicitErrors.ToArray()));
            var collisionErrors = new List<string>();
            RuntimeLines.Parse(new List<string> { "id\tkind\twhen\tspanish\tenglish", "fuel\treport\t\tA.\tA.", "rt_fuel\treport\t\tB.\tB." }, collisionErrors);
            Check(collisionErrors.Count == 1, "ID migration: legacy and canonical aliases cannot create duplicate templates", null);
            var oldMemory = SceneMemory.Parse(new[] { "rt_chat_legacy 12", "slot:version:rt_bo_greetings_1__mun:0 20", "bo_greetings_1 15", "bo_greetings_1__duna 18" });
            Check(oldMemory.LastSeq("chat_legacy") == 12 && oldMemory.LastSeq("rt_chat_legacy") == 12
                && oldMemory.LastSeq("slot:version:bo_greetings_1:0") == 20 && oldMemory.LastSeq("bo_greetings_1") == 18,
                "ID migration: repetition history preserves legacy identities and merges body aliases using the newest timestamp", null);
            var arbitraryMemory = SceneMemory.Parse(new[] { "slot:thing:rt_item 9", "slot:probe:rt_bo_greetings_1__mun:1:0 14" });
            Check(arbitraryMemory.LastSeq("slot:thing:rt_item") == 9 && arbitraryMemory.LastSeq("slot:thing:item") == -1
                && arbitraryMemory.LastSeq("slot:probe:bo_greetings_1:1:0") == 14,
                "ID migration: dialogue keys migrate without rewriting arbitrary vocabulary values", null);
            Check(Persona.JobForLine("fuel_low") == "pilot" && Persona.JobForLine("rt_fuel_low") == "pilot"
                && Persona.JobForLine("ec_low") == "engineer" && Persona.JobForLine("sci_pts") == "scientist",
                "ID migration: reply job preferences survive prefix removal", null);
            var structuredErrors = new List<string>();
            var structuredRows = new List<string> {
                "id\tkind\twhen\tspanish\tenglish\tscene\tseq\tevent\trole\tcore\tband\tbeep",
                "structured_1\tscene\tec<20\tHola, {body}. | Vista de {body}.\tHello, {body}. | View of {body}.\tstructured\t1\tprobe_chat\tmc\tokto\ttense\t",
                "structured_2\tscene\t\t\t[beeps happily]\tstructured\t2\t\tprobe\t\t\thappy",
                "separate\tscene\t\tBien.\tGood.\tseparate\t1\t\tcrew\t\t\t" };
            var structured = PhraseTable.Parse(RuntimeSceneTable.Compile(structuredRows, "structured.tsv", structuredErrors), structuredErrors);
            Check(structuredErrors.Count == 0 && structured.Get("structured_2").Core == "okto" && structured.Get("structured_2").Band == "tense"
                && structured.Get("separate").Core == "any" && structured.Get("separate").Band == "calm"
                && structured.Get("structured_1").RuntimeWhen == "ec<20",
                "category columns: scene settings inherit locally while when retains only the numeric predicate", string.Join("; ", structuredErrors.ToArray()));
            var bodyLine = structured.Get("structured_1");
            string previousBodySpeech = null;
            foreach (string bodyName in new[] { "the Mun", "Asteria" })
            {
                var bodyValues = new Dictionary<string, string> { { "body", bodyName } };
                var bodyResult = SubtitleSlots.Fill(new List<PhraseEntry> { bodyLine }, null, bodyValues, null,
                    (pool, choices) => "1", null, null, true);
                string said = RuntimeSpeech.Spoken(bodyResult[0].RuntimeSpanish);
                Check(bodyResult[0].English == "View of " + bodyName + "." && !string.IsNullOrEmpty(said)
                    && said.IndexOf('{') < 0 && said != previousBodySpeech,
                    "body variables: selected bilingual alternative resolves stock or modded body " + bodyName, said);
                previousBodySpeech = said;
            }

            var targetErrors = new List<string>();
            var targetTable = PhraseTable.Parse(RuntimeSceneTable.Compile(new List<string> {
                "id\tkind\twhen\tspanish\tenglish",
                "target_report\tscene\t\tVemos {target}.\tWe see {target}." }, "target.tsv", targetErrors), targetErrors);
            var targetLine = targetTable.Get("target_report");
            bool targetNamed;
            var targetResult = SubtitleSlots.Fill(new List<PhraseEntry> { targetLine }, null,
                new Dictionary<string, string> { { "target", "Station Alpha" } }, null, (pool, choices) => choices[0], null, null,
                true, false, out targetNamed, new Dictionary<string, string[]> { { "target", new[] { "Estación Alfa", "Station Alpha" } } });
            Check(targetErrors.Count == 0 && targetResult[0].English == "We see Station Alpha."
                && targetResult[0].RuntimeSpanish.Contains(RuntimeSpeech.MarkRaw("Estación Alfa")),
                "scene variables: named flight values use their paired spoken translation", null);
            Check(!SubtitleSlots.CanFill(new List<PhraseEntry> { targetLine }, null, new Dictionary<string, string>(), null, null),
                "scene variables: an unavailable target makes the scene ineligible", null);

            var routingErrors = new List<string>();
            var routed = RuntimeLines.Parse(new List<string> {
                "id\tkind\ton\tto\twhen\tspanish\tenglish",
                "named_event\tevent\tmymod.current\t\ton=mymod.legacy fuel<20\tHola.\tHello.",
                "named_reply\treply\t\trt_named*\t\tSí.\tYes." }, routingErrors);
            Check(routingErrors.Count == 0 && routed[0].On.Count == 1 && routed[0].On[0] == "mymod.current"
                && routed[0].Checks.Count == 1 && RuntimeLines.Answers(routed[1], "named_event", "event"),
                "routing columns: named on/to override inline routes and retain numeric conditions and legacy references", string.Join("; ", routingErrors.ToArray()));
            var probeColumnErrors = new List<string>();
            var probeColumns = ProbeRuntimeTable.Parse(new List<string> {
                "id\tkind\ton\twhen\tspanish\tenglish\tscene\tseq\tevent\trole\tcore\tbeep",
                "power_words\tprobe\tprobe.power\tec<20\tHola, {probe}.\tHello, {probe}.\tpower_scene\t1\tprobe_chat\tmc\tokto\t",
                "power_beep\tprobe\t\t\t\t[beeps happily]\tpower_scene\t2\t\tprobe\t\thappy" }, "Probe/power.tsv", probeColumnErrors);
            Check(probeColumnErrors.Count == 0 && probeColumns.Templates.Count == 1
                && probeColumns.Templates[0].On.Contains("probe.power") && probeColumns.Templates[0].ProbeLines[1].Mood == "happy",
                "probe columns: routing, inherited lineset and authored beep order compile together", string.Join("; ", probeColumnErrors.ToArray()));

            var nativeErrors = new List<string>();
            string nativeHeader = "clip_key\tscene\tseq\tevent\trole\tcore\tbeep\tspanish\tenglish\truntime_topic\twhen\tband\tphase";
            var nativeRows = new List<string> { nativeHeader,
                "native_1\trt_native\t1\tprobe_chat\tprobe\tcustom_lines\tcurious\t\t[beeps curiously]\tprobe.power\tec<20\tcalm\tany",
                "native_2\trt_native\t2\tprobe_chat\tmc\tcustom_lines\t\tHola, {probe}.\tHello, {probe}.\t\t\tcalm\tany",
                "native_3\trt_native\t3\tprobe_chat\tprobe\tcustom_lines\tproud\t\t[beeps proudly]\t\t\tcalm\tany",
                "native_4\trt_native\t4\tprobe_chat\tmc\tcustom_lines\t\tBatería al {ec} por ciento.\tBattery at {ec} percent.\t\t\tcalm\tany" };
            var native = ProbeRuntimeTable.Parse(nativeRows, "Example/Lonapse/Runtime_Probe/native.tsv", nativeErrors);
            var nativeNames = new Dictionary<string, string[]> { { "probe", new[] { "Test", "Test" } } };
            Check(nativeErrors.Count == 0 && native.Templates.Count == 1 && native.SceneRows.Count == 0,
                "Runtime_Probe contextual scenes compile without entering the fixed scene pool", string.Join(";", nativeErrors.ToArray()));
            RuntimeTemplate nativeTemplate = native.Templates[0];
            var nativeValues = new Dictionary<string, double> { { "ec", 12 }, { "x_core_custom_lines", 1 } };
            var nativeFit = RuntimeLines.Fitting(native.Templates, "event", "flight", nativeValues, nativeNames);
            Check(nativeFit.Count == 1 && nativeTemplate.Where.StartsWith("Example/Lonapse/Runtime_Probe/"), "Runtime_Probe preserves core conditions and mod identity", null);
            nativeValues["ec"] = 50;
            Check(RuntimeLines.Fitting(native.Templates, "event", "flight", nativeValues, nativeNames).Count == 0, "Runtime_Probe rejects a scene whose numeric condition does not hold", null);
            nativeValues.Remove("ec");
            Check(!ProbeRuntimeTable.CanFill(nativeTemplate, nativeValues, nativeNames), "Runtime_Probe checks slots in later MC lines, not only the first", null);
            nativeValues["ec"] = 12;
            var nativeFilled = ProbeRuntimeTable.Fill(nativeTemplate, nativeValues, nativeNames, new SceneMemory(), new Random(1));
            Check(nativeFilled.Count == 4 && nativeFilled[0].Role == "probe" && nativeFilled[1].Role == "mc"
                && nativeFilled[2].Mood == "proud" && nativeFilled[3].English == "Battery at 12 percent.",
                "Runtime_Probe fills all spoken lines and preserves authored beep order and mood", null);
            var invalidRows = new List<string>(nativeRows); invalidRows[2] = invalidRows[2].Replace("\t2\t", "\t1\t");
            var invalidErrors = new List<string>();
            Check(ProbeRuntimeTable.Parse(invalidRows, "bad.tsv", invalidErrors).Templates.Count == 0 && invalidErrors.Count > 0,
                "Runtime_Probe rejects duplicate sequence numbers instead of playing a partial scene", null);
            bool uniform = true, scriptsFill = true;
            foreach (string path in System.IO.Directory.GetFiles(probeRuntimeDir, "*.tsv"))
            {
                var sourceRows = System.IO.File.ReadAllLines(path);
                foreach (string row in sourceRows) uniform &= row.Split('\t').Length == sourceRows[0].Split('\t').Length;
            }
            var allNativeValues = ProbeContext.StressValues(Calm(), 0.8f, true);
            foreach (string slot in Slots.Numbers) allNativeValues[slot] = 50;
            var allNativeNames = new Dictionary<string, string[]>();
            foreach (string slot in RuntimeLines.NameSlots) allNativeNames[slot] = new[] { "Test", "Test" };
            allNativeNames["x_old"] = allNativeNames["x_new"] = new[] { "Test", "Test" };   // a rename
            foreach (RuntimeTemplate template in rtAll)
                if (template.ProbeLines != null) foreach (var speechLine in template.ProbeLines)
                    if (speechLine.Role != "probe") for (int version = 0; version < speechLine.Speech.Versions.Count; version++)
                    { string es, en; scriptsFill &= RuntimeLines.Fill(speechLine.Speech, version, allNativeValues, allNativeNames, out es, out en); }
            Check(uniform && scriptsFill, "all Runtime_Probe files use uniform scene columns and all authored speech fills", null);
        }
        int rtVersions = 0;
        foreach (RuntimeTemplate t in rtAll) rtVersions += t.Versions.Count;
        var kindCount = new Dictionary<string, int>();
        foreach (RuntimeTemplate t in rtAll) { int c0; kindCount.TryGetValue(t.Kind, out c0); kindCount[t.Kind] = c0 + 1; }
        var kc = new List<string>();
        foreach (var kv in kindCount) kc.Add(kv.Key + " " + kv.Value);
        Check(rtErr.Count == 0 && rtAll.Count >= 40 && rtVersions > rtAll.Count && rtFiles.Count >= 5
              && System.Linq.Enumerable.All(RuntimeLines.Kinds, k => kindCount.ContainsKey(k) || Array.IndexOf(RuntimeLines.ModKinds, k) >= 0),
              "runtime voice: Phrases/Runtime parses (" + rtFiles.Count + " files, " + rtVersions + " versions), every kind has templates (" + rtAll.Count + ": " + string.Join(", ", kc.ToArray()) + ")",
              string.Join(" ; ", rtErr.ToArray()));
        {
            // science talk: every stock experiment has its talks, a talk without a when always fills (every line keeps
            // a version without values), a version with a value only when the value is there
            List<List<RuntimeTemplate>> talks = RuntimeLines.Talks(rtAll);
            var perTopic = new Dictionary<string, int>();
            var emptyFail = new List<string>();
            var noNums = new Dictionary<string, double>();
            var crewN = new Dictionary<string, string[]> { { "self", new[] { "Jeb", "Jeb" } } };
            var mcN = new Dictionary<string, string[]> { { "kerbal", new[] { "Jeb", "Jeb" } } };
            foreach (List<RuntimeTemplate> t in talks)
            {
                foreach (string o in t[0].On) { int c0; perTopic.TryGetValue(o, out c0); perTopic[o] = c0 + 1; }
                bool plain = t[0].Checks.Count == 0 && t[0].Situations.Count == 0;
                if (plain && !RuntimeLines.TalkFits(t, "orbit", noNums, new Dictionary<string, string[]> { { "exp", new[] { "experimento", "experiment" } } }, new Dictionary<string, string[]>(), "scientist"))
                    emptyFail.Add(t[0].Id);
            }
            var lowTopics = new List<string>();
            foreach (string expId in EventWatchers.KnownExperiments)
            {
                int talkN;
                if (expId != "other" && (!perTopic.TryGetValue(expId, out talkN) || talkN < 22)) lowTopics.Add(expId + " " + talkN);
            }
            Check(talks.Count >= 338 && lowTopics.Count == 0 && perTopic.ContainsKey("science") && emptyFail.Count == 0,
                  "science talk: every stock experiment has at least 22 talks, the talks without a when fill without any value (" + talks.Count + " talks)",
                  "low " + string.Join(",", lowTopics.ToArray()) + " no fill " + string.Join(",", emptyFail.ToArray()));

            // with every value there, every version of every talk line fills (no slot the director never gives)
            var allNums = new Dictionary<string, double>();
            foreach (string n in Slots.Numbers) allNums[n] = 5;
            var allNames = new Dictionary<string, string[]>();
            foreach (string n in Slots.Names) allNames[n] = new[] { "Mun", "Mun" };
            allNames["self"] = allNames["kerbal"] = new[] { "Jeb", "Jeb" };
            var noFill = new List<string>();
            int talkVersions = 0;
            foreach (List<RuntimeTemplate> t in talks)
                foreach (RuntimeTemplate line in t)
                    for (int v = 0; v < line.Versions.Count; v++)
                    {
                        string fs, fe;
                        talkVersions++;
                        if (!RuntimeLines.Fill(line, v, allNums, allNames, out fs, out fe)) noFill.Add(line.Id + " v" + (v + 1));
                    }
            var special = talks.FindAll(t => t[0].Checks.Count > 0 || t[0].Situations.Count > 0);
            var firstTalk = talks.Find(t => t[0].Id == "st_x_first_1");
            var firstNums = new Dictionary<string, double> { { "sci_first", 1 }, { "sci", 3 } };
            var firstNames = new Dictionary<string, string[]>(crewN) { { "exp", new[] { "goo", "goo" } }, { "here", new[] { "Mun", "Mun" } } };
            var firstMc = new Dictionary<string, string[]>(mcN) { { "exp", new[] { "goo", "goo" } }, { "here", new[] { "Mun", "Mun" } } };
            Check(noFill.Count == 0 && special.Count >= 70 && firstTalk != null
                  && RuntimeLines.TalkFits(firstTalk, "landed", firstNums, firstNames, firstMc)
                  && !RuntimeLines.TalkFits(firstTalk, "landed", new Dictionary<string, double> { { "sci_first", 0 } }, firstNames, firstMc),
                  "science talk: every version fills with all values (" + talkVersions + " versions), " + special.Count + " talks fit only now (first data ...)",
                  string.Join(",", noFill.ToArray()));

            int talkTopic = 0, talkSci = 0;
            foreach (List<RuntimeTemplate> t in talks)
                if (!t[0].On.Contains("science")) { talkTopic++; if (t[0].TraitA == "scientist") talkSci++; }
            Check(talkTopic > 0 && talkSci * 4 >= talkTopic && talkSci * 3 <= talkTopic * 2,
                  "science talk: a fair share of the talks about one experiment need a scientist", talkSci + " of " + talkTopic);

            var medal = talks.Find(t => t[0].Id == "st_medal_1");
            var goo = talks.Find(t => t[0].Id == "st_mysterygoo_a_1");
            Check(medal != null && medal[0].McFirst && !RuntimeLines.TalkCrewLine(medal, 0) && RuntimeLines.TalkCrewLine(medal, 1)
                  && goo != null && !goo[0].McFirst && RuntimeLines.TalkCrewLine(goo, 0) && !RuntimeLines.TalkCrewLine(goo, 1)
                  && RuntimeLines.TalkFits(goo, "orbit", noNums, crewN, mcN, "scientist")
                  && RuntimeLines.TalkFits(goo, "orbit", noNums, crewN, mcN, "pilot"),
                  "science talk: explicit speakers preserve MC-first order and specialist wording has an other-job fallback", null);

            RuntimeTemplate temp = talks.Find(t => t[0].Id == "st_temperature_a03_1")[0];
            var tempNums = new Dictionary<string, double> { { "temp_c", -12.4 } };
            string tsp = null, ten = null;
            int tv = temp.Versions.FindIndex(v => v[1].Contains("{temp_c}"));
            bool tFilled = tv >= 0 && RuntimeLines.Fill(temp, tv, tempNums, crewN, out tsp, out ten);
            Check(tv >= 0 && !RuntimeLines.FillableVersions(temp, noNums, crewN).Contains(tv)
                  && RuntimeLines.FillableVersions(temp, tempNums, crewN).Contains(tv) && tFilled && ten.Contains("-12 degrees"),
                  "science talk: a thermometer version with {temp_c} only plays with the reading, and says it", tFilled ? ten : "not filled");

            var talkErr = new List<string>();
            var talkBad = RuntimeLines.ParseAll(new[] { new KeyValuePair<string, IList<string>>("t.tsv", new List<string> {
                "id\tkind\twhen\tspanish\tenglish",
                "st_ok_1\tscience_talk\ton=crewreport a=pilot\tA.\tA.", "st_ok_2\tscience_talk\t\tB.\tB.",
                "st_one_1\tscience_talk\ton=crewreport\tC.\tC.",
                "st_noon_1\tscience_talk\t\tD.\tD.", "st_noon_2\tscience_talk\t\tE.\tE.",
                "st_bjob_1\tscience_talk\ton=science b=pilot\tF.\tF.", "st_bjob_2\tscience_talk\t\tG.\tG.",
                "st_who_1\tscience_talk\ton=science who=probe\tH.\tH.", "st_who_2\tscience_talk\t\tI.\tI.",
                "st_late_1\tscience_talk\ton=science\tJ.\tJ.", "st_late_2\tscience_talk\twho=mc\tK.\tK.",
                "chat_st_1\tscience_talk\ton=science\tL.\tL.", "chat_st_2\tscience_talk\t\tM.\tM." }) }, talkErr);
            var okTalks = RuntimeLines.Talks(talkBad);
            string talkErrs = string.Join(" ; ", talkErr.ToArray());
            Check(okTalks.Count == 1 && okTalks[0][0].Id == "st_ok_1" && okTalks[0][0].TraitA == "pilot"
                  && System.Linq.Enumerable.All(new[] { "b=pilot", "who=probe", "st_one", "st_noon", "st_late", "chat_st_1" }, talkErrs.Contains),
                  "science talk: bad talks are reported (one line, no on=, b=, a bad who=, a when after line 1, a chat id)",
                  string.Join(" ; ", talkErr.ToArray()));

            // batch talks: experiments run close together in one talk. A single experiment (no exp_count) never fits
            // one, a batch of two fills every talk without an extra check with only the batch values
            var batchTalks = talks.FindAll(RuntimeLines.ForBatch);
            var batchNums = new Dictionary<string, double> { { "exp_count", 2 } };
            var batchCrew = new Dictionary<string, string[]>(crewN) { { "exp_list", new[] { "x", "goo and pressure" } } };
            var batchMc = new Dictionary<string, string[]>(mcN) { { "exp_list", new[] { "x", "goo and pressure" } } };
            var batchSingle = new List<string>();
            var batchNoFill = new List<string>();
            var singleNums = new Dictionary<string, double>(allNums);
            singleNums.Remove("exp_count");
            foreach (List<RuntimeTemplate> t in batchTalks)
            {
                if (RuntimeLines.TalkFits(t, "orbit", singleNums, allNames, allNames, "scientist")) batchSingle.Add(t[0].Id);
                bool plainBatch = RuntimeLines.SpecialChecks(t[0]) == 0 && t[0].Situations.Count == 0 && t[0].TraitA != "scientist"
                                  && t[0].Checks.Count == 1 && t[0].Checks[0].Value.Value <= 2;
                if (plainBatch && !RuntimeLines.TalkFits(t, "orbit", batchNums, batchCrew, batchMc, "pilot")) batchNoFill.Add(t[0].Id);
            }
            Check(batchTalks.Count >= 30 && batchSingle.Count == 0 && batchNoFill.Count == 0,
                  "science talk: " + batchTalks.Count + " batch talks, a single experiment never fits one, a batch of two always fills",
                  "single " + string.Join(",", batchSingle.ToArray()) + " no fill " + string.Join(",", batchNoFill.ToArray()));

            // sent or kept: a talk that says the data arrived needs data_sent=1, a kept talk data_sent=0, and that
            // check alone does not make a talk one that only fits now
            var fresh = talks.Find(t => t[0].Id == "st_fresh_data_1");
            var keepSafe = talks.Find(t => t[0].Id == "st_keep_safe_1");
            var sentN = new Dictionary<string, double> { { "data_sent", 1 } };
            var keptN = new Dictionary<string, double> { { "data_sent", 0 } };
            var expCrew = new Dictionary<string, string[]>(crewN) { { "exp", new[] { "x", "goo" } }, { "here", new[] { "x", "Mun" } } };
            var expMc = new Dictionary<string, string[]>(mcN) { { "exp", new[] { "x", "goo" } }, { "here", new[] { "x", "Mun" } } };
            Check(fresh != null && keepSafe != null
                  && RuntimeLines.TalkFits(fresh, "orbit", sentN, expCrew, expMc) && !RuntimeLines.TalkFits(fresh, "orbit", keptN, expCrew, expMc)
                  && !RuntimeLines.TalkFits(fresh, "orbit", noNums, expCrew, expMc)
                  && RuntimeLines.TalkFits(keepSafe, "orbit", keptN, expCrew, expMc) && !RuntimeLines.TalkFits(keepSafe, "orbit", sentN, expCrew, expMc)
                  && RuntimeLines.SpecialChecks(keepSafe[0]) == 0,
                  "science talk: data that arrived needs data_sent=1, kept data gets its own talks (data_sent=0)", null);

            // no link: experiments run close together get a batch chat among the kerbals, one experiment never does
            var nlChats = RuntimeLines.Chats(rtAll).FindAll(c => c[0].Checks.Exists(k => k.Key == "link" && k.Value.Value == 0) && c[0].On.Contains("science"));
            var nlBatch = nlChats.FindAll(RuntimeLines.ForBatch);
            var nlBatchNums = new Dictionary<string, double> { { "link", 0 }, { "exp_count", 2 }, { "data_sent", 0 } };
            var nlNamesA = new Dictionary<string, string[]> { { "self", new[] { "Jeb", "Jeb" } }, { "other", new[] { "Bill", "Bill" } }, { "exp_list", new[] { "x", "goo and pressure" } } };
            var nlNamesB = new Dictionary<string, string[]> { { "self", new[] { "Bill", "Bill" } }, { "other", new[] { "Jeb", "Jeb" } }, { "exp_list", new[] { "x", "goo and pressure" } } };
            var nlBatchFit = nlBatch.FindAll(c => RuntimeLines.ChatFits(c, "orbit", nlBatchNums, nlNamesA, nlNamesB, "pilot", "pilot"));
            Check(nlChats.Count >= 20 && nlBatch.Count >= 5 && nlBatchFit.Count >= 4 && nlBatch.Exists(c => c.Count == 1) && nlBatch.Exists(c => c.Count > 1),
                  "science without a link: " + nlChats.Count + " chats, " + nlBatch.Count + " for a batch (alone and with a crewmate), " + nlBatchFit.Count + " fit a batch of two",
                  null);

            string[] l1 = RuntimeLines.ListWords(new[] { "moco" }, new[] { "goo" }, 4);
            string[] l2 = RuntimeLines.ListWords(new[] { "moco", "presión" }, new[] { "goo", "pressure" }, 4);
            string[] l3 = RuntimeLines.ListWords(new[] { "moco", "presión", "informe" }, new[] { "goo", "pressure", "report" }, 4);
            string[] l5 = RuntimeLines.ListWords(new[] { "a", "b", "c", "d", "e" }, new[] { "a", "b", "c", "d", "e" }, 4);
            Check(l1[1] == "goo" && l2[0] == "moco y presión" && l2[1] == "goo and pressure"
                  && l3[0] == "moco, presión e informe" && l3[1] == "goo, pressure, and report"
                  && l5[0] == "a, b, c, d y más" && l5[1] == "a, b, c, d and more",
                  "science talk: {exp_list} joins the experiments (y, e before an i sound, and more)", l3[0] + " / " + l3[1] + " / " + l5[1]);
        }
        {
            // the shipped Phrases/Runtime_Probe tables after the shipped phrases.tsv, as PhraseClips.Build reads them: no bad
            // row, no key or scene twice, and every probe core has its runtime-only scenes
            string gdPhrases = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../GameData/Lonapse/Phrases"));
            string shipped = System.IO.Path.Combine(gdPhrases, "Crew");
            string[] extraPaths = System.IO.Directory.Exists(System.IO.Path.Combine(gdPhrases, "Probe"))
                ? System.IO.Directory.GetFiles(System.IO.Path.Combine(gdPhrases, "Probe"), "*.tsv") : new string[0];
            if (System.IO.Directory.Exists(shipped) && extraPaths.Length > 0)
            {
                Array.Sort(extraPaths, StringComparer.Ordinal);
                var exRows = new List<string>();
                var exErr = new List<string>();
                foreach (string folder in new[] { "Crew", "Probe" }) foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.Combine(gdPhrases, folder), "*.tsv"))
                {
                    var source = System.IO.File.ReadAllLines(f);
                    if (RuntimeSceneTable.IsSceneFile(source)) exRows.AddRange(RuntimeSceneTable.Compile(source, f, exErr));
                    else if (folder == "Probe") exRows.AddRange(ProbeRuntimeTable.Parse(source, f, exErr).SceneRows);
                }
                PhraseTable ex = PhraseTable.Parse(exRows, exErr);
                var perCore = new Dictionary<string, int>();
                foreach (PhraseScene sc in ex.Scenes)
                {
                    if (!sc.IsProbe || !sc.Lines[0].ClipKey.StartsWith("px_")) continue;
                    int c0; perCore.TryGetValue(sc.Core, out c0); perCore[sc.Core] = c0 + 1;
                }
                bool allCores = System.Linq.Enumerable.All(ProbeCores.Keys, k => perCore.ContainsKey(k) && perCore[k] >= 10);
                var pc = new List<string>();
                foreach (var kv in perCore) pc.Add(kv.Key + " " + kv.Value);
                Check(exErr.Count == 0 && allCores,
                      "runtime voice: shipped Phrases/Runtime_Probe parses after phrases.tsv, runtime probe scenes per core (" + string.Join(", ", pc.ToArray()) + ")",
                      string.Join(" ; ", exErr.Count > 5 ? exErr.GetRange(0, 5).ToArray() : exErr.ToArray()));
            }
            else Console.WriteLine("SKIP  runtime voice: no shipped phrases.tsv or Phrases/Runtime_Probe");
        }
        {
            // a report that talks to one kerbal by name gets a reply of its own (to=), not only the generic ones
            var noReply = new List<string>();
            foreach (RuntimeTemplate t in rtAll)
            {
                if (t.Kind != "report" || !t.NamesKerbal) continue;
                bool has = false;
                foreach (RuntimeTemplate r in rtAll)
                    if (r.Kind == "reply")
                        foreach (string to in r.To)
                            if (to == t.Id || (to.EndsWith("*") && t.Id.StartsWith(to.Substring(0, to.Length - 1)))) has = true;
                if (!has) noReply.Add(t.Id);
            }
            Check(noReply.Count == 0, "runtime voice: every report that names a kerbal has its own reply", string.Join(" ", noReply.ToArray()));
            // tourists: the career lines are for crew who work here, tourists get their own lines, answers and chats
            var careerOpen = new List<string>();
            int tourReports = 0, tourReplies = 0, tourA = 0, tourB = 0, tourPair = 0;
            foreach (RuntimeTemplate t in rtAll)
            {
                if (t.Kind == "report" && t.Where.StartsWith("crew.tsv") && !t.Id.StartsWith("crew_tourist"))
                {
                    bool gated = false;
                    foreach (var c in t.Checks) if (c.Key == "is_tourist" && c.Value.Value == 0) gated = true;
                    if (!gated) careerOpen.Add(t.Id);
                }
                if (t.Kind == "report" && RuntimeLines.ForTourist(t)) tourReports++;
                if (t.Kind == "reply" && RuntimeLines.ForTourist(t)) tourReplies++;
                if (t.Kind == "chat")
                {
                    bool sa = Persona.ChatSideFits(t.TraitA, "tourist") && t.TraitA != null, sb = Persona.ChatSideFits(t.TraitB, "tourist") && t.TraitB != null;
                    if (sa && sb) tourPair++; else if (sa) tourA++; else if (sb) tourB++;
                }
            }
            Check(careerOpen.Count == 0 && tourReports >= 5 && tourReplies >= 6 && tourA >= 24 && tourB >= 23 && tourPair >= 24,
                  "runtime voice: career lines skip tourists, tourists have own reports (" + tourReports + "), answers (" + tourReplies
                  + ") and chats (" + tourA + " tourist to crew, " + tourB + " crew to tourist, " + tourPair + " two tourists)",
                  string.Join(" ", careerOpen.ToArray()));
        }
        var rtBadErr = new List<string>();
        RuntimeLines.Parse(new List<string> { "id\tkind\twhen\tspanish\tenglish", "a\treport\tfuel<<2\tA {fuel}.\tA {fuel}.",
            "b\tnope\t\tB.\tB.", "c\treport\t\tC {fuel}.\tC.", "d\treport\t\tD {nothing}.\tD {nothing}.", "BadId\treport\t\tE.\tE.",
            "f\treport\torbit fuel>=2\tF {fuel}.\tF {fuel}.", "f\treport\t\tF.\tF.",
            "g\treport\t\tG. | G2.\tG.", "h\treport\t\tH {fuel}. | H.\tH {fuel}. | H {ec}." }, rtBadErr);
        Check(rtBadErr.Count == 8, "runtime voice: bad template rows are reported (condition, kind, slots differ, unknown slot, id, duplicate, version count, version slots)",
              rtBadErr.Count + ": " + string.Join(" ; ", rtBadErr.ToArray()));

        var vals = new Dictionary<string, double> { { "alt_km", 85.2 }, { "pe_km", 80.4 }, { "ap_km", 91.0 }, { "speed", 2281 }, { "fuel", 63 }, { "day", 3 },
                                                    { "inc_deg", 0.4 }, { "ec", 95 } };
        var nms = new Dictionary<string, string[]> { { "body", new[] { "Kérbin", "Kerbin" } }, { "vessel", new[] { "Kerbal X", "Kerbal X" } } };
        var orbit = RuntimeLines.Fitting(rtAll, "report", "orbit", vals, nms);
        string rs, re;
        RuntimeTemplate t0 = rtAll.Find(t => t.Id == "orbit");
        bool filled = t0 != null && RuntimeLines.Fill(t0, vals, nms, out rs, out re)
                      && re == "Stable orbit. Periapsis 80 km, apoapsis 91 km."
                      && RuntimeSpeech.Spoken(rs) == LonapseText.ReverseText("Órbita estable. Periapsis ochenta kilómetros, apoapsis noventa y un kilómetros.");
        Check(filled, "runtime voice: an orbit report, numbers in reversed Spanish words, digits in the subtitle",
              t0 == null ? "no orbit" : (RuntimeLines.Fill(t0, vals, nms, out rs, out re) ? RuntimeSpeech.Spoken(rs) + " / " + re : "fill failed"));
        var ids = new List<string>();
        foreach (RuntimeTemplate t in orbit) ids.Add(t.Id);
        Check(!ids.Contains("flight") && !ids.Contains("fuel_low") && !ids.Contains("orbit_inc") && !ids.Contains("node")
              && ids.Contains("fuel") && ids.Contains("vessel") && ids.Contains("orbit_eq") && ids.Contains("ec_ok")
              && RuntimeLines.Fitting(rtAll, "report", "landed", new Dictionary<string, double>(), new Dictionary<string, string[]>()).Count == 0,
              "runtime voice: templates fit the situation, the checks and the values there are", string.Join(", ", ids.ToArray()));

        // every template fills with every value, the check bounds are respected by a value that fits them
        var full = new Dictionary<string, double>();
        foreach (string k in RuntimeLines.NumberSlots) full[k] = 50;
        foreach (var value in ProbeContext.StressValues(Calm(), 0.8f, true)) full[value.Key] = value.Value;
        var fullN = new Dictionary<string, string[]>();
        foreach (string k in RuntimeLines.NameSlots) fullN[k] = new[] { "Nombre", "Name" };
        fullN["x_old"] = fullN["x_new"] = new[] { "Nombre", "Name" };   // a rename
        var badT = new List<string>();
        foreach (RuntimeTemplate t in rtAll)
        for (int v = 0; v < t.Versions.Count; v++)
        {
            string a1, a2;
            if (!RuntimeLines.Fill(t, v, full, fullN, out a1, out a2)) badT.Add(t.Id + " version " + (v + 1) + " does not fill");
            else if (a2.IndexOf('{') >= 0 || a1.IndexOf('{') >= 0) badT.Add(t.Id + " has a slot left");
            else if (PhraseTable.HasExplosionWord(a1) || PhraseTable.HasExplosionWord(a2)) badT.Add(t.Id + " has an explosion word");
            else if (RuntimeSpeech.Spoken(a1).IndexOfAny(new[] { '{', '}', '⟪', '⟫' }) >= 0) badT.Add(t.Id + " spoken text has marks left");
        }
        Check(badT.Count == 0, "runtime voice: every version of every template fills and speaks cleanly (" + rtVersions + ")", string.Join(" ; ", badT.ToArray()));
        {
            var stressFixture = Calm(); stressFixture.qKPa = 36; stressFixture.omega = 2; stressFixture.g = 4;
            stressFixture.heatRatio = 0.85; stressFixture.h = 800; stressFixture.vs = -35; stressFixture.fuelFrac = 0.08;
            int stressVersions = 0;
            foreach (string stressCause in new[] { "q", "heat", "spin", "gforce", "fuel", "ground", "plasma", "impulse", "engine_out", "any" })
                foreach (bool stressPanic in new[] { false, true })
                {
                    var stressNums = ProbeContext.StressValues(stressFixture, stressPanic ? 0.9f : 0.5f, stressPanic);
                    var stressFit = RuntimeLines.Fitting(rtAll, "event", "flight", stressNums, fullN)
                        .FindAll(line => line.On.Contains("probe.stress_" + stressCause));
                    bool clean = stressFit.Count == 1 && stressFit[0].Versions.Count >= 3;
                    foreach (RuntimeTemplate line in stressFit)
                        for (int version = 0; version < line.Versions.Count; version++)
                        {
                            string spokenStress, subtitleStress;
                            clean &= RuntimeLines.Fill(line, version, stressNums, fullN, out spokenStress, out subtitleStress);
                            stressVersions++;
                        }
                    Check(clean, "runtime probe stress: " + stressCause + (stressPanic ? " panic" : " tense") + " has three fillable versions and excludes the other band", null);
                }
            Check(stressVersions >= 60, "runtime probe stress has at least sixty bilingual variants", stressVersions.ToString());
            var stressBefore = ProbeContext.StressValues(stressFixture, 0.6f, false);
            Near(stressBefore["x_spin_rpm"], 60 / Math.PI, 0.001, "runtime probe spin converts radians per second to rpm");
            stressFixture.qKPa = 4;
            Check(!ProbeContext.StressReadingFresh(stressBefore, ProbeContext.StressValues(stressFixture, 0.5f, false), "q"), "runtime probe discards pressure readings after a large change", null);
            stressFixture.qKPa = double.NaN;
            Check(!ProbeContext.StressValues(stressFixture, 0.5f, false).ContainsKey("x_q_kpa"), "runtime probe does not speak invalid telemetry", null);
            Check(ProbeContext.StressCause("custom_cause") == "any", "unknown probe stress causes use neutral fallback wording", null);
            var sharedProbeCooldown = new ProbeRepeatCooldown();
            sharedProbeCooldown.Stamp("probe_stress_q", "probe_stress", "q", 0);
            Check(!sharedProbeCooldown.Allowed("pp_stress_q_any", "probe_stress", "q", 4, 45, 600), "runtime pressure warning prevents immediate recorded pressure fallback", null);
            sharedProbeCooldown.Clear(); sharedProbeCooldown.Stamp("pp_stress_q_any", "probe_stress", "q", 0);
            Check(!sharedProbeCooldown.Allowed("probe_stress_q", "probe_stress", "q", 4, 45, 600), "recorded pressure warning prevents immediate runtime pressure fallback", null);
            Check(RuntimeDelivery.KindFor("mc", "tense", "chatter", "probe_stress") == "mc.tense"
                && RuntimeDelivery.KindFor("mc", "panic", "chatter", "probe_stress") == "mc.mc_panic", "runtime probe stress uses tense and controlled panic MC deliveries", null);
        }

        {
            // versions: only the ones whose slots have a value are picked
            var vt = RuntimeLines.Parse(new List<string> { "kind\tid\twhen\tnote\tenglish\tspanish",
                "report\trt_v\t\tany note\tA {fuel}. | B {ec}. | C.\tA {fuel}. | B {ec}. | C." }, null);
            List<int> fv = vt.Count == 1 ? RuntimeLines.FillableVersions(vt[0], new Dictionary<string, double> { { "ec", 5 } }, null) : null;
            Check(fv != null && fv.Count == 2 && fv[0] == 1 && fv[1] == 2,
                  "runtime voice: columns by name, and a template only picks the versions it can fill", fv == null ? "parse failed" : string.Join(",", fv.ConvertAll(vx => vx.ToString()).ToArray()));
            var dupErr = new List<string>();
            RuntimeLines.ParseAll(new[] {
                new KeyValuePair<string, IList<string>>("a.tsv", new List<string> { "id\tkind\twhen\tspanish\tenglish", "x\treport\t\tX.\tX.", "chat_s_1\tchat\t\tS.\tS." }),
                new KeyValuePair<string, IList<string>>("b.tsv", new List<string> { "id\tkind\twhen\tspanish\tenglish", "x\treport\t\tX.\tX.", "chat_s_2\tchat\t\tS.\tS." }) }, dupErr);
            Check(dupErr.Count == 2, "runtime voice: an id is unique over all files, a chat stays in one file", string.Join(" ; ", dupErr.ToArray()));
        }
        Check(RuntimeLines.BiomeSpeakable("Highlands") == "Highlands" && RuntimeLines.BiomeSpeakable("Northern Basin") == "Northern Basin"
              && RuntimeLines.BiomeSpeakable("Côte Sauvage") == "Côte Sauvage" && RuntimeLines.BiomeSpeakable("#LOC_Pack_Biome3") == null
              && RuntimeLines.BiomeSpeakable("高地") == "高地" && RuntimeLines.BiomeSpeakable("Высокогорье") == "Высокогорье"
              && RuntimeLines.BiomeSpeakable("Northern Polar Highland Craters") == null && RuntimeLines.BiomeSpeakable("") == null,
              "runtime voice: Latin, Russian and Chinese biome names pass, untranslated tags and unsupported scripts do not", null);
        Check(RuntimeLines.VesselSpeakable("Kerbal X") == "Kerbal X" && RuntimeLines.VesselSpeakable("Señora Brillitos") == "Señora Brillitos"
              && RuntimeLines.VesselSpeakable("Восток 1") == "Восток 1" && RuntimeLines.VesselSpeakable("はやぶさ") == null
              && RuntimeLines.VesselSpeakable("KSP-Союз II") == "KSP-Союз 2" && RuntimeLines.VesselSpeakable("Союз高地") == "Союз高地"
              && RuntimeLines.VesselSpeakable("\U00020000 II") == "\U00020000 2" && RuntimeLines.VesselSpeakable("〇号") == "〇号"
              && RuntimeLines.VesselSpeakable("\U0003347F") == null && RuntimeLines.VesselSpeakable("神舟はやぶさ") == null
              && RuntimeLines.VesselSpeakable("Mun Lander II") == "Mun Lander 2",
              "runtime voice: Latin, Russian and Chinese vessel names pass, unsupported scripts do not", null);
        {
            // shadow: behind the body inside its cylinder is dark, in front or beside it is lit
            bool shadowOk = DcMath.InShadow(-700, 0, 0, 1e9, 0, 0, 600) && !DcMath.InShadow(700, 0, 0, 1e9, 0, 0, 600)
                            && !DcMath.InShadow(-700, 650, 0, 1e9, 0, 0, 600) && DcMath.InShadow(-5000, 100, 100, 1, 0, 0, 600)
                            && !DcMath.InShadow(-700, 0, 0, 0, 0, 0, 600);
            // personas in chats: a=dim b=brave, several keys for one kerbal must all hold
            var pErr = new List<string>();
            var pChats = RuntimeLines.Chats(RuntimeLines.Parse(new List<string> { "id\tkind\twhen\tspanish\tenglish",
                "chat_p_1\tchat\ta=dim a=pilot b=brave\tP.\tP.", "chat_p_2\tchat\t\tP.\tP.",
                "chat_q_1\tchat\ta=clever\tQ.\tQ.", "chat_q_2\tchat\t\tQ.\tQ." }, pErr));
            var pc = pChats.Count == 1 ? pChats[0] : null;
            var pn = new Dictionary<string, double>();
            bool personaOk = pc != null && pErr.Count == 2
                && RuntimeLines.ChatFits(pc, "orbit", pn, fullN, fullN, "pilot dim nervous", "engineer brave")
                && !RuntimeLines.ChatFits(pc, "orbit", pn, fullN, fullN, "pilot nervous", "engineer brave")
                && !RuntimeLines.ChatFits(pc, "orbit", pn, fullN, fullN, "scientist dim", "engineer brave")
                && new Persona(0.9f, 0.9f, false, false, "Pilot").ChatKeys == "pilot brave dim";
            // sunrise lines and recorded MC lines get the general replies, a to= reply only its own lines
            var rec = new RuntimeTemplate("cm_001", RuntimeLines.RecordedKind, "", "");
            var rRec = RuntimeLines.Replies(rtAll, rec, "orbit", new Dictionary<string, double>(),
                new Dictionary<string, string[]> { { "self", new[] { "Yeb", "Jeb" } } }).ConvertAll(t => t.Id);
            RuntimeTemplate sunT = rtAll.Find(t => t.Id == "sunrise_count");
            var rSun = RuntimeLines.Replies(rtAll, sunT, "orbit", new Dictionary<string, double>(),
                new Dictionary<string, string[]> { { "self", new[] { "Yeb", "Jeb" } } }).ConvertAll(t => t.Id);
            Check(shadowOk && personaOk && rRec.Contains("re_any") && !rRec.Contains("re_fuel") && !rRec.Contains("re_sunrise")
                  && rSun.Contains("re_sunrise") && rSun.Contains("re_any"),
                  "runtime voice: sunrise shadow test, persona checks in chats, replies to sunrise and recorded MC lines",
                  "shadow " + shadowOk + " persona " + personaOk + " (" + string.Join(" ; ", pErr.ToArray()) + ") / " + string.Join(",", rRec.ToArray()) + " / " + string.Join(",", rSun.ToArray()));
        }
        {
            var aBase = new Dictionary<string, double> { { "arrival_base", 1 } };
            var aStation = new Dictionary<string, double> { { "arrival_base", 0 } };
            var aNames = new Dictionary<string, string[]> { { "base", new[] { "Duna Base", "Duna Base" } },
                { "resident", new[] { "Bill", "Bill" } }, { "body", new[] { "Duna", "Duna" } }, { "self", new[] { "Yeb", "Jeb" } } };
            var aBare = new Dictionary<string, string[]> { { "base", new[] { "Duna Base", "Duna Base" } },
                { "body", new[] { "Duna", "Duna" } }, { "self", new[] { "Yeb", "Jeb" } } };
            var aNone = new Dictionary<string, string[]> { { "body", new[] { "Duna", "Duna" } }, { "self", new[] { "Yeb", "Jeb" } } };
            var emptyValues = new Dictionary<string, double>();
            aNames["probe"] = new[] { "OKTO", "OKTO" };
            var greetings = rtAll.FindAll(t => t.Kind == "arrival" || t.Kind == "arrival_probe");
            var visitor = rtAll.FindAll(t => t.On.Contains("probe.arrival") || t.On.Contains("probe.arrival_peer"));
            var arrivalIds = new HashSet<string>();
            bool pairs = true;
            foreach (var t in greetings)
            {
                var values = t.Kind == "arrival_probe" ? emptyValues : t.Id.StartsWith("arrival_station_") ? aStation : aBase;
                var replies = RuntimeLines.Replies(rtAll, t, "orbit", values, aNames);
                pairs &= arrivalIds.Add(t.Id) && RuntimeLines.Holds(t, "orbit", values)
                    && RuntimeLines.FillableVersions(t, values, aNames).Count > 0
                    && RuntimeLines.FillableVersions(t, values, aNone).Count == 0
                    && replies.Count == 1 && replies[0].Id == "re_" + t.Id;
            }
            foreach (var t in visitor)
            {
                var values = t.On.Contains("probe.arrival") ? aStation : emptyValues;
                pairs &= arrivalIds.Add(t.Id) && ProbeRuntimeTable.CanFill(t, values, aNames)
                    && !ProbeRuntimeTable.CanFill(t, values, aNone) && t.ProbeLines.Count == 2
                    && t.ProbeLines[0].Role == "mc" && t.ProbeLines[1].Role == "probe";
            }
            Check(pairs && arrivalIds.Count == 120 && greetings.FindAll(t => t.Kind == "arrival").Count == 30
                && greetings.Count == 60 && visitor.Count == 60 && visitor.FindAll(t => t.On.Contains("probe.arrival")).Count == 30,
                "arrival: 30 distinct scenes per visitor and resident pairing with matching answers", arrivalIds.Count.ToString());
            var bases = RuntimeLines.Fitting(rtAll, "arrival", "orbit", aBase, aBare);
            var stations = RuntimeLines.Fitting(rtAll, "arrival", "orbit", aStation, aBare);
            var dockedRec = new RuntimeTemplate("arrival_radio_02_1", RuntimeLines.RecordedKind, "", "");
            Check(bases.Exists(t => t.Id == "arrival_base_boots") && !bases.Exists(t => t.Id == "arrival_base_coffee")
                && !bases.Exists(t => t.Id.StartsWith("arrival_station_")) && stations.Exists(t => t.Id == "arrival_station_port")
                && !stations.Exists(t => t.Id.StartsWith("arrival_base_"))
                && !RuntimeLines.Replies(rtAll, dockedRec, "orbit", aBase, aNames).Exists(t => t.Id.StartsWith("re_arrival_")),
                "arrival: location, optional resident and docking reply isolation", null);
        }
        {
            // crew replies: a reply answers its to= lines, or any report and warp line without one
            var rn = new Dictionary<string, string[]> { { "self", new[] { "Yeb", "Jeb" } }, { "vessel", new[] { "Kerbal X", "Kerbal X" } },
                                                        { "body", new[] { "Kérbin", "Kerbin" } } };
            var rv = new Dictionary<string, double> { { "fuel", 12 }, { "crew", 3 } };
            RuntimeTemplate fuelLow = rtAll.Find(t => t.Id == "fuel_low"), dockFar = rtAll.Find(t => t.Id == "dock_far"),
                            orbitInc = rtAll.Find(t => t.Id == "orbit_inc"), sciPts = rtAll.Find(t => t.Id == "sci_pts");
            var rFuel = RuntimeLines.Replies(rtAll, fuelLow, "orbit", rv, rn).ConvertAll(t => t.Id);
            var rDock = RuntimeLines.Replies(rtAll, dockFar, "orbit", rv, rn).ConvertAll(t => t.Id);
            var rOrbit = RuntimeLines.Replies(rtAll, orbitInc, "orbit", rv, rn).ConvertAll(t => t.Id);
            var rSci = RuntimeLines.Replies(rtAll, sciPts, "orbit", rv, rn).ConvertAll(t => t.Id);
            var toErr = new List<string>();
            var toParsed = RuntimeLines.Parse(new List<string> { "id\tkind\twhen\tspanish\tenglish", "r1\treport\tto=fuel\tA.\tA.",
                "r2\treply\tto=fuel\tB.\tB.", "r3\treply\tto=fuel* to=ec\tC.\tC." }, toErr);
            Check(rFuel.Contains("re_fuel_low") && rFuel.Contains("re_any") && rFuel.Contains("re_vessel") && !rFuel.Contains("re_fuel")
                  && rDock.Count == 0 && rOrbit.Contains("re_orbit") && rSci.Contains("re_sci") && !rSci.Contains("re_any")
                  && toErr.Count == 1 && toParsed.Count == 2,
                  "runtime voice: crew replies answer their own MC lines, the general ones any report",
                  string.Join(",", rFuel.ToArray()) + " / dock " + rDock.Count + " / " + string.Join(",", rOrbit.ToArray()) + " / " + string.Join(",", rSci.ToArray())
                  + " / " + string.Join(" ; ", toErr.ToArray()));
            {
                var en = new Dictionary<string, double> { { "splashed", 0 }, { "eva_grounded", 1 }, { "eva_thrusting", 0 }, { "jet", 80 }, { "ship_m", 120 }, { "eva_mins", 6 }, { "at_home", 0 }, { "day", 3 } };
                var enm = new Dictionary<string, string[]> { { "kerbal", new[] { "Yeb", "Jeb" } }, { "here", new[] { "Mun", "Mun" } },
                                                            { "biome", new[] { "Midlands", "Midlands" } }, { "vessel", new[] { "Kerbal X", "Kerbal X" } } };
                Check(kindCount["eva"] >= 120, "EVA: at least 120 contextual reports", kindCount["eva"].ToString());
                var evaErrors = new List<string>();
                var evaTable = PhraseTable.Parse(DialogueTable.Parse(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/eva_flag.tsv"), "eva_flag.tsv", evaErrors).SceneRows(), evaErrors);
                int checks = evaTable.ScenesFor("eva_check", null, null).Count;
                Check(checks >= 120 && evaErrors.Count == 0, "EVA: at least 120 check-ins", checks.ToString());
                // the director only picks chatter with on_eva=1 outside, and a cabin has no such value
                var outside = evaTable.ScenesFor("chatter", "calm", null);
                var silent = outside.FindAll(walk => !walk.Lines[0].Asks("on_eva=1"));
                bool everywhere = true;
                foreach (string place in new[] { FlightPhase.Orbit, FlightPhase.Coast, FlightPhase.Landed })
                    everywhere &= outside.Exists(walk => walk.Phase == place);
                Check(outside.Count >= 70 && silent.Count == 0 && everywhere && !outside.Exists(walk => walk.Phase == "any"),
                      "EVA: calm chatter for orbit, coast and the ground, all of it written for outside", outside.Count + " / " + silent.Count);
                var checkIns = evaTable.ScenesFor("eva_check", null, null);
                Check(checkIns.Exists(walk => walk.Lines[0].Asks("suit_talk=1")) && checkIns.Exists(walk => walk.Lines[0].Asks("inspect=1"))
                      && checkIns.Exists(walk => !walk.Lines[0].Asks("suit_talk=1")), "EVA: a check-in says itself that it is about work or the suit", null);
                var groupTalk = outside.FindAll(walk => walk.Id.StartsWith("eva_calm_") && walk.Lines.Exists(said => !LoneWords.Fits(said.Role, said.English)));
                Check(groupTalk.Count == 0, "EVA: somebody alone outside fits every new small talk", string.Join(" ", groupTalk.ConvertAll(walk => walk.Id).ToArray()));
                var evaFit = RuntimeLines.Fitting(rtAll, "eva", "landed", en, enm).ConvertAll(t => t.Id);
                var closeEva = new Dictionary<string, double>(en) { { "eva_wonder", 0 }, { "eva_first", 0 } };
                closeEva["ship_m"] = 5;
                closeEva["near_hull"] = 0;
                var inspection = rtAll.Find(t => t.Id == "eva_latch");
                Check(RuntimeLines.FillableVersions(inspection, closeEva, enm).Count == 0,
                      "EVA: five metres from the ship centre alone does not permit inspection", null);
                closeEva["near_hull"] = 1;
                closeEva["inspect"] = 0;
                Check(RuntimeLines.FillableVersions(inspection, closeEva, enm).Count == 0, "EVA: no maintenance right after going out", null);
                closeEva["inspect"] = 1;
                Check(inspection.Checks.Exists(c => c.Key == "inspect") && rtAll.Find(t => t.Id == "chat_evasuit68_1").Checks.Exists(c => c.Key == "suit_talk")
                      && rtAll.Find(t => t.Id == "chat_evasuit68_1").Checks.Exists(c => c.Key == "on_eva"), "EVA: a line says itself that it is about work or the suit", null);
                Check(RuntimeLines.FillableVersions(inspection, closeEva, enm).Count > 0,
                      "EVA: standing beside a part permits inspection on a long ship", null);
                closeEva["at_home"] = 1;
                closeEva["eva_mins"] = 0;
                var nearLine = rtAll.Find(t => t.Id == "eva_near");
                Check(RuntimeLines.FillableVersions(nearLine, closeEva, enm).Count == 1,
                      "EVA: no hatch reminder on Kerbin", null);
                closeEva["at_home"] = 0;
                Check(RuntimeLines.FillableVersions(nearLine, closeEva, enm).Count == 2,
                      "EVA: hatch reminder available near the ship just after exiting away from home", null);
                closeEva["eva_mins"] = 2;
                Check(RuntimeLines.FillableVersions(nearLine, closeEva, enm).Count == 1,
                      "EVA: hatch reminder expires after two minutes", null);
                var orbitNums = new Dictionary<string, double>(en) { { "tag_orbit", 1 } };
                orbitNums["eva_grounded"] = 0;
                RuntimeTemplate evaGeneric = rtAll.Find(t => t.Id == "eva");
                var orbitVersions = RuntimeLines.FillableVersions(evaGeneric, orbitNums, enm);
                Check(!orbitVersions.Exists(i => evaGeneric.Versions[i][1].Contains("one foot")),
                      "EVA: orbital and ladder reports cannot select the walking alternative", null);
                orbitNums["eva_thrusting"] = 1;
                var thrusting = RuntimeLines.Fitting(rtAll, "eva", "orbit", orbitNums, enm);
                orbitNums["eva_thrusting"] = 0;
                var coasting = RuntimeLines.Fitting(rtAll, "eva", "orbit", orbitNums, enm);
                Check(thrusting.Exists(t => t.Id == "eva_jet_orbit") && !coasting.Exists(t => t.Id == "eva_jet_orbit"),
                      "EVA: orbital jetpack lines require active thrust, without a body restriction", null);
                var waterNums = new Dictionary<string, double>(en) { { "tag_landed", 1 }, { "link", 1 } };
                waterNums["splashed"] = 1; waterNums["eva_grounded"] = 0;
                var waterReports = RuntimeLines.Fitting(rtAll, "eva", "landed", waterNums, enm);
                Check(waterReports.Exists(t => t.Id == "eva_water") && !waterReports.Exists(t => t.Id == "eva_landed"),
                      "EVA: splashed reports select water lines and exclude dry ground", null);
                var waterNames = new Dictionary<string, string[]>(enm) { { "self", new[] { "Yeb", "Jeb" } } };
                foreach (string topic in new[] { "evareport", "surfacesample" })
                {
                    var waterTalks = RuntimeLines.Talks(rtAll).FindAll(t => t[0].On.Contains(topic)
                        && RuntimeLines.TalkFits(t, "landed", waterNums, waterNames, enm, "scientist"));
                    Check(waterTalks.Count == 3 && waterTalks.TrueForAll(t => t[0].Id.Contains("_water")),
                          "water science: " + topic + " uses complete water exchanges, with no rock or walking scenes", waterTalks.Count.ToString());
                    var waterChats = RuntimeLines.Chats(rtAll).FindAll(t => t[0].On.Contains(topic)
                        && RuntimeLines.ChatFits(t, "landed", waterNums, waterNames, waterNames));
                    Check(waterChats.Exists(t => t[0].Id == "chat_" + topic + "_water"),
                          "water science: " + topic + " has a suitable event chat too", null);
                }
                RuntimeTemplate flagNamed = rtAll.Find(t => t.Id == "flag_named");
                var fn = new Dictionary<string, string[]>(enm) { { "flag", new[] { "Bob", "Bob" } }, { "self", new[] { "Yeb", "Jeb" } } };
                var flagRe = flagNamed != null ? RuntimeLines.Replies(rtAll, flagNamed, "landed", en, fn).ConvertAll(t => t.Id) : new List<string>();
                var noFlag = RuntimeLines.Fitting(rtAll, "flag", "landed", en, enm).ConvertAll(t => t.Id);
                Check(evaFit.Contains("eva_far") && evaFit.Contains("eva_jet") && evaFit.Contains("eva_away") && evaFit.Contains("eva_time")
                      && !evaFit.Contains("eva_near") && !evaFit.Contains("eva_jet_low") && !evaFit.Contains("eva_orbit")
                      && flagRe.Contains("re_flag_named") && flagRe.Contains("re_flag") && !noFlag.Contains("flag_named") && noFlag.Contains("flag_ship"),
                      "runtime voice: EVA lines fit the jetpack, the ship distance and the time outside. Flag lines get the planter's answer",
                      string.Join(",", evaFit.ToArray()) + " / " + string.Join(",", flagRe.ToArray()));
            }
            {
                var evaChats = RuntimeLines.Chats(rtAll).FindAll(c => c[0].AboutEva);
                var na = new Dictionary<string, string[]> { { "self", new[] { "Yeb", "Jeb" } }, { "other", new[] { "Bil", "Bill" } },
                                                           { "vessel", new[] { "Kerbal X", "Kerbal X" } }, { "biome", new[] { "Midlands", "Midlands" } } };
                var nb = new Dictionary<string, string[]>(na);
                nb["self"] = new[] { "Bil", "Bill" };
                nb["other"] = new[] { "Yeb", "Jeb" };
                var onEva = new Dictionary<string, double> { { "on_eva", 1 }, { "pair_m", 50 }, { "jet", 20 }, { "ship_m", 80 }, { "eva_mins", 12 } };
                var inside = new Dictionary<string, double> { { "fuel", 50 }, { "crew", 2 } };
                List<RuntimeTemplate> pair = evaChats.Find(c => c[0].Id == "chat_evapair_1");
                bool evaFits = pair != null && RuntimeLines.ChatFits(pair, "landed", onEva, na, nb, "pilot", "scientist");
                bool insideFits = evaChats.Exists(c => RuntimeLines.ChatFits(c, "landed", inside, na, nb, "pilot brave", "scientist nervous"));
                int suitScenes = evaChats.FindAll(c => c[0].Id.StartsWith("chat_eva", StringComparison.Ordinal)).Count;
                Check(suitScenes >= 120 && evaFits && !insideFits,
                      "runtime voice: EVA suit radio chats fit on EVA with their values, never inside", evaChats.Count + " EVA chats");

                // radio chats between two vessels: only with apart, and the a_eva/b_eva checks pick the right side
                var allChats = RuntimeLines.Chats(rtAll);
                var apartChats = allChats.FindAll(c => c[0].AboutApart);
                var shipToEva = new Dictionary<string, double> { { "apart", 1 }, { "a_eva", 0 }, { "b_eva", 1 }, { "pair_m", 80 }, { "link", 1 }, { "eva_mins", 12 } };
                var evaToShip = new Dictionary<string, double> { { "apart", 1 }, { "a_eva", 1 }, { "b_eva", 0 }, { "pair_m", 80 }, { "jet", 20 }, { "link", 1 } };
                var na2 = new Dictionary<string, string[]>(na) { { "my_ship", new[] { "Kerbal X", "Kerbal X" } } };
                var nb2 = new Dictionary<string, string[]>(nb) { { "their_ship", new[] { "Kerbal X", "Kerbal X" } } };
                var se = apartChats.FindAll(c => RuntimeLines.ChatFits(c, "landed", shipToEva, na2, nb2)).ConvertAll(c => c[0].Id);
                var es = apartChats.FindAll(c => RuntimeLines.ChatFits(c, "landed", evaToShip, nb2, na2)).ConvertAll(c => c[0].Id);
                bool noApartInside = !apartChats.Exists(c => RuntimeLines.ChatFits(c, "landed", inside, na, nb));
                Check(apartChats.Count >= 12 && se.Contains("chat_rshipeva_1") && !se.Contains("chat_rjet_1")
                      && es.Contains("chat_rjet_1") && !es.Contains("chat_rshipeva_1") && !se.Contains("chat_rnolink_1") && noApartInside
                      && !apartChats.Exists(c => c[0].AboutEva || c[0].IsEvent),
                      "runtime voice: radio chats between two vessels fit the side of each kerbal, never in one cabin",
                      apartChats.Count + " radio chats, ship to EVA " + string.Join(",", se.ToArray()) + " / EVA to ship " + string.Join(",", es.ToArray()));

                // event chats: only on their event, one line for a kerbal alone, link picks Control or not
                var ev = allChats.FindAll(c => c[0].IsEvent);
                Func<string, bool, double, List<string>> evFit = (e, alone, link) => ev.FindAll(c => RuntimeLines.OnFits(c[0], e) && alone == (c.Count == 1)
                    && RuntimeLines.ChatFits(c, "landed", new Dictionary<string, double> { { "splashed", 0 }, { "link", link }, { "at_home", 0 } },
                        new Dictionary<string, string[]>(na) { { "here", new[] { "la Mun", "Mun" } }, { "exp", new[] { "x", "surface sample" } },
                                                               { "device", new[] { "x", "the antenna" } } }, nb)).ConvertAll(c => c[0].Id);
                List<string> sampleLink = evFit("surfacesample", true, 1), sampleNo = evFit("surfacesample", true, 0),
                             flagAloneLink = evFit("flag", true, 1), flagAloneNo = evFit("flag", true, 0), flagPair = evFit("flag", false, 1),
                             deploy = evFit("deploy", true, 1), tempNo = evFit("temperaturescan", true, 0);
                bool noControlWithoutLink = !ev.Exists(c => c[0].Checks.Exists(k => k.Key == "link" && k.Value.Value == 0)
                                                            && c.Exists(l => l.Versions.Exists(vv => System.Text.RegularExpressions.Regex.IsMatch(vv[1], @"\bControl\b"))));
                Check(ev.Count >= 15 && sampleLink.Contains("chat_ssample_1") && !sampleLink.Contains("chat_ssamplenolink_1")
                      && sampleNo.Contains("chat_ssamplenolink_1") && flagAloneLink.Count == 0 && flagAloneNo.Contains("chat_fsolo_1")
                      && flagPair.Contains("chat_fflag_1") && deploy.Contains("chat_sdeploy_1") && tempNo.Contains("chat_snolink_1")
                      && !tempNo.Contains("chat_ssamplenolink_1") && noControlWithoutLink
                      && !RuntimeLines.OnFits(ev.Find(c => c[0].Id == "chat_snolink_1")[0], "flag")
                      && !RuntimeLines.OnFits(ev.Find(c => c[0].Id == "chat_snolink_1")[0], "deploy"),
                      "runtime voice: event chats play on their event, alone one line, without a link never to Control",
                      ev.Count + " event chats; sample " + string.Join(",", sampleLink.ToArray()) + " / " + string.Join(",", sampleNo.ToArray())
                      + "; flag " + string.Join(",", flagAloneNo.ToArray()) + " / " + string.Join(",", flagPair.ToArray()));
                var resetTalks = RuntimeLines.Talks(rtAll).FindAll(c => RuntimeLines.OnFits(c[0], "reset"));
                var resetChats = ev.FindAll(c => RuntimeLines.OnFits(c[0], "reset"));
                Check(resetTalks.Count >= 6 && resetTalks.TrueForAll(c => c[0].On.Contains("reset") && !RuntimeLines.OnFits(c[0], "mysterygoo"))
                      && resetTalks.Exists(RuntimeLines.ForBatch) && resetChats.Exists(c => c.Count == 1) && resetChats.Exists(c => c.Count > 1)
                      && resetChats.TrueForAll(c => c[0].On.Contains("reset") && !RuntimeLines.OnFits(c[0], "mysterygoo"))
                      && rtAll.Exists(t => t.On.Contains("probe.science_reset")),
                      "runtime voice: a reset experiment only gets the lines about a reset, and no other experiment gets those",
                      resetTalks.Count + " talks, " + resetChats.Count + " chats");
                foreach (string hand in new[] { "restore", "evarun" })
                {
                    var handTalks = RuntimeLines.Talks(rtAll).FindAll(c => RuntimeLines.OnFits(c[0], hand));
                    var handChats = ev.FindAll(c => RuntimeLines.OnFits(c[0], hand));
                    Check(handTalks.Count >= 10 && handTalks.TrueForAll(c => c[0].On.Contains(hand)) && handChats.Exists(c => c.Count == 1)
                          && handChats.Exists(c => c.Count > 1) && handChats.TrueForAll(c => c[0].On.Contains(hand) && !RuntimeLines.OnFits(c[0], "mysterygoo")),
                          "EVA science: " + hand + " only gets its own lines, with and without a signal", handTalks.Count + " talks, " + handChats.Count + " chats");
                }
                var kitTalks = RuntimeLines.Talks(rtAll).FindAll(c => c[0].On.Contains("evascience"));
                var kitWrong = new List<string>();
                for (int act = 0; act <= 3; act++)
                {
                    var kitNums = new Dictionary<string, double> { { "link", 1 }, { "at_home", 0 }, { "low_g", 1 } };
                    if (act > 0) kitNums["eva_kit"] = act;
                    var kitNames = new Dictionary<string, string[]> { { "self", new[] { "Yeb", "Jeb" } }, { "kerbal", new[] { "Yeb", "Jeb" } }, { "here", new[] { "Mun", "Mun" } }, { "exp", new[] { "a", "a" } } };
                    var fits = kitTalks.FindAll(c => RuntimeLines.TalkFits(c, act == 3 ? "orbit" : "landed", kitNums, kitNames, kitNames, "scientist"));
                    if (fits.Count != (act == 0 ? 4 : 10)) kitWrong.Add(act + ":" + fits.Count);
                }
                Check(kitWrong.Count == 0, "EVA science: golf, the banana and the spinning part each get their own lines, an unknown act only the general ones",
                      string.Join(" ", kitWrong.ToArray()));
                var sciOn = rtAll.FindAll(t => (t.Kind == "science" || t.Kind == "science_pts") && t.On.Count > 0).ConvertAll(t => t.Id);
                Check(sciOn.Contains("sci_sample_pts") && sciOn.Contains("sci_deploy") && sciOn.Contains("sci_evarep"),
                      "runtime voice: Mission Control has science lines for the EVA experiments and deployed parts", string.Join(",", sciOn.ToArray()));
                var oneErr = new List<string>();
                var one = RuntimeLines.ParseAll(new[] { new KeyValuePair<string, IList<string>>("a.tsv", new List<string> {
                    "id\tkind\twhen\tspanish\tenglish", "chat_ok_1\tchat\ton=flag\tA.\tA.", "chat_bad_1\tchat\t\tB.\tB.",
                    "x\treport\ton=flag\tX.\tX.", "chat_ev_1\tchat\ton=nothing\tE.\tE." }) }, oneErr);
                Check(one.Count == 1 && one[0].Id == "chat_ok_1" && oneErr.Count == 3,
                      "runtime voice: an event chat may have one line, a normal chat not, on= only on chats and science, known events only",
                      string.Join(" ; ", oneErr.ToArray()));
            }
            {
                // the API for other mods: a mod's own file next to the Lonapse files, with an example mod
                string exPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../docs/api/example_mod.tsv"));
                var modFiles = new List<KeyValuePair<string, IList<string>>>(rtFiles);
                modFiles.Add(new KeyValuePair<string, IList<string>>("ExampleMod/Lonapse/example_mod.tsv",
                    System.IO.File.ReadAllLines(exPath, System.Text.Encoding.UTF8)));
                var modErr = new List<string>();
                List<RuntimeTemplate> withMod = RuntimeLines.ParseAll(modFiles, modErr);
                withMod.AddRange(rtAll.FindAll(t => t.ProbeLines != null));
                var mine = withMod.FindAll(t => t.Where.StartsWith("ExampleMod/", StringComparison.Ordinal));
                ModEventInfo repair = ModEvents.Info(withMod, "examplemod.repair_done");
                ModEventInfo supplies = ModEvents.Info(withMod, "examplemod.supplies_low");
                ModEventInfo exp = ModEvents.Info(withMod, "examplemod.experiment_done");
                List<string> modIds = ModEvents.Ids(withMod).FindAll(i => i.StartsWith("examplemod.", StringComparison.Ordinal));
                Check(modErr.Count == 0 && mine.Count >= 10 && withMod.Count == rtAll.Count + mine.Count
                      && repair.HasChat && repair.HasMc && repair.Cooldown == 180 && repair.Priority == 1 && repair.Who == "any"
                      && supplies.Priority == 2 && supplies.Cooldown == 600 && exp.Who == "mc" && exp.Priority == 0 && exp.HasLines
                      && !ModEvents.Info(withMod, "examplemod.nothing").HasLines && modIds.Count == 3 && modIds[0] == "examplemod.experiment_done",
                      "mod API: the example mod file parses next to the Lonapse files, with its meta settings",
                      mine.Count + " mod templates; " + string.Join(" ; ", modErr.ToArray()));
                var repairOpener = mine.Find(t => t.Id == "chat_examplemod_repair_1").Dialogue;
                var repairNames = new Dictionary<string, string[]> { { "other", new[] { "Bob", "Bob" } },
                    { "x_part", new[] { "la antena", "the antenna" } } };
                var repairNumbers = new Dictionary<string, double>();
                RuntimeLines.ActorConditions(repairNumbers, "engineer nervous", "scientist");
                var expertRepair = repairOpener.Matching(repairNumbers, repairNames);
                RuntimeLines.ActorConditions(repairNumbers, "pilot", "scientist");
                var cautiousRepair = repairOpener.Matching(repairNumbers, repairNames);
                RuntimeLines.ActorConditions(repairNumbers, "pilot nervous", "scientist");
                var nervousRepair = repairOpener.Matching(repairNumbers, repairNames);
                Check(expertRepair.Count == 1 && repairOpener.Alternatives[expertRepair[0]].Id == "chat_examplemod_repair_1"
                    && cautiousRepair.Count == 1 && repairOpener.Alternatives[cautiousRepair[0]].Id == "chat_examplemod_repair_1__v02"
                    && nervousRepair.Count == 1 && repairOpener.Alternatives[nervousRepair[0]].Id == "chat_examplemod_repair_1__nervous",
                    "API examples: repair wording distinguishes profession from personality and prefers the matching trait", null);
                // DeepFreeze: the lines Lonapse ships in Compat/DeepFreeze, read as that mod's files
                {
                    string dfPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../GameData/Lonapse/Compat/DeepFreeze/deepfreeze.tsv"));
                    var dfFiles = new List<KeyValuePair<string, IList<string>>>(rtFiles);
                    dfFiles.Add(new KeyValuePair<string, IList<string>>("DeepFreeze/Lonapse/deepfreeze.tsv",
                        System.IO.File.ReadAllLines(dfPath, System.Text.Encoding.UTF8)));
                    var dfErr = new List<string>();
                    List<RuntimeTemplate> dfAll = RuntimeLines.ParseAll(dfFiles, dfErr);
                    var dfBad = new List<string>(dfErr);
                    foreach (string ev in new[] { "deepfreeze.frozen", "deepfreeze.thawed", "deepfreeze.comatose" })
                        for (int n = 1; n <= 4; n++)
                        {
                            string id = NameBatch.IdFor(ev, n);
                            ModEventInfo inf = ModEvents.Info(dfAll, id);
                            if (!inf.HasLines || !inf.HasChat || !inf.HasMc) dfBad.Add(id + " misses chat or Mission Control lines");
                            if (inf.Cooldown != 0) dfBad.Add(id + " cooldown " + inf.Cooldown);
                        }
                    var dfN = new Dictionary<string, string[]>();
                    foreach (string k in RuntimeLines.NameSlots) dfN[k] = new[] { "Nombre", "Name" };
                    dfN["x_frozen"] = new[] { "Jeb", "Jeb" };
                    dfN["x_frozen2"] = new[] { "Bill", "Bill" };
                    var dfV = new Dictionary<string, double>();
                    foreach (string k in RuntimeLines.NumberSlots) dfV[k] = 50;
                    dfV["x_count"] = 4;
                    int dfCount = 0;
                    foreach (RuntimeTemplate t in dfAll)
                    {
                        if (!t.Where.StartsWith("DeepFreeze/Lonapse/", StringComparison.Ordinal)) continue;
                        dfCount++;
                        if (t.Kind == "event" && !dfAll.Exists(r => r.Kind == "reply" && r.To.Contains(t.Id))) dfBad.Add(t.Id + " has no reply");
                        for (int v = 0; v < t.Versions.Count; v++)
                        {
                            string a1, a2;
                            if (!RuntimeLines.Fill(t, v, dfV, dfN, out a1, out a2) || a1.IndexOf('{') >= 0 || a2.IndexOf('{') >= 0)
                                dfBad.Add(t.Id + " version " + (v + 1) + " does not fill");
                        }
                    }
                    Check(dfBad.Count == 0 && dfCount >= 50 && !rtAll.Exists(t => t.Id.StartsWith("deepfreeze") || t.Id.StartsWith("chat_deepfreeze")),
                          "DeepFreeze: the Compat lines parse as the mod DeepFreeze, frozen, thawed and comatose for one, two and a group have chats, Mission Control lines and replies, no cooldown ("
                          + dfCount + ")", string.Join(" ; ", dfBad.ToArray()));
                }

                // mod events never mix with the stock events, the stock lines never answer them
                RuntimeTemplate anySci = withMod.Find(t => t.Id == "chat_snolink_1");
                RuntimeTemplate modChat = withMod.Find(t => t.Id == "chat_examplemod_repair_1");
                Check(anySci != null && modChat != null && !RuntimeLines.OnFits(anySci, "examplemod.repair_done")
                      && RuntimeLines.OnFits(modChat, "examplemod.repair_done") && !RuntimeLines.OnFits(modChat, "examplemod.supplies_low")
                      && !RuntimeLines.OnFits(modChat, "flag") && !withMod.Exists(t => t.Kind == "reply" && t.To.Count == 0
                          && RuntimeLines.Answers(t, "examplemod_repair", "event")),
                      "mod API: a mod event only fits its own lines, and only its own replies answer it", "");

                // a mod experiment through stock science: the experiment row names its topic and the words of {exp}
                RuntimeTemplate soilSci = withMod.Find(t => t.Id == "sci_examplemod_soil");
                RuntimeTemplate stockSci = withMod.Find(t => t.On.Contains("science"));
                RuntimeTemplate soilChat = withMod.Find(t => t.Id == "chat_examplemod_soil_1");
                string soilTopic = RuntimeLines.ScienceTopic(withMod, "exampleSoil@KerbinSrfLandedShores");
                string soilGen = RuntimeLines.GeneralOf(withMod, soilTopic);
                Check(soilTopic == "examplemod.soil" && RuntimeLines.ScienceTopic(withMod, "crewReport@KerbinFlyingLow") == "crewreport"
                      && RuntimeLines.ModExperiment(withMod, "examplesoil") != null
                      && RuntimeLines.ExperimentWords(withMod, "exampleSoil")[1] == "soil analysis"
                      && RuntimeLines.ExperimentWords(withMod, "otherModThing")[1] == "experiment"
                      && soilGen == "science" && RuntimeLines.GeneralOf(withMod, "examplemod.repair_done") == null
                      && soilSci != null && RuntimeLines.OnFits(soilSci, soilTopic, soilGen)
                      && !RuntimeLines.OnFits(soilSci, "crewreport", "science")
                      && stockSci != null && RuntimeLines.OnFits(stockSci, soilTopic, soilGen)
                      && !RuntimeLines.OnFits(stockSci, "examplemod.repair_done", null)
                      && soilChat != null && RuntimeLines.OnFits(soilChat, soilTopic, soilGen)
                      && !modIds.Contains("examplemod.soil") && ModEvents.IsRegisteredTopic(withMod, "examplemod.soil")
                      && !ModEvents.IsRegisteredTopic(withMod, "examplemod.repair_done"),
                      "mod API: an experiment row gives a mod experiment its topic and {exp} words, on=science fits it, Trigger never lists it",
                      soilTopic + " " + (stockSci != null ? stockSci.Id : "no on=science line"));

                // a mod's Breaking Ground part and contract type: the device and contract rows
                string drill = RuntimeLines.DeviceTopic(withMod, "exampleDrillRig");
                string drillGen = RuntimeLines.GeneralOf(withMod, drill);
                RuntimeTemplate deployChat = withMod.Find(t => t.Kind == "chat" && t.On.Contains("deploy"));
                RuntimeTemplate drillSci = withMod.Find(t => t.Id == "sci_examplemod_drill");
                RuntimeTemplate salvage = withMod.Find(t => t.Id == "con_examplemod_salvage");
                Check(drill == "examplemod.drill" && drillGen == "deploy" && RuntimeLines.DeviceTopic(withMod, "DeployedRTG") == "deploy"
                      && RuntimeLines.DeviceWords(withMod, "exampleDrillRig", "part")[1] == "the drill rig"
                      && RuntimeLines.DeviceWords(withMod, "DeployedRTG", "power")[1] == "the generator"
                      && deployChat != null && RuntimeLines.OnFits(deployChat, drill, drillGen)
                      && !RuntimeLines.OnFits(deployChat, soilTopic, soilGen)
                      && drillSci != null && RuntimeLines.OnFits(drillSci, drill, drillGen)
                      && RuntimeLines.ContractTopic(withMod, "ExampleSalvageContract") == "examplemod.salvage"
                      && RuntimeLines.ContractTopic(withMod, "PartTest") == null
                      && RuntimeLines.ContractWords(withMod, "examplesalvagecontract")[1] == "the salvage job"
                      && RuntimeLines.ContractWords(withMod, "PartTest") == null
                      && RuntimeLines.GeneralOf(withMod, "examplemod.salvage") == null
                      && salvage != null && salvage.On.Contains("examplemod.salvage")
                      && RuntimeLines.FillableVersions(salvage, new Dictionary<string, double> { { "funds", 5000 } },
                             new Dictionary<string, string[]> { { "contract", new[] { "x", "the salvage job" } } }).Count == 1
                      && RuntimeLines.FillableVersions(salvage, new Dictionary<string, double> { { "funds", 5000 } },
                             new Dictionary<string, string[]>()).Count == 0
                      && !modIds.Contains("examplemod.drill") && !modIds.Contains("examplemod.salvage"),
                      "mod API: device and contract rows give a mod's part and contract type a topic and words, on=deploy fits the part",
                      drill + " " + drillGen + " " + (deployChat != null ? deployChat.Id : "no on=deploy chat"));

                // x_ slots: numbers in Spanish words and digits, names as "spanish|english", checks on x_ values
                var xn = new Dictionary<string, double> { { "x_days", 4 } };
                var xs = new Dictionary<string, string[]> { { "other", new[] { "Bil", "Bill" } } };
                RuntimeTemplate sup = withMod.Find(t => t.Id == "examplemod_supplies");
                RuntimeTemplate one = withMod.Find(t => t.Id == "examplemod_supplies_one");
                string es0, en0;
                bool supFill = sup != null && RuntimeLines.Fill(sup, 0, xn, xs, out es0, out en0)
                               && en0 == "You have supplies for 4 days. Plan the trip home."
                               && RuntimeSpeech.Spoken(es0).Contains(LonapseText.ReverseText("cuatro"));
                string[] nm = ModEvents.SplitName("el grifo|the tap");
                var expNames = new Dictionary<string, string[]> { { "x_experiment", ModEvents.SplitName("plant growth") }, { "kerbal", new[] { "Yeb", "Jeb" } } };
                RuntimeTemplate et = withMod.Find(t => t.Id == "examplemod_experiment");
                Check(supFill && RuntimeLines.Fitting(withMod, "event", "orbit", xn, xs).Contains(sup)
                      && !RuntimeLines.Fitting(withMod, "event", "orbit", xn, xs).Contains(one)
                      && RuntimeLines.Fitting(withMod, "event", "orbit", new Dictionary<string, double> { { "x_days", 1 } }, xs).Contains(one)
                      && nm[0] == "el grifo" && nm[1] == "the tap" && ModEvents.SplitName("") == null && ModEvents.SplitName("|x") == null
                      && et != null && RuntimeLines.FillableVersions(et, null, expNames).Count == 2,
                      "mod API: x_ slots fill from the mod's numbers and names, and checks work on them", "");

                // bad mod rows: each one only skips itself
                var badErr = new List<string>();
                var badFiles = new List<KeyValuePair<string, IList<string>>>(rtFiles);
                badFiles.Add(new KeyValuePair<string, IList<string>>("SomeMod/Lonapse/a.tsv", new List<string> {
                        "id\tkind\twhen\tspanish\tenglish",
                        "somemod_ok\tevent\ton=somemod.thing\tVale {x_n}.\tOkay {x_n}.",
                        "somemod_noon\tevent\t\tA.\tA.",
                        "somemod_stock\tevent\ton=flag\tB.\tB.",
                        "somemod_unknown\tchat\ton=nothing\tC.\tC.",
                        "somemod_onelang\tevent\ton=somemod.thing\tD {x_n}.\tD.",
                        "somemod_meta\tmeta\ton=somemod.thing cooldown=abc\t\t",
                        "orbit\tevent\ton=somemod.thing\tE.\tE.",
                        "somemod_check\tevent\ton=somemod.thing x_n>=2\tF.\tF.",
                        "somemod_sci\tscience\ton=somemod.thing\tG.\tG.",
                        "somemod_exp\texperiment\ton=somemod.scan id=someScan\tescaneo\tscan",
                        "somemod_scan\tscience\ton=somemod.scan\tEl {exp}.\tThe {exp}.",
                        "somemod_stockexp\texperiment\ton=somemod.crew id=crewReport\tinforme\treport",
                        "somemod_noid\texperiment\ton=somemod.noid\tH\tH",
                        "somemod_slotexp\texperiment\ton=somemod.slot id=slotScan\t{x_n}\t{x_n}",
                        "somemod_twice\texperiment\ton=somemod.other id=someScan\tI\tI",
                        "somemod_dev\tdevice\ton=somemod.rig id=someRig\tel equipo\tthe rig",
                        "somemod_rigsci\tscience\ton=somemod.rig\tJ.\tJ.",
                        "somemod_stockdev\tdevice\ton=somemod.rtg id=DeployedRTG\tK\tK",
                        "somemod_con\tcontract\ton=somemod.job id=SomeJob\tel trabajo\tthe job",
                        "somemod_jobdone\tcontract_done\ton=somemod.job\tHecho {contract}.\tDone: {contract}.",
                        "somemod_jobsci\tscience\ton=somemod.job\tL.\tL.",
                        "somemod_rigcon\tcontract_done\ton=somemod.rig\tM.\tM.",
                        "somemod_stockcon\tcontract_done\ton=flag\tN.\tN." }));
                List<RuntimeTemplate> badRows = RuntimeLines.ParseAll(badFiles, badErr)
                    .FindAll(t => t.Where.StartsWith("SomeMod/", StringComparison.Ordinal));
                var badIds = badRows.ConvertAll(t => t.Id);
                Check(string.Join(",", badIds.ToArray()) == "somemod_ok,somemod_check,somemod_exp,somemod_scan,somemod_dev,somemod_rigsci,somemod_con,somemod_jobdone"
                      && badErr.Count == 15,
                      "mod API: bad mod rows are reported and skipped one by one (no on=, a stock event, unknown event, one language, bad meta, duplicate id, a science line on an unregistered topic, a stock experiment id, no id=, slots in the words, an id registered twice, a stock part, a science line on a contract topic, a contract line on a device topic or a stock event)",
                      badErr.Count + ": " + string.Join(" ; ", badErr.ToArray()));
                Check(ModEvents.ValidId("examplemod.repair_done") && ModEvents.ValidId("m2.e_1") && !ModEvents.ValidId("flag")
                      && !ModEvents.ValidId("a.b.c") && !ModEvents.ValidId(".x") && !ModEvents.ValidId("x.") && !ModEvents.ValidId("Mod.Event")
                      && !ModEvents.ValidId(null) && Slots.IsModSlot("x_days") && !Slots.IsModSlot("x_") && !Slots.IsModSlot("days")
                      && !Slots.IsModSlot("x_Days") && Slots.IsReserved("x_days"),
                      "mod API: event ids are mod.event, mod slots start with x_", "");

                // the pending list: cooldown per event, the global gap, high priority, max age, capacity
                var q = new ModEventQueue();
                bool okQ = q.Offer("m.a", 1, 120, 0, null) == null && q.Offer("m.a", 1, 120, 1, null) == "already waiting";
                var first = q.Take(2, 0);
                okQ &= first != null && first.Id == "m.a" && q.Offer("m.a", 1, 120, 50, null) == "cooldown";
                okQ &= q.Offer("m.b", 1, 120, 10, null) == null && q.Take(20, 0) == null;      // global gap of 30 s
                okQ &= q.Offer("m.c", 2, 120, 21, null) == null;
                var high = q.Take(22, 0);
                okQ &= high != null && high.Id == "m.c";                                        // high skips the gap
                okQ &= q.Take(60, 2) == null;                                                   // only high allowed now
                var qb = q.Take(60, 0);
                okQ &= qb != null && qb.Id == "m.b";
                okQ &= q.Offer("m.a", 1, 120, 130, null) == null;                               // its cooldown is over
                okQ &= q.Count == 1 && q.Take(300, 0) == null && q.Count == 0;                  // older than 90 s: gone
                for (int i = 0; i < 8; i++) q.Offer("m.e" + i, 0, 0, 400, null);
                okQ &= q.Count == ModEvents.MaxPending && q.Offer("m.z", 2, 0, 400, null) == "queue full";
                Check(okQ, "mod API: pending mod events keep their cooldowns, the gap between events, priorities, max age and the cap", "");
                var qc = new ModEventQueue();
                bool okC = qc.Offer("m.a", 1, 120, 0, null) == null && qc.Cancel("m.a") && !qc.Cancel("m.a") && qc.Count == 0
                           && !qc.Cancel("m.none") && qc.Offer("m.a", 1, 120, 1, null) == null;   // a cancelled event has no cooldown
                Check(okC, "mod API: Cancel drops a waiting event, without starting its cooldown", "");
            }
            Check(DcMath.WarpFactor(1f, 0.4f, 2.5f) == 1f && Math.Abs(DcMath.WarpFactor(100f, 0.4f, 2.5f) - 1.8f) < 1e-4f
                  && DcMath.WarpFactor(100000f, 0.4f, 2.5f) == 2.5f && DcMath.WarpFactor(1000f, 0f, 2.5f) == 1f
                  && Math.Abs(DcMath.WarpFactor(10f, 0.04f, 1.18f) - 1.04f) < 1e-4f && DcMath.WarpFactor(1e6f, 0.04f, 1.18f) == 1.18f,
                  "time warp: more talk and faster voices with the warp rate, capped", "");
            Check(RuntimeLines.DeviceWords("DeployedSeismicSensor", "experiment")[1] == "the seismometer"
                  && RuntimeLines.DeviceWords("SomeModdedThing", "comms")[1] == "the antenna"
                  && RuntimeLines.DeviceWords(null, "part")[1] == "the gadget",
                  "deployed parts: words by part name, else by kind", "");
            Check(Persona.JobFor("staging") == "pilot" && Persona.JobFor("touchdown") == "pilot" && Persona.JobFor("power_low") == "engineer"
                  && Persona.JobFor("refuel_open") == "engineer" && Persona.JobFor("engine_wait") == "engineer"
                  && Persona.JobFor("sci_sample") == "scientist" && Persona.JobFor("science") == "scientist" && Persona.JobFor("chatter") == null && Persona.JobFor(null) == null
                  && Persona.JobForLine("fuel_low") == "pilot" && Persona.JobForLine("ec_ok") == "engineer"
                  && Persona.JobForLine("sci_pts") == "scientist" && Persona.JobForLine("funds") == null && Persona.JobForLine("crew") == null,
                  "jobs: the pilot flies, the engineer watches power and parts, the scientist the science", "");
            Check(!rtAll.Exists(t => t.Kind == "reply" && t.Versions.Exists(vv0 => vv0[1].Contains("{self"))),
                  "runtime voice: no crew reply says its own name", "");
        }
        {
            // science and contracts: the extra values pick their own lines
            var sn = new Dictionary<string, string[]> { { "exp", new[] { "arutarepmet", "temperature" } }, { "body", new[] { "la Mun", "Mun" } },
                                                        { "vessel", new[] { "Kerbal X", "Kerbal X" } } };
            var sFirst = new Dictionary<string, double> { { "sci", 8.5 }, { "sci_first", 1 }, { "sci_left", 20 }, { "at_home", 0 } };
            var sDone = new Dictionary<string, double> { { "sci", 0.4 }, { "sci_first", 0 }, { "sci_new", 0 }, { "sci_left", 0.2 }, { "at_home", 0 } };
            // a crew report in a new situation: all of its points at once, so nothing left, but no repeat
            var sNewSit = new Dictionary<string, double> { { "sci", 5 }, { "sci_first", 0 }, { "sci_new", 1 }, { "sci_left", 0 }, { "at_home", 0 } };
            var idsF = RuntimeLines.Fitting(rtAll, "science_pts", null, sFirst, sn).ConvertAll(t => t.Id);
            var idsD = RuntimeLines.Fitting(rtAll, "science_pts", null, sDone, sn).ConvertAll(t => t.Id);
            var idsN = RuntimeLines.Fitting(rtAll, "science_pts", null, sNewSit, sn).ConvertAll(t => t.Id);
            var cFail = new Dictionary<string, double> { { "funds", 12000 }, { "con_rep", 15 }, { "contracts", 0 } };
            var idsC = RuntimeLines.Fitting(rtAll, "contract_failed", null, cFail, sn).ConvertAll(t => t.Id);
            var idsP = RuntimeLines.Fitting(rtAll, "contract_funds", null, cFail, sn).ConvertAll(t => t.Id);
            Check(idsF.Contains("sci_first") && idsF.Contains("sci_left") && idsF.Contains("sci_far") && !idsF.Contains("sci_repeat")
                  && idsD.Contains("sci_repeat") && idsD.Contains("sci_small") && !idsD.Contains("sci_first") && !idsD.Contains("sci_pts_more")
                  && !idsN.Contains("sci_repeat")
                  && idsC.Contains("con_fail_cost") && idsC.Contains("con_fail_rep") && !idsC.Contains("con_fail_left")
                  && idsP.Contains("con_last") && !idsP.Contains("con_left") && !idsP.Contains("con_one"),
                  "runtime voice: science and contract lines fit the first data, what is left, the penalty and the open contracts",
                  string.Join(",", idsF.ToArray()) + " / " + string.Join(",", idsD.ToArray()) + " / " + string.Join(",", idsC.ToArray()) + " / " + string.Join(",", idsP.ToArray()));
        }
        {
            // time warp: warp chats only fit with in_warp, which the director only gives in warp
            var wv = new Dictionary<string, double> { { "in_warp", 1 }, { "node_h", 5.2 }, { "node_min", 312 }, { "soi_h", 12.4 }, { "day", 9 } };
            var wn = new Dictionary<string, string[]> { { "body", new[] { "Kérbin", "Kerbin" } }, { "next", new[] { "Duna", "Duna" } },
                                                        { "other", new[] { "Bil", "Bill" } } };
            var wIds = new List<string>();
            foreach (RuntimeTemplate t in RuntimeLines.Fitting(rtAll, "warp", "orbit", wv, wn)) wIds.Add(t.Id);
            var noWarp = new Dictionary<string, double>(wv);
            noWarp.Remove("in_warp");
            int chatsWarp = RuntimeLines.Fitting(rtAll, "chat", "orbit", wv, wn).FindAll(t => t.Id.StartsWith("chat_warp", StringComparison.Ordinal) && t.Id.EndsWith("_1", StringComparison.Ordinal)).Count;
            int chatsNoWarp = RuntimeLines.Fitting(rtAll, "chat", "orbit", noWarp, wn).FindAll(t => t.Id.StartsWith("chat_warp", StringComparison.Ordinal) && t.Id.EndsWith("_1", StringComparison.Ordinal)).Count;
            RuntimeTemplate soi = rtAll.Find(t => t.Id == "warp_soi");
            string ws, we;
            bool soiOk = soi != null && RuntimeLines.Fill(soi, 0, wv, wn, out ws, out we) && we == "You reach Duna in 12 hours."
                         && RuntimeSpeech.Unmarked(ws) == "Llegáis a Duna en doce horas." && RuntimeSpeech.Spoken(ws).Contains(" Duna ");
            Check(wIds.Contains("warp") && wIds.Contains("warp_node_h") && wIds.Contains("warp_soi") && wIds.Contains("warp_orbit")
                  && !wIds.Contains("warp_node") && !wIds.Contains("warp_soi_soon") && !wIds.Contains("warp_landed")
                  && chatsWarp >= 3 && chatsNoWarp == 0 && soiOk,
                  "runtime voice: warp lines fit the burn and the next body, warp chats only in warp",
                  string.Join(", ", wIds.ToArray()) + " / chats " + chatsWarp + " and " + chatsNoWarp + " without warp / soi "
                  + (soi != null && RuntimeLines.Fill(soi, 0, wv, wn, out ws, out we) ? RuntimeSpeech.Spoken(ws) + " / " + we : "no fill"));
        }
        {
            // air and kerbin lines: blocked without the tag, there with it
            var worldErr = new List<string>(); var worldBad = new List<string>(); int worldLines = 0;
            var airIds = new List<string> { "la_lau_s6_1", "la_lau_s7_1", "lx_calm_06_1", "lx_tense_02_1", "lx_tense_12_1", "re_des_s1_1", "re_des_s2_1", "re_des_s3_1", "re_dten_s3_1", "re_dten_s4_1", "sr_012", "sr_013_1", "im_011_1" };
            var homeIds = new List<string> { "re_des_s5_1", "re_des_08", "cm_007_1", "sr_032_2", "sr_033", "sr_023_2", "sr_024", "re_sd_s1_2", "re_sd_s3_2", "em_079_2", "em_081_2", "rx_calm_07_1", "rx_calm_19_1", "im_068_1" };
            var worldVals = new Dictionary<string, string> { { "vessel", "Kerbal X" }, { "air_hot", "1" }, { "supersonic", "0" }, { "engine_on", "1" } };
            var worldPer = new Dictionary<string, string> { { "other", "Bob" }, { "self", "Bill" } };
            foreach (string path in System.IO.Directory.GetFiles(rtDir, "*.tsv"))
                foreach (DialogueLine line in DialogueTable.Parse(System.IO.File.ReadAllLines(path), path, worldErr).Lines)
                {
                    bool air = airIds.Contains(line.Id);
                    if (!air && !homeIds.Contains(line.Id)) continue;
                    worldLines++;
                    worldVals["max_q"] = line.Id == "la_lau_s7_1" ? "2" : "1";   // before and after the peak
                    Dictionary<string, double> wNums; Dictionary<string, string[]> wNames;
                    int without = DialogueTable.Resolve(line, worldVals, worldPer, null, air ? new[] { "away", "chute" } : new[] { "away", "air", "chute" }, out wNums, out wNames).Count;
                    int with = DialogueTable.Resolve(line, worldVals, worldPer, null, air ? new[] { "away", "air", "chute" } : new[] { "kerbin" }, out wNums, out wNames).Count;
                    if (without != 0 || with == 0) worldBad.Add(line.Id + " " + without + "/" + with);
                }
            Check(worldLines == airIds.Count + homeIds.Count && worldBad.Count == 0, "air and kerbin lines only play where they fit (" + worldLines + " lines)", string.Join(", ", worldBad.ToArray()));
        }
        // runtime chats: chat_<name>_<seq>, two kerbals take turns, self and other per speaker
        var chats = RuntimeLines.Chats(rtAll);
        var nA = new Dictionary<string, string[]>(fullN);
        nA["self"] = new[] { "Bil", "Bill" }; nA["other"] = new[] { "Bob", "Bob" };
        var nB = new Dictionary<string, string[]>(fullN);
        nB["self"] = new[] { "Bob", "Bob" }; nB["other"] = new[] { "Bil", "Bill" };
        var badChat = new List<string>();
        foreach (var c in chats)
        {
            if (c.Count < 2 && !c[0].IsEvent) badChat.Add(c[0].Id + " has one line");
            string sit = c[0].Situations.Count > 0 ? c[0].Situations[0] : "orbit";
            // a value that meets each check of line 1
            var cv = new Dictionary<string, double>(full);
            foreach (var ck in c[0].Checks)
            {
                double n = ck.Value.Value;
                if (ck.Value.Key == "<" || ck.Value.Key == "<=") cv[ck.Key] = Math.Min(cv[ck.Key], n - 1 > 0 ? n - 1 : n / 2);
                else if (ck.Value.Key == ">" || ck.Value.Key == ">=") cv[ck.Key] = Math.Max(cv[ck.Key], n + 1);
                else cv[ck.Key] = n;
            }
            cv["tag_stock"] = 1;
            string actorA = c[0].TraitA ?? "pilot", actorB = c[0].TraitB ?? "engineer";
            if (!RuntimeLines.ChatFits(c, sit, cv, nA, nB, actorA, actorB)) badChat.Add(c[0].Id + " does not fit with values and actors that meet its checks");
        }
        string c1, c2;
        var dayChat = chats.Find(c => c[0].Id == "chat_day_1");
        bool dayOk = dayChat != null && RuntimeLines.Fill(dayChat[2], new Dictionary<string, double> { { "day", 4 } }, nA, out c1, out c2)
                     && c2 == "That's the ship's paint, Bob." && RuntimeSpeech.Spoken(c1).EndsWith(", Bob.");
        Check(chats.Count >= 12 && badChat.Count == 0 && dayOk,
              "runtime voice: " + chats.Count + " runtime chats, each fits and fills with the names of its speakers", string.Join(" ; ", badChat.ToArray()));
        var chatErr = new List<string>();
        var badChats = RuntimeLines.Parse(new List<string> { "id\tkind\twhen\tspanish\tenglish",
            "chat_a_1\tchat\t\tA.\tA.", "chat_b_1\tchat\t\tB.\tB.", "chat_b_3\tchat\t\tB.\tB.",
            "chat_c_1\tchat\t\tC.\tC.", "chat_c_2\tchat\torbit\tC.\tC.", "chat_ok_1\tchat\t\tD.\tD.", "chat_ok_2\tchat\t\tD.\tD." }, chatErr);
        Check(chatErr.Count == 3 && RuntimeLines.Chats(badChats).Count == 1, "runtime voice: a bad chat is dropped (one line, a gap, a when after line 1)",
              string.Join(" ; ", chatErr.ToArray()));
        // jobs in a chat: a=pilot b=scientist on line 1 only, a known job, chats only
        var jobErr = new List<string>();
        var jobChats = RuntimeLines.Chats(RuntimeLines.Parse(new List<string> { "id\tkind\twhen\tspanish\tenglish",
            "chat_j_1\tchat\ta=pilot b=scientist\tJ.\tJ.", "chat_j_2\tchat\t\tJ.\tJ.",
            "chat_x_1\tchat\ta=cook\tX.\tX.", "chat_x_2\tchat\t\tX.\tX.",
            "chat_y_1\tchat\t\tY.\tY.", "chat_y_2\tchat\tb=pilot\tY.\tY.",
            "jobreport\treport\ta=pilot\tR.\tR." }, jobErr));
        var jc = jobChats.Count == 1 ? jobChats[0] : null;
        var none = new Dictionary<string, double>();
        bool jobsOk = jc != null && jc[0].TraitA == "pilot" && jc[0].TraitB == "scientist"
            && RuntimeLines.ChatFits(jc, "orbit", none, nA, nB, "pilot", "scientist")
            && !RuntimeLines.ChatFits(jc, "orbit", none, nA, nB, "scientist", "pilot")
            && !RuntimeLines.ChatFits(jc, "orbit", none, nA, nB, "pilot", "pilot")
            && !RuntimeLines.ChatFits(jc, "orbit", none, nA, nB, Persona.Any, "scientist")
            && RuntimeLines.ChatFits(jc, "orbit", none, nA, nB)
            && RuntimeLines.ChatFits(chats.Find(c => c[0].TraitA == null && c[0].TraitB == null && c[0].Situations.Count == 0 && c[0].Checks.Count == 0),
                                     "orbit", full, nA, nB, Persona.Any, Persona.Any);
        Check(jobErr.Count == 4 && jobsOk && chats.Exists(c => c[0].TraitA != null),
              "runtime voice: a chat with a=/b= jobs only fits kerbals with those jobs (bad job, line 2 and a report are refused)",
              string.Join(" ; ", jobErr.ToArray()));
        Check(RuntimeLines.HasWord("Good to hear, Kerbal X.", "Kerbal X") && RuntimeLines.HasWord("bob, hi", "Bob")
              && !RuntimeLines.HasWord("Bobby is here.", "Bob") && !RuntimeLines.HasWord("", "Bob") && RuntimeLines.HasWord("Hi Bob", "Bob"),
              "runtime voice: a name in a subtitle is found as a whole word only", "");
        var hist = new Dictionary<string, double>();
        RuntimeLines.CrewHistory(new List<string[]> {
            new[] { "0", "Training1", "Kerbin" },
            new[] { "1", "Orbit", "Kerbin" }, new[] { "1", "Flyby", "Mun" }, new[] { "1", "Recover", "Kerbin" },
            new[] { "2", "Land", "Mun" }, new[] { "2", "Orbit", "Mun" }, new[] { "2", "Recover", "Kerbin" },
            new[] { "3", "Flyby", "Minmus" } }, "Mun", 2, hist);
        Check(hist["missions"] == 2 && hist["flight_no"] == 3 && hist["visits"] == 2 && hist["landings"] == 1 && hist["stars"] == 2,
              "runtime voice: crew history counts recovered flights, visits and landings per flight, without training",
              hist["missions"] + " " + hist["flight_no"] + " " + hist["visits"] + " " + hist["landings"] + " " + hist["stars"]);
        // spanish_rt (runtime Spanish next to the line) and the spanish column of pools.tsv
        {
            string dir = System.IO.Path.GetDirectoryName(rtDir);
            var tErr = new List<string>();
            var categoryRows = new List<string>();
            foreach (string category in new[] { "Crew", "Probe" })
                foreach (string path in System.IO.Directory.GetFiles(System.IO.Path.Combine(dir, category), "*.tsv"))
                {
                    var source = System.IO.File.ReadAllLines(path);
                    if (RuntimeSceneTable.IsSceneFile(source)) categoryRows.AddRange(RuntimeSceneTable.Compile(source, path, tErr));
                }
            PhraseTable built = PhraseTable.Parse(categoryRows, tErr);
            var pErr = new List<string>();
            SlotPools realPools = new SlotPools();
            int slotted = 0, withRt = 0, versionsNoRt = 0, rtLines = 0;
            var noEs = new List<string>();
            foreach (PhraseEntry pe in built.Entries)
            {
                if (pe.SpanishRt != null) rtLines++;
                if (!SubtitleSlots.HasSlots(pe.English)) continue;
                slotted++;
                if (pe.SpanishRt != null) withRt++;
                List<string> vs = SubtitleSlots.Versions(pe.English);
                for (int k = 0; k < vs.Count; k++)
                {
                    if (!SubtitleSlots.HasSlots(vs[k])) continue;
                    string rtv = pe.SpanishRtVersion(k);
                    if (string.IsNullOrEmpty(rtv)) { versionsNoRt++; continue; }
                    // every pool the runtime Spanish uses has Spanish for each of its values
                    foreach (System.Text.RegularExpressions.Match m in SubtitleSlots.EsSlotRe.Matches(rtv))
                    {
                        string pool = m.Groups[2].Value;
                        IList<string> vals0 = realPools.Values(pool);
                        if (vals0 == null) continue;
                        foreach (string raw in vals0)
                        {
                            string text, g, es0;
                            SubtitleSlots.SplitConditions(raw, null, out text);
                            if (!realPools.Spanish(pool, text, out g, out es0) && !noEs.Contains(pool + "/" + text)) noEs.Add(pool + "/" + text);
                            else if (m.Groups[1].Success && g == null && !noEs.Contains(pool + "/" + text + " (no gender)")) noEs.Add(pool + "/" + text + " (no gender)");
                        }
                    }
                }
            }
            Check(tErr.Count == 0 && pErr.Count == 0 && rtLines >= 65 && realPools.Count == 0 && noEs.Count == 0,
                  "spanish_rt: " + rtLines + " rows with runtime Spanish, " + realPools.SpanishCount + " pool values with Spanish, every pool value a runtime line uses has its Spanish",
                  string.Join(" ; ", tErr.ToArray()) + string.Join(" ; ", pErr.ToArray()) + string.Join(" ; ", noEs.ToArray()));
            // every runtime Spanish version fills, with every value there is, and speaks without marks or slots left
            {
                var allVals = new Dictionary<string, string> { { "day", "3" }, { "here", "the Mun" }, { "vessel", "Kerbal X" }, { "alt_km", "85" } };
                foreach (string k in Slots.Numbers) if (!allVals.ContainsKey(k)) allVals[k] = "42";
                foreach (string k in Slots.Names) if (!allVals.ContainsKey(k)) allVals[k] = "Test";
                var badRt = new List<string>();
                int spoken = 0;
                int dialogueCovered = 0;
                foreach (PhraseEntry pe in built.Entries)
                {
                    if (pe.Dialogue != null) { dialogueCovered++; continue; }
                    if (pe.SpanishRt == null) continue;
                    for (int k = 0; k < pe.SpanishRt.Count; k++)
                    {
                        if (string.IsNullOrEmpty(pe.SpanishRt[k])) continue;
                        int wantV = k;
                        // the conditions of this version, and every vessel part (pool values like [goo] need them)
                        var vc = new List<string>();
                        string vtext;
                        SubtitleSlots.SplitConditions(SubtitleSlots.Versions(pe.English)[k], vc, out vtext);
                        var phases = new List<string> { "prelaunch", "launch", "ascent", "orbit", "coast", "reentry", "descent", "landed", "blackout", "kerbin", "away" };
                        foreach (string c0 in SubtitleSlots.Conditions) if (!phases.Contains(c0) && !vc.Contains(c0)) vc.Add(c0);
                        var o = SubtitleSlots.Fill(new List<PhraseEntry> { pe }, realPools, allVals,
                            i => new Dictionary<string, string> { { "other", "Bob" }, { "self", "Bill" } },
                            (pool, vv) => pool.StartsWith(SceneMemory.VersionPool, StringComparison.Ordinal)
                                          ? (vv.Contains(wantV.ToString()) ? wantV.ToString() : vv[0]) : vv[0], null,
                            vc, true);
                        if (o.Count == 0) { badRt.Add(pe.ClipKey + " v" + (k + 1) + " cannot fill"); continue; }
                        string said = o[0].RuntimeSpanish;
                        if (said == null) { badRt.Add(pe.ClipKey + " v" + (k + 1) + " gives no runtime Spanish"); continue; }
                        string spk = RuntimeSpeech.Spoken(said);
                        if (spk.IndexOfAny(new[] { '{', '}', '‹', '›', '⟪', '⟫' }) >= 0 || o[0].English.IndexOf('{') >= 0) badRt.Add(pe.ClipKey + " v" + (k + 1) + ": " + spk);
                        spoken++;
                    }
                }
                Check(badRt.Count == 0 && (spoken > 300 || dialogueCovered > 300), "spanish_rt: legacy versions fill and unified dialogue is covered (" + spoken + " legacy, " + dialogueCovered + " unified)",
                      string.Join(" ; ", badRt.GetRange(0, Math.Min(8, badRt.Count)).ToArray()) + (badRt.Count > 8 ? " ... " + badRt.Count : ""));
            }
            Console.WriteLine("INFO  spanish_rt coverage: " + slotted + " slotted rows, " + withRt + " with spanish_rt, " + versionsNoRt + " slotted versions without");

            var esPools = SlotPools.Parse(new List<string> { "pool\tenglish\tspanish", "thing\tlucky rock\tf:piedra de la suerte" }, null);
            var rowErr = new List<string>();
            var tbl = PhraseTable.Parse(new List<string> {
                "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish\tenglish\tspanish_rt",
                "t_1\tchatter\tchatter\tcalm\tcrew\tt\t1\tboth\tA.\tA. | {other}, where is my {thing}?\t | {other}, ¿dónde está {el thing}?",
                "t_2\tchatter\tchatter\tcalm\tcrew\tt\t2\tboth\tB.\tB. | B {thing}.\tB.",
                "t_3\tchatter\tchatter\tcalm\tcrew\tt\t3\tboth\tC.\tC. | Fuel at {fuel} percent.",
                "t_4\tchatter\tchatter\tcalm\tcrew\tt\t4\tboth\tD.\tD. | D.\t | D {vessel}.",
                "u_1\tchatter\tchatter\tcalm\tcrew\tu\t1\tboth\tE.\tE. | Fuel at {fuel} percent.\t | Combustible al {fuel} por ciento." }, rowErr);
            PhraseEntry row = new List<PhraseEntry>(tbl.Entries).Find(q0 => q0.ClipKey == "t_1");
            Check(rowErr.Count == 3 && row != null && new List<PhraseEntry>(tbl.Entries).Exists(q0 => q0.ClipKey == "u_1"),
                  "spanish_rt: a wrong version count, a runtime number without Spanish and a slot its english lacks are refused (a missing last cell is fine)",
                  rowErr.Count + ": " + string.Join(" ; ", rowErr.ToArray()));
            var outE = SubtitleSlots.Fill(new List<PhraseEntry> { row }, esPools, new Dictionary<string, string>(),
                i => new Dictionary<string, string> { { "other", "Bob" } }, (pool, vv) => pool.StartsWith("version:") ? "1" : vv[0], null, null, true);
            string esText = outE[0].RuntimeSpanish;
            Check(outE[0].English == "Bob, where is my lucky rock?" && esText == "‹Bob›, ¿dónde está la piedra de la suerte?"
                  && SubtitleSlots.Article("del", "mp") == "de los" && SubtitleSlots.Article("el", null) == null,
                  "spanish_rt: the filled version gets its Spanish with the same values (name mark, article by gender)", outE[0].English + " / " + esText);
            var outO = SubtitleSlots.Fill(new List<PhraseEntry> { row }, esPools, new Dictionary<string, string>(),
                i => new Dictionary<string, string> { { "other", "Bob" } }, (pool, vv) => pool.StartsWith("version:") ? "0" : vv[0], null, null, true);
            var outOff = SubtitleSlots.Fill(new List<PhraseEntry> { row }, esPools, new Dictionary<string, string>(),
                i => new Dictionary<string, string> { { "other", "Bob" } }, (pool, vv) => pool.StartsWith("version:") ? "1" : vv[0], null, null, false);
            Check(outO[0].RuntimeSpanish == null && outOff[0].RuntimeSpanish == null && outOff[0].English == "Bob, where is my lucky rock?",
                  "spanish_rt: an empty piece and the runtime voice off keep the recorded clip", outO[0].RuntimeSpanish + " / " + outOff[0].RuntimeSpanish);

            // names: one per scene, none when one was said a moment ago
            var nmTbl = PhraseTable.Parse(new List<string> {
                "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish\tenglish",
                "n_1\tchatter\tchatter\tcalm\tcrew\tn\t1\tboth\tA.\t{other}, hi. | Hi.",
                "n_2\tchatter\tchatter\tcalm\tcrew\tn\t2\tboth\tB.\t{other}, go. | Go." }, null);
            var nmLines = new List<PhraseEntry>(nmTbl.Entries);
            Func<int, IDictionary<string, string>> nmPer = i => new Dictionary<string, string> { { "other", i == 0 ? "Bob" : "Jeb" } };
            Func<string, IList<string>, string> nmPick = (pool, vv) => vv[0];
            bool nmNamed, nmNamedFew;
            var nmOut = SubtitleSlots.Fill(nmLines, esPools, new Dictionary<string, string>(), nmPer, nmPick, null, null, false, false, out nmNamed);
            var nmFew = SubtitleSlots.Fill(nmLines, esPools, new Dictionary<string, string>(), nmPer, nmPick, null, null, false, true, out nmNamedFew);
            Check(nmOut[0].English == "Bob, hi." && nmOut[1].English == "Go." && nmNamed
                  && nmFew[0].English == "Hi." && nmFew[1].English == "Go." && !nmNamedFew
                  && SubtitleSlots.NamesSomeone("{vessel} here.") && SubtitleSlots.NamesSomeone("Hi {other:2}.")
                  && !SubtitleSlots.NamesSomeone("Fuel at {fuel}.") && !SubtitleSlots.NamesSomeone("Over {here}."),
                  "names: a scene says one name, and none right after another name",
                  nmOut[0].English + " " + nmOut[1].English + " / " + nmFew[0].English + " " + nmFew[1].English);

            // a runtime number: only with its value (the runtime voice on), said in words, shown in digits
            PhraseEntry fuel = new List<PhraseEntry>(tbl.Entries).Find(q0 => q0.ClipKey == "u_1");
            var lines1 = new List<PhraseEntry> { fuel };
            var off = new Dictionary<string, string> { { "day", "2" } };
            var on = new Dictionary<string, string> { { "day", "2" }, { "fuel", "21.4" } };
            int picked1 = 0;
            for (int i = 0; i < 20; i++)
            {
                var o = SubtitleSlots.Fill(lines1, esPools, off, null, (pool, vv) => vv[vv.Count - 1], null, null, false);
                if (o[0].English.IndexOf("Fuel", StringComparison.Ordinal) >= 0) picked1++;
            }
            var onF = SubtitleSlots.Fill(lines1, esPools, on, null, (pool, vv) => vv[vv.Count - 1], null, null, true);
            Check(picked1 == 0 && onF[0].English == "Fuel at 21 percent." && onF[0].RuntimeSpanish == "Combustible al veintiún por ciento."
                  && SubtitleSlots.CanFill(lines1, esPools, off, null, null),
                  "spanish_rt: a {fuel} version is never picked without the value, with it the voice says the number in words",
                  onF[0].English + " / " + onF[0].RuntimeSpanish);
        }
        // the slot catalogue in src/Phrases/Slots.cs and in audio/build_lonapse.py are the same
        {
            string py = System.IO.File.ReadAllText(System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../audio/build_lonapse.py")), System.Text.Encoding.UTF8);
            Func<string, string> list = name =>
            {
                var m = System.Text.RegularExpressions.Regex.Match(py, "\n" + name + @" = \[([^\]]*)\]");
                if (!m.Success) return "(missing " + name + ")";
                var items = new List<string>();
                foreach (System.Text.RegularExpressions.Match q in System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "\"([a-z_]+)\"")) items.Add(q.Groups[1].Value);
                return string.Join(" ", items.ToArray());
            };
            bool same = list("NUMBER_SLOTS") == string.Join(" ", Slots.Numbers) && list("NAME_SLOTS") == string.Join(" ", Slots.Names)
                        && list("RUNTIME_PERSONS") == string.Join(" ", Slots.Persons) && list("FLIGHT_SLOTS") == string.Join(" ", Slots.Flight);
            Check(same, "slots: src/Phrases/Slots.cs and audio/build_lonapse.py list the same slots", list("NUMBER_SLOTS") + " | " + list("NAME_SLOTS"));
        }
        {
            float[] pitch = { 1.005f, 0.948f, 1.163f };
            float[] mul = DcMath.SpreadPitches(pitch, 0.09f, 0.82f, 1.28f);
            float pa = pitch[0] * mul[0], pb = pitch[1] * mul[1], pc = pitch[2] * mul[2];
            bool gaps = Math.Abs(pa - pb) >= 0.0899f && Math.Abs(pa - pc) >= 0.0899f && Math.Abs(pb - pc) >= 0.0899f;
            bool mean = Math.Abs((pa + pb + pc) - (pitch[0] + pitch[1] + pitch[2])) < 0.001f;
            bool order = pb < pa && pa < pc;
            float[] far = DcMath.SpreadPitches(new[] { 0.9f, 1.1f }, 0.09f, 0.82f, 1.28f);
            float[] one = DcMath.SpreadPitches(new[] { 1.0f }, 0.09f, 0.82f, 1.28f);
            Check(gaps && mean && order && far[0] == 1f && far[1] == 1f && one[0] == 1f,
                  "voices: a crew's pitches are pushed apart to the gap, the average and the order stay, far apart stays as it is",
                  pa.ToString("0.000") + " " + pb.ToString("0.000") + " " + pc.ToString("0.000"));
            // a station: eight male kerbals at low base pitches must all stay in the crew range
            float[] st = { 0.864f, 0.87f, 0.88f, 0.88f, 0.90f, 0.95f, 1.0f, 1.07f };
            float[] sm = DcMath.SpreadPitches(st, 0.09f, DcMath.CrewPitchMin, DcMath.CrewSpreadMax);
            float sLo = float.MaxValue, sHi = 0f;
            for (int i = 0; i < st.Length; i++) { sLo = Math.Min(sLo, st[i] * sm[i]); sHi = Math.Max(sHi, st[i] * sm[i]); }
            Check(sLo >= DcMath.CrewPitchMin - 1e-4f && sHi <= DcMath.CrewSpreadMax + 1e-4f,
                  "voices: a big crew is spread inside the crew range (the gap shrinks), nobody under the floor",
                  sLo.ToString("0.000") + " .. " + sHi.ToString("0.000"));
            RuntimeDelivery mcCalm = RuntimeDelivery.For("mc"), mcPanic = RuntimeDelivery.For(RuntimeDelivery.KindFor("mc", "panic", "chatter", "chatter"));
            RuntimeDelivery mT = RuntimeDelivery.For(RuntimeDelivery.KindFor("m", "tense", "chatter", "chatter"));
            RuntimeDelivery fP = RuntimeDelivery.For(RuntimeDelivery.KindFor("f", "panic", "chatter", "chatter"));
            RuntimeDelivery mC = RuntimeDelivery.For(RuntimeDelivery.KindFor("m", "calm", "callout", "staging"));
            bool same = RuntimeDelivery.KindFor("m", "calm", "chatter", "chatter") == "m" && RuntimeDelivery.KindFor("f", "none", "chatter", "x") == "f"
                && mcCalm.Tempo == 1.0 && mcCalm.NoiseScale == RuntimeDelivery.KerbalNoise && mcCalm.PitchSt == 4.5 && mcCalm.SpeakerId == 0
                && mcPanic.Tempo == 1.0 && mcPanic.PitchSt == 4.5 && mcPanic.SpeakerId == 0 && !mcPanic.Sharpen
                && Math.Abs(mT.LengthScale - 1.0) < 1e-9 && mT.PitchSt == 0 && mT.Sharpen
                && fP.Kind == "f.panic" && fP.SpeakerId == RuntimeDelivery.KerbalScared && fP.NoiseScale == RuntimeDelivery.KerbalNoise && RuntimeDelivery.For("m.tense", true).NoiseScale == RuntimeDelivery.TenseNoise && fP.Tempo == 1.0 && fP.PitchSt == 4.5
                && mC.Tempo == 1.0 && mC.PitchSt == 7.0 && mC.SpeakerId == 0
                && RuntimeDelivery.KindFor("mc", "calm", "chatter", "countdown") == null && RuntimeDelivery.BaseKind("m.tense") == "m";
            Check(same, "voices: the loñapsE voices keep their own pace and pitch in every band, and countdown uses recordings", "");
            {
                // the sad mood: only for a loss, only when the voice has it, in the calm process with the same settings
                Func<string, string, string, string> kindOf = (speaker, mood, ev) => RuntimeDelivery.KindFor(speaker, mood, "chatter", ev);
                bool without = kindOf("m", "tense", "crew_lost") == "m.tense" && kindOf("mc", "calm", "after_loss") == "mc";
                const string config = "{\"num_speakers\": 5, \"speaker_id_map\": { \"calm\": 0,\n \"tense\": 1, \"scared\": 2, \"joke\": 3, \"sad\": 4 }, \"other\": {\"sad\": 9}}";
                bool read = RuntimeDelivery.SpeakerNamed(config, "sad") == 4 && RuntimeDelivery.SpeakerNamed("{\"speaker_id_map\": {\"calm\": 0}, \"x\": {\"sad\": 9}}", "sad") == -1 && RuntimeDelivery.SpeakerNamed(null, "sad") == -1;
                bool wasEnglish = RuntimeSpeech.English, wasTower = RuntimeDelivery.TowerOnAir;
                try
                {
                    RuntimeSpeech.English = false; RuntimeDelivery.TowerOnAir = false;
                    foreach (RuntimeDelivery d in RuntimeDelivery.All) RuntimeDelivery.SadSpeakers[d.Voice] = d.Kind == "m" || d.Kind == "f" ? 4 : 1;
                    bool with = kindOf("m", "tense", "crew_lost") == "m.sad" && kindOf("f", "panic", "crew_lost") == "f.sad" && kindOf("mc", "tense", "vessel_lost") == "mc.sad"
                                && kindOf("mc", "calm", "after_loss") == "mc.sad" && kindOf("mc", "calm", "probe_lost") == "mc.sad" && kindOf("f", "calm", "mate_lost") == "f.sad"
                                && kindOf("mc", "tense", "part_lost") == "mc.tense" && kindOf("mc", "calm", "lost_crash") == "mc" && kindOf("m", "calm", "chatter") == "m";
                    RuntimeDelivery.TowerOnAir = true;
                    with &= kindOf("mc", "tense", "crew_lost") == "tower.sad" && kindOf("mc", "calm", "chatter") == "tower";
                    bool process = true;
                    foreach (string who in new[] { "m", "f", "mc", "tower" })
                    {
                        RuntimeDelivery calmly = RuntimeDelivery.For(who, false), sad = RuntimeDelivery.For(who + ".sad", false);
                        process &= RuntimeDelivery.ProcessKind(who + ".sad", false) == who && sad.SpeakerId == (who == "m" || who == "f" ? 4 : 1) && sad.Voice == calmly.Voice && sad.LengthScale == calmly.LengthScale
                                   && sad.NoiseScale == calmly.NoiseScale && sad.NoiseW == calmly.NoiseW && sad.PitchSt == calmly.PitchSt && !sad.Sharpen;
                    }
                    RuntimeSpeech.English = true; RuntimeDelivery.TowerOnAir = false;
                    bool english = kindOf("m", "tense", "crew_lost") == "m.tense" && kindOf("mc", "calm", "after_loss") == "mc";
                    Check(without && read && with && process && english, "voices: a loss is sad when the voice learned it, in the calm process, and English stays as it was",
                          without + " " + read + " " + with + " " + process + " " + english);
                }
                finally { RuntimeSpeech.English = wasEnglish; RuntimeDelivery.TowerOnAir = wasTower; RuntimeDelivery.SadSpeakers.Clear(); }
            }
            {
                string panic = RuntimeDelivery.KindFor("m", "panic", "warning", "chatter"), process = RuntimeDelivery.ProcessKind(panic, false), enProcess = RuntimeDelivery.ProcessKind(panic, true);
                RuntimeDelivery calm = RuntimeDelivery.For("m", false), scared = RuntimeDelivery.For(panic, false), proc = RuntimeDelivery.For(process, false);
                Check(panic == "m.panic" && process == "m" && enProcess == "m.tense" && calm.SpeakerId == 0 && RuntimeDelivery.For("m.tense", false).SpeakerId == 1 && scared.SpeakerId == 2 && !scared.Sharpen && !calm.Sharpen
                      && scared.Voice == proc.Voice && scared.LengthScale == proc.LengthScale && scared.NoiseScale == proc.NoiseScale && scared.NoiseW == proc.NoiseW && scared.PitchSt == proc.PitchSt,
                      "voices: a scared man is a mood in the calm process, with the same Piper settings", "");
                RuntimeDelivery enScared = RuntimeDelivery.For(panic, true), enTense = RuntimeDelivery.For(enProcess, true);
                Check(enScared.SpeakerId == 410 && enScared.LengthScale == enTense.LengthScale && enScared.NoiseScale == enTense.NoiseScale && enScared.NoiseW == enTense.NoiseW && enScared.PitchSt == enTense.PitchSt && !enTense.Sharpen,
                      "voices: English panic still sounds like English tense", "");
                Check(RuntimeDelivery.KindFor("f", PacingRules.VoiceBand("tense", true), "warning", "chatter") == "f.panic" && RuntimeDelivery.KindFor("m", PacingRules.VoiceBand("tense", false), "warning", "chatter") == "m.tense",
                      "voices: a kerbal who panics says every tense line scared", "");
                Check(RuntimeDelivery.For("f", false).SayAgain && RuntimeDelivery.For("f.tense", false).SayAgain && RuntimeDelivery.For("f.panic", false).SayAgain && !RuntimeDelivery.For("f.callout", false).SayAgain
                      && !RuntimeDelivery.For("m", false).SayAgain && !RuntimeDelivery.For("mc", false).SayAgain && !RuntimeDelivery.For("f", true).SayAgain, "voices: only Seratna says a line with a break again, and never a callout", "");
                // a vowel of 1.5 s, in the middle 25 ms of it are noise or silence
                Func<int, float[]> vowel = what =>
                {
                    var wave = new float[33075];
                    var hiss = new Random(3);
                    double turn = 0;
                    for (int at = 0; at < wave.Length; at++)
                    {
                        bool odd = at > 16000 && at < 16000 + 22050 * 0.025;
                        turn += 210.0 / 22050;
                        for (int over = 1; over < 8; over++) wave[at] += (float)(0.2 / over * Math.Sin(2 * Math.PI * over * turn));
                        if (odd && what == 1) wave[at] = (float)(hiss.NextDouble() - 0.5);
                        if (odd && what == 2) wave[at] = 0;
                    }
                    return wave;
                };
                int clean = VoiceCracks.Count(vowel(0), 22050), noisy = VoiceCracks.Count(vowel(1), 22050), pause = VoiceCracks.Count(vowel(2), 22050);
                Check(clean == 0 && noisy == 1 && pause == 0 && VoiceCracks.Count(null, 22050) == 0 && VoiceCracks.Count(new float[100], 22050) == 0 && VoiceCracks.Count(new float[22050], 22050) == 0,
                      "voices: a break in a vowel is found, a pause is not one", clean + " " + noisy + " " + pause);
            }
            {
                RuntimeDelivery fT = RuntimeDelivery.For("f.tense", false), fS = RuntimeDelivery.For("f.panic", false), fC = RuntimeDelivery.For("f", false);
                Check(fT.SpeakerId == 1 && fT.PitchSt == 0 && fT.Sharpen && Math.Abs(fT.LengthScale - 1.0) < 1e-9
                      && RuntimeDelivery.ProcessKind("f.panic", false) == "f" && fS.SpeakerId == 2 && !fS.Sharpen && fS.Voice == fC.Voice && fS.PitchSt == fC.PitchSt
                      && fS.LengthScale == fC.LengthScale && fS.NoiseScale == fC.NoiseScale && fS.NoiseW == fC.NoiseW, "voices: the women have the same three moods as the men", null);
                RuntimeDelivery enS = RuntimeDelivery.For("f.panic", true), enT = RuntimeDelivery.For(RuntimeDelivery.ProcessKind("f.panic", true), true);
                Check(enT.Kind == "f.tense" && enS.SpeakerId == enT.SpeakerId && enS.PitchSt == enT.PitchSt && enS.LengthScale == enT.LengthScale && enS.NoiseScale == enT.NoiseScale
                      && enS.NoiseW == enT.NoiseW && enS.HighCutHz == enT.HighCutHz, "voices: a scared English woman still sounds like a tense one", null);
            }
            {
                RuntimeDelivery enM = RuntimeDelivery.For("m.tense", true), enMc = RuntimeDelivery.For("mc", true);
                RuntimeDelivery esM = RuntimeDelivery.For("m.tense", false), esMc = RuntimeDelivery.For("mc", false);
                Check(enM.Voice == "en_US-libritts-high" && enM.SpeakerId == 410 && enMc.SpeakerId == 400 && esM.SpeakerId == RuntimeDelivery.KerbalTense
                      && RuntimeDelivery.For("f", true).Voice == "en_US-ljspeech-high" && RuntimeDelivery.For("f", true).SpeakerId == -1
                      && enM.PitchSt == 8.0 && Math.Abs(enM.Tempo - 1.10) < 1e-9
                      && Math.Abs(enM.LengthScale - Math.Pow(2, 8 / 12.0) / 1.15 / 1.10) < 1e-9 && Math.Abs(esM.LengthScale - 1.0) < 1e-9
                      && enMc.NoiseW == 0.5 && esMc.NoiseW == RuntimeDelivery.KerbalNoiseW && enMc.NoiseScale == RuntimeDelivery.McLivelyNoise
                      && RuntimeDelivery.AllEnglish.Length == RuntimeDelivery.All.Length,
                      "voices: English mode has a voice and speaker for every kind, a little stretch, its own rhythm in every band", "");
                bool was = RuntimeSpeech.English;
                RuntimeSpeech.English = true;
                bool byFlag = RuntimeDelivery.For("mc").Voice == "en_US-libritts-high";
                RuntimeSpeech.English = false;
                byFlag &= RuntimeDelivery.For("mc").Voice == "lonapse-lortnoc-medium";
                RuntimeSpeech.English = was;
                Check(byFlag, "voices: the English flag picks the voice set", "");
                string enSp = RuntimeSpeech.SpokenEnglish("‹Jebediah›, closing at 12 m/s. We're 82 km up, 2.3 km/s. EVA ready, Commander Valentina.");
                Check(enSp == "Jebediah, closing at 12 meters per second. We're 82 kilometers up, 2.3 kilometers per second. E V A ready, Commander Valentina."
                      && RuntimeSpeech.SpokenEnglish(null) == "" && RuntimeSpeech.SpokenEnglish("  ") == ""
                      && RuntimeSpeech.SpokenEnglish("The km sign, Kim's m/s.") == "The km sign, Kim's m/s.",
                      "speech: English mode reads the subtitle, units in full only after a number", enSp);
                string foreign = RuntimeSpeech.SpokenEnglish("Good work, Союз. [CWA] F-16 pack 飞机 is home, 天宫 too.");
                Check(foreign.IndexOf("Soyus", StringComparison.Ordinal) >= 0 && foreign.IndexOf("Tien Gong", StringComparison.Ordinal) >= 0
                      && foreign.StartsWith("Good work, ", StringComparison.Ordinal) && foreign.IndexOf("F-16 pack ", StringComparison.Ordinal) >= 0
                      && !System.Linq.Enumerable.Any(foreign, c => char.IsLetter(c) && c > '\u024F')
                      && RuntimeSpeech.ForeignRespelled("Jebediah, café") == "Jebediah, café",
                      "speech: English mode respells Russian and Chinese names in Latin letters, Latin text stays", foreign);
            }
            // every kind a line can ask for is loaded at the save start, and the crew kinds fit the worker cap: a flight
            // never stops a Piper process and loads a model again (that cut the audio)
            var kinds = new HashSet<string>();
            foreach (string who in new[] { "m", "f", "mc" })
                foreach (string band in new[] { "calm", "tense", "panic", "none" })
                    foreach (string sev in new[] { "chatter", "warning", "callout" })
                        kinds.Add(RuntimeDelivery.ProcessKind(RuntimeDelivery.KindFor(who, band, sev, "chatter")));
            kinds.Add(RuntimeDelivery.KindFor("mc", "calm", "chatter", "tower_ready"));
            bool covered = true;
            foreach (string k in kinds) if (Array.IndexOf(RuntimeDelivery.Kinds, k) < 0) covered = false;
            Check(covered && kinds.Count == RuntimeDelivery.Kinds.Length,
                  "voices: every runtime kind is loaded at the save start and fits the Piper worker cap", kinds.Count + " kinds");
        }
        // a value of 1: the noun after it is singular, in both languages ("un kilómetro", "1 minute")
        var plural = new List<string>();
        var pluralRe = new System.Text.RegularExpressions.Regex(@"\b(un|1) (kilómetros|metros|minutos|grados|puntos|fondos|piezas|contratos|kerbals|meters|minutes|degrees|points|funds|parts|contracts)\b");
        foreach (RuntimeTemplate t in rtAll)
        for (int v = 0; v < t.Versions.Count; v++)
        {
            var one = new Dictionary<string, double>();
            foreach (string k in RuntimeLines.NumberSlots) one[k] = 1;
            string a1, a2;
            if (RuntimeLines.Fill(t, v, one, fullN, out a1, out a2) && (pluralRe.IsMatch(a1) || pluralRe.IsMatch(a2))) plural.Add(t.Id + ": " + a1 + " / " + a2);
        }
        string o1, o2;
        RuntimeLines.Fill(rtAll.Find(t => t.Id == "orbit_period"), new Dictionary<string, double> { { "period_min", 1.04 } }, null, out o1, out o2);
        string m1, m2;
        RuntimeLines.Fill(rtAll.Find(t => t.Id == "orbit"), 1, new Dictionary<string, double> { { "alt_km", 15e6 } },
                          new Dictionary<string, string[]> { { "body", new[] { "Kérbol", "Kerbol" } } }, out m1, out m2);
        Check(m1 == "Os vemos a quince millones de kilómetros sobre ⟪Kérbol⟫." && m2 == "We see you 15 million km above Kerbol.",
              "runtime voice: a value in millions: \"quince millones de kilómetros\", \"15 million km\"", m1 + " / " + m2);
        Check(plural.Count == 0 && o1 == "Una vuelta completa os lleva un minuto." && o2 == "One full orbit takes you 1 minute.",
              "runtime voice: a value of 1 takes the singular noun", string.Join(" ; ", plural.ToArray()) + " | " + o1 + " / " + o2);
        Check(RuntimeLines.ExperimentId("temperatureScan@KerbinSrfLanded") == "temperatureScan"
              && RuntimeLines.ExperimentWords("cometSample_long")[1] == "comet sample" && RuntimeLines.ExperimentWords("modThing")[0] == "experimento",
              "runtime voice: experiment words from the subject id", null);
        Check(RuntimeLines.ScienceSituation("crewReport@KerbinSrfLandedLaunchPad") == 1 && RuntimeLines.ScienceSituation("crewReport@KerbinSrfSplashedWater") == 2
              && RuntimeLines.ScienceSituation("crewReport@KerbinFlyingLowShores") == 3 && RuntimeLines.ScienceSituation("crewReport@KerbinFlyingHigh") == 4
              && RuntimeLines.ScienceSituation("evaReport@MunInSpaceLow") == 5 && RuntimeLines.ScienceSituation("crewReport@SunInSpaceHigh") == 6
              && RuntimeLines.ScienceSituation("asteroidSample@PotatoRoid") == 0 && RuntimeLines.ScienceSituation(null) == 0,
              "runtime voice: {sci_sit} from the situation in the subject id", null);
        // extra rows (Phrases/Extra) in the source format after the built table: both parse, lonapse_text is made
        var mixed = new List<string> {
            "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tphase\tcause\ttrait\tpersona\ttopic\tcore\tbeep\tspanish\tlonapse_text\tfolder\tbody\tenglish",
            "a_1\tchatter\tchatter\tcalm\tmc\ta\t1\tm\tany\tany\tany\tany\tany\tany\t\tHola.\taloH.\tcontrol/calm\t\tHello.",
            "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tphase\tcause\tspanish\tenglish",
            "x_1\tchatter\tchatter\tcalm\tmc\tx\t1\tm\torbit\tany\tSaludos para {body}.\tSay hi to {body}.",
        };
        var mixErr = new List<string>();
        PhraseTable mt = PhraseTable.Parse(mixed, mixErr);
        PhraseEntry x1 = mt.Get("x_1");
        Check(mixErr.Count == 0 && mt.Count == 2 && x1 != null && x1.LonapseText == LonapseText.ReverseText(x1.Spanish) && x1.Folder == "control/calm",
              "runtime voice: extra rows in the source format parse after the built table", string.Join(" ; ", mixErr.ToArray()));
        Check(RuntimeDelivery.For("mc").Voice == "lonapse-lortnoc-medium" && RuntimeDelivery.For("f").Voice == "lonapse-seratna-medium" && RuntimeDelivery.For("m").Voice == "lonapse-noiro-medium" && Math.Abs(RuntimeDelivery.For("m").LengthScale - Math.Pow(2, 7 / 12.0)) < 1e-9
              && RuntimeDelivery.For("x") == null, "runtime voice: delivery per kind like the build (voice, length scale)", null);
    }
}
